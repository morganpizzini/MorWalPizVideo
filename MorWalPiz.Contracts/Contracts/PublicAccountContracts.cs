using System.ComponentModel.DataAnnotations;

namespace MorWalPiz.Contracts.Contracts;

public sealed record PublicAccountRegistrationRequest
{
    [RegularExpression("^(workshop|public-site|travel)$")]
    public string Site { get; init; } = string.Empty;

    [Required, StringLength(40, MinimumLength = 3)]
    public string Username { get; init; } = string.Empty;

    [Required, EmailAddress, StringLength(256)]
    public string Email { get; init; } = string.Empty;

    [Required, StringLength(128, MinimumLength = 8)]
    public string Password { get; init; } = string.Empty;

    [StringLength(120)]
    public string DisplayName { get; init; } = string.Empty;

    [Range(typeof(bool), "true", "true", ErrorMessage = "Terms acceptance is required.")]
    public bool TermsAccepted { get; init; }

    [Range(typeof(bool), "true", "true", ErrorMessage = "Privacy Notice acknowledgement is required.")]
    public bool PrivacyNoticeAcknowledged { get; init; }
}

public sealed record PublicAccountLoginRequest
{
    [RegularExpression("^(workshop|public-site|travel)$")]
    public string? Site { get; init; }

    [Required, StringLength(256)]
    public string Identifier { get; init; } = string.Empty;

    [Required, StringLength(128)]
    public string Password { get; init; } = string.Empty;

    public bool RememberMe { get; init; }
}

public sealed record PublicAccountProfileUpdateRequest
{
    [Required, StringLength(120)]
    public string DisplayName { get; init; } = string.Empty;

    [Required, EmailAddress, StringLength(256)]
    public string Email { get; init; } = string.Empty;
}

public sealed record WorkshopCapabilityGuideSeenRequest
{
    [Range(1, 1)]
    public int Version { get; init; }
}

public sealed record WorkshopCapabilityGuideSeenResponse
{
    public int EffectiveVersion { get; init; }
}

public sealed record PublicAccountSummaryContract
{
    public bool EmailConfirmed { get; init; }
    public bool EmailConfirmationRequired { get; init; }
    public string Id { get; init; } = string.Empty;
    public string Username { get; init; } = string.Empty;
    public string Email { get; init; } = string.Empty;
    public string DisplayName { get; init; } = string.Empty;
    public int WorkshopCapabilityGuideSeenVersion { get; init; }
}

public sealed record PublicAccountSessionContract
{
    public bool Authenticated { get; init; }
    public bool EmailConfirmationRequired { get; init; }
    public string? ConfirmationEmailStatus { get; init; }
    public PublicAccountSummaryContract? Account { get; init; }
}

public sealed record PublicAccountMailRequest
{
    [Required, EmailAddress, StringLength(256)]
    public string Email { get; init; } = string.Empty;

    [Required, RegularExpression("^(workshop|public-site|travel)$")]
    public string Site { get; init; } = string.Empty;
}

public sealed record PublicAccountContactHandleContract
{
    [Required, RegularExpression("^(Facebook|Instagram|WhatsApp)$")]
    public string Platform { get; init; } = string.Empty;

    [Required, StringLength(64, MinimumLength = 2)]
    public string Handle { get; init; } = string.Empty;
}

public sealed record PublicAccountContactsRequest
{
    [MaxLength(3)]
    public PublicAccountContactHandleContract[] ContactHandles { get; init; } = [];

    public bool ShareContactsWithAttendees { get; init; }
}

public sealed record PublicAccountContactsContract
{
    public PublicAccountContactHandleContract[] ContactHandles { get; init; } = [];
    public bool ShareContactsWithAttendees { get; init; }
}

public record PublicAccountTokenRequest
{
    [Required, RegularExpression("^[a-fA-F0-9]{24}$")]
    public string AccountId { get; init; } = string.Empty;

    [Required, RegularExpression("^[a-fA-F0-9]{64}$")]
    public string Token { get; init; } = string.Empty;
}

public sealed record PublicAccountDeletionRequest
{
    [Required, RegularExpression("^(workshop|public-site)$")]
    public string Site { get; init; } = string.Empty;
}

public sealed record PublicAccountDeletionResponse
{
    public DateTime? DeletionScheduledAtUtc { get; init; }
    public string RecoveryEmailStatus { get; init; } = "pending";
}

public sealed record PublicAccountPasswordResetRequest : PublicAccountTokenRequest
{
    [Required, StringLength(128, MinimumLength = 8)]
    public string Password { get; init; } = string.Empty;
}

public sealed record PublicAccountMailReceipt(bool Accepted);

public sealed record PublicAccountCsrfContract
{
    public string Token { get; init; } = string.Empty;
}
