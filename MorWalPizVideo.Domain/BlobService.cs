using Microsoft.Extensions.Options;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using MorWalPizVideo.Models.Configuration;
using Azure;
using Azure.Core;
using Azure.Storage.Blobs;
using Azure.Storage.Blobs.Models;
using Azure.Storage.Sas;
using System.Security.Cryptography;

namespace MorWalPizVideo.Domain
{
    public enum BlobDownloadStatus
    {
        Success,
        NotFound,
        Forbidden,
        Unavailable,
        ChecksumMismatch
    }

    public sealed record BlobDownloadResult(
        BlobDownloadStatus Status,
        Stream? Content = null,
        string? ContentType = null,
        string? ETag = null,
        IReadOnlyDictionary<string, string>? Metadata = null)
    {
        public bool IsSuccess => Status == BlobDownloadStatus.Success;
    }

    public interface IBlobService
    {
        public Task<List<string>> GetImagesInFolderAsync(string folderName, CancellationToken cancellationToken = default);
        public Task UploadImagesAsync(string filePath, MemoryStream stream, bool loadInMatchFolder = false, CancellationToken cancellationToken = default);
        public Task UploadImageAsync(string filePath, MemoryStream stream, string containerName, CancellationToken cancellationToken = default);
        public Task DeleteImageAsync(string filePath, bool loadInMatchFolder = false, CancellationToken cancellationToken = default);
        public Task DeleteImageAsync(string filePath, string containerName, CancellationToken cancellationToken = default);
        public string GetImageUrl(string filePath, bool loadInMatchFolder = false);
        public string GetImageUrl(string filePath, string containerName);
        public Task<Stream?> DownloadImageAsync(string filePath, bool loadInMatchFolder = false, CancellationToken cancellationToken = default);
        public Task<BlobDownloadResult> DownloadWithMetadataAsync(string filePath, bool loadInMatchFolder = false, CancellationToken cancellationToken = default);
        public Task<BlobDownloadResult> DownloadWithMetadataAsync(string filePath, string containerName, CancellationToken cancellationToken = default);
        public Task<string> CreateReadSasUrlAsync(string filePath, TimeSpan lifetime, CancellationToken cancellationToken = default);
    }

    public enum BlobMockOutcome
    {
        Success,
        TransientFailure,
        PermanentFailure,
        MalformedResponse
    }

    public class BlobServiceMock : IBlobService
    {
        private sealed record StoredBlob(byte[] Content, string ContentType, IReadOnlyDictionary<string, string> Metadata);

        private readonly Dictionary<string, StoredBlob> blobs = new(StringComparer.OrdinalIgnoreCase);
        private readonly object sync = new();
        public string? LastContainerName { get; private set; }

        public BlobMockOutcome Outcome { get; set; } = BlobMockOutcome.Success;

        public Task<List<string>> GetImagesInFolderAsync(string folderName, CancellationToken cancellationToken = default)
        {
            ThrowIfConfigured(cancellationToken);
            lock (sync)
            {
                var normalizedFolder = folderName.Trim().Trim('/');
                if (normalizedFolder.Length == 0)
                    return Task.FromResult(new List<string>());

                var prefix = normalizedFolder + "/";
                return Task.FromResult(blobs.Keys
                    .Where(path => path.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                    .Select(path => $"mock://blob/{path}")
                    .ToList());
            }
        }

        public Task UploadImagesAsync(string filePath, MemoryStream stream, bool loadInMatchFolder = false, CancellationToken cancellationToken = default)
            => UploadAsync(filePath, stream, cancellationToken);

        public Task UploadImageAsync(string filePath, MemoryStream stream, string containerName, CancellationToken cancellationToken = default)
        {
            LastContainerName = containerName;
            return UploadAsync(filePath, stream, cancellationToken);
        }

        public Task DeleteImageAsync(string filePath, bool loadInMatchFolder = false, CancellationToken cancellationToken = default)
        {
            ThrowIfConfigured(cancellationToken);
            lock (sync)
                blobs.Remove(filePath);
            return Task.CompletedTask;
        }

        public string GetImageUrl(string filePath, bool loadInMatchFolder = false) => $"mock://blob/{filePath}";

        public Task DeleteImageAsync(string filePath, string containerName, CancellationToken cancellationToken = default)
        {
            LastContainerName = containerName;
            return DeleteImageAsync(filePath, false, cancellationToken);
        }

        public string GetImageUrl(string filePath, string containerName) => GetImageUrl(filePath);

        public async Task<Stream?> DownloadImageAsync(string filePath, bool loadInMatchFolder = false, CancellationToken cancellationToken = default)
        {
            var result = await DownloadWithMetadataAsync(filePath, loadInMatchFolder, cancellationToken);
            return result.IsSuccess ? result.Content : null;
        }

        public Task<BlobDownloadResult> DownloadWithMetadataAsync(string filePath, bool loadInMatchFolder = false, CancellationToken cancellationToken = default)
        {
            ThrowIfConfigured(cancellationToken);
            lock (sync)
            {
                if (!blobs.TryGetValue(filePath, out var blob))
                    return Task.FromResult(new BlobDownloadResult(BlobDownloadStatus.NotFound));

                if (Outcome == BlobMockOutcome.MalformedResponse)
                    return Task.FromResult(new BlobDownloadResult(BlobDownloadStatus.ChecksumMismatch, Metadata: blob.Metadata));

                return Task.FromResult(new BlobDownloadResult(
                    BlobDownloadStatus.Success,
                    new MemoryStream(blob.Content.ToArray()),
                    blob.ContentType,
                    $"\"{Convert.ToHexString(SHA256.HashData(blob.Content)).ToLowerInvariant()}\"",
                    new Dictionary<string, string>(blob.Metadata, StringComparer.OrdinalIgnoreCase)));
            }
        }

        public Task<BlobDownloadResult> DownloadWithMetadataAsync(
            string filePath,
            string containerName,
            CancellationToken cancellationToken = default)
        {
            LastContainerName = containerName;
            return DownloadWithMetadataAsync(filePath, false, cancellationToken);
        }

        public Task<string> CreateReadSasUrlAsync(string filePath, TimeSpan lifetime, CancellationToken cancellationToken = default)
        {
            ThrowIfConfigured(cancellationToken);
            var expiresAt = DateTimeOffset.UtcNow.Add(lifetime);
            return Task.FromResult($"mock://blob/{filePath}?sp=r&se={Uri.EscapeDataString(expiresAt.ToString("O"))}");
        }

        private Task UploadAsync(string filePath, MemoryStream stream, CancellationToken cancellationToken)
        {
            ThrowIfConfigured(cancellationToken);
            var content = stream.ToArray();
            var metadata = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                ["sha256"] = Convert.ToHexString(SHA256.HashData(content)).ToLowerInvariant()
            };
            lock (sync)
                blobs[filePath] = new StoredBlob(content, GetContentType(filePath), metadata);
            return Task.CompletedTask;
        }

        private void ThrowIfConfigured(CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (Outcome == BlobMockOutcome.TransientFailure)
                throw new RequestFailedException(503, "Configured transient blob failure.");
            if (Outcome == BlobMockOutcome.PermanentFailure)
                throw new RequestFailedException(500, "Configured permanent blob failure.");
        }

        private static string GetContentType(string filePath) => Path.GetExtension(filePath).ToLowerInvariant() switch
        {
            ".jpg" or ".jpeg" => "image/jpeg",
            ".png" => "image/png",
            ".webp" => "image/webp",
            _ => "application/octet-stream"
        };
    }
    public class BlobService : IBlobService
    {
        private readonly BlobStorageOptions _options;
        private readonly BlobServiceClient _serviceClient;
        private readonly ILogger<BlobService> _logger;

        public BlobService(
            IOptions<BlobStorageOptions> options,
            BlobServiceClient serviceClient,
            ILogger<BlobService> logger)
        {
            _options = options.Value;
            _serviceClient = serviceClient;
            _logger = logger;
        }

        public async Task<List<string>> GetImagesInFolderAsync(string folderName, CancellationToken cancellationToken = default)
        {
            var blobContainerClient = _serviceClient.GetBlobContainerClient(_options.ContainerName);
            var images = new List<string>();
            var normalizedFolder = folderName.Trim().Trim('/');
            if (normalizedFolder.Length == 0)
                return images;

            var prefix = normalizedFolder + "/";
            await foreach (var blobItem in blobContainerClient.GetBlobsAsync(BlobTraits.None, BlobStates.None, prefix: prefix, cancellationToken: cancellationToken))
            {
                if (blobItem.Properties.ContentType?.StartsWith("image/") == true)
                {
                    var blobClient = blobContainerClient.GetBlobClient(blobItem.Name);
                    images.Add(blobClient.Uri.ToString());
                }
            }
            return images;
        }
        public Task UploadImagesAsync(string filePath, MemoryStream stream, bool loadInMatchFolder = false, CancellationToken cancellationToken = default)
        {
            var containerName = loadInMatchFolder ? _options.ContainerName : _options.UploadContainerName;
            return UploadAsync(filePath, stream, containerName, cancellationToken);
        }

        public Task UploadImageAsync(string filePath, MemoryStream stream, string containerName, CancellationToken cancellationToken = default)
        {
            return UploadAsync(filePath, stream, containerName, cancellationToken);
        }

        public async Task DeleteImageAsync(string filePath, string containerName, CancellationToken cancellationToken = default)
        {
            var blobClient = _serviceClient.GetBlobContainerClient(containerName).GetBlobClient(filePath);
            await blobClient.DeleteIfExistsAsync(cancellationToken: cancellationToken);
            _logger.LogInformation(
                "Deleted blob from container {ContainerName} at path {BlobPath}",
                containerName,
                filePath);
        }

        public async Task DeleteImageAsync(string filePath, bool loadInMatchFolder = false, CancellationToken cancellationToken = default)
        {
            var containerName = loadInMatchFolder ? _options.ContainerName : _options.UploadContainerName;
            var blobClient = _serviceClient.GetBlobContainerClient(containerName).GetBlobClient(filePath);
            await blobClient.DeleteIfExistsAsync(cancellationToken: cancellationToken);
            _logger.LogInformation(
                "Deleted blob from container {ContainerName} at path {BlobPath}",
                containerName,
                filePath);
        }

        public string GetImageUrl(string filePath, bool loadInMatchFolder = false)
        {
            var containerName = loadInMatchFolder ? _options.ContainerName : _options.UploadContainerName;
            return _serviceClient.GetBlobContainerClient(containerName).GetBlobClient(filePath).Uri.ToString();
        }

        public string GetImageUrl(string filePath, string containerName) =>
            _serviceClient.GetBlobContainerClient(containerName).GetBlobClient(filePath).Uri.ToString();

        public async Task<Stream?> DownloadImageAsync(string filePath, bool loadInMatchFolder = false, CancellationToken cancellationToken = default)
        {
            try
            {
                var containerName = loadInMatchFolder ? _options.ContainerName : _options.UploadContainerName;
                var blobClient = _serviceClient.GetBlobContainerClient(containerName).GetBlobClient(filePath);
                var response = await blobClient.DownloadStreamingAsync(cancellationToken: cancellationToken);
                return response.Value.Content;
            }
            catch (RequestFailedException exception) when (exception.Status == 404)
            {
                _logger.LogInformation(
                    "Blob not found in container {ContainerName} at path {BlobPath}",
                    loadInMatchFolder ? _options.ContainerName : _options.UploadContainerName,
                    filePath);
                return null;
            }
        }

        public async Task<BlobDownloadResult> DownloadWithMetadataAsync(
            string filePath,
            bool loadInMatchFolder = false,
            CancellationToken cancellationToken = default)
        {
            var containerName = loadInMatchFolder ? _options.ContainerName : _options.UploadContainerName;
            return await DownloadWithMetadataAsync(filePath, containerName, cancellationToken);
        }

        public async Task<BlobDownloadResult> DownloadWithMetadataAsync(
            string filePath,
            string containerName,
            CancellationToken cancellationToken = default)
        {
            try
            {
                var blobClient = _serviceClient.GetBlobContainerClient(containerName).GetBlobClient(filePath);
                var response = await blobClient.DownloadStreamingAsync(cancellationToken: cancellationToken);
                await using var source = response.Value.Content;
                var content = new MemoryStream();
                await source.CopyToAsync(content, cancellationToken);
                content.Position = 0;

                var metadata = new Dictionary<string, string>(response.Value.Details.Metadata, StringComparer.OrdinalIgnoreCase);
                if (metadata.TryGetValue("sha256", out var expectedChecksum) &&
                    !VerifyChecksum(content, expectedChecksum))
                {
                    content.Dispose();
                    _logger.LogError(
                        "Blob checksum verification failed for container {ContainerName} at path {BlobPath}",
                        containerName,
                        filePath);
                    return new BlobDownloadResult(BlobDownloadStatus.ChecksumMismatch, Metadata: metadata);
                }

                return new BlobDownloadResult(
                    BlobDownloadStatus.Success,
                    content,
                    response.Value.Details.ContentType,
                    response.Value.Details.ETag.ToString(),
                    metadata);
            }
            catch (RequestFailedException exception) when (exception.Status == 404)
            {
                return new BlobDownloadResult(BlobDownloadStatus.NotFound);
            }
            catch (RequestFailedException exception) when (exception.Status is 401 or 403)
            {
                _logger.LogWarning(
                    "Blob access was denied for container {ContainerName} at path {BlobPath}",
                    containerName,
                    filePath);
                return new BlobDownloadResult(BlobDownloadStatus.Forbidden);
            }
            catch (RequestFailedException exception)
            {
                _logger.LogError(
                    exception,
                    "Blob service request failed for container {ContainerName} at path {BlobPath}",
                    containerName,
                    filePath);
                return new BlobDownloadResult(BlobDownloadStatus.Unavailable);
            }
        }

        public async Task<string> CreateReadSasUrlAsync(string filePath, TimeSpan lifetime, CancellationToken cancellationToken = default)
        {
            var startsOn = DateTimeOffset.UtcNow.AddMinutes(-5);
            var expiresOn = DateTimeOffset.UtcNow.Add(lifetime);
            var container = _serviceClient.GetBlobContainerClient(_options.ContainerName);
            var blob = container.GetBlobClient(filePath);
            var delegationKey = await _serviceClient.GetUserDelegationKeyAsync(startsOn, expiresOn, cancellationToken);
            var sas = new BlobSasBuilder
            {
                BlobContainerName = container.Name,
                BlobName = filePath,
                Resource = "b",
                StartsOn = startsOn,
                ExpiresOn = expiresOn
            };
            sas.SetPermissions(BlobSasPermissions.Read);
            var query = sas.ToSasQueryParameters(delegationKey.Value, _serviceClient.AccountName);
            return new UriBuilder(blob.Uri) { Query = query.ToString() }.Uri.ToString();
        }

        private async Task UploadAsync(
            string filePath,
            MemoryStream stream,
            string containerName,
            CancellationToken cancellationToken)
        {
            var blobClient = _serviceClient.GetBlobContainerClient(containerName).GetBlobClient(filePath);
            var checksum = Convert.ToHexString(SHA256.HashData(stream.ToArray())).ToLowerInvariant();
            stream.Position = 0;

            await blobClient.UploadAsync(stream, new BlobUploadOptions
            {
                HttpHeaders = new BlobHttpHeaders { ContentType = GetContentType(filePath) },
                Metadata = new Dictionary<string, string>
                {
                    ["sha256"] = checksum,
                    ["sizebytes"] = stream.Length.ToString(System.Globalization.CultureInfo.InvariantCulture),
                    ["uploadedatutc"] = DateTimeOffset.UtcNow.ToString("O")
                }
            }, cancellationToken);

            _logger.LogInformation(
                "Uploaded blob to container {ContainerName} at path {BlobPath} with SHA-256 {Checksum}",
                containerName,
                filePath,
                checksum);
        }

        public static string GetContentType(string filePath) => Path.GetExtension(filePath).ToLowerInvariant() switch
        {
            ".jpg" or ".jpeg" => "image/jpeg",
            ".png" => "image/png",
            ".gif" => "image/gif",
            ".webp" => "image/webp",
            ".mp4" => "video/mp4",
            ".json" => "application/json",
            ".pdf" => "application/pdf",
            _ => "application/octet-stream"
        };

        public static bool VerifyChecksum(Stream content, string expectedChecksum)
        {
            var originalPosition = content.CanSeek ? content.Position : 0;
            if (content.CanSeek)
            {
                content.Position = 0;
            }

            var checksum = Convert.ToHexString(SHA256.HashData(content)).ToLowerInvariant();
            if (content.CanSeek)
            {
                content.Position = originalPosition;
            }

            return string.Equals(checksum, expectedChecksum, StringComparison.OrdinalIgnoreCase);
        }

    }

    public static class BlobStorageClientFactory
    {
        public static BlobServiceClient Create(BlobStorageOptions options, TokenCredential credential)
        {
            if (options.PreferManagedIdentity || string.IsNullOrWhiteSpace(options.ConnectionString))
            {
                if (!Uri.TryCreate(options.Endpoint, UriKind.Absolute, out var endpoint))
                {
                    throw new InvalidOperationException(
                        "BlobStorage:Endpoint is required when managed identity is preferred or no connection string fallback is configured.");
                }

                return new BlobServiceClient(endpoint, credential);
            }

            return new BlobServiceClient(options.ConnectionString);
        }

        public static bool IsConfigured(BlobStorageOptions options) =>
            !string.IsNullOrWhiteSpace(options.Endpoint) ||
            !string.IsNullOrWhiteSpace(options.ConnectionString);
    }

    public sealed class BlobStorageOptionsValidator : IValidateOptions<BlobStorageOptions>
    {
        private readonly bool _requirePrivateContainers;

        public BlobStorageOptionsValidator(bool requirePrivateContainers = false)
        {
            _requirePrivateContainers = requirePrivateContainers;
        }

        public ValidateOptionsResult Validate(string? name, BlobStorageOptions options)
        {
            var failures = new List<string>();
            if (string.IsNullOrWhiteSpace(options.Endpoint) && string.IsNullOrWhiteSpace(options.ConnectionString))
            {
                failures.Add("BlobStorage requires Endpoint or ConnectionString.");
            }

            if ((options.PreferManagedIdentity || string.IsNullOrWhiteSpace(options.ConnectionString)) &&
                (!Uri.TryCreate(options.Endpoint, UriKind.Absolute, out var endpoint) || endpoint.Scheme != Uri.UriSchemeHttps))
            {
                failures.Add("BlobStorage:Endpoint must be an absolute HTTPS URI when managed identity is used.");
            }

            if (string.IsNullOrWhiteSpace(options.ContainerName))
            {
                failures.Add("BlobStorage:ContainerName is required.");
            }

            if (string.IsNullOrWhiteSpace(options.SponsorContainerName))
            {
                failures.Add("BlobStorage:SponsorContainerName is required.");
            }

            if (string.IsNullOrWhiteSpace(options.PageContainerName))
            {
                failures.Add("BlobStorage:PageContainerName is required.");
            }

            if (_requirePrivateContainers && string.IsNullOrWhiteSpace(options.UploadContainerName))
            {
                failures.Add("BlobStorage:UploadContainerName is required by BackOffice.");
            }

            if (_requirePrivateContainers && string.IsNullOrWhiteSpace(options.RecoveryContainerName))
            {
                failures.Add("BlobStorage:RecoveryContainerName is required by BackOffice operations.");
            }

            return failures.Count == 0
                ? ValidateOptionsResult.Success
                : ValidateOptionsResult.Fail(failures);
        }
    }

    public sealed class BlobStorageHealthCheck : IHealthCheck
    {
        private readonly BlobServiceClient _serviceClient;
        private readonly BlobStorageOptions _options;

        public BlobStorageHealthCheck(
            BlobServiceClient serviceClient,
            IOptions<BlobStorageOptions> options)
        {
            _serviceClient = serviceClient;
            _options = options.Value;
        }

        public async Task<HealthCheckResult> CheckHealthAsync(
            HealthCheckContext context,
            CancellationToken cancellationToken = default)
        {
            try
            {
                await _serviceClient
                    .GetBlobContainerClient(_options.ContainerName)
                    .GetPropertiesAsync(cancellationToken: cancellationToken);
                return HealthCheckResult.Healthy(
                    "Blob service is reachable.",
                    new Dictionary<string, object>
                    {
                        ["endpoint"] = _serviceClient.Uri.GetLeftPart(UriPartial.Authority),
                        ["authenticationMode"] = _options.PreferManagedIdentity || string.IsNullOrWhiteSpace(_options.ConnectionString)
                            ? "managed-identity"
                            : "connection-string"
                    });
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception exception)
            {
                return HealthCheckResult.Unhealthy(
                    "Blob service is unavailable.",
                    data: new Dictionary<string, object>
                    {
                        ["endpoint"] = _serviceClient.Uri.GetLeftPart(UriPartial.Authority),
                        ["failureType"] = exception.GetType().Name
                    });
            }
        }
    }
}
