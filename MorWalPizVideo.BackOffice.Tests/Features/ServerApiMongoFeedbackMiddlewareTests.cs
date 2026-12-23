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
        Assert.NotNull(feedback.DiagnosticDeduplicationKey);

        Assert.True(await repository.UpdateStatusAsync(
            feedback.Id,
            FeedbackStatus.Resolved,
            feedback.Revision,
            DateTime.UtcNow,
            "admin",
            "Admin"));
        context.TraceIdentifier = "different-trace";
        context.Request.Method = HttpMethods.Post;

        var repeated = await Assert.ThrowsAsync<MongoException>(() => middleware.InvokeAsync(context));
        var afterRepeat = Assert.Single(await repository.ListAsync(null, null, 1, 10, DateTime.UtcNow));

        Assert.Same(original, repeated);
        Assert.Equal(feedback.Id, afterRepeat.Id);
        Assert.Equal(FeedbackStatus.Resolved, afterRepeat.Status);
        Assert.Equal("trace-id", afterRepeat.Diagnostic?.TraceId);
    }

    [Fact]
    public async Task Serverapi_diagnostic_identity_includes_exception_type_and_error_code_only()
    {
        var repository = new FeedbackMockRepository(new PrimaryScenario());
        var feedbackService = new FeedbackService(
            repository,
            TimeProvider.System,
            NullLogger<FeedbackService>.Instance);

        var first = await feedbackService.RecordSystemDiagnosticAsync(new FeedbackDiagnosticDetails
        {
            Kind = "ServerApiMongo",
            ExceptionType = "MongoCommandException",
            ErrorCode = 2,
            TraceId = "trace-1",
            RouteTemplate = "/route/one"
        });
        var duplicate = await feedbackService.RecordSystemDiagnosticAsync(new FeedbackDiagnosticDetails
        {
            Kind = "ServerApiMongo",
            ExceptionType = "MongoCommandException",
            ErrorCode = 2,
            TraceId = "trace-2",
            RouteTemplate = "/route/two"
        });
        var differentCode = await feedbackService.RecordSystemDiagnosticAsync(new FeedbackDiagnosticDetails
        {
            Kind = "ServerApiMongo",
            ExceptionType = "MongoCommandException",
            ErrorCode = 3
        });
        var differentType = await feedbackService.RecordSystemDiagnosticAsync(new FeedbackDiagnosticDetails
        {
            Kind = "ServerApiMongo",
            ExceptionType = "MongoWriteException",
            ErrorCode = 2
        });
        var records = await repository.ListAsync(null, null, 1, 10, DateTime.UtcNow);

        Assert.Equal(first.Id, duplicate.Id);
        Assert.Equal(first.DiagnosticDeduplicationKey, duplicate.DiagnosticDeduplicationKey);
        Assert.NotEqual(first.DiagnosticDeduplicationKey, differentCode.DiagnosticDeduplicationKey);
        Assert.NotEqual(first.DiagnosticDeduplicationKey, differentType.DiagnosticDeduplicationKey);
        Assert.Equal(3, records.Count);
    }

    [Fact]
    public async Task Concurrent_duplicate_diagnostics_share_one_live_feedback_record()
    {
        var repository = new FeedbackMockRepository(new PrimaryScenario());
        var feedbackService = new FeedbackService(
            repository,
            TimeProvider.System,
            NullLogger<FeedbackService>.Instance);

        var records = await Task.WhenAll(Enumerable.Range(0, 10).Select(_ =>
            feedbackService.RecordSystemDiagnosticAsync(new FeedbackDiagnosticDetails
            {
                Kind = "ServerApiMongo",
                ExceptionType = "MongoCommandException",
                ErrorCode = 2,
                TraceId = Guid.NewGuid().ToString("N")
            })));
        var stored = await repository.ListAsync(null, null, 1, 20, DateTime.UtcNow);

        Assert.Single(records.Select(record => record.Id).Distinct());
        Assert.Single(stored);
    }

    [Fact]
    public async Task Expired_diagnostic_record_does_not_block_a_new_record_with_the_same_key()
    {
        var timeProvider = new MutableTimeProvider(DateTimeOffset.UtcNow);
        var repository = new FeedbackMockRepository(new PrimaryScenario());
        var feedbackService = new FeedbackService(
            repository,
            timeProvider,
            NullLogger<FeedbackService>.Instance);
        var details = new FeedbackDiagnosticDetails
        {
            Kind = "ServerApiMongo",
            ExceptionType = "MongoCommandException",
            ErrorCode = 2
        };

        var expired = await feedbackService.RecordSystemDiagnosticAsync(details);
        timeProvider.Advance(TimeSpan.FromDays(91));
        var replacement = await feedbackService.RecordSystemDiagnosticAsync(details);
        var stored = await repository.ListAsync(null, null, 1, 10, timeProvider.GetUtcNow().UtcDateTime);

        Assert.NotEqual(expired.Id, replacement.Id);
        Assert.Single(stored);
        Assert.Equal(replacement.Id, stored[0].Id);
    }

    private sealed class MutableTimeProvider(DateTimeOffset now) : TimeProvider
    {
        private DateTimeOffset utcNow = now;

        public override DateTimeOffset GetUtcNow() => utcNow;
        public void Advance(TimeSpan duration) => utcNow += duration;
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
