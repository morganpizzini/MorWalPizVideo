using MorWalPizVideo.Domain.FreezerAnalysis;

namespace FreezerAnalysis.Api.Services;

public sealed class FreezerAccountDeletionService(
    IFreezerAnalysisRepository repository,
    IFreezerPrivateObjectStorage objectStorage)
{
    public async Task DeleteAccountAsync(string accountId, CancellationToken cancellationToken)
    {
        var unreferencedObjects = await repository.DeleteAccountDataAsync(accountId, cancellationToken);
        foreach (var reference in unreferencedObjects)
            await objectStorage.DeleteAsync(reference, cancellationToken);

        await repository.CompleteAccountDeletionAsync(accountId, cancellationToken);
    }
}
