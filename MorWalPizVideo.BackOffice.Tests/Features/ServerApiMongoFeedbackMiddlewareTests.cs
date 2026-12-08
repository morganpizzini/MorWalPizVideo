using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.Routing.Patterns;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using MorWalPizVideo.Domain.Feedback;
using MorWalPizVideo.Domain.Interfaces;
using MorWalPizVideo.Domain.Scenarios;
using MorWalPizVideo.Models.Models;
using MorWalPizVideo.Server.Services.Interfaces;
using MorWalPizVideo.ServerAPI.Services;
using MongoDB.Driver;

namespace MorWalPizVideo.BackOffice.Tests.Features;

public sealed class ServerApiMongoFeedbackMiddlewareTests
{
    [Fact]
    public async Task Captures_safe_request_metadata_and_rethrows_the_original_mongo_failure()
    {
        var repository = new FeedbackMockRepository(new PrimaryScenario());
        var feedbackService = new FeedbackService(
            repository,
            TimeProvider.System,
            NullLogger<FeedbackService>.Instance);
        using var services = new ServiceCollection()
            .AddSingleton(feedbackService)
            .BuildServiceProvider();
        var context = new DefaultHttpContext
        {
            RequestServices = services
        };
        context.Request.Method = HttpMethods.Get;
        context.Request.Path = "/api/v1/workshop/recipes/private-recipe-id/journal";
        context.TraceIdentifier = "trace-id";
        context.SetEndpoint(new RouteEndpointBuilder(
            _ => Task.CompletedTask,
            RoutePatternFactory.Parse("/api/v1/workshop/recipes/{recipeId}/journal"),
            0).Build());
        var original = new MongoException("provider details must not be stored");
        var middleware = new ServerApiMongoFeedbackMiddleware(
            _ => throw original,
            new MongoFeedbackCaptureLimiter(TimeProvider.System),
            NullLogger<ServerApiMongoFeedbackMiddleware>.Instance);

        var thrown = await Assert.ThrowsAsync<MongoException>(() => middleware.InvokeAsync(context));
        var records = await repository.ListAsync(null, null, 1, 10, DateTime.UtcNow);
        var feedback = Assert.Single(records);

        Assert.Same(original, thrown);
        Assert.Equal(FeedbackSources.System, feedback.Source);
        Assert.Equal("System", feedback.Application);
        Assert.Null(feedback.ReporterAccountId);
        Assert.Equal("ServerApiMongo", feedback.Diagnostic?.Kind);
        Assert.Equal("MongoException", feedback.Diagnostic?.ExceptionType);
        Assert.Equal(HttpMethods.Get, feedback.Diagnostic?.HttpMethod);
        Assert.Equal("/api/v1/workshop/recipes/{recipeId}/journal", feedback.Diagnostic?.RouteTemplate);
        Assert.Equal("trace-id", feedback.Diagnostic?.TraceId);
        Assert.DoesNotContain("private-recipe-id", feedback.Diagnostic?.RouteTemplate ?? string.Empty);
        Assert.DoesNotContain("provider details", feedback.Description);
        Assert.DoesNotContain("provider details", feedback.Diagnostic?.ExceptionType ?? string.Empty);
    }

    [Fact]
    public async Task Does_not_capture_non_mongo_request_failures()
    {
        var repository = new FeedbackMockRepository(new PrimaryScenario());
        var feedbackService = new FeedbackService(
            repository,
            TimeProvider.System,
            NullLogger<FeedbackService>.Instance);
        using var services = new ServiceCollection()
            .AddSingleton(feedbackService)
            .BuildServiceProvider();
        var context = new DefaultHttpContext { RequestServices = services };
        var middleware = new ServerApiMongoFeedbackMiddleware(
            _ => throw new InvalidOperationException("ordinary failure"),
            new MongoFeedbackCaptureLimiter(TimeProvider.System),
            NullLogger<ServerApiMongoFeedbackMiddleware>.Instance);

        await Assert.ThrowsAsync<InvalidOperationException>(() => middleware.InvokeAsync(context));

        Assert.Empty(await repository.ListAsync(null, null, 1, 10, DateTime.UtcNow));
    }

    [Fact]
    public void Capture_limiter_allows_only_five_reports_per_minute()
    {
        var limiter = new MongoFeedbackCaptureLimiter(TimeProvider.System);

        for (var i = 0; i < 5; i++)
            Assert.True(limiter.TryAcquire(out _));

        Assert.False(limiter.TryAcquire(out _));
    }
}
