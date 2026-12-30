using MorWalPizVideo.Server.Models;

namespace MorWalPiz.Contracts.Contracts;

public static class ReservationContractUtils
{
    public static ReservationFormContract ToForm(ReservationEvent item) => new()
    {
        Version = item.FormVersion,
        Title = item.FormTitle,
        Description = item.FormDescription,
        Questions = item.Questions
    };

    public static PublicReservationEventContract ToPublicEvent(
        ReservationEvent item,
        string title,
        DateTime nowUtc) => new()
    {
        Id = item.CalendarEventId,
        Slug = item.Slug ?? item.CalendarEventId,
        Title = title,
        TimeZone = item.TimeZone,
        MaxActiveRequestsPerAccount = item.MaxActiveRequestsPerAccount,
        FormVersion = item.FormVersion,
        Form = ToForm(item),
        Slots = item.Slots
            .OrderBy(slot => slot.StartUtc)
            .ThenBy(slot => slot.Id, StringComparer.Ordinal)
            .Select(slot => ToSlot(item, slot, nowUtc))
            .ToArray()
    };

    public static ReservationRequestContract ToRequest(
        ReservationEvent item,
        ReservationEventRequest request,
        string title) => new()
    {
        Id = request.Id,
        EventId = item.CalendarEventId,
        EventTitle = title,
        TimeZone = item.TimeZone,
        SlotId = request.SlotId,
        SlotStartUtc = item.Slots.First(slot => slot.Id == request.SlotId).StartUtc,
        SlotEndUtc = item.Slots.First(slot => slot.Id == request.SlotId).EndUtc,
        Status = request.Status.ToString(),
        Revision = request.Revision,
        Answers = VisibleAnswers(item.Questions, request.Answers),
        Form = ToForm(item),
        CreatedAtUtc = request.CreatedAtUtc,
        UpdatedAtUtc = request.UpdatedAtUtc,
        RetainedUntilUtc = request.RetainedUntilUtc,
        WithdrawalDeadlineUtc = item.WithdrawalLimitDays == 0
            ? null
            : WithdrawalDeadlineUtc(item.WithdrawalLimitDays, request.SlotStartUtc)
    };

    public static ReservationSlotContract ToSlot(
        ReservationEvent item,
        ReservationEventSlot slot,
        DateTime nowUtc)
    {
        var active = ActiveRequests(item, slot, nowUtc);
        var remaining = active < slot.Capacity
            ? slot.Capacity - active
            : active < (long)slot.Capacity + slot.Overbooking
                ? 1
                : 0;
        return new ReservationSlotContract
        {
            Id = slot.Id,
            StartUtc = slot.StartUtc,
            EndUtc = slot.EndUtc,
            Capacity = slot.Capacity,
            Remaining = remaining
        };
    }

    public static int ActiveRequests(
        ReservationEvent item,
        ReservationEventSlot slot,
        DateTime nowUtc) =>
        item.Requests.Count(request =>
            request.SlotId == slot.Id &&
            request.RetainedUntilUtc > nowUtc &&
            request.Status is ReservationRequestStatus.Pending or ReservationRequestStatus.Accepted);

    public static int AdmissionRemaining(
        ReservationEvent item,
        ReservationEventSlot slot,
        DateTime nowUtc) =>
        (int)Math.Max(0, (long)slot.Capacity + slot.Overbooking - ActiveRequests(item, slot, nowUtc));

    private static CustomFormAnswer[] VisibleAnswers(
        CustomFormQuestion[] questions,
        CustomFormAnswer[] answers)
    {
        var current = questions.ToDictionary(question => question.QuestionId, StringComparer.Ordinal);
        return answers.Where(answer =>
            current.TryGetValue(answer.QuestionId, out var question) &&
            IsCompatible(question, answer)).ToArray();
    }

    private static bool IsCompatible(
        CustomFormQuestion question,
        CustomFormAnswer answer) =>
        (question, answer) switch
        {
            (OpenQuestion, OpenAnswer) => true,
            (TextInputQuestion, OpenAnswer) => true,
            (NumberQuestion, OpenAnswer number) => NumberQuestionValidation.IsValid(number.TextResponse),
            (EmailQuestion, EmailAnswer) => true,
            (BooleanQuestion, BooleanAnswer) => true,
            (SingleChoiceQuestion single, SingleChoiceAnswer selection) =>
                single.Options.Any(option => option.OptionId == selection.SelectedOptionId),
            (MultipleChoiceQuestion multiple, MultipleChoiceAnswer selection) =>
                selection.SelectedOptionIds.All(id =>
                    multiple.Options.Any(option => option.OptionId == id)),
            _ => false
        };

    private static DateTime WithdrawalDeadlineUtc(int limitDays, DateTime slotStartUtc)
    {
        var daysUntilMinimum = (slotStartUtc - DateTime.MinValue).TotalDays;
        return limitDays >= daysUntilMinimum
            ? DateTime.SpecifyKind(DateTime.MinValue, DateTimeKind.Utc)
            : slotStartUtc.AddDays(-limitDays);
    }
}
