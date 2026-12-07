using MorWalPizVideo.BackOffice.Services.Ai;

namespace MorWalPizVideo.BackOffice.Tests.Features;

public sealed class FeedbackTriagePrivacyFilterTests
{
    [Theory]
    [InlineData("The page failed for alice@example.test when saving.", "alice@example.test")]
    [InlineData("The page failed for +39 123 456 7890 when saving.", "+39 123 456 7890")]
    [InlineData("The page failed at https://example.test/a?token=abc when saving.", "https://example.test/a?token=abc")]
    [InlineData("The page failed at 192.0.2.1 when saving.", "192.0.2.1")]
    [InlineData("The page failed with password=secret123 when saving.", "secret123")]
    [InlineData("The page failed with Bearer secret123 when saving.", "secret123")]
    public void Removes_recognizable_sensitive_values_before_analysis(string input, string sensitive)
    {
        var result = FeedbackTriagePrivacyFilter.Filter(input);

        Assert.True(result.CanAnalyze);
        Assert.DoesNotContain(sensitive, result.Text);
        Assert.Contains("[REDACTED]", result.Text);
    }

    [Theory]
    [InlineData("alice@example.test")]
    [InlineData("{\"password\":\"abc\"}")]
    [InlineData("")]
    public void Holds_insufficient_or_structured_content(string input)
    {
        var result = FeedbackTriagePrivacyFilter.Filter(input);

        Assert.False(result.CanAnalyze);
        Assert.NotNull(result.HoldReason);
    }

    [Fact]
    public void Holds_oversized_content()
    {
        var result = FeedbackTriagePrivacyFilter.Filter(new string('a', 4001));

        Assert.False(result.CanAnalyze);
        Assert.Equal("invalid_input", result.HoldReason);
    }
}
