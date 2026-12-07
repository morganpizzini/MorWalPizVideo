using System.Text.RegularExpressions;

namespace MorWalPizVideo.BackOffice.Services.Ai;

public sealed record FeedbackTriageFilterResult(string? Text, string? HoldReason)
{
    public bool CanAnalyze => Text is not null;
}

public static class FeedbackTriagePrivacyFilter
{
    private const string Placeholder = "[REDACTED]";
    private static readonly TimeSpan MatchTimeout = TimeSpan.FromMilliseconds(100);
    private static readonly RegexOptions Options = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;

    private static readonly Regex StructuredDump = Create(
        @"(?:-----BEGIN [A-Z ]*PRIVATE KEY-----|^\s*[\{\[]\s*[""'\{]|(?:[A-Za-z0-9+/]{120,}={0,2}))");
    private static readonly Regex Credential = Create(
        @"\b(?:authorization|cookie|set-cookie|password|passwd|secret|token|api[-_ ]?key|connection[-_ ]?string|access[-_ ]?key|client[-_ ]?secret|username|user[-_ ]?id|account[-_ ]?id)\s*[:=]\s*[^\s,;\r\n]+");
    private static readonly Regex Authorization = Create(@"\b(?:bearer|basic)\s+[^\s,;]+");
    private static readonly Regex Token = Create(@"\b(?:gh[pousr]_[A-Za-z0-9_]{20,}|github_pat_[A-Za-z0-9_]{20,}|sk-[A-Za-z0-9_-]{20,}|eyJ[A-Za-z0-9_-]{10,}\.[A-Za-z0-9_-]{10,}\.[A-Za-z0-9_-]+)\b");
    private static readonly Regex Url = Create(@"\b(?:https?://|www\.)[^\s<>]+|\b(?:mongodb(?:\+srv)?|postgres(?:ql)?|mysql|sqlserver)://[^\s<>]+");
    private static readonly Regex Email = Create(@"\b[A-Z0-9._%+-]+@[A-Z0-9.-]+\.[A-Z]{2,}\b");
    private static readonly Regex IpAddress = Create(@"\b(?:\d{1,3}\.){3}\d{1,3}\b|(?<![\w:])(?:[0-9a-f]{0,4}:){2,}[0-9a-f]{0,4}(?![\w:])");
    private static readonly Regex Phone = Create(@"(?<![\w])(?:\+?\d[\d .()\-]{6,}\d)(?![\w])");
    private static readonly Regex Address = Create(@"\b\d{1,6}\s+(?:[\p{L}.'-]+\s+){0,4}(?:street|st|road|rd|avenue|ave|lane|ln|drive|dr|via|viale|piazza|corso)\b(?:[^\r\n,;]*)?");
    private static readonly Regex Identity = Create(@"\b(?:name|full name|first name|last name|nome|cognome|account|user|utente)\s*[:=]\s*[\p{L}\p{M}][\p{L}\p{M} .'-]{0,80}");
    private static readonly Regex PlaceholderText = Create(@"\[REDACTED\]");
    private static readonly Regex Meaningful = Create(@"[\p{L}]{2,}");

    public static FeedbackTriageFilterResult Filter(string? input)
    {
        if (string.IsNullOrWhiteSpace(input) || input.Length > 4000)
            return new(null, "invalid_input");

        try
        {
            if (StructuredDump.IsMatch(input))
                return new(null, "structured_or_encoded_content");

            var filtered = DiagnosticsRedactor.Redact(input)!;
            foreach (var pattern in new[] { Credential, Authorization, Token, Url, Email, IpAddress, Phone, Address, Identity })
                filtered = pattern.Replace(filtered, Placeholder);

            if (StructuredDump.IsMatch(filtered) ||
                new[] { Credential, Authorization, Token, Url, Email, IpAddress, Phone, Address, Identity }.Any(pattern => pattern.IsMatch(filtered)))
                return new(null, "sensitive_content");

            var meaningful = PlaceholderText.Replace(filtered, string.Empty);
            if (Meaningful.Matches(meaningful).Count < 2)
                return new(null, "insufficient_content");

            return new(filtered.Trim(), null);
        }
        catch (RegexMatchTimeoutException)
        {
            return new(null, "filter_timeout");
        }
    }

    private static Regex Create(string pattern) => new(pattern, Options, MatchTimeout);
}
