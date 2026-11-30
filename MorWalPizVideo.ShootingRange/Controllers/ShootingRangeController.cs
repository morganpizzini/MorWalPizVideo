using System.Security.Claims;
using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using MorWalPizVideo.ShootingRange.Contracts;
using MorWalPizVideo.ShootingRange.Models;
using MorWalPizVideo.ShootingRange.Repositories;
using MorWalPizVideo.ShootingRange.Security;
using MorWalPizVideo.ShootingRange.Services;

namespace MorWalPizVideo.ShootingRange.Controllers;

[ApiController, Route("api/shooting-range")]
public sealed class ShootingRangeController(ShootingRangeService service, IShootingRangeRepositorySet repositories, ShootingRangeSessions localSessions) : ControllerBase
{
    [HttpGet("csrf"), AllowAnonymous]
    public IActionResult Csrf([FromServices] IAntiforgery antiforgery) => Ok(new { token = antiforgery.GetAndStoreTokens(HttpContext).RequestToken });

    [HttpPost("auth/login"), AllowAnonymous, ValidateAntiForgeryToken, EnableRateLimiting("range-login")]
    public async Task<IActionResult> Login(ShootingRangeLoginRequest request, CancellationToken cancellationToken)
    {
        var transition = await repositories.ExecuteGuardedAsync(async () =>
        {
            var user = await service.AuthenticateAsync(request.Username, request.Password);
            if (user is null) return (User: (ShootingRangeUser?)null, Session: (ShootingRangeLocalSession?)null);
            await localSessions.RevokeAsync(User, cancellationToken);
            var session = await localSessions.CreateSessionAsync(user, cancellationToken);
            return (User: user, Session: session);
        }, cancellationToken);
        if (transition.User is null || transition.Session is null)
            return Unauthorized(new { message = "Credentials invalid or account not approved." });
        await localSessions.SignInAsync(HttpContext, transition.User, transition.Session);
        return Ok(ToAccount(transition.User));
    }

    [HttpGet("auth/session"), Authorize]
    public async Task<IActionResult> Session(CancellationToken cancellationToken)
    {
        var user = await repositories.Users.GetAsync(UserId(), cancellationToken);
        return user is null ? Unauthorized() : Ok(ToAccount(user));
    }

    [HttpPost("auth/logout"), Authorize, ValidateAntiForgeryToken]
    public async Task<IActionResult> Logout(CancellationToken cancellationToken) { await localSessions.RevokeAsync(User, cancellationToken); await HttpContext.SignOutAsync(); return NoContent(); }

    [HttpPost("auth/password"), Authorize, ValidateAntiForgeryToken]
    public async Task<IActionResult> ChangePassword(PasswordChangeRequest request, CancellationToken cancellationToken)
    {
        var transition = await repositories.ExecuteGuardedAsync(async () =>
    {
        var user = await repositories.Users.GetAsync(UserId(), cancellationToken);
        if (user is null || user.Status != ShootingRangeAccountStatus.Approved || !PasswordMatches(user, request.CurrentPassword))
            return (User: (ShootingRangeUser?)null, Session: (ShootingRangeLocalSession?)null);
        var hash = PasswordHashing.HashPassword(request.NewPassword, out var salt);
        var updated = await repositories.Users.ReplaceAsync(user with { PasswordHash = $"{hash}:{salt}", ForcePasswordChange = false, SecurityVersion = Guid.NewGuid().ToString("N") }, cancellationToken);
        await localSessions.RevokeAsync(User, cancellationToken);
        var session = await localSessions.CreateSessionAsync(updated, cancellationToken);
        return (User: updated, Session: session);
        }, cancellationToken);
        if (transition.User is null || transition.Session is null) return Unauthorized();
        await localSessions.SignInAsync(HttpContext, transition.User, transition.Session);
        return NoContent();
    }

    [HttpGet("config"), Authorize]
    public Task<ShootingRangeConfig> Config(CancellationToken cancellationToken) => service.GetConfigAsync(cancellationToken);

    [HttpGet("cards/mine"), Authorize]
    public Task<CardProfileDto> MyCards(CancellationToken cancellationToken) => service.GetCardProfileAsync(UserId(), cancellationToken);

    [HttpGet("cards/{id}/usage"), Authorize]
    public Task<CardUsagePageDto> CardUsage(string id, [FromQuery] int page = 0, [FromQuery] int pageSize = 25, CancellationToken cancellationToken = default) =>
        service.GetCardUsageAsync(UserId(), id, page, pageSize, cancellationToken);

    [HttpPost("card-requests"), Authorize, ValidateAntiForgeryToken]
    public async Task<IActionResult> RequestCard(CardRequestCreate request, CancellationToken cancellationToken)
    {
        await service.RequestCardAsync(UserId(), request.Entrances, cancellationToken);
        return NoContent();
    }

    [HttpGet("admin/card-sizes"), Authorize(Roles = "admin")]
    public async Task<IReadOnlyList<int>> CardSizes(CancellationToken cancellationToken)
    {
        await service.RequireAdminAsync(UserId(), cancellationToken);
        return await service.GetCardSizesAsync(cancellationToken);
    }

    [HttpPut("admin/card-sizes"), Authorize(Roles = "admin"), ValidateAntiForgeryToken]
    public Task<IReadOnlyList<int>> SaveCardSizes(CardSizesRequest request, CancellationToken cancellationToken) =>
        service.SaveCardSizesAsync(UserId(), request.Sizes, cancellationToken);

    [HttpGet("admin/users/{id}/cards"), Authorize(Roles = "admin")]
    public Task<CardProfileDto> UserCards(string id, CancellationToken cancellationToken) =>
        service.GetAdminCardProfileAsync(UserId(), id, cancellationToken);

    [HttpGet("admin/card-requests"), Authorize(Roles = "admin")]
    public Task<IReadOnlyList<CardRequestDto>> PendingCardRequests(CancellationToken cancellationToken) =>
        service.GetPendingCardRequestsAsync(UserId(), cancellationToken);

    [HttpPost("admin/card-requests/{id}/decision"), Authorize(Roles = "admin"), ValidateAntiForgeryToken]
    public async Task<IActionResult> DecideCardRequest(string id, CardRequestDecision request, CancellationToken cancellationToken)
    {
        await service.DecideCardRequestAsync(UserId(), id, request.Approved, request.IsPaid, cancellationToken);
        return NoContent();
    }

    [HttpPost("admin/cards"), Authorize(Roles = "admin"), ValidateAntiForgeryToken]
    public async Task<IActionResult> AssignCard(CardAssignRequest request, CancellationToken cancellationToken)
    {
        await service.AssignCardAsync(UserId(), request.UserId, request.Entrances, request.IsPaid, cancellationToken);
        return NoContent();
    }

    [HttpPost("admin/cards/{id}/paid"), Authorize(Roles = "admin"), ValidateAntiForgeryToken]
    public async Task<IActionResult> SetCardPaid(string id, CardPaidRequest request, CancellationToken cancellationToken)
    {
        await service.SetCardPaidAsync(UserId(), id, request.IsPaid, cancellationToken);
        return NoContent();
    }

    [HttpGet("sessions"), Authorize]
    public Task<SessionsDto> Sessions([FromQuery] DateOnly date, CancellationToken cancellationToken) => service.GetSessionsAsync(date, cancellationToken);

    [HttpGet("availability"), Authorize]
    public Task<AvailabilityDto> Availability([FromQuery] DateOnly date, [FromQuery] string period = "morning", CancellationToken cancellationToken = default) => service.GetAvailabilityAsync(date, period, cancellationToken, User.FindFirstValue(ClaimTypes.NameIdentifier));

    [HttpGet("friends"), Authorize]
    public Task<IReadOnlyList<FriendDto>> Friends(CancellationToken cancellationToken) =>
        service.GetFriendsAsync(UserId(), cancellationToken);

    [HttpPost("friends"), Authorize, ValidateAntiForgeryToken]
    public IActionResult AddFriend()
        => StatusCode(StatusCodes.Status410Gone, new { message = "Use friend requests to establish a friendship." });

    [HttpGet("friend-requests"), Authorize]
    public Task<FriendRequestsDto> FriendRequests(CancellationToken cancellationToken) =>
        service.GetFriendRequestsAsync(UserId(), cancellationToken);

    [HttpPost("friend-requests"), Authorize, ValidateAntiForgeryToken]
    public async Task<IActionResult> CreateFriendRequest(CreateFriendRequest request, CancellationToken cancellationToken)
    {
        try
        {
            await service.RequestFriendAsync(UserId(), request.Username, cancellationToken);
            return NoContent();
        }
        catch (InvalidOperationException)
        {
            return Conflict(new { message = "Unable to create friend request." });
        }
    }

    [HttpDelete("friends/{userId}"), Authorize, ValidateAntiForgeryToken]
    public async Task<IActionResult> RemoveFriend(string userId, CancellationToken cancellationToken)
    {
        try
        {
            await service.RemoveFriendAsync(UserId(), userId, cancellationToken);
            return NoContent();
        }
        catch (InvalidOperationException)
        {
            return Conflict(new { message = "Unable to remove friend." });
        }
    }

    [HttpPost("friend-requests/{id}/accept"), Authorize, ValidateAntiForgeryToken]
    public async Task<IActionResult> AcceptFriendRequest(string id, CancellationToken cancellationToken) =>
        await DecideFriendRequestAsync(id, true, cancellationToken);

    [HttpPost("friend-requests/{id}/decline"), Authorize, ValidateAntiForgeryToken]
    public async Task<IActionResult> DeclineFriendRequest(string id, CancellationToken cancellationToken) =>
        await DecideFriendRequestAsync(id, false, cancellationToken);

    [HttpDelete("friend-requests/{id}"), Authorize, ValidateAntiForgeryToken]
    public async Task<IActionResult> CancelFriendRequest(string id, CancellationToken cancellationToken)
    {
        try
        {
            await service.CancelFriendRequestAsync(UserId(), id, cancellationToken);
            return NoContent();
        }
        catch (InvalidOperationException)
        {
            return Conflict(new { message = "Unable to cancel friend request." });
        }
    }

    [HttpPost("bookings"), Authorize, ValidateAntiForgeryToken]
    public async Task<IActionResult> Book(BookingRequest request, CancellationToken cancellationToken) { try { var booking = await service.CreateBookingAsync(UserId(), request, cancellationToken); return Created($"api/shooting-range/bookings/{booking.Id}", booking); } catch (UnauthorizedAccessException error) { return StatusCode(403, new { message = error.Message }); } catch (InvalidOperationException error) { return Conflict(new { message = error.Message }); } }

    [HttpGet("bookings/mine"), Authorize]
    public Task<IReadOnlyList<MemberBookingDto>> Mine(CancellationToken cancellationToken) => service.GetUserBookingsAsync(UserId(), cancellationToken);

    [HttpPost("bookings/{id}/cancel"), Authorize, ValidateAntiForgeryToken]
    public async Task<IActionResult> CancelBooking(string id, CancellationToken cancellationToken)
    {
        try
        {
            await service.CancelBookingAsync(UserId(), id, cancellationToken);
            return NoContent();
        }
        catch (KeyNotFoundException)
        {
            return NotFound();
        }
        catch (InvalidOperationException error)
        {
            return Conflict(new { message = error.Message });
        }
        catch (UnauthorizedAccessException error)
        {
            return StatusCode(StatusCodes.Status403Forbidden, new { message = error.Message });
        }
    }

    [HttpGet("admin/users"), Authorize(Roles = "admin")]
    public async Task<IReadOnlyList<AdminUserDto>> Users(CancellationToken cancellationToken)
    {
        await service.RequireAdminAsync(UserId(), cancellationToken);
        return (await repositories.Users.GetAllAsync(cancellationToken)).Select(user => new AdminUserDto(user.Id, user.CreationDateTime, user.Username, user.FirstName, user.LastName, user.Status, user.IsAdmin, user.ForcePasswordChange)).ToArray();
    }

    [HttpPost("admin/users/{id}/approve"), Authorize(Roles = "admin"), ValidateAntiForgeryToken]
    public Task<IActionResult> Approve(string id, CancellationToken cancellationToken) => service.AdminMutationAsync<IActionResult>(UserId(), async () => { var user = await repositories.Users.GetAsync(id, cancellationToken); if (user is null) return NotFound(); await repositories.Users.ReplaceAsync(user with { Status = ShootingRangeAccountStatus.Approved }, cancellationToken); return NoContent(); }, cancellationToken);

    [HttpPost("admin/users/{id}/password"), Authorize(Roles = "admin"), ValidateAntiForgeryToken]
    public Task<IActionResult> ResetPassword(string id, AdminPasswordResetRequest request, CancellationToken cancellationToken) => service.AdminMutationAsync<IActionResult>(UserId(), async () => { var user = await repositories.Users.GetAsync(id, cancellationToken); if (user is null) return NotFound(); var hash = PasswordHashing.HashPassword(request.NewPassword, out var salt); await repositories.Users.ReplaceAsync(user with { PasswordHash = $"{hash}:{salt}", ForcePasswordChange = true, SecurityVersion = Guid.NewGuid().ToString("N") }, cancellationToken); return NoContent(); }, cancellationToken);

    [HttpGet("admin/bays"), Authorize(Roles = "admin")]
    public async Task<IReadOnlyList<ShootingRangeBay>> Bays(CancellationToken cancellationToken) { await service.RequireAdminAsync(UserId(), cancellationToken); return await repositories.Bays.GetAllAsync(cancellationToken); }

    [HttpGet("admin/mechanism-types"), Authorize(Roles = "admin")]
    public async Task<IReadOnlyList<MechanismTypeDto>> MechanismTypes(CancellationToken cancellationToken)
    {
        await service.RequireAdminAsync(UserId(), cancellationToken);
        return (await repositories.MechanismTypes.GetAllAsync(cancellationToken))
            .OrderBy(item => item.Name, StringComparer.OrdinalIgnoreCase)
            .Select(item => new MechanismTypeDto(item.Id, item.Name))
            .ToArray();
    }

    [HttpPost("admin/mechanism-types"), Authorize(Roles = "admin"), ValidateAntiForgeryToken]
    public async Task<IActionResult> CreateMechanismType(CreateMechanismTypeRequest request, CancellationToken cancellationToken)
    {
        var mechanismType = await service.CreateMechanismTypeAsync(UserId(), request.Name, cancellationToken);
        return Ok(new MechanismTypeDto(mechanismType.Id, mechanismType.Name));
    }

    [HttpPut("admin/bays/{id}"), Authorize(Roles = "admin"), ValidateAntiForgeryToken]
    public Task<IActionResult> SaveBay(string id, ShootingRangeBay bay, CancellationToken cancellationToken) => service.AdminMutationAsync<IActionResult>(UserId(), async () => { var saved = await repositories.Bays.ReplaceAsync(bay with { Id = id }, cancellationToken); return Ok(saved); }, cancellationToken);

    [HttpGet("admin/config"), Authorize(Roles = "admin")]
    public async Task<ShootingRangeConfig> AdminConfig(CancellationToken cancellationToken) { await service.RequireAdminAsync(UserId(), cancellationToken); return await service.GetConfigAsync(cancellationToken); }

    [HttpPut("admin/config"), Authorize(Roles = "admin"), ValidateAntiForgeryToken]
    public Task<IActionResult> SaveConfig(ShootingRangeConfig config, CancellationToken cancellationToken) => service.AdminMutationAsync<IActionResult>(UserId(), async () =>
    {
        var existing = (await repositories.Configs.GetAllAsync(cancellationToken)).SingleOrDefault();
        var saved = await repositories.Configs.ReplaceAsync(config with
        {
            Id = existing?.Id ?? ShootingRangeIds.NewId(),
            MinimumCancellationDays = existing?.MinimumCancellationDays ?? 0,
            PolicyRevision = existing?.PolicyRevision ?? 0,
            NoShowRules = existing?.NoShowRules ?? [],
            CardSizes = existing?.CardSizes ?? []
        }, cancellationToken);
        return Ok(saved);
    }, cancellationToken);

    [HttpGet("admin/booking-policy"), Authorize(Roles = "admin")]
    public Task<BookingPolicyDto> BookingPolicy(CancellationToken cancellationToken) =>
        service.GetBookingPolicyAsync(UserId(), cancellationToken);

    [HttpPut("admin/booking-policy"), Authorize(Roles = "admin"), ValidateAntiForgeryToken]
    public async Task<IActionResult> SaveBookingPolicy(BookingPolicyRequest request, CancellationToken cancellationToken)
    {
        try
        {
            return Ok(await service.SaveBookingPolicyAsync(UserId(), request, cancellationToken));
        }
        catch (InvalidOperationException error)
        {
            return Conflict(new { message = error.Message });
        }
        catch (ArgumentException error)
        {
            return BadRequest(new { message = error.Message });
        }
    }

    [HttpGet("admin/bookings/no-show-alerts"), Authorize(Roles = "admin")]
    public Task<IReadOnlyList<BookingNoShowAlertDto>> BookingNoShowAlerts(CancellationToken cancellationToken) =>
        service.GetBookingNoShowAlertsAsync(UserId(), cancellationToken);

    [HttpGet("admin/exceptions"), Authorize(Roles = "admin")]
    public async Task<IReadOnlyList<ShootingRangeException>> Exceptions(CancellationToken cancellationToken) { await service.RequireAdminAsync(UserId(), cancellationToken); return await repositories.Exceptions.GetAllAsync(cancellationToken); }

    [HttpPost("admin/exceptions"), Authorize(Roles = "admin"), ValidateAntiForgeryToken]
    public Task<ShootingRangeException> AddException(ShootingRangeException exception, CancellationToken cancellationToken) => service.AdminMutationAsync(UserId(), () => repositories.Exceptions.InsertAsync(exception with { Id = ShootingRangeIds.NewId() }, cancellationToken), cancellationToken);

    [HttpPut("admin/exceptions/{id}"), Authorize(Roles = "admin"), ValidateAntiForgeryToken]
    public Task<ShootingRangeException> SaveException(string id, ShootingRangeException exception, CancellationToken cancellationToken) => service.AdminMutationAsync(UserId(), async () =>
    {
        var previous = await repositories.Exceptions.GetAsync(id, cancellationToken) ?? throw new KeyNotFoundException("Closure not found.");
        return await repositories.Exceptions.ReplaceAsync(exception with { Id = id, CreationDateTime = previous.CreationDateTime }, cancellationToken);
    }, cancellationToken);

    [HttpGet("admin/bookings"), Authorize(Roles = "admin")]
    public Task<IReadOnlyList<AdminBookingDto>> AllBookings(CancellationToken cancellationToken) => service.GetAdminBookingsAsync(UserId(), cancellationToken);

    [HttpGet("admin/bookings/history"), Authorize(Roles = "admin")]
    public async Task<IActionResult> BookingHistory(
        [FromQuery] DateOnly date,
        [FromQuery] int page = 0,
        [FromQuery] int pageSize = 25,
        CancellationToken cancellationToken = default)
    {
        try
        {
            return Ok(await service.GetAdminBookingHistoryPageAsync(UserId(), date, page, pageSize, cancellationToken));
        }
        catch (ArgumentOutOfRangeException error)
        {
            return BadRequest(new { message = error.Message });
        }
    }

    [HttpGet("admin/reports/bookings"), Authorize(Roles = "admin")]
    public async Task<IActionResult> BookingReport(
        [FromQuery, Required] string userId,
        [FromQuery] string attendance = "all",
        [FromQuery] int page = 0,
        [FromQuery] int pageSize = 25,
        CancellationToken cancellationToken = default)
    {
        bool? isNoShow = attendance switch
        {
            "all" => null,
            "show" => false,
            "no-show" => true,
            _ => null
        };
        if (attendance is not "all" and not "show" and not "no-show")
            return BadRequest(new { message = "Choose all, show, or no-show attendance." });
        try
        {
            return Ok(await service.GetAdminUserBookingReportPageAsync(
                UserId(), userId, isNoShow, page, pageSize, cancellationToken));
        }
        catch (KeyNotFoundException)
        {
            return NotFound(new { message = "User not found." });
        }
        catch (ArgumentOutOfRangeException error)
        {
            return BadRequest(new { message = error.Message });
        }
    }

    [HttpPost("admin/bookings/{id}/attendance"), Authorize(Roles = "admin"), ValidateAntiForgeryToken]
    public async Task<IActionResult> SetBookingAttendance(
        string id, BookingAttendanceRequest request, CancellationToken cancellationToken)
    {
        try
        {
            await service.SetBookingAttendanceAsync(UserId(), id, request.IsNoShow, cancellationToken, request.CountCardEntrance);
            return NoContent();
        }
        catch (KeyNotFoundException)
        {
            return NotFound();
        }
        catch (InvalidOperationException error)
        {
            return Conflict(new { message = error.Message });
        }
    }

    [HttpPost("admin/bookings/{id}/cancel"), Authorize(Roles = "admin"), ValidateAntiForgeryToken]
    public async Task<IActionResult> CancelBookingAsAdmin(
        string id, AdminBookingCancellationRequest request, CancellationToken cancellationToken)
    {
        try
        {
            await service.CancelBookingAsAdminAsync(UserId(), id, request, cancellationToken);
            return NoContent();
        }
        catch (KeyNotFoundException)
        {
            return NotFound();
        }
        catch (InvalidOperationException error)
        {
            return Conflict(new { message = error.Message });
        }
    }

    [HttpPost("admin/bookings"), Authorize(Roles = "admin"), ValidateAntiForgeryToken]
    public async Task<IActionResult> CreateAdminBooking(AdminBookingRequest request, CancellationToken cancellationToken)
    {
        try
        {
            await service.CreateAdminBookingAsync(UserId(), request, cancellationToken);
            return NoContent();
        }
        catch (ArgumentException)
        {
            return Conflict(new { message = "The selected session is no longer available. Refresh sessions and try again." });
        }
    }

    [HttpGet("admin/bookings/pending-count"), Authorize(Roles = "admin")]
    public async Task<PendingBookingCountDto> PendingBookingCount(CancellationToken cancellationToken) =>
        new(await service.GetPendingBookingCountAsync(UserId(), cancellationToken));

    [HttpPost("admin/bookings/{id}/decision"), Authorize(Roles = "admin"), ValidateAntiForgeryToken]
    public async Task<IActionResult> DecideBooking(string id, BookingDecisionRequest request, CancellationToken cancellationToken)
    {
        try
        {
            await service.DecideBookingAsync(UserId(), id, request.Approved, cancellationToken);
            return NoContent();
        }
        catch (KeyNotFoundException)
        {
            return NotFound();
        }
        catch (InvalidOperationException error)
        {
            return Conflict(new { message = error.Message });
        }
    }

    [HttpGet("messages"), Authorize]
    public async Task<IReadOnlyList<ShootingRangeThread>> Messages(CancellationToken cancellationToken)
        => (await repositories.Threads.GetAllAsync(cancellationToken)).Where(x => User.IsInRole("admin") || x.UserId == UserId()).OrderByDescending(x => x.CreationDateTime).ToArray();

    [HttpPost("messages"), Authorize, ValidateAntiForgeryToken]
    public async Task<IActionResult> OpenMessage(ThreadRequest request, CancellationToken cancellationToken)
    {
        var thread = new ShootingRangeThread { Id = ShootingRangeIds.NewId(), UserId = UserId(), Subject = request.Subject.Trim(), Messages = [new(UserId(), false, request.Text.Trim(), DateTime.UtcNow)] };
        await repositories.Threads.InsertAsync(thread, cancellationToken);
        return Created($"api/shooting-range/messages/{thread.Id}", thread);
    }

    [HttpPost("messages/{id}/replies"), Authorize, ValidateAntiForgeryToken]
    public async Task<IActionResult> Reply(string id, ThreadMessageRequest request, CancellationToken cancellationToken)
    {
        try
        {
            return Ok(await service.ReplyToThreadAsync(UserId(), id, request.Text, cancellationToken));
        }
        catch (KeyNotFoundException)
        {
            return NotFound();
        }
    }

    [HttpPost("admin/messages/{id}/status"), Authorize(Roles = "admin"), ValidateAntiForgeryToken]
    public async Task<IActionResult> DecideMessageStatus(string id, ThreadStatusDecisionRequest request, CancellationToken cancellationToken)
    {
        try
        {
            var status = request.Status ?? throw new ArgumentException("Choose a message status.");
            var thread = await service.DecideThreadStatusAsync(UserId(), id, status, cancellationToken);
            return Ok(thread);
        }
        catch (KeyNotFoundException)
        {
            return NotFound();
        }
    }

    private string UserId() => User.FindFirstValue(ClaimTypes.NameIdentifier) ?? throw new UnauthorizedAccessException();
    private static AccountDto ToAccount(ShootingRangeUser user) => new(user.Id, user.Username, user.FirstName, user.LastName, user.Status, user.IsAdmin, user.ForcePasswordChange);
    private static bool PasswordMatches(ShootingRangeUser user, string password) { var parts = user.PasswordHash.Split(':', 2); return parts.Length == 2 && PasswordHashing.VerifyPassword(password, parts[0], parts[1]); }

    private async Task<IActionResult> DecideFriendRequestAsync(string id, bool accept, CancellationToken cancellationToken)
    {
        try
        {
            await service.RespondToFriendRequestAsync(UserId(), id, accept, cancellationToken);
            return NoContent();
        }
        catch (InvalidOperationException)
        {
            return Conflict(new { message = "Unable to decide friend request." });
        }
    }
}
