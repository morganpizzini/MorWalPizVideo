using System.Text.Json;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using MorWalPizVideo.BackOffice.Services.Ai;
using MorWalPizVideo.Domain.Interfaces;
using MorWalPizVideo.Domain.Scenarios;

namespace MorWalPizVideo.BackOffice.Tests.Features;

public sealed class FeedbackTriageWorkflowTests
{
    [Fact]
    public async Task Sends_only_filtered_text_to_model()
    {
        var gateway = new RecordingGateway("""{"category":"CodeIssue","confidence":0.95}""");
        var workflow = await CreateWorkflow(gateway);

        var result = await workflow.ClassifyAsync("Feedback",
            "The save button fails for alice@example.test.", CancellationToken.None);

        Assert.Equal("CodeIssue", result.Classification?.Category);
        Assert.NotNull(gateway.Request);
        using var payload = JsonDocument.Parse(gateway.Request.Messages.Last().Content);
        Assert.Equal("Feedback", payload.RootElement.GetProperty("sourceKind").GetString());
        Assert.DoesNotContain("alice@example.test", payload.RootElement.GetProperty("text").GetString());
        Assert.Equal(2, payload.RootElement.EnumerateObject().Count());
    }

    [Fact]
    public async Task Privacy_hold_does_not_invoke_provider()
    {
        var gateway = new RecordingGateway("""{"category":"CodeIssue","confidence":0.95}""");
        var workflow = await CreateWorkflow(gateway);

        var result = await workflow.ClassifyAsync("Feedback", "alice@example.test", CancellationToken.None);

        Assert.Null(result.Classification);
        Assert.NotNull(result.HoldReason);
        Assert.Null(gateway.Request);
    }

    [Theory]
    [InlineData("""{"category":"CodeIssue"}""")]
    [InlineData("""{"category":"Other","confidence":0.9}""")]
    [InlineData("""{"category":"CodeIssue","confidence":1.1}""")]
    public async Task Rejects_invalid_model_output(string response)
    {
        var workflow = await CreateWorkflow(new RecordingGateway(response));

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            workflow.ClassifyAsync("Feedback", "The save button fails.", CancellationToken.None));
    }

    [Fact]
    public async Task Routing_never_falls_back_to_chat_gateway()
    {
        var primary = new RecordingGateway("{}");
        var gateway = new WorkflowRoutingAiModelGateway(primary, null);
        var request = new AiModelRequest("execution", AiPromptStageCatalog.FeedbackTriageWorkflow,
            AiPromptStageKeys.FeedbackTriage, "revision", [], typeof(FeedbackTriageClassification));

        await Assert.ThrowsAsync<InvalidOperationException>(() => gateway.CompleteAsync(request, CancellationToken.None));
        Assert.Null(primary.Request);
    }

    [Fact]
    public async Task Routing_uses_the_dedicated_gateway_for_triage()
    {
        var primary = new RecordingGateway("primary");
        var triage = new RecordingGateway("triage");
        var gateway = new WorkflowRoutingAiModelGateway(primary, triage);
        var request = new AiModelRequest("execution", AiPromptStageCatalog.FeedbackTriageWorkflow,
            AiPromptStageKeys.FeedbackTriage, "revision", [], typeof(FeedbackTriageClassification));

        Assert.Equal("triage", await gateway.CompleteAsync(request, CancellationToken.None));
        Assert.Null(primary.Request);
        Assert.Same(request, triage.Request);
    }

    private static async Task<AiWorkflowService> CreateWorkflow(IAiModelGateway gateway)
    {
        var repository = new AiOrchestrationMockRepository(new PrimaryScenario());
        var options = Options.Create(new AiOrchestrationOptions());
        var tools = new AiToolRegistry();
        var catalog = new AiPromptCatalog(repository, tools, options);
        var operations = new AiPromptOperationsService(repository, catalog, tools, gateway, options);
        await operations.BootstrapAsync("test", CancellationToken.None);
        return new AiWorkflowService(catalog, gateway, repository, options, NullLogger<AiWorkflowService>.Instance);
    }

    private sealed class RecordingGateway(string response) : IAiModelGateway
    {
        public AiModelRequest? Request { get; private set; }

        public Task<string> CompleteAsync(AiModelRequest request, CancellationToken cancellationToken)
        {
            Request = request;
            return Task.FromResult(response);
        }
    }
}
