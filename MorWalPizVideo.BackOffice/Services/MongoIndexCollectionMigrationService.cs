using System.IO.Compression;
using System.Security.Cryptography;
using Microsoft.Extensions.Options;
using MongoDB.Bson;
using MongoDB.Bson.Serialization;
using MongoDB.Driver;
using MorWalPizVideo.Domain;
using MorWalPizVideo.Models.Configuration;
using MorWalPizVideo.Models.Constraints;

namespace MorWalPizVideo.BackOffice.Services;

public sealed record MongoIndexCollectionMigrationResult(
    string MigrationId,
    string Collection,
    string Status,
    string BackupBlobName,
    string BackupSha256,
    int DocumentCount,
    IReadOnlyList<string> RecreatedIndexes,
    IReadOnlyList<MongoIndexDuplicateGroup> DuplicateGroups,
    bool RecoveryRequired,
    string? FailureCode,
    string? Message);

public sealed record MongoIndexDuplicateGroup(string IndexKey, string KeyHash, long Count);

public sealed class MongoIndexCollectionMigrationException(string message) : Exception(message);

public sealed class MongoIndexCollectionMigrationService(
    IMongoDatabase database,
    IBlobService blobService,
    IOptions<BlobStorageOptions> blobOptions,
    ILogger<MongoIndexCollectionMigrationService> logger)
{
    private const int BackupFormatVersion = 1;
    private const int MaximumDocumentCount = 5000;
    private const int MaximumDocumentBytes = 8 * 1024 * 1024;
    private const int MaximumBackupBytes = 12 * 1024 * 1024;
    private const int InsertBatchSize = 100;
    private const string ApprovalToken = "migrate-approved-indexes";

    private static readonly HashSet<string> AllowedCollections =
    [
        DbCollections.BlogPosts,
        DbCollections.Pages,
        DbCollections.ChannelNavigations,
        DbCollections.BackOfficeQuickActionPreferences,
        DbCollections.CustomForms,
        DbCollections.Feedback,
        DbCollections.WorkshopOperations
    ];

    private static readonly HashSet<string> RestorableIndexOptions =
    [
        "name",
        "key",
        "unique",
        "sparse",
        "partialFilterExpression",
        "expireAfterSeconds",
        "v",
        "ns",
        "background"
    ];

    private readonly BlobStorageOptions storage = blobOptions.Value;

    public async Task<MongoIndexCollectionMigrationResult> MigrateAsync(
        string collectionName,
        string migrationId,
        string approvalToken,
        bool confirmDataRewrite,
        bool confirmConcurrentWriteRisk,
        IReadOnlyList<string>? shardKeyFields,
        bool confirmUnsharded,
        CancellationToken cancellationToken)
    {
        ValidateRequest(collectionName, migrationId, approvalToken, confirmDataRewrite, confirmConcurrentWriteRisk);
        ValidateRecoveryContainer();

        var targetEntries = MongoIndexOperationsService.Manifest
            .Where(entry => entry.Collection == collectionName && entry.Unique)
            .ToArray();
        if (targetEntries.Length == 0)
            throw new MongoIndexCollectionMigrationException("The selected collection has no approved unique indexes to migrate.");

        var collection = database.GetCollection<BsonDocument>(collectionName);
        var collectionInfo = await GetCollectionInfoAsync(collectionName, cancellationToken);
        if (collectionInfo is null)
            throw new MongoIndexCollectionMigrationException("The selected collection does not exist.");
        var effectiveShardKey = ResolveShardKey(collectionInfo, shardKeyFields, confirmUnsharded);
        ValidateUniqueIndexesForShardKey(targetEntries, effectiveShardKey);

        var originalIndexes = await ListIndexesAsync(collection, cancellationToken);
        EnsureIndexesCanBeRestored(originalIndexes);
        var documents = await ReadDocumentsAsync(collection, cancellationToken);
        ValidateUniqueIndexedValues(documents, targetEntries);
        var duplicateGroups = await FindDuplicateGroupsAsync(collection, targetEntries, cancellationToken);
        if (duplicateGroups.Count > 0)
        {
            return new MongoIndexCollectionMigrationResult(
                migrationId,
                collectionName,
                "blocked_duplicates",
                string.Empty,
                string.Empty,
                documents.Count,
                [],
                duplicateGroups,
                false,
                "duplicate_unique_keys",
                "Duplicate unique-index keys were found. No data or indexes were changed.");
        }

        var indexesToCreate = targetEntries
            .Where(entry => !originalIndexes.Any(index =>
                index.GetValue("name", string.Empty).AsString == entry.Name &&
                MongoIndexOperationsService.HasExpectedDefinition(index, entry)))
            .ToArray();
        if (indexesToCreate.Length == 0)
        {
            return new MongoIndexCollectionMigrationResult(
                migrationId,
                collectionName,
                "already_current",
                string.Empty,
                string.Empty,
                documents.Count,
                [],
                [],
                false,
                null,
                "All approved unique indexes for this collection already match the manifest.");
        }

        var indexesToDrop = originalIndexes
            .Where(index => index.GetValue("name", string.Empty).AsString != "_id_")
            .Where(index => indexesToCreate.Any(entry =>
                index.GetValue("name", string.Empty).AsString == entry.Name ||
                (index.TryGetValue("key", out var keys) &&
                 keys.IsBsonDocument &&
                 keys.AsBsonDocument.Equals(entry.Keys))))
            .GroupBy(index => index.GetValue("name", string.Empty).AsString, StringComparer.Ordinal)
            .Select(group => group.First())
            .ToArray();

        var documentFingerprint = CalculateDocumentsFingerprint(documents);
        var backup = BuildBackupDocument(migrationId, collectionName, collectionInfo, originalIndexes, documents);
        var backupBytes = Compress(backup.ToBson());
        if (backupBytes.Length > MaximumBackupBytes)
            throw new MongoIndexCollectionMigrationException(
                $"The compressed backup exceeds the {MaximumBackupBytes} byte safety limit.");

        var backupBlobName = GetBackupBlobName(migrationId);
        await EnsureBackupDoesNotExistAsync(backupBlobName, cancellationToken);
        await UploadAndVerifyBackupAsync(backupBlobName, backupBytes, cancellationToken);
        var backupHash = Convert.ToHexString(SHA256.HashData(backupBytes)).ToLowerInvariant();

        var currentDocuments = await ReadDocumentsAsync(collection, cancellationToken);
        if (!string.Equals(documentFingerprint, CalculateDocumentsFingerprint(currentDocuments), StringComparison.Ordinal))
        {
            return BuildResult(
                migrationId,
                collectionName,
                "aborted_changed_before_rewrite",
                backupBlobName,
                backupHash,
                documents.Count,
                [],
                [],
                false,
                "source_changed",
                "The collection changed while the backup was being verified. No data or indexes were changed.");
        }

        var rewriteStarted = false;
        try
        {
            rewriteStarted = true;
            await collection.DeleteManyAsync(
                FilterDefinition<BsonDocument>.Empty,
                cancellationToken);
            if (await collection.CountDocumentsAsync(
                    FilterDefinition<BsonDocument>.Empty,
                    cancellationToken: cancellationToken) != 0)
            {
                throw new MongoIndexCollectionMigrationException(
                    "The collection was not empty after document removal; a concurrent writer may be active.");
            }

            foreach (var index in indexesToDrop)
                await collection.Indexes.DropOneAsync(index["name"].AsString, cancellationToken);

            foreach (var entry in indexesToCreate)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (await collection.CountDocumentsAsync(
                        FilterDefinition<BsonDocument>.Empty,
                        cancellationToken: cancellationToken) != 0)
                {
                    throw new MongoIndexCollectionMigrationException(
                        "A concurrent write was detected before unique index creation.");
                }

                await collection.Indexes.CreateOneAsync(BuildIndexModel(entry), cancellationToken: cancellationToken);
            }

            await InsertDocumentsAsync(collection, documents, cancellationToken);
            var restoredDocuments = await ReadDocumentsAsync(collection, cancellationToken);
            if (!string.Equals(documentFingerprint, CalculateDocumentsFingerprint(restoredDocuments), StringComparison.Ordinal))
                throw new MongoIndexCollectionMigrationException("Restored document verification did not match the backup.");

            var finalIndexes = await ListIndexesAsync(collection, cancellationToken);
            var missingIndexes = targetEntries.Where(entry => !finalIndexes.Any(index =>
                index.GetValue("name", string.Empty).AsString == entry.Name &&
                MongoIndexOperationsService.HasExpectedDefinition(index, entry))).ToArray();
            if (missingIndexes.Length > 0)
                throw new MongoIndexCollectionMigrationException(
                    $"Post-migration index verification failed for: {string.Join(", ", missingIndexes.Select(entry => entry.Key))}.");

            return BuildResult(
                migrationId,
                collectionName,
                "completed",
                backupBlobName,
                backupHash,
                documents.Count,
                indexesToCreate.Select(entry => entry.Name).ToArray(),
                [],
                false,
                null,
                "Backup verified, indexes reconciled, and all documents restored and verified.");
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            if (rewriteStarted)
                await TryRestoreBackupAsync(collection, backup, migrationId);
            throw;
        }
        catch (Exception exception)
        {
            var recoveryRequired = rewriteStarted;
            if (rewriteStarted)
            {
                try
                {
                    await RestoreSnapshotAsync(collection, backup, CancellationToken.None);
                    recoveryRequired = false;
                }
                catch (Exception recoveryException)
                {
                    logger.LogCritical(
                        recoveryException,
                        "Mongo index migration {MigrationId} failed at {Collection}; restore from recovery blob {BackupBlobName}",
                        migrationId,
                        collectionName,
                        backupBlobName);
                }
            }

            logger.LogError(
                exception,
                "Mongo index migration {MigrationId} failed at {Collection}; recovery required: {RecoveryRequired}",
                migrationId,
                collectionName,
                recoveryRequired);
            return BuildResult(
                migrationId,
                collectionName,
                "failed",
                backupBlobName,
                backupHash,
                documents.Count,
                [],
                [],
                recoveryRequired,
                exception is MongoException mongoException
                    ? $"mongo_error_{(mongoException is MongoCommandException command ? command.Code : 0)}"
                    : exception.GetType().Name,
                recoveryRequired
                    ? "The collection could not be fully restored. Use the migration ID with the restore endpoint and retain the private backup."
                    : "The migration failed and the original snapshot was restored. The private backup is retained.");
        }
    }

    public async Task<MongoIndexCollectionMigrationResult> RestoreAsync(
        string migrationId,
        string collectionName,
        string approvalToken,
        bool confirmDataRewrite,
        CancellationToken cancellationToken)
    {
        ValidateCollection(collectionName);
        ValidateMigrationId(migrationId);
        if (!string.Equals(approvalToken, ApprovalToken, StringComparison.Ordinal))
            throw new MongoIndexCollectionMigrationException($"ApprovalToken must be '{ApprovalToken}'.");
        if (!confirmDataRewrite)
            throw new MongoIndexCollectionMigrationException("ConfirmDataRewrite must be true before a collection restore.");
        ValidateRecoveryContainer();

        var (backup, backupBytes) = await DownloadBackupAsync(migrationId, cancellationToken);
        ValidateBackup(backup, migrationId, collectionName);
        EnsureIndexesCanBeRestored(backup["indexes"].AsBsonArray.Select(value => value.AsBsonDocument));
        var collection = database.GetCollection<BsonDocument>(collectionName);
        if (await GetCollectionInfoAsync(collectionName, cancellationToken) is null)
            throw new MongoIndexCollectionMigrationException("The selected collection does not exist; collection recreation is not supported.");

        try
        {
            await RestoreSnapshotAsync(collection, backup, cancellationToken);
            return BuildResult(
                migrationId,
                collectionName,
                "restored",
                GetBackupBlobName(migrationId),
                Convert.ToHexString(SHA256.HashData(backupBytes)).ToLowerInvariant(),
                backup["documents"].AsBsonArray.Count,
                [],
                [],
                false,
                null,
                "The backed-up documents and indexes were restored and verified.");
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            try
            {
                await RestoreSnapshotAsync(collection, backup, CancellationToken.None);
            }
            catch (Exception recoveryException)
            {
                logger.LogCritical(
                    recoveryException,
                    "Mongo collection restore {MigrationId} was cancelled and recovery retry failed for {Collection}",
                    migrationId,
                    collectionName);
            }

            throw;
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            logger.LogCritical(
                exception,
                "Manual Mongo collection restore {MigrationId} failed for {Collection}; recovery blob {BackupBlobName} remains available",
                migrationId,
                collectionName,
                GetBackupBlobName(migrationId));
            return BuildResult(
                migrationId,
                collectionName,
                "restore_failed",
                GetBackupBlobName(migrationId),
                Convert.ToHexString(SHA256.HashData(backupBytes)).ToLowerInvariant(),
                backup["documents"].AsBsonArray.Count,
                [],
                [],
                true,
                exception is MongoException mongoException
                    ? $"mongo_error_{(mongoException is MongoCommandException command ? command.Code : 0)}"
                    : exception.GetType().Name,
                "Restore failed partway. Keep the private backup and retry only after reviewing the current collection state.");
        }
    }

    internal static IReadOnlyList<MongoIndexManifestEntry> GetUniqueMigrationEntries(string collectionName)
    {
        ValidateCollection(collectionName);
        return MongoIndexOperationsService.Manifest
            .Where(entry => entry.Collection == collectionName && entry.Unique)
            .ToArray();
    }

    private static void ValidateRequest(
        string collectionName,
        string migrationId,
        string approvalToken,
        bool confirmDataRewrite,
        bool confirmConcurrentWriteRisk)
    {
        ValidateCollection(collectionName);
        ValidateMigrationId(migrationId);
        if (!string.Equals(approvalToken, ApprovalToken, StringComparison.Ordinal))
            throw new MongoIndexCollectionMigrationException($"ApprovalToken must be '{ApprovalToken}'.");
        if (!confirmDataRewrite)
            throw new MongoIndexCollectionMigrationException("ConfirmDataRewrite must be true.");
        if (!confirmConcurrentWriteRisk)
            throw new MongoIndexCollectionMigrationException(
                "ConfirmConcurrentWriteRisk must be true. The operation does not pause application writers.");
    }

    private static IReadOnlyList<string> ResolveShardKey(
        BsonDocument collectionInfo,
        IReadOnlyList<string>? requestedShardKeyFields,
        bool confirmUnsharded)
    {
        var options = collectionInfo.GetValue("options", new BsonDocument());
        var shardKey = options.IsBsonDocument &&
            options.AsBsonDocument.TryGetValue("shardKey", out var optionsShardKey)
                ? optionsShardKey
                : collectionInfo.GetValue("shardKey", BsonNull.Value);

        IReadOnlyList<string>? actualFields = shardKey.IsBsonDocument
            ? shardKey.AsBsonDocument.Names.ToArray()
            : null;
        if (shardKey is not BsonNull && !shardKey.IsBsonDocument)
            throw new MongoIndexCollectionMigrationException(
                "The collection shard-key metadata has an unsupported shape; no data was changed.");

        if (actualFields is { Count: > 0 })
        {
            if (requestedShardKeyFields is { Count: > 0 } &&
                !actualFields.SequenceEqual(requestedShardKeyFields, StringComparer.Ordinal))
                throw new MongoIndexCollectionMigrationException(
                "ShardKeyFields does not match the collection metadata; no data was changed.");
            return actualFields;
        }

        if (requestedShardKeyFields is { Count: > 0 })
            return requestedShardKeyFields;
        if (confirmUnsharded)
            return [];

        throw new MongoIndexCollectionMigrationException(
            "The provider did not return a shard key. Supply ShardKeyFields from Azure or explicitly confirm ConfirmUnsharded.");
    }

    internal static void ValidateUniqueIndexesForShardKey(
        IReadOnlyList<MongoIndexManifestEntry> entries,
        IReadOnlyList<string> shardKeyFields)
    {
        if (shardKeyFields.Count == 0)
            return;

        foreach (var entry in entries)
        {
            var indexFields = entry.Keys.Names.ToArray();
            if (indexFields.Length < shardKeyFields.Count ||
                !shardKeyFields.SequenceEqual(indexFields.Take(shardKeyFields.Count), StringComparer.Ordinal))
                throw new MongoIndexCollectionMigrationException(
                $"Unique index '{entry.Key}' must start with the collection shard key ({string.Join(", ", shardKeyFields)}); no data was changed.");
        }
    }

    private static void ValidateUniqueIndexedValues(
        IReadOnlyList<BsonDocument> documents,
        IReadOnlyList<MongoIndexManifestEntry> entries)
    {
        foreach (var entry in entries)
        {
            foreach (var key in entry.Keys)
            {
                if (key.Name.Contains('.', StringComparison.Ordinal))
                    throw new MongoIndexCollectionMigrationException(
                        $"Unique index '{entry.Key}' uses a nested key and requires a separately reviewed migration.");

                if (documents.Any(document =>
                        document.TryGetValue(key.Name, out var value) &&
                        value.BsonType == BsonType.Array))
                    throw new MongoIndexCollectionMigrationException(
                        $"Unique index '{entry.Key}' has array-valued data; a separate multikey duplicate audit is required.");
            }
        }
    }

    private static void ValidateCollection(string collectionName)
    {
        if (string.IsNullOrWhiteSpace(collectionName) || !AllowedCollections.Contains(collectionName))
            throw new MongoIndexCollectionMigrationException("The collection is not allowlisted for migration.");
    }

    private static void ValidateMigrationId(string migrationId)
    {
        if (!Guid.TryParse(migrationId, out var parsed) || parsed == Guid.Empty)
            throw new MongoIndexCollectionMigrationException("MigrationId must be a non-empty GUID.");
    }

    private void ValidateRecoveryContainer()
    {
        if (string.IsNullOrWhiteSpace(storage.RecoveryContainerName))
            throw new MongoIndexCollectionMigrationException("BlobStorage:RecoveryContainerName must be configured.");

        var publicContainers = new[]
        {
            storage.ContainerName,
            storage.SponsorContainerName,
            storage.PageContainerName,
            storage.UploadContainerName,
            storage.SocialAssetContainerName
        };
        if (publicContainers.Any(container =>
                !string.IsNullOrWhiteSpace(container) &&
                string.Equals(container, storage.RecoveryContainerName, StringComparison.OrdinalIgnoreCase)))
            throw new MongoIndexCollectionMigrationException("The recovery container must not be a public content container.");
    }

    private async Task<BsonDocument?> GetCollectionInfoAsync(string collectionName, CancellationToken cancellationToken)
    {
        var cursor = await database.ListCollectionsAsync(
            new ListCollectionsOptions { Filter = new BsonDocument("name", collectionName) },
            cancellationToken);
        var collections = await cursor.ToListAsync(cancellationToken);
        return collections.FirstOrDefault();
    }

    private static async Task<List<BsonDocument>> ListIndexesAsync(
        IMongoCollection<BsonDocument> collection,
        CancellationToken cancellationToken)
    {
        var cursor = await collection.Indexes.ListAsync(cancellationToken);
        return await cursor.ToListAsync(cancellationToken);
    }

    private static async Task<List<BsonDocument>> ReadDocumentsAsync(
        IMongoCollection<BsonDocument> collection,
        CancellationToken cancellationToken)
    {
        var documents = new List<BsonDocument>();
        var totalBytes = 0L;
        using var cursor = await collection.Find(FilterDefinition<BsonDocument>.Empty)
            .ToCursorAsync(cancellationToken);
        while (await cursor.MoveNextAsync(cancellationToken))
        {
            foreach (var document in cursor.Current)
            {
                totalBytes += document.ToBson().Length;
                if (documents.Count >= MaximumDocumentCount || totalBytes > MaximumDocumentBytes)
                    throw new MongoIndexCollectionMigrationException(
                        $"The collection exceeds the safety limit of {MaximumDocumentCount} documents or {MaximumDocumentBytes} BSON bytes.");
                documents.Add(document);
            }
        }

        return documents;
    }

    private static async Task<IReadOnlyList<MongoIndexDuplicateGroup>> FindDuplicateGroupsAsync(
        IMongoCollection<BsonDocument> collection,
        IReadOnlyList<MongoIndexManifestEntry> entries,
        CancellationToken cancellationToken)
    {
        var duplicateGroups = new List<MongoIndexDuplicateGroup>();
        foreach (var entry in entries)
        {
            var groupId = new BsonDocument();
            foreach (var key in entry.Keys)
            {
                if (key.Name.Contains('.', StringComparison.Ordinal))
                    throw new MongoIndexCollectionMigrationException(
                        $"Unique index '{entry.Key}' uses a nested key and requires a separately reviewed duplicate audit.");

                groupId.Add(key.Name, new BsonDocument("$ifNull", new BsonArray
                {
                    $"${key.Name}",
                    BsonNull.Value
                }));
            }

            var stages = new List<BsonDocument>();
            if (entry.PartialFilter is not null)
                stages.Add(new BsonDocument("$match", entry.PartialFilter));
            stages.Add(new BsonDocument("$group", new BsonDocument
            {
                { "_id", groupId },
                { "count", new BsonDocument("$sum", 1) }
            }));
            stages.Add(new BsonDocument("$match", new BsonDocument("count", new BsonDocument("$gt", 1))));
            stages.Add(new BsonDocument("$limit", 20));

            var duplicates = await collection.Aggregate<BsonDocument>(
                    stages,
                    new AggregateOptions { MaxTime = TimeSpan.FromSeconds(30) })
                .ToListAsync(cancellationToken);
            duplicateGroups.AddRange(duplicates.Select(duplicate => new MongoIndexDuplicateGroup(
                entry.Key,
                Convert.ToHexString(SHA256.HashData(duplicate["_id"].ToBson())).ToLowerInvariant(),
                duplicate["count"].ToInt64())));
        }

        return duplicateGroups;
    }

    private static void EnsureIndexesCanBeRestored(IEnumerable<BsonDocument> indexes)
    {
        foreach (var index in indexes.Where(index => index.GetValue("name", string.Empty).AsString != "_id_"))
        {
            var unsupported = index.Names
                .Where(name => !RestorableIndexOptions.Contains(name))
                .ToArray();
            if (unsupported.Length > 0)
                throw new MongoIndexCollectionMigrationException(
                    $"Index '{index.GetValue("name", string.Empty).AsString}' has unsupported restore option(s): {string.Join(", ", unsupported)}.");
            if (index.Contains("collation"))
                throw new MongoIndexCollectionMigrationException(
                    $"Index '{index.GetValue("name", string.Empty).AsString}' uses collation, which is not supported by this migration endpoint.");
        }
    }

    private static BsonDocument BuildBackupDocument(
        string migrationId,
        string collectionName,
        BsonDocument collectionInfo,
        IReadOnlyList<BsonDocument> indexes,
        IReadOnlyList<BsonDocument> documents) =>
        new()
        {
            { "formatVersion", BackupFormatVersion },
            { "migrationId", Guid.Parse(migrationId).ToString("N") },
            { "collection", collectionName },
            { "capturedAtUtc", DateTime.UtcNow },
            { "collectionInfo", collectionInfo.DeepClone() },
            { "indexes", new BsonArray(indexes.Select(index => index.DeepClone())) },
            { "documents", new BsonArray(documents.Select(document => document.DeepClone())) }
        };

    private static byte[] Compress(byte[] input)
    {
        using var output = new MemoryStream();
        using (var gzip = new GZipStream(output, CompressionLevel.Optimal, leaveOpen: true))
            gzip.Write(input);
        return output.ToArray();
    }

    private async Task UploadAndVerifyBackupAsync(
        string backupBlobName,
        byte[] backupBytes,
        CancellationToken cancellationToken)
    {
        await blobService.UploadImageAsync(
            backupBlobName,
            new MemoryStream(backupBytes, writable: false),
            storage.RecoveryContainerName,
            cancellationToken);

        var download = await blobService.DownloadWithMetadataAsync(
            backupBlobName,
            storage.RecoveryContainerName,
            cancellationToken);
        if (!download.IsSuccess || download.Content is null)
            throw new MongoIndexCollectionMigrationException(
                $"The recovery backup could not be verified in Blob Storage ({download.Status}).");

        await using var content = download.Content;
        using var verified = new MemoryStream();
        await content.CopyToAsync(verified, cancellationToken);
        if (!CryptographicOperations.FixedTimeEquals(
                SHA256.HashData(backupBytes),
                SHA256.HashData(verified.ToArray())))
            throw new MongoIndexCollectionMigrationException("The recovery backup checksum did not match after upload.");

        _ = ReadBackup(verified.ToArray());
    }

    private async Task EnsureBackupDoesNotExistAsync(string backupBlobName, CancellationToken cancellationToken)
    {
        var existing = await blobService.DownloadWithMetadataAsync(
            backupBlobName,
            storage.RecoveryContainerName,
            cancellationToken);
        if (existing.Status == BlobDownloadStatus.NotFound)
            return;

        existing.Content?.Dispose();
        throw new MongoIndexCollectionMigrationException(
            existing.IsSuccess
                ? "This MigrationId already has a recovery backup. Use a new MigrationId; backups are never overwritten."
                : $"The recovery container could not be checked ({existing.Status}); no migration was started.");
    }

    private async Task<(BsonDocument Backup, byte[] Compressed)> DownloadBackupAsync(
        string migrationId,
        CancellationToken cancellationToken)
    {
        var blobName = GetBackupBlobName(migrationId);
        var download = await blobService.DownloadWithMetadataAsync(
            blobName,
            storage.RecoveryContainerName,
            cancellationToken);
        if (!download.IsSuccess || download.Content is null)
            throw new MongoIndexCollectionMigrationException(
                $"The recovery backup could not be downloaded ({download.Status}).");

        await using var content = download.Content;
        using var buffer = new MemoryStream();
        await content.CopyToAsync(buffer, cancellationToken);
        var compressed = buffer.ToArray();
        return (ReadBackup(compressed), compressed);
    }

    internal static BsonDocument ReadBackup(byte[] compressed)
    {
        using var source = new MemoryStream(compressed);
        using var gzip = new GZipStream(source, CompressionMode.Decompress);
        using var decompressed = new MemoryStream();
        var buffer = new byte[81920];
        int read;
        while ((read = gzip.Read(buffer, 0, buffer.Length)) > 0)
        {
            if (decompressed.Length + read > MaximumBackupBytes)
                throw new MongoIndexCollectionMigrationException("The recovery backup exceeds the decompression safety limit.");
            decompressed.Write(buffer, 0, read);
        }
        decompressed.Position = 0;
        return BsonSerializer.Deserialize<BsonDocument>(decompressed);
    }

    private static void ValidateBackup(BsonDocument backup, string migrationId, string collectionName)
    {
        if (backup.GetValue("formatVersion", 0).ToInt32() != BackupFormatVersion ||
            backup.GetValue("migrationId", string.Empty).AsString != Guid.Parse(migrationId).ToString("N") ||
            backup.GetValue("collection", string.Empty).AsString != collectionName ||
            !backup.TryGetValue("documents", out var documents) ||
            !documents.IsBsonArray ||
            !backup.TryGetValue("indexes", out var indexes) ||
            !indexes.IsBsonArray)
            throw new MongoIndexCollectionMigrationException(
                "The recovery blob does not match the requested migration and collection.");
    }

    private static async Task RestoreSnapshotAsync(
        IMongoCollection<BsonDocument> collection,
        BsonDocument backup,
        CancellationToken cancellationToken)
    {
        var originalIndexes = backup["indexes"].AsBsonArray
            .Select(value => value.AsBsonDocument)
            .Where(index => index.GetValue("name", string.Empty).AsString != "_id_")
            .ToArray();
        EnsureIndexesCanBeRestored(originalIndexes);

        await collection.DeleteManyAsync(FilterDefinition<BsonDocument>.Empty, cancellationToken);
        var currentIndexes = await ListIndexesAsync(collection, cancellationToken);
        foreach (var index in currentIndexes.Where(index => index.GetValue("name", string.Empty).AsString != "_id_"))
            await collection.Indexes.DropOneAsync(index["name"].AsString, cancellationToken);

        foreach (var index in originalIndexes)
            await collection.Indexes.CreateOneAsync(BuildIndexModel(index), cancellationToken: cancellationToken);

        var documents = backup["documents"].AsBsonArray
            .Select(value => value.AsBsonDocument)
            .ToArray();
        await InsertDocumentsAsync(collection, documents, cancellationToken);
        var restored = await ReadDocumentsAsync(collection, cancellationToken);
        if (!string.Equals(
                CalculateDocumentsFingerprint(documents),
                CalculateDocumentsFingerprint(restored),
                StringComparison.Ordinal))
            throw new MongoIndexCollectionMigrationException("Restored documents do not match the recovery backup.");
    }

    private async Task TryRestoreBackupAsync(
        IMongoCollection<BsonDocument> collection,
        BsonDocument backup,
        string migrationId)
    {
        try
        {
            await RestoreSnapshotAsync(collection, backup, CancellationToken.None);
        }
        catch (Exception exception)
        {
            logger.LogCritical(
                exception,
                "Mongo index migration {MigrationId} was cancelled and automatic restore failed",
                migrationId);
        }
    }

    private static CreateIndexModel<BsonDocument> BuildIndexModel(MongoIndexManifestEntry entry)
    {
        var options = new CreateIndexOptions<BsonDocument>
        {
            Name = entry.Name,
            Unique = entry.Unique,
            Collation = entry.Collation,
            ExpireAfter = entry.ExpireAfter,
            PartialFilterExpression = entry.PartialFilter is null
                ? null
                : new BsonDocumentFilterDefinition<BsonDocument>(entry.PartialFilter)
        };
        return new CreateIndexModel<BsonDocument>(entry.Keys, options);
    }

    private static CreateIndexModel<BsonDocument> BuildIndexModel(BsonDocument specification)
    {
        var options = new CreateIndexOptions<BsonDocument>
        {
            Name = specification["name"].AsString,
            Unique = specification.GetValue("unique", false).ToBoolean(),
            Sparse = specification.GetValue("sparse", false).ToBoolean(),
            ExpireAfter = specification.TryGetValue("expireAfterSeconds", out var expiration)
                ? TimeSpan.FromSeconds(expiration.ToInt64())
                : null,
            PartialFilterExpression = specification.TryGetValue("partialFilterExpression", out var partialFilter)
                ? new BsonDocumentFilterDefinition<BsonDocument>(partialFilter.AsBsonDocument)
                : null
        };
        return new CreateIndexModel<BsonDocument>(specification["key"].AsBsonDocument, options);
    }

    private static async Task InsertDocumentsAsync(
        IMongoCollection<BsonDocument> collection,
        IReadOnlyList<BsonDocument> documents,
        CancellationToken cancellationToken)
    {
        for (var offset = 0; offset < documents.Count; offset += InsertBatchSize)
        {
            var batch = documents.Skip(offset).Take(InsertBatchSize).ToArray();
            await collection.InsertManyAsync(
                batch,
                new InsertManyOptions { IsOrdered = true },
                cancellationToken);
        }
    }

    private static string CalculateDocumentsFingerprint(IEnumerable<BsonDocument> documents)
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        foreach (var document in documents
                     .OrderBy(item => item.GetValue("_id", BsonNull.Value).ToJson(), StringComparer.Ordinal))
        {
            var bytes = document.ToBson();
            hash.AppendData(BitConverter.GetBytes(bytes.Length));
            hash.AppendData(bytes);
        }

        return Convert.ToHexString(hash.GetHashAndReset()).ToLowerInvariant();
    }

    private static string GetBackupBlobName(string migrationId) =>
        $"mongo-index-recovery/{Guid.Parse(migrationId):N}.bson.gz";

    private static MongoIndexCollectionMigrationResult BuildResult(
        string migrationId,
        string collectionName,
        string status,
        string backupBlobName,
        string backupSha256,
        int documentCount,
        IReadOnlyList<string> recreatedIndexes,
        IReadOnlyList<MongoIndexDuplicateGroup> duplicateGroups,
        bool recoveryRequired,
        string? failureCode,
        string? message) =>
        new(
            migrationId,
            collectionName,
            status,
            backupBlobName,
            backupSha256,
            documentCount,
            recreatedIndexes,
            duplicateGroups,
            recoveryRequired,
            failureCode,
            message);
}
