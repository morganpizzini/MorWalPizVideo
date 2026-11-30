using MorWalPizVideo.ShootingRange.Contracts;
using MorWalPizVideo.ShootingRange.Models;

namespace MorWalPizVideo.ShootingRange.Services;

public sealed partial class ShootingRangeService
{
    private const int MaximumCardEntrances = 10000;

    public async Task<IReadOnlyList<int>> GetCardSizesAsync(CancellationToken cancellationToken) =>
        (await GetConfigAsync(cancellationToken)).CardSizes.Order().ToArray();

    public Task<IReadOnlyList<int>> SaveCardSizesAsync(string actorId, IReadOnlyList<int>? sizes, CancellationToken cancellationToken) =>
        AdminMutationAsync(actorId, async () =>
        {
            if (sizes is null || sizes.Count > 100 || sizes.Any(size => size is < 1 or > MaximumCardEntrances) ||
                sizes.Distinct().Count() != sizes.Count)
                throw new ArgumentException("Card sizes must be distinct positive integers no greater than 10000.");
            var config = await GetConfigAsync(cancellationToken);
            await repositories.Configs.ReplaceAsync(config with { CardSizes = sizes.Order().ToList() }, cancellationToken);
            return (IReadOnlyList<int>)sizes.Order().ToArray();
        }, cancellationToken);

    public Task<CardProfileDto> GetCardProfileAsync(string userId, CancellationToken cancellationToken) =>
        repositories.ExecuteGuardedAsync(async () =>
        {
            await RequireApprovedMemberAsync(userId, cancellationToken);
            return await BuildCardProfileAsync(userId, cancellationToken);
        }, cancellationToken);

    public Task<CardProfileDto> GetAdminCardProfileAsync(string actorId, string userId, CancellationToken cancellationToken) =>
        AdminMutationAsync(actorId, async () =>
        {
            if (await repositories.Users.GetAsync(userId, cancellationToken) is null)
                throw new KeyNotFoundException("User not found.");
            return await BuildCardProfileAsync(userId, cancellationToken);
        }, cancellationToken);

    private async Task<CardProfileDto> BuildCardProfileAsync(string userId, CancellationToken cancellationToken)
    {
        var cards = (await repositories.Cards.GetAllAsync(cancellationToken)).Where(card => card.UserId == userId).ToArray();
        var usages = (await repositories.CardUsages.GetAllAsync(cancellationToken)).Where(usage => usage.UserId == userId).ToArray();
        var requests = (await repositories.CardRequests.GetAllAsync(cancellationToken))
            .Where(request => request.UserId == userId).OrderByDescending(request => request.CreationDateTime)
            .Select(ToCardRequest).ToArray();
        var config = await GetConfigAsync(cancellationToken);
        return new(config.CardSizes.Order().ToArray(),
            cards.OrderBy(card => card.IssuedUtc).ThenBy(card => card.Id, StringComparer.Ordinal)
                .Select(card => ToCard(card, usages)).ToArray(), requests, config.TimeZone);
    }

    public Task<CardUsagePageDto> GetCardUsageAsync(string userId, string cardId, int page, int pageSize, CancellationToken cancellationToken) =>
        repositories.ExecuteGuardedAsync(async () =>
        {
            await RequireApprovedMemberAsync(userId, cancellationToken);
            ValidatePage(page, pageSize);
            if (page > int.MaxValue / pageSize) throw new ArgumentOutOfRangeException(nameof(page));
            var card = await repositories.Cards.GetAsync(cardId, cancellationToken);
            if (card is null || card.UserId != userId) throw new KeyNotFoundException("Card not found.");
            var (items, total) = await repositories.CardUsages.GetUsagePageAsync(
                userId, cardId, checked(page * pageSize), pageSize, cancellationToken);
            return new CardUsagePageDto(items, page, pageSize, total);
        }, cancellationToken);

    public Task RequestCardAsync(string userId, int entrances, CancellationToken cancellationToken) =>
        repositories.ExecuteGuardedAsync(async () =>
        {
            await RequireApprovedMemberAsync(userId, cancellationToken);
            await RequireOfferedSizeAsync(entrances, cancellationToken);
            if ((await repositories.CardRequests.GetAllAsync(cancellationToken))
                .Any(request => request.UserId == userId && request.Status == ShootingRangeCardRequestStatus.Pending))
                throw new InvalidOperationException("A card request is already pending.");
            await repositories.CardRequests.InsertAsync(new ShootingRangeCardRequest
            {
                Id = ShootingRangeIds.NewId(), UserId = userId, Entrances = entrances
            }, cancellationToken);
            return true;
        }, cancellationToken);

    public Task<IReadOnlyList<CardRequestDto>> GetPendingCardRequestsAsync(string actorId, CancellationToken cancellationToken) =>
        AdminMutationAsync(actorId, async () => (IReadOnlyList<CardRequestDto>)(await repositories.CardRequests.GetAllAsync(cancellationToken))
            .Where(request => request.Status == ShootingRangeCardRequestStatus.Pending)
            .OrderBy(request => request.CreationDateTime).Select(ToCardRequest).ToArray(), cancellationToken);

    public Task DecideCardRequestAsync(string actorId, string id, bool? approved, bool? isPaid, CancellationToken cancellationToken) =>
        AdminMutationAsync(actorId, async () =>
        {
            var request = await repositories.CardRequests.GetAsync(id, cancellationToken) ?? throw new KeyNotFoundException("Card request not found.");
            if (request.Status != ShootingRangeCardRequestStatus.Pending)
                throw new InvalidOperationException("This card request has already been decided.");
            if (!approved.HasValue) throw new ArgumentException("Choose whether to approve the request.");
            if (approved.Value && !isPaid.HasValue) throw new ArgumentException("Choose whether the card is marked paid.");
            if (approved.Value)
                await CreateCardAsync(request.UserId, request.Entrances, isPaid!.Value, request.Id, cancellationToken);
            await repositories.CardRequests.ReplaceAsync(request with
            {
                Status = approved.Value ? ShootingRangeCardRequestStatus.Approved : ShootingRangeCardRequestStatus.Rejected
            }, cancellationToken);
            return true;
        }, cancellationToken);

    public Task AssignCardAsync(string actorId, string userId, int entrances, bool? isPaid, CancellationToken cancellationToken) =>
        AdminMutationAsync(actorId, async () =>
        {
            if (!isPaid.HasValue) throw new ArgumentException("Choose whether the card is marked paid.");
            await RequireOfferedSizeAsync(entrances, cancellationToken);
            await CreateCardAsync(userId, entrances, isPaid.Value, null, cancellationToken);
            return true;
        }, cancellationToken);

    public Task SetCardPaidAsync(string actorId, string cardId, bool? isPaid, CancellationToken cancellationToken) =>
        AdminMutationAsync(actorId, async () =>
        {
            if (!isPaid.HasValue) throw new ArgumentException("Choose whether the card is marked paid.");
            var card = await repositories.Cards.GetAsync(cardId, cancellationToken) ?? throw new KeyNotFoundException("Card not found.");
            await repositories.Cards.ReplaceAsync(card with { IsPaid = isPaid.Value }, cancellationToken);
            return true;
        }, cancellationToken);

    private async Task CreateCardAsync(string userId, int entrances, bool isPaid, string? requestId, CancellationToken cancellationToken)
    {
        var user = await repositories.Users.GetAsync(userId, cancellationToken);
        if (user is not { Status: ShootingRangeAccountStatus.Approved, ForcePasswordChange: false })
            throw new InvalidOperationException("The card owner must be an approved account.");
        await repositories.Cards.InsertAsync(new ShootingRangeCard
        {
            Id = ShootingRangeIds.NewId(), UserId = userId, Entrances = entrances, IsPaid = isPaid,
            IssuedUtc = repositories.Clock.GetUtcNow().UtcDateTime, RequestId = requestId
        }, cancellationToken);
    }

    private async Task RequireOfferedSizeAsync(int entrances, CancellationToken cancellationToken)
    {
        if (!(await GetConfigAsync(cancellationToken)).CardSizes.Contains(entrances))
            throw new InvalidOperationException("This card size is not currently offered.");
    }

    private async Task ApplyCardToBookingAsync(ShootingRangeBooking booking, CancellationToken cancellationToken)
    {
        var usages = await repositories.CardUsages.GetAllAsync(cancellationToken);
        var card = (await repositories.Cards.GetAllAsync(cancellationToken))
            .Where(item => item.UserId == booking.UserId && usages.Count(usage => usage.CardId == item.Id) < item.Entrances)
            .OrderBy(item => item.IssuedUtc).ThenBy(item => item.Id, StringComparer.Ordinal).FirstOrDefault();
        if (card is not null)
            await repositories.CardUsages.InsertAsync(new ShootingRangeCardUsage
            {
                Id = ShootingRangeIds.NewId(), UserId = booking.UserId, CardId = card.Id, BookingId = booking.Id
            }, cancellationToken);
    }

    private async Task<bool> ApplyNoShowCardChoiceAsync(ShootingRangeBooking booking, bool? countEntrance, CancellationToken cancellationToken)
    {
        var usage = (await repositories.CardUsages.GetAllAsync(cancellationToken)).SingleOrDefault(item => item.BookingId == booking.Id);
        if (usage is null)
        {
            if (booking.CardEntranceReturned && countEntrance == true)
                throw new InvalidOperationException("The card entrance was already returned. Refresh the booking.");
            return booking.CardEntranceReturned;
        }
        if (!countEntrance.HasValue) throw new InvalidOperationException("Choose whether to count the card entrance.");
        if (!countEntrance.Value) await repositories.CardUsages.DeleteUsageAsync(usage.Id, cancellationToken);
        return !countEntrance.Value;
    }

    private static CardDto ToCard(ShootingRangeCard card, IReadOnlyCollection<ShootingRangeCardUsage> usages) =>
        new(card.Id, card.UserId, card.Entrances, card.Entrances - usages.Count(usage => usage.CardId == card.Id), card.IsPaid, card.IssuedUtc);

    private static CardRequestDto ToCardRequest(ShootingRangeCardRequest request) =>
        new(request.Id, request.UserId, request.Entrances, request.Status, request.CreationDateTime);
}
