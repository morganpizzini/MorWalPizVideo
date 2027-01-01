using System.Security.Claims;
using System.Security.Cryptography;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Cors;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.OutputCaching;
using Microsoft.AspNetCore.RateLimiting;
using MorWalPiz.Contracts.Contracts;
using MorWalPizVideo.Domain.Accounts;
using MorWalPizVideo.MvcHelpers.Authentication;
using MorWalPizVideo.Models.Models;
using MorWalPizVideo.ServerAPI.Services;

namespace MorWalPizVideo.ServerAPI.Controllers;

[ApiController]
[EnableCors("public-account")]
[Route("api/v1")]
public sealed class PublicAccountController(
    IPublicAccountService accountService,
    AccountMailQueue mailQueue,
    IWebHostEnvironment environment,
    Microsoft.Extensions.Options.IOptions<PublicAccountDeletionOptions> deletionOptions,
    Microsoft.Extensions.Options.IOptions<AccountMailOptions> accountMailOptions,
    IAccountMailSender mailSender,
    PublicAccountDeletionTokenService deletionTokenService) : ControllerBase
{
    [HttpGet("account/csrf")]
    [AllowAnonymous]
    [OutputCache(NoStore = true)]
    public ActionResult<PublicAccountCsrfContract> GetCsrf()
    {
        Response.Headers.CacheControl = "no-store";
        var hasExistingToken = Request.Cookies.TryGetValue(
            PublicAccountSecurity.CsrfCookie,
            out var existingToken) &&
            !string.IsNullOrWhiteSpace(existingToken);
        var token = hasExistingToken
            ? existingToken!
            : Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));
        if (!hasExistingToken)
            Response.Cookies.Append(
                PublicAccountSecurity.CsrfCookie,
                token,
                PublicAccountSecurity.CreateCookieOptions(IsSecureCookie()));
        return Ok(new PublicAccountCsrfContract { Token = token });
    }

    [HttpPost("accounts")]
    [AllowAnonymous]
    [EnableRateLimiting("public-account-register")]
    public async Task<ActionResult<PublicAccountSessionContract>> Register(
        PublicAccountRegistrationRequest request,
        CancellationToken cancellationToken)
    {
        if (!PublicAccountSecurity.HasValidCsrf(Request))
            return CsrfFailure();
        if (request.Site is not ("workshop" or "public-site" or "travel"))
            return ValidationProblem(new ValidationProblemDetails(new Dictionary<string, string[]> { ["Site"] = ["Select a supported account site."] }));
        if (!mailQueue.IsAvailable)
            return StatusCode(503, new ProblemDetails { Title = "Account mail is unavailable. Please try again later." });

        try
        {
            var account = await accountService.RegisterPendingAsync(
                new PublicAccountRegistrationCommand(
                    request.Username,
                    request.Email,
                    request.Password,
                    request.DisplayName,
                    request.TermsAccepted,
                    request.PrivacyNoticeAcknowledged),
                cancellationToken);
            if (account is null)
                return ValidationProblem("The account details are not valid.");
            var requested = mailQueue.TryEnqueue(new(account.Email, request.Site, PublicAccountMailPurpose.EmailConfirmation));
            return Ok(new PublicAccountSessionContract
            {
                Authenticated = false, EmailConfirmationRequired = true,
                ConfirmationEmailStatus = requested ? "requested" : "unavailable"
            });
        }
        catch (PublicAccountConflictException)
        {
            return Conflict(new ProblemDetails { Title = "The account could not be created." });
        }
    }

    [HttpPost("account/sessions")]
    [AllowAnonymous]
    [EnableRateLimiting("public-account-login")]
    public async Task<ActionResult<PublicAccountSessionContract>> Login(
        PublicAccountLoginRequest request,
        CancellationToken cancellationToken)
    {
        if (!PublicAccountSecurity.HasValidCsrf(Request))
            return CsrfFailure();

        var result = await accountService.LoginForPublicClientAsync(
            new PublicAccountLoginCommand(request.Identifier, request.Password, request.RememberMe),
            cancellationToken);
        if (result is null)
            return Unauthorized(new ProblemDetails { Title = "Invalid account credentials." });
        if (result.Authentication is null)
            return Ok(new PublicAccountSessionContract { Authenticated = false, EmailConfirmationRequired = true });
        SetSessionCookie(result.Authentication.SessionToken, result.Authentication.SessionExpiresAtUtc, request.RememberMe);
        var session = ToSessionContract(result.Account);
        if (!result.Account.EmailConfirmed && request.Site is "workshop" or "public-site")
            session = session with
            {
                ConfirmationEmailStatus = mailQueue.TryEnqueue(new(result.Account.Email, request.Site,
                    PublicAccountMailPurpose.EmailConfirmation, Automatic: true)) ? "requested" : "unavailable"
            };
        return Ok(session);
    }

    [HttpGet("account/session")]
    [AllowAnonymous]
    [OutputCache(NoStore = true)]
    public async Task<ActionResult<PublicAccountSessionContract>> Session(CancellationToken cancellationToken)
    {
        Response.Headers.CacheControl = "no-store";
        if (!Request.Cookies.TryGetValue(PublicAccountSecurity.SessionCookie, out var token))
            return Ok(new PublicAccountSessionContract { Authenticated = false });

        var session = await accountService.ValidateSessionAsync(token, cancellationToken);
        return session is null
            ? Ok(new PublicAccountSessionContract { Authenticated = false })
            : Ok(ToSessionContract(session.Account));
    }

    [HttpDelete("account/sessions/current")]
    [Authorize(AuthenticationSchemes = PublicAccountSecurity.Scheme)]
    public async Task<IActionResult> Logout(CancellationToken cancellationToken)
    {
        if (!PublicAccountSecurity.HasValidCsrf(Request))
            return CsrfFailure();
        if (Request.Cookies.TryGetValue(PublicAccountSecurity.SessionCookie, out var token))
            await accountService.RevokeSessionAsync(token, cancellationToken);
        Response.Cookies.Delete(PublicAccountSecurity.SessionCookie, PublicAccountSecurity.CreateCookieOptions(IsSecureCookie()));
        return NoContent();
    }

    [HttpPost("account/deletion-requests")]
    [Authorize(AuthenticationSchemes = PublicAccountSecurity.Scheme)]
    public async Task<ActionResult<PublicAccountDeletionResponse>> RequestDeletion(
        PublicAccountDeletionRequest request,
        CancellationToken cancellationToken)
    {
        Response.Headers.CacheControl = "no-store";
        if (!PublicAccountSecurity.HasValidCsrf(Request))
            return CsrfFailure();
        if (!deletionOptions.Value.Enabled || !deletionTokenService.IsConfigured)
            return StatusCode(StatusCodes.Status503ServiceUnavailable,
                new ProblemDetails { Title = "Account deletion is not currently available." });
        if (!mailSender.IsConfigured || !accountMailOptions.Value.HasValidOrigins)
            return StatusCode(StatusCodes.Status503ServiceUnavailable,
                new ProblemDetails { Title = "Account recovery email is not available. Please try again later." });

        var accountId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (accountId is null)
            return Unauthorized();

        var currentTime = DateTime.UtcNow;
        var now = new DateTime(
            currentTime.Ticks - currentTime.Ticks % TimeSpan.TicksPerMillisecond,
            DateTimeKind.Utc);
        var token = deletionTokenService.CreateToken(accountId, now);
        var tokenHash = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(
            System.Text.Encoding.UTF8.GetBytes(token)));
        var account = await accountService.RequestDeletionAsync(
            accountId, tokenHash, request.Site, deletionOptions.Value.EffectiveRetentionDays, now, cancellationToken);
        if (account is null)
            return Conflict(new ProblemDetails { Title = "The account already has a pending deletion request or is unavailable." });

        Response.Cookies.Delete(
            PublicAccountSecurity.SessionCookie,
            PublicAccountSecurity.CreateCookieOptions(IsSecureCookie()));
        return Accepted(new PublicAccountDeletionResponse
        {
            RecoveryEmailStatus = "pending"
        });
    }

    [HttpPost("account/deletion-restore")]
    [AllowAnonymous]
    [EnableRateLimiting("account-mail-redeem")]
    public async Task<IActionResult> RestoreDeletion(
        PublicAccountTokenRequest request,
        CancellationToken cancellationToken)
    {
        Response.Headers.CacheControl = "no-store";
        if (!PublicAccountSecurity.HasValidCsrf(Request))
            return CsrfFailure();
        var tokenHash = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(
            System.Text.Encoding.UTF8.GetBytes(request.Token)));
        var restored = await accountService.RestoreDeletionRequestAsync(
            request.AccountId, tokenHash, DateTime.UtcNow, cancellationToken);
        return restored
            ? NoContent()
            : Conflict(new ProblemDetails { Title = "This account can no longer be restored." });
    }

    private void SetSessionCookie(string token, DateTime expiresAtUtc, bool persistent)
    {
        var options = PublicAccountSecurity.CreateCookieOptions(IsSecureCookie());
        if (persistent)
            options.Expires = new DateTimeOffset(expiresAtUtc, TimeSpan.Zero);
        Response.Cookies.Append(PublicAccountSecurity.SessionCookie, token, options);
    }

    private bool IsSecureCookie() => !environment.IsDevelopment() && !environment.IsEnvironment("Test");
    private ObjectResult CsrfFailure() => new(new ProblemDetails
    {
        Status = StatusCodes.Status403Forbidden,
        Title = "The CSRF token is invalid",
        Extensions = { ["code"] = "csrf_invalid" }
    })
    { StatusCode = StatusCodes.Status403Forbidden };

    private static PublicAccountSessionContract ToSessionContract(MorWalPizVideo.Models.Models.PublicAccount account) =>
        new() { Authenticated = true, Account = new PublicAccountSummaryContract
        {
            Id = account.Id,
            Username = account.Username,
            Email = account.Email,
            DisplayName = account.DisplayName,
            EmailConfirmed = account.EmailConfirmed,
            EmailConfirmationRequired = account.EmailConfirmationRequired,
            WorkshopCapabilityGuideSeenVersion = account.WorkshopCapabilityGuideSeenVersion
        }};
}

[ApiController]
[EnableCors("public-account")]
[Route("api/v1/profile")]
[Authorize(AuthenticationSchemes = PublicAccountSecurity.Scheme)]
public sealed class PublicProfileController(IPublicAccountService accountService) : ControllerBase
{
    [HttpGet]
    [OutputCache(NoStore = true)]
    public async Task<ActionResult<PublicAccountSummaryContract>> Get(CancellationToken cancellationToken)
    {
        var accountId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        var account = accountId is null ? null : await accountService.GetAccountAsync(accountId, cancellationToken);
        return account is null ? Unauthorized() : Ok(ToContract(account));
    }

    [HttpPut]
    public async Task<ActionResult<PublicAccountSummaryContract>> Update(
        PublicAccountProfileUpdateRequest request,
        CancellationToken cancellationToken)
    {
        if (!PublicAccountSecurity.HasValidCsrf(Request))
            return StatusCode(StatusCodes.Status403Forbidden);
        var accountId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (accountId is null)
            return Unauthorized();

        try
        {
            var account = await accountService.UpdateProfileAsync(
                accountId,
                new PublicAccountProfileUpdateCommand(request.DisplayName, request.Email),
                cancellationToken);
            return account is null ? NotFound() : Ok(ToContract(account));
        }
        catch (PublicAccountConflictException)
        {
            return Conflict(new ProblemDetails { Title = "The profile could not be updated." });
        }
    }

    [HttpGet("contacts")]
    [OutputCache(NoStore = true)]
    public async Task<ActionResult<PublicAccountContactsContract>> GetContacts(CancellationToken cancellationToken)
    {
        var accountId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        var account = accountId is null ? null : await accountService.GetAccountAsync(accountId, cancellationToken);
        return account is null
            ? Unauthorized()
            : Ok(ToContactsContract(account));
    }

    [HttpPut("contacts")]
    public async Task<ActionResult<PublicAccountContactsContract>> UpdateContacts(
        PublicAccountContactsRequest request,
        CancellationToken cancellationToken)
    {
        if (!PublicAccountSecurity.HasValidCsrf(Request))
            return StatusCode(StatusCodes.Status403Forbidden);
        var accountId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (accountId is null)
            return Unauthorized();

        try
        {
            var handles = request.ContactHandles.Select(x =>
                new MorWalPizVideo.Models.Models.PublicAccountContactHandle
                {
                    Platform = x.Platform,
                    Handle = x.Handle
                }).ToArray();
            var account = await accountService.UpdateContactsAsync(
                accountId, handles, request.ShareContactsWithAttendees, cancellationToken);
            return account is null ? NotFound() : Ok(ToContactsContract(account));
        }
        catch (PublicAccountValidationException)
        {
            return ValidationProblem("A contact handle is invalid or uses a phone number.");
        }
    }

    private static PublicAccountContactsContract ToContactsContract(MorWalPizVideo.Models.Models.PublicAccount account) =>
        new()
        {
            ShareContactsWithAttendees = account.ShareContactsWithAttendees,
            ContactHandles = account.ContactHandles.Select(x => new PublicAccountContactHandleContract
            {
                Platform = x.Platform,
                Handle = x.Handle
            }).ToArray()
        };

    private static PublicAccountSummaryContract ToContract(MorWalPizVideo.Models.Models.PublicAccount account) =>
        new()
        {
            Id = account.Id,
            Username = account.Username,
            Email = account.Email,
            DisplayName = account.DisplayName,
            EmailConfirmed = account.EmailConfirmed,
            EmailConfirmationRequired = account.EmailConfirmationRequired,
            WorkshopCapabilityGuideSeenVersion = account.WorkshopCapabilityGuideSeenVersion
        };
}
