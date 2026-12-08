using Microsoft.Extensions.Logging.Abstractions;
using MorWalPizVideo.BackOffice.Services;
using MorWalPizVideo.Domain.Feedback;
using MorWalPizVideo.Domain.Interfaces;
using MorWalPizVideo.Domain.Scenarios;
using MorWalPizVideo.Models.Models;
using MorWalPizVideo.Server.Services.Interfaces;
using MongoDB.Bson;
using MongoDB.Driver;

namespace MorWalPizVideo.BackOffice.Tests.Features;

public sealed class MongoIndexFeedbackReporterTests
{
    [Fact]
    public async Task Records_index_identity_and_safe_failure_context_without_provider_message()
    {
        var repository = new FeedbackMockRepository(new PrimaryScenario());
        var feedbackService = new FeedbackService(
            repository,
            TimeProvider.System,
            NullLogger<FeedbackService>.Instance);
        var reporter = new MongoIndexFeedbackReporter(
            feedbackService,
            NullLogger<MongoIndexFeedbackReporter>.Instance);
        var index = MongoIndexOperationsService.Manifest.Single(item =>
            item.Key == "recipejournal.account_recipe_date");
        var exception = new MongoIndexOperationException(
            "Index apply failed",
            new MongoException("provider message must not be stored"),
            index,
            "apply",
            "attempt-123");

        await reporter.RecordFailureAsync(
            index,
            "apply",
            "operation_failed",
            "attempt-123",
            exception,
            CancellationToken.None);

        var records = await repository.ListAsync(null, null, 1, 10, DateTime.UtcNow);
        var feedback = Assert.Single(records, item => item.Diagnostic?.AttemptId == "attempt-123");
        Assert.Equal(FeedbackSources.System, feedback.Source);
        Assert.Equal("BackOfficeMongoIndex", feedback.Diagnostic?.Kind);
        Assert.Equal(index.Key, feedback.Diagnostic?.IndexKey);
        Assert.Equal(index.Collection, feedback.Diagnostic?.IndexCollection);
        Assert.Equal(index.Name, feedback.Diagnostic?.IndexName);
        Assert.Equal(index.Keys.ToJson(), feedback.Diagnostic?.IndexDefinition?.Split(" | unique=")[0]);
        Assert.Equal("apply", feedback.Diagnostic?.Phase);
        Assert.Equal("operation_failed", feedback.Diagnostic?.Outcome);
        Assert.Equal("attempt-123", feedback.Diagnostic?.AttemptId);
        Assert.Equal(nameof(MongoException), feedback.Diagnostic?.ExceptionType);
        Assert.DoesNotContain("provider message", feedback.Description);
        Assert.Null(feedback.ReporterAccountId);
    }
}
