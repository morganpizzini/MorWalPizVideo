using System.Globalization;
using System.Text.RegularExpressions;

namespace MorWalPizVideo.Server.Models;

public static partial class NumberQuestionValidation
{
    [GeneratedRegex(@"^[+-]?(?:[0-9]+(?:\.[0-9]*)?|\.[0-9]+)(?:[eE][+-]?[0-9]+)?$", RegexOptions.CultureInvariant)]
    private static partial Regex NumberPattern();

    public static bool IsValid(string? value) =>
        !string.IsNullOrWhiteSpace(value) &&
        NumberPattern().IsMatch(value) &&
        decimal.TryParse(value, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint |
            NumberStyles.AllowExponent, CultureInfo.InvariantCulture, out _);
}
