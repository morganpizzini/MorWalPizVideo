using System.Net;
using System.Net.Http.Json;
using Microsoft.Extensions.DependencyInjection;
using MorWalPizVideo.BackOffice.Tests.Infrastructure;
using MorWalPizVideo.Domain.Scenarios;
using MorWalPizVideo.Server.Models;
using MorWalPizVideo.Server.Services;

namespace MorWalPizVideo.BackOffice.Tests.Features;

public sealed class NumberQuestionEndpointTests
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task BothHosts_ValidateNumberAnswersBeforeSaving(bool backOffice)
    {
        await using var admin = new BackOfficeWebApplicationFactory();
        await using var publicApi = new ServerApiWebApplicationFactory();
        using var client = backOffice ? admin.CreateClientWithPermissions() : publicApi.CreateClient();
        var services = backOffice ? admin.Services : publicApi.Services;
        using var scope = services.CreateScope();
        var forms = scope.ServiceProvider.GetRequiredService<IFormsService>();
        var form = new CustomForm("Number form", "Description", $"number-{Guid.NewGuid():N}",
            [new NumberQuestion("number", "Amount", true, 0)], channelId: PrimaryScenario.ChannelId)
        {
            Id = Guid.NewGuid().ToString()
        };
        Assert.True(await forms.SaveFormAsync(form, PrimaryScenario.ChannelId));

        var url = $"/api/CustomForms/{form.Id}/responses";
        async Task<HttpResponseMessage> Submit(object answer) =>
            await client.PostAsJsonAsync(url, new { answers = new[] { answer } });

        using var invalid = await Submit(new { _t = "OpenAnswer", questionId = "number", answerType = 0, textResponse = "1,5" });
        using var wrongType = await Submit(new { _t = "BooleanAnswer", questionId = "number", answerType = 3, value = true });
        using var blank = await Submit(new { _t = "OpenAnswer", questionId = "number", answerType = 0, textResponse = "" });
        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, wrongType.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, blank.StatusCode);
        Assert.Equal(0, await forms.GetResponseCountAsync(form.Id, PrimaryScenario.ChannelId));

        using var valid = await Submit(new { _t = "OpenAnswer", questionId = "number", answerType = 0, textResponse = "-1.25e2" });
        Assert.Equal(HttpStatusCode.OK, valid.StatusCode);
        var saved = Assert.Single(await forms.GetResponsesAsync(form.Id, PrimaryScenario.ChannelId));
        Assert.Equal("-1.25e2", Assert.IsType<OpenAnswer>(Assert.Single(saved.Answers)).TextResponse);

        Assert.True(await forms.UpdateFormAsync(form with
        {
            Questions = [new NumberQuestion("number", "Amount", false, 0)]
        }, PrimaryScenario.ChannelId));
        using var optional = await Submit(new { _t = "OpenAnswer", questionId = "number", answerType = 0, textResponse = "" });
        Assert.Equal(HttpStatusCode.OK, optional.StatusCode);
    }
}
