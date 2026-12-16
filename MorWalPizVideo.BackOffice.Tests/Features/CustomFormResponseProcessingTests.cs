using System.Text.Json;
using MongoDB.Bson;
using MongoDB.Bson.Serialization;
using Microsoft.Extensions.Logging.Abstractions;
using MorWalPizVideo.BackOffice.Jobs;
using MorWalPizVideo.Domain;
using MorWalPizVideo.Domain.Scenarios;
using MorWalPizVideo.Models.Converters;
using MorWalPizVideo.Server.Models;
using MorWalPizVideo.Server.Services;
using MorWalPizVideo.Server.Services.Interfaces;

namespace MorWalPizVideo.BackOffice.Tests.Features;

[Trait("Category", "TestGroup:BackOffice")]
public sealed class CustomFormResponseProcessingTests
{
    [Fact]
    public async Task HistoricalResponse_IsClaimedOnce_AndProcessedStateIsNotClaimedAgain()
    {
        var repository = new CustomFormResponseMockRepository(new PrimaryScenario());
        var document = CustomFormResponseDocument.FromResponse(
            "form-1",
            new CustomFormResponse("response-1", DateTime.UtcNow.AddDays(-1), [new EmailAnswer("email", "person@example.com")]));

        await repository.UpsertByFormAndResponseIdAsync(document);

        var claimed = await repository.ClaimBatchAsync(
            DateTime.UtcNow,
            DateTime.UtcNow.AddMinutes(15),
            "worker-1",
            10);

        Assert.Single(claimed);
        Assert.Equal(ResponseProcessingStatus.Claimed, claimed[0].ProcessingStatus);
        Assert.Empty(await repository.ClaimBatchAsync(
            DateTime.UtcNow,
            DateTime.UtcNow.AddMinutes(15),
            "worker-2",
            10));

        Assert.True(await repository.MarkProcessedAsync("form-1", "response-1", "worker-1"));
        Assert.Empty(await repository.ClaimBatchAsync(
            DateTime.UtcNow,
            DateTime.UtcNow.AddMinutes(15),
            "worker-3",
            10));
    }

    [Fact]
    public void EmailQuestionAndAnswer_RoundTripThroughPolymorphicJson()
    {
        var options = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        options.Converters.Add(new CustomFormQuestionJsonConverter());
        options.Converters.Add(new CustomFormAnswerJsonConverter());

        var questionJson = JsonSerializer.Serialize<CustomFormQuestion>(
            new EmailQuestion("email", "Email address", true, 1), options);
        var answerJson = JsonSerializer.Serialize<CustomFormAnswer>(
            new EmailAnswer("email", "person@example.com"), options);

        var question = JsonSerializer.Deserialize<CustomFormQuestion>(questionJson, options);
        var answer = JsonSerializer.Deserialize<CustomFormAnswer>(answerJson, options);

        Assert.IsType<EmailQuestion>(question);
        Assert.Equal(QuestionType.Email, question!.QuestionType);
        Assert.IsType<EmailAnswer>(answer);
        Assert.Equal("person@example.com", ((EmailAnswer)answer!).Email);
    }

    [Fact]
    public void EverySupportedQuestionType_RoundTripsThroughPolymorphicJson()
    {
        var options = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        options.Converters.Add(new CustomFormQuestionJsonConverter());
        CustomFormQuestion[] questions =
        [
            new OpenQuestion("open", "Open", true, 0),
            new MultipleChoiceQuestion(
                "multiple",
                "Multiple choice",
                false,
                1,
                [new QuestionOption("option-multiple", "First", 0)]),
            new SingleChoiceQuestion(
                "single",
                "Single choice",
                false,
                2,
                [new QuestionOption("option-single", "First", 0)]),
            new BooleanQuestion("boolean", "Yes or no", false, 3),
            new EmailQuestion("email", "Email", false, 4),
            new TextInputQuestion("text", "Short text", true, 5),
            new NumberQuestion("number", "Number", false, 6)
        ];

        foreach (var question in questions)
        {
            var json = JsonSerializer.Serialize<CustomFormQuestion>(question, options);
            using var document = JsonDocument.Parse(json);
            var restored = JsonSerializer.Deserialize<CustomFormQuestion>(json, options);

            Assert.Equal(question.GetType().Name, document.RootElement.GetProperty("_t").GetString());
            Assert.NotNull(restored);
            Assert.Equal(question.GetType(), restored.GetType());
            Assert.Equal(question.QuestionType, restored.QuestionType);
            Assert.Equal(question.QuestionId, restored.QuestionId);
        }
    }

    [Theory]
    [InlineData("0", true)]
    [InlineData("-12.50", true)]
    [InlineData("+1.2e3", true)]
    [InlineData("79228162514264337593543950335", true)]
    [InlineData("79228162514264337593543950336", false)]
    [InlineData("1,2", false)]
    [InlineData("NaN", false)]
    [InlineData("1e100", false)]
    [InlineData("", false)]
    [InlineData("1\n", false)]
    public void NumberValidation_UsesInvariantDecimal(string value, bool expected) =>
        Assert.Equal(expected, NumberQuestionValidation.IsValid(value));

    [Fact]
    public void NumberQuestion_RoundTripsBsonAndHierarchyJson()
    {
        CustomFormQuestion original = new NumberQuestion("number", "Amount", true, 0);
        var bson = original.ToBsonDocument(typeof(CustomFormQuestion));
        var restored = BsonSerializer.Deserialize<CustomFormQuestion>(bson);
        var options = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        options.Converters.Add(new CustomFormQuestionJsonConverter());
        var json = """{"_t":["CustomFormQuestion","NumberQuestion"],"questionId":"number","questionText":"Amount","questionType":6,"isRequired":true,"order":0}""";

        Assert.IsType<NumberQuestion>(restored);
        Assert.IsType<NumberQuestion>(JsonSerializer.Deserialize<CustomFormQuestion>(json, options));
    }

    [Fact]
    public void MongoDbDocumentShape_DeserializesPolymorphicQuestionsAndAnswers()
    {
        const string documentJson = """
            {
              "questions": [
                {
                  "_t": ["CustomFormQuestion", "EmailQuestion"],
                  "questionId": "email",
                  "questionText": "Email address",
                  "questionType": 4,
                  "isRequired": true,
                  "order": 1
                }
              ],
              "answers": [
                {
                  "_t": ["CustomFormAnswer", "EmailAnswer"],
                  "questionId": "email",
                  "answerType": 4,
                  "email": "person@example.com"
                }
              ]
            }
            """;
        var options = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        options.Converters.Add(new CustomFormQuestionJsonConverter());
        options.Converters.Add(new CustomFormAnswerJsonConverter());

        using var document = JsonDocument.Parse(documentJson);
        var questions = JsonSerializer.Deserialize<CustomFormQuestion[]>(
            document.RootElement.GetProperty("questions").GetRawText(), options);
        var answers = JsonSerializer.Deserialize<CustomFormAnswer[]>(
            document.RootElement.GetProperty("answers").GetRawText(), options);

        var question = Assert.Single(questions!);
        var answer = Assert.Single(answers!);
        Assert.IsType<EmailQuestion>(question);
        Assert.IsType<EmailAnswer>(answer);
        Assert.Equal("email", question.QuestionId);
        Assert.Equal("person@example.com", ((EmailAnswer)answer).Email);
    }

    [Fact]
    public async Task Job_BackfillsHistoricalResponses_SendsAcknowledgement_AndSkipsInvalidEmailPermanently()
    {
        var scenario = new PrimaryScenario();
        var formRepository = new CustomFormMockRepository(scenario);
        var responseRepository = new CustomFormResponseMockRepository(scenario);
        var emailService = new SmtpMockService();
        var formsService = new FormsService(formRepository, responseRepository);
        var submittedAt = DateTime.UtcNow.AddDays(-2);
        var emailForm = new CustomForm(
            "Email form",
            "Description",
            "email-form",
            [new EmailQuestion("email", "Email address", true, 1)]) { Id = "email-form" };
        var validResponse = new CustomFormResponse(
            "valid-response",
            submittedAt,
            [new EmailAnswer("email", "person@example.com")]);
        await formRepository.AddItemAsync(emailForm.AddResponse(validResponse));

        var invalidForm = new CustomForm(
            "Invalid form",
            "Description",
            "invalid-form",
            [new EmailQuestion("email", "Email address", false, 1)]) { Id = "invalid-form" };
        var invalidResponse = new CustomFormResponse(
            "invalid-response",
            submittedAt,
            [new EmailAnswer("email", "not-an-email")]);
        await formRepository.AddItemAsync(invalidForm.AddResponse(invalidResponse));

        var historyRepository = new MorWalPizVideo.Domain.EmailHistory.EmailHistoryMockRepository(new MorWalPizVideo.Domain.Scenarios.PrimaryScenario());
        var history = new MorWalPizVideo.Domain.EmailHistory.EmailHistoryService(() => historyRepository,
            TimeProvider.System, NullLogger<MorWalPizVideo.Domain.EmailHistory.EmailHistoryService>.Instance);
        var job = new CustomFormResponseEmailJob(
            responseRepository,
            formRepository,
            formsService,
            emailService,
            history,
            EmailHistoryTestFixture.Options,
            NullLogger<CustomFormResponseEmailJob>.Instance);

        await job.ExecuteAsync();

        var processed = (await responseRepository.GetItemsAsync(item => item.ResponseId == "valid-response")).Single();
        var skipped = (await responseRepository.GetItemsAsync(item => item.ResponseId == "invalid-response")).Single();
        Assert.Equal(ResponseProcessingStatus.Processed, processed.ProcessingStatus);
        Assert.Equal(1, processed.ProcessingAttemptCount);
        Assert.Equal(ResponseProcessingStatus.Skipped, skipped.ProcessingStatus);
        Assert.Single(emailService.Messages);
        Assert.Equal("person@example.com", emailService.Messages[0].Recipient);
        var archived = Assert.Single(await historyRepository.ListAsync(new(null, null, null, null), 1, 20, DateTime.UtcNow, CancellationToken.None));
        Assert.Equal("FormResponse", archived.Purpose);
        Assert.Equal(emailService.Messages[0].HtmlBody, archived.Body);

        await job.ExecuteAsync();

        var processedAfterSecondRun = (await responseRepository.GetItemsAsync(item => item.ResponseId == "valid-response")).Single();
        Assert.Equal(1, processedAfterSecondRun.ProcessingAttemptCount);
        Assert.Single(emailService.Messages);
    }
}
