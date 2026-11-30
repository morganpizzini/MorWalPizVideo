using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using MorWalPizVideo.Domain;
using MorWalPizVideo.Domain.EmailHistory;
using MorWalPizVideo.Domain.Scenarios;

namespace MorWalPizVideo.BackOffice.Tests.Features;

internal static class EmailHistoryTestFixture
{
    public static EmailHistoryService Create() => new(() => new EmailHistoryMockRepository(new PrimaryScenario()),
        TimeProvider.System, NullLogger<EmailHistoryService>.Instance);
    public static EmailHistoryHost Host => new("Test");
    public static IOptions<NewsletterSmtpOptions> Options => Microsoft.Extensions.Options.Options.Create(new NewsletterSmtpOptions());
}
