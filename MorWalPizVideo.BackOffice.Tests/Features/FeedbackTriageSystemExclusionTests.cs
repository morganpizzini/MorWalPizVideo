using MongoDB.Bson;
using MongoDB.Bson.Serialization;
using MongoDB.Driver;
using MorWalPizVideo.BackOffice.Services;
using MorWalPizVideo.Models.Models;

namespace MorWalPizVideo.BackOffice.Tests.Features;

public sealed class FeedbackTriageSystemExclusionTests
{
    [Fact]
    public void Feedback_discovery_filter_excludes_system_diagnostics_and_keeps_cursor_predicates()
    {
        var cursor = new FeedbackTriageCursor
        {
            ActivationCutoffUtc = new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc),
            LastCreatedAtUtc = new DateTime(2026, 12, 5, 0, 0, 0, DateTimeKind.Utc),
            LastSourceId = ObjectId.GenerateNewId().ToString()
        };
        var filter = FeedbackTriageJob.BuildFeedbackDiscoveryFilter(
            cursor,
            new DateTime(2026, 12, 7, 0, 0, 0, DateTimeKind.Utc));
        var rendered = filter.Render(new RenderArgs<Feedback>(
            BsonSerializer.LookupSerializer<Feedback>(),
            BsonSerializer.SerializerRegistry));

        Assert.Contains(rendered, element => element.Name == "source");
        Assert.Contains("System", rendered.ToJson());
        Assert.Contains("$ne", rendered.ToJson());
        Assert.Contains(cursor.LastSourceId, rendered.ToJson());
    }
}
