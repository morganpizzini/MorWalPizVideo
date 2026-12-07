using System.Net;
using System.Net.Http.Json;
using Microsoft.Extensions.Options;
using MorWalPizVideo.BackOffice.Services;

namespace MorWalPizVideo.BackOffice.Tests.Features;

public sealed class FeedbackTriageGitHubClientTests
{
    [Fact]
    public async Task Marker_lookup_returns_only_an_issue_in_the_configured_repository()
    {
        const string marker = "morwalpiz-triage:test";
        using var httpClient = new HttpClient(new StubHandler(_ => JsonResponse(new[]
        {
            new { number = 42, html_url = "https://github.com/owner/repository/issues/42", body = marker }
        })))
        {
            BaseAddress = new Uri("https://api.github.com/")
        };
        var client = new GitHubIssueClient(httpClient, Options.Create(CreateOptions()));

        var issue = await client.FindByMarkerAsync(marker, CancellationToken.None);

        Assert.Equal((42, "https://github.com/owner/repository/issues/42"), issue);
    }

    [Fact]
    public async Task Marker_lookup_rejects_urls_outside_the_configured_repository()
    {
        using var httpClient = new HttpClient(new StubHandler(_ => JsonResponse(new[]
        {
            new { number = 42, html_url = "https://github.com/other/repository/issues/42", body = "marker" }
        })))
        {
            BaseAddress = new Uri("https://api.github.com/")
        };
        var client = new GitHubIssueClient(httpClient, Options.Create(CreateOptions()));

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            client.FindByMarkerAsync("marker", CancellationToken.None));
    }

    private static FeedbackTriageOptions CreateOptions() => new()
    {
        GitHub = new FeedbackTriageOptions.GitHubOptions
        {
            Owner = "owner",
            Repository = "repository",
            Token = "test-token"
        }
    };

    private static HttpResponseMessage JsonResponse<T>(T value) =>
        new(HttpStatusCode.OK) { Content = JsonContent.Create(value) };

    private sealed class StubHandler(Func<HttpRequestMessage, HttpResponseMessage> responseFactory) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(responseFactory(request));
    }
}
