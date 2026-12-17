using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace MorWalPizVideo.Server.Services;

public static partial class ReservationEventSlug
{
    public static string FromTitle(string? title)
    {
        var decomposed = (title ?? string.Empty).Normalize(NormalizationForm.FormD);
        var ascii = new string(decomposed
            .Where(character =>
                CharUnicodeInfo.GetUnicodeCategory(character) != UnicodeCategory.NonSpacingMark)
            .ToArray());
        var slug = NonSlugCharacters().Replace(ascii.ToLowerInvariant(), "-").Trim('-');
        return slug[..Math.Min(slug.Length, 120)].TrimEnd('-');
    }

    public static string Normalize(string? slug) =>
        (slug ?? string.Empty).Trim().ToLowerInvariant();

    public static bool IsValid(string? slug)
    {
        if (string.IsNullOrEmpty(slug) || slug.Length > 120 ||
            !SlugPattern().IsMatch(slug))
            return false;

        return !ObjectIdPattern().IsMatch(slug);
    }

    public static string FromTitleWithCalendarEventId(string? title, string calendarEventId)
    {
        var suffix = FromTitle(calendarEventId);
        if (suffix.Length > 80)
            suffix = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(calendarEventId)))[..16]
                .ToLowerInvariant();
        if (suffix.Length == 0)
            suffix = "event";

        var titleSlug = FromTitle(title);
        if (titleSlug.Length == 0)
            titleSlug = "event";
        var titleLength = Math.Min(titleSlug.Length, 119 - suffix.Length);
        var prefix = titleSlug[..titleLength].TrimEnd('-');
        return $"{prefix}-{suffix}";
    }

    public static string AppendNumericSuffix(string slug, int suffix)
    {
        var ending = $"-{suffix}";
        var prefixLength = Math.Max(0, 120 - ending.Length);
        var prefix = slug[..Math.Min(slug.Length, prefixLength)].TrimEnd('-');
        return $"{prefix}{ending}";
    }

    [GeneratedRegex("[^a-z0-9]+", RegexOptions.CultureInvariant)]
    private static partial Regex NonSlugCharacters();

    [GeneratedRegex("^[a-z0-9](?:[a-z0-9-]{0,118}[a-z0-9])?$", RegexOptions.CultureInvariant)]
    private static partial Regex SlugPattern();

    [GeneratedRegex("^[a-f0-9]{24}$", RegexOptions.CultureInvariant)]
    private static partial Regex ObjectIdPattern();
}
