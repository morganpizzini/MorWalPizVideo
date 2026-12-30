import { useCallback, useEffect, useRef, useState, type FormEvent } from 'react';
import { Alert, Button, Card, Form, Table } from 'react-bootstrap';
import { Link } from 'react-router';
import { useResolvedLoaderData } from '@/router/asyncData';
import type {
  AdminReservationEvent,
  AdminReservationFormSource,
  AnyAnswer,
  AnyQuestion,
  ReservationConfigurationRequest,
  ReservationSlotConfiguration,
} from '@morwalpizvideo/models';
import { AnswerType, QuestionType } from '@morwalpizvideo/models';
import { CustomFormQuestions, emptyFormAnswer } from '@morwalpiz/layout';
import {
  createManualReservationRequest,
  getPublicAccountErrorMessage,
  moderateReservationRequest,
  saveReservationEventConfiguration,
  setReservationEventPublished,
} from '@morwalpizvideo/services';
import PageHeader from '@components/PageHeader';
import { useToast } from '@components/ToastNotification/ToastContext';

interface LoaderData {
  reservationEvent: AdminReservationEvent;
  formSources: AdminReservationFormSource[];
}

interface SlotDraft extends ReservationSlotConfiguration {
  remaining: number;
  activeRequestCount: number;
  admissionRemaining: number;
  lifetimeRequestCount: number;
}

function localInput(instant: string, timeZone: string): string {
  const parts = new Intl.DateTimeFormat('en-CA', {
    timeZone,
    year: 'numeric',
    month: '2-digit',
    day: '2-digit',
    hour: '2-digit',
    minute: '2-digit',
    hourCycle: 'h23',
  }).formatToParts(new Date(instant));
  const value = (type: Intl.DateTimeFormatPartTypes) =>
    parts.find(part => part.type === type)?.value ?? '';
  return `${value('year')}-${value('month')}-${value('day')}T${value('hour')}:${value('minute')}`;
}

function draftsFrom(event: AdminReservationEvent): SlotDraft[] {
  return event.slots.map(slot => ({
    id: slot.id,
    startLocal: localInput(slot.startUtc, event.timeZone),
    endLocal: localInput(slot.endUtc, event.timeZone),
    capacity: slot.capacity,
    overbooking: slot.overbooking,
    remaining: slot.remaining,
    activeRequestCount: slot.activeRequestCount,
    admissionRemaining: slot.admissionRemaining,
    lifetimeRequestCount: slot.lifetimeRequestCount,
  }));
}

function initialAnswers(questions: AnyQuestion[]): Record<string, AnyAnswer> {
  return Object.fromEntries(questions.map(question => [
    question.questionId,
    emptyFormAnswer(question),
  ]));
}

function isBlank(answer: AnyAnswer | undefined): boolean {
  if (!answer) return true;
  switch (answer.answerType) {
    case AnswerType.Open:
      return !answer.textResponse.trim();
    case AnswerType.Email:
      return !answer.email.trim();
    case AnswerType.SingleChoice:
      return !answer.selectedOptionId;
    case AnswerType.MultipleChoice:
      return answer.selectedOptionIds.length === 0;
    case AnswerType.Boolean:
      return false;
  }
}

function newQuestion(): AnyQuestion {
  return {
    _t: 'OpenQuestion',
    questionId: crypto.randomUUID(),
    questionText: '',
    questionType: QuestionType.Open,
    isRequired: false,
    order: 0,
  };
}

function newChoiceId(): string {
  return crypto.randomUUID();
}

function statusLabel(status: string): string {
  if (status === 'Pending') return 'Pending';
  if (status === 'Accepted') return 'Accepted';
  return 'Revoked';
}

function displayAnswer(answer: AnyAnswer, question: AnyQuestion | undefined): string {
  switch (answer.answerType) {
    case AnswerType.Open:
      return answer.textResponse;
    case AnswerType.Email:
      return answer.email;
    case AnswerType.Boolean:
      return answer.value ? 'Yes' : 'No';
    case AnswerType.SingleChoice:
      return question && 'options' in question
        ? (question.options.find(option => option.optionId === answer.selectedOptionId)
            ?.optionText ?? '')
        : '';
    case AnswerType.MultipleChoice:
      return question && 'options' in question
        ? answer.selectedOptionIds
            .map(id => question.options.find(option => option.optionId === id)?.optionText ?? '')
            .filter(Boolean)
            .join(', ')
        : '';
  }
}

export default function ReservationEventEditor() {
  const data = useResolvedLoaderData<LoaderData>();
  const toast = useToast();
  const [event, setEvent] = useState(data.reservationEvent);
  const [formSources, setFormSources] = useState(data.formSources);
  const [slots, setSlots] = useState<SlotDraft[]>(() => draftsFrom(data.reservationEvent));
  const [questions, setQuestions] = useState<AnyQuestion[]>(data.reservationEvent.form.questions);
  const [formTitle, setFormTitle] = useState(data.reservationEvent.form.title);
  const [formDescription, setFormDescription] = useState(data.reservationEvent.form.description);
  const [slug, setSlug] = useState(data.reservationEvent.slug);
  const [slugError, setSlugError] = useState('');
  const [timeZone, setTimeZone] = useState(data.reservationEvent.timeZone);
  const [accountLimit, setAccountLimit] = useState(
    data.reservationEvent.maxActiveRequestsPerAccount
  );
  const [withdrawalLimitDays, setWithdrawalLimitDays] = useState(
    data.reservationEvent.withdrawalLimitDays ?? 0
  );
  const [configurationRevision, setConfigurationRevision] = useState(
    data.reservationEvent.configurationRevision
  );
  const [manualSlotId, setManualSlotId] = useState('');
  const [manualAnswers, setManualAnswers] = useState(() =>
    initialAnswers(data.reservationEvent.form.questions)
  );
  const [manualSaving, setManualSaving] = useState(false);
  const [configurationDirty, setConfigurationDirty] = useState(false);
  const [sourceFormId, setSourceFormId] = useState('');
  const [error, setError] = useState('');
  const [message, setMessage] = useState('');
  const [saving, setSaving] = useState(false);
  const draftDirty = useRef(false);
  const manualKey = useRef<{ signature: string; key: string } | null>(null);

  const updateEvent = useCallback((updated: AdminReservationEvent, resetConfiguration = true) => {
    setEvent(updated);
    if (!resetConfiguration) return;
    draftDirty.current = false;
    setConfigurationDirty(false);
    setConfigurationRevision(updated.configurationRevision);
    setSlots(draftsFrom(updated));
    setQuestions(updated.form.questions);
    setFormTitle(updated.form.title);
    setFormDescription(updated.form.description);
    setSlug(updated.slug);
    setSlugError('');
    setTimeZone(updated.timeZone);
    setAccountLimit(updated.maxActiveRequestsPerAccount);
    setWithdrawalLimitDays(updated.withdrawalLimitDays ?? 0);
    setManualSlotId('');
    setManualAnswers(initialAnswers(updated.form.questions));
    manualKey.current = null;
  }, []);

  useEffect(() => {
    if (draftDirty.current) return;
    updateEvent(data.reservationEvent);
    setFormSources(data.formSources);
    setSourceFormId('');
    setError('');
    setMessage('');
    setSlugError('');
  }, [data, updateEvent]);

  const saveConfiguration = async (formEvent: FormEvent) => {
    formEvent.preventDefault();
    setError('');
    setMessage('');
    draftDirty.current = true;
    setConfigurationDirty(true);
    setSaving(true);
    const request: ReservationConfigurationRequest = {
      revision: event.revision,
      configurationRevision,
      slug,
      sourceFormId: sourceFormId || undefined,
      timeZone,
      maxActiveRequestsPerAccount: accountLimit,
      withdrawalLimitDays,
      formTitle,
      formDescription,
      questions,
      slots: slots.map(({ id, startLocal, endLocal, capacity, overbooking }) => ({
        id,
        startLocal,
        endLocal,
        capacity,
        overbooking,
      })),
    };
    try {
      const updated = await saveReservationEventConfiguration(event.calendarEventId, request);
      updateEvent(updated);
      setSourceFormId('');
      setMessage('Attendance configuration saved.');
    } catch (requestError) {
      const errorCode =
        typeof requestError === 'object' &&
        requestError !== null &&
        'code' in requestError &&
        typeof requestError.code === 'string'
          ? requestError.code
          : undefined;
      const isSlugConflict = errorCode === 'slug_conflict';
      const isSlugError = isSlugConflict || errorCode === 'invalid_slug';
      if (isSlugError) {
        setSlugError(isSlugConflict
          ? 'This slug is already used by another event in this channel.'
          : 'Use a valid slug that is not a 24-character event ID.');
      }
      const isRevisionConflict =
        typeof requestError === 'object' &&
        requestError !== null &&
        'status' in requestError &&
        requestError.status === 409 &&
        !isSlugConflict;
      const failureMessage = isSlugConflict
        ? 'Choose a different slug. The URL must be unique within this channel.'
        : errorCode === 'invalid_slug'
          ? 'Enter a valid public URL slug.'
        : isRevisionConflict
        ? 'This event changed since you loaded it. Your changes are still here; reload the page only if you are ready to discard them.'
        : getPublicAccountErrorMessage(requestError);
      setError(failureMessage);
      toast.show('Attendance configuration not saved', failureMessage, {
        variant: 'danger',
        autohide: false,
      });
    } finally {
      setSaving(false);
    }
  };

  const addManualAttendee = async (formEvent: FormEvent<HTMLFormElement>) => {
    formEvent.preventDefault();
    setError('');
    setMessage('');
    const slot = event.slots.find(candidate => candidate.id === manualSlotId);
    if (!slot || Date.parse(slot.startUtc) <= Date.now()) {
      setError('Choose a future slot before adding an attendee.');
      return;
    }
    if (configurationDirty) {
      setError('Save or discard attendance settings before adding an attendee.');
      return;
    }
    if (event.form.questions.some(question =>
      question.isRequired && isBlank(manualAnswers[question.questionId]))) {
      setError('Complete every required attendee question.');
      return;
    }
    const answers = event.form.questions
      .map(question => manualAnswers[question.questionId] ?? emptyFormAnswer(question))
      .filter(answer => !isBlank(answer));
    const signature = JSON.stringify([slot.id, event.form.version, answers]);
    if (manualKey.current?.signature !== signature) {
      manualKey.current = { signature, key: crypto.randomUUID() };
    }

    setManualSaving(true);
    try {
      const updated = await createManualReservationRequest(event.calendarEventId, {
        slotId: slot.id,
        formVersion: event.form.version,
        answers,
        idempotencyKey: manualKey.current.key,
      });
      updateEvent(updated);
      setMessage('Accepted attendee added.');
    } catch (requestError) {
      const failureMessage = getPublicAccountErrorMessage(requestError);
      setError(failureMessage);
      toast.show('Attendee not added', failureMessage, {
        variant: 'danger',
        autohide: false,
      });
    } finally {
      setManualSaving(false);
    }
  };

  const togglePublished = async () => {
    setError('');
    setMessage('');
    try {
      updateEvent(
        await setReservationEventPublished(
          event.calendarEventId,
          event.revision,
          !event.published,
          event.configurationRevision
        ),
        !draftDirty.current
      );
      setMessage(event.published ? 'Attendance unpublished.' : 'Attendance published.');
    } catch (requestError) {
      setError(getPublicAccountErrorMessage(requestError));
    }
  };

  const moderate = async (requestId: string, status: 'Accepted' | 'Revoked') => {
    setError('');
    try {
      updateEvent(
        await moderateReservationRequest(event.calendarEventId, requestId, {
          revision: event.revision,
          status,
        }),
        !draftDirty.current
      );
      setMessage(`Request ${status.toLowerCase()}.`);
    } catch (requestError) {
      setError(getPublicAccountErrorMessage(requestError));
    }
  };

  const updateQuestion = (questionId: string, update: (question: AnyQuestion) => AnyQuestion) => {
    setQuestions(current =>
      current.map(question => (question.questionId === questionId ? update(question) : question))
    );
  };

  const changeQuestionType = (question: AnyQuestion, value: QuestionType) => {
    const common = {
      questionId: question.questionId,
      questionText: question.questionText,
      isRequired: question.isRequired,
      order: question.order,
    };
    const next: AnyQuestion =
      value === QuestionType.MultipleChoice
        ? { ...common, _t: 'MultipleChoiceQuestion', questionType: value, options: [] }
        : value === QuestionType.SingleChoice
          ? { ...common, _t: 'SingleChoiceQuestion', questionType: value, options: [] }
          : value === QuestionType.Boolean
            ? { ...common, _t: 'BooleanQuestion', questionType: value }
            : value === QuestionType.Email
              ? { ...common, _t: 'EmailQuestion', questionType: value }
              : value === QuestionType.TextInput
                ? { ...common, _t: 'TextInputQuestion', questionType: value }
                : value === QuestionType.Number
                  ? { ...common, _t: 'NumberQuestion', questionType: value }
                  : { ...common, _t: 'OpenQuestion', questionType: QuestionType.Open };
    updateQuestion(question.questionId, () => next);
  };

  return (
    <>
      <PageHeader title={`Attendance: ${event.eventTitle}`} backLink="/reservationevents" />
      {event.sourceEventMissing && (
        <Alert variant="warning">
          The calendar event was deleted. Existing attendees remain available to manage, but this
          event cannot be published again.
        </Alert>
      )}
      {error && (
        <Alert variant="danger" role="alert">
          {error}
        </Alert>
      )}
      {message && (
        <Alert variant="success" role="status">
          {message}
        </Alert>
      )}

      {!event.sourceEventMissing && (
        <Card className="mb-4">
          <Card.Body>
            <div className="d-flex flex-wrap justify-content-between align-items-center gap-2 mb-3">
              <h2 className="h5 mb-0">Publication</h2>
              <Button
                variant={event.published ? 'outline-danger' : 'primary'}
                onClick={() => void togglePublished()}
                disabled={saving || (!event.published && slots.length === 0)}
              >
                {event.published ? 'Unpublish' : 'Publish'}
              </Button>
            </div>
            <p className="mb-0">
              Configuration revision {event.configurationRevision} · {event.lifetimeRequestCount}{' '}
              lifetime requests
            </p>
          </Card.Body>
        </Card>
      )}

      {!event.sourceEventMissing && (
        <Form
          onSubmit={saveConfiguration}
          onChange={() => {
            draftDirty.current = true;
            setConfigurationDirty(true);
          }}
          onClick={formEvent => {
            const target = formEvent.target;
            if (target instanceof Element && target.closest('button[type="button"]')) {
              draftDirty.current = true;
              setConfigurationDirty(true);
            }
          }}
        >
          <fieldset disabled={saving} className="border-0 p-0 m-0">
            <Card className="mb-4">
              <Card.Body>
                <h2 className="h5">Reservation form</h2>
                <Form.Group className="mb-3">
                  <Form.Label htmlFor="reservation-event-slug">Public URL slug</Form.Label>
                  <Form.Control
                    id="reservation-event-slug"
                    value={slug}
                    maxLength={120}
                    pattern="[a-z0-9]+(?:-[a-z0-9]+)*"
                    required
                    isInvalid={!!slugError}
                    aria-describedby="reservation-event-slug-help reservation-event-slug-error"
                    onChange={input => {
                      setSlug(input.target.value.toLowerCase());
                      setSlugError('');
                    }}
                  />
                  <Form.Control.Feedback
                    id="reservation-event-slug-error"
                    type="invalid"
                    role={slugError ? 'alert' : undefined}
                  >
                    {slugError || 'Use lowercase letters, numbers, and internal hyphens.'}
                  </Form.Control.Feedback>
                  <Form.Text id="reservation-event-slug-help">
                    Public URL: /reservations/{slug || 'your-event-slug'}. Changing a saved slug
                    makes its previous URL unavailable.
                  </Form.Text>
                </Form.Group>
                <Form.Group className="mb-3">
                  <Form.Label htmlFor="reservation-source-form">
                    Copy questions from an online channel form
                  </Form.Label>
                  <Form.Select
                    id="reservation-source-form"
                    value={sourceFormId}
                    onChange={input => setSourceFormId(input.target.value)}
                  >
                    <option value="">Keep and edit the current questions</option>
                    {formSources.map(form => (
                      <option key={form.id} value={form.id}>
                        {form.title}
                      </option>
                    ))}
                  </Form.Select>
                  <Form.Text>
                    Importing replaces this event's question copy when you save.
                  </Form.Text>
                </Form.Group>
                <Form.Group className="mb-3">
                  <Form.Label htmlFor="reservation-form-title">Form title</Form.Label>
                  <Form.Control
                    id="reservation-form-title"
                    value={formTitle}
                    maxLength={200}
                    required
                    onChange={input => setFormTitle(input.target.value)}
                  />
                </Form.Group>
                <Form.Group className="mb-3">
                  <Form.Label htmlFor="reservation-form-description">Description</Form.Label>
                  <Form.Control
                    id="reservation-form-description"
                    as="textarea"
                    rows={3}
                    value={formDescription}
                    maxLength={2000}
                    onChange={input => setFormDescription(input.target.value)}
                  />
                </Form.Group>
                <Form.Group className="mb-3">
                  <Form.Label htmlFor="reservation-time-zone">Time zone</Form.Label>
                  <Form.Control
                    id="reservation-time-zone"
                    value={timeZone}
                    disabled={slots.some(slot => !!slot.id)}
                    onChange={input => setTimeZone(input.target.value)}
                    required
                  />
                  <Form.Text>Use an IANA time-zone identifier; default: Europe/Rome.</Form.Text>
                </Form.Group>
                <Form.Group className="mb-4">
                  <Form.Label htmlFor="reservation-account-limit">
                    Maximum active requests per account
                  </Form.Label>
                  <Form.Control
                    id="reservation-account-limit"
                    type="number"
                    min={1}
                    max={100}
                    value={accountLimit}
                    onChange={input => setAccountLimit(Number(input.target.value))}
                  />
                </Form.Group>
                <Form.Group className="mb-4">
                  <Form.Label htmlFor="reservation-withdrawal-limit">
                    Withdrawal limit (days before slot)
                  </Form.Label>
                  <Form.Control
                    id="reservation-withdrawal-limit"
                    type="number"
                    min={0}
                    max={2147483647}
                    step={1}
                    value={withdrawalLimitDays}
                    onChange={input => setWithdrawalLimitDays(Number(input.target.value))}
                    required
                  />
                  <Form.Text>
                    0 means no time limit. Otherwise, attendees can revoke only while more than
                    this many days remain before the slot starts. This applies to existing
                    reservations too.
                  </Form.Text>
                </Form.Group>

                <h3 className="h6">Questions</h3>
                {questions.map((question, index) => (
                  <fieldset key={question.questionId} className="border rounded p-3 mb-3">
                    <legend className="float-none w-auto px-2">Question {index + 1}</legend>
                    <div className="row g-3">
                      <div className="col-md-8">
                        <Form.Label htmlFor={`${question.questionId}-text`}>Question</Form.Label>
                        <Form.Control
                          id={`${question.questionId}-text`}
                          value={question.questionText}
                          maxLength={500}
                          required
                          onChange={input =>
                            updateQuestion(question.questionId, current => ({
                              ...current,
                              questionText: input.target.value,
                            }))
                          }
                        />
                      </div>
                      <div className="col-md-4">
                        <Form.Label htmlFor={`${question.questionId}-type`}>Type</Form.Label>
                        <Form.Select
                          id={`${question.questionId}-type`}
                          value={question.questionType}
                          onChange={input =>
                            changeQuestionType(question, Number(input.target.value) as QuestionType)
                          }
                        >
                          <option value={QuestionType.Open}>Open text</option>
                          <option value={QuestionType.TextInput}>Short text</option>
                          <option value={QuestionType.Number}>Number</option>
                          <option value={QuestionType.MultipleChoice}>Multiple choice</option>
                          <option value={QuestionType.SingleChoice}>Single choice</option>
                          <option value={QuestionType.Boolean}>Yes/no</option>
                          <option value={QuestionType.Email}>Email</option>
                        </Form.Select>
                      </div>
                      <div className="col-md-8">
                        <Form.Check
                          id={`${question.questionId}-required`}
                          type="checkbox"
                          label="Required"
                          checked={question.isRequired}
                          onChange={input =>
                            updateQuestion(question.questionId, current => ({
                              ...current,
                              isRequired: input.target.checked,
                            }))
                          }
                        />
                      </div>
                      <div className="col-md-4 text-md-end">
                        <Button
                          type="button"
                          variant="outline-danger"
                          onClick={() =>
                            setQuestions(current =>
                              current.filter(item => item.questionId !== question.questionId)
                            )
                          }
                        >
                          Remove question
                        </Button>
                      </div>
                    </div>
                    {'options' in question && (
                      <div className="mt-3">
                        <p className="form-label">Choices</p>
                        {question.options.map((option, optionIndex) => (
                          <div key={option.optionId} className="d-flex gap-2 mb-2">
                            <Form.Control
                              id={`${question.questionId}-${option.optionId}`}
                              aria-label={`Choice ${optionIndex + 1}`}
                              value={option.optionText}
                              maxLength={200}
                              required
                              onChange={input =>
                                updateQuestion(question.questionId, current =>
                                  'options' in current
                                    ? {
                                        ...current,
                                        options: current.options.map(item =>
                                          item.optionId === option.optionId
                                            ? { ...item, optionText: input.target.value }
                                            : item
                                        ),
                                      }
                                    : current
                                )
                              }
                            />
                            <Button
                              type="button"
                              variant="outline-secondary"
                              aria-label="Remove choice"
                              disabled={question.options.length <= 1}
                              onClick={() =>
                                updateQuestion(question.questionId, current =>
                                  'options' in current
                                    ? {
                                        ...current,
                                        options: current.options.filter(
                                          item => item.optionId !== option.optionId
                                        ),
                                      }
                                    : current
                                )
                              }
                            >
                              Remove
                            </Button>
                          </div>
                        ))}
                        <Button
                          type="button"
                          variant="outline-secondary"
                          onClick={() =>
                            updateQuestion(question.questionId, current =>
                              'options' in current
                                ? {
                                    ...current,
                                    options: [
                                      ...current.options,
                                      {
                                        optionId: newChoiceId(),
                                        optionText: '',
                                        order: current.options.length,
                                      },
                                    ],
                                  }
                                : current
                            )
                          }
                        >
                          Add choice
                        </Button>
                      </div>
                    )}
                  </fieldset>
                ))}
                <Button
                  type="button"
                  variant="outline-secondary"
                  className="mb-4"
                  disabled={questions.length >= 100}
                  onClick={() =>
                    setQuestions(current => [
                      ...current,
                      {
                        ...newQuestion(),
                        order: current.length,
                      },
                    ])
                  }
                >
                  Add question
                </Button>
              </Card.Body>
            </Card>

            <Card className="mb-4">
              <Card.Body>
                <div className="d-flex justify-content-between gap-2 align-items-center mb-3">
                  <h2 className="h5 mb-0">Available slots</h2>
                  <Button
                    type="button"
                    variant="outline-primary"
                    disabled={slots.length >= 100}
                    onClick={() => {
                      const hour = 60 * 60 * 1000;
                      const start = new Date(Math.ceil((Date.now() + 7 * 24 * hour) / hour) * hour);
                      const end = new Date(start.getTime() + 60 * 60 * 1000);
                      setSlots(current => [
                        ...current,
                        {
                          startLocal: localInput(start.toISOString(), timeZone),
                          endLocal: localInput(end.toISOString(), timeZone),
                          capacity: 1,
                          overbooking: 0,
                          remaining: 1,
                          activeRequestCount: 0,
                          admissionRemaining: 1,
                          lifetimeRequestCount: 0,
                        },
                      ]);
                    }}
                  >
                    Add slot
                  </Button>
                </div>
                {slots.map((slot, index) => (
                  <fieldset key={slot.id ?? `new-${index}`} className="border rounded p-3 mb-3">
                    <legend className="float-none w-auto px-2">Slot {index + 1}</legend>
                    <div className="row g-3">
                      <div className="col-md-4">
                        <Form.Label htmlFor={`reservation-slot-${index}-start`}>
                          Start ({timeZone})
                        </Form.Label>
                        <Form.Control
                          id={`reservation-slot-${index}-start`}
                          type="datetime-local"
                          value={slot.startLocal}
                          disabled={!!slot.id}
                          required
                          onChange={input =>
                            setSlots(current =>
                              current.map((item, i) =>
                                i === index ? { ...item, startLocal: input.target.value } : item
                              )
                            )
                          }
                        />
                      </div>
                      <div className="col-md-4">
                        <Form.Label htmlFor={`reservation-slot-${index}-end`}>
                          End ({timeZone})
                        </Form.Label>
                        <Form.Control
                          id={`reservation-slot-${index}-end`}
                          type="datetime-local"
                          value={slot.endLocal}
                          disabled={!!slot.id}
                          required
                          onChange={input =>
                            setSlots(current =>
                              current.map((item, i) =>
                                i === index ? { ...item, endLocal: input.target.value } : item
                              )
                            )
                          }
                        />
                      </div>
                      <div className="col-md-2">
                        <Form.Label htmlFor={`reservation-slot-${index}-capacity`}>
                          Capacity
                        </Form.Label>
                        <Form.Control
                          id={`reservation-slot-${index}-capacity`}
                          type="number"
                          min={Math.max(1, slot.activeRequestCount - (slot.overbooking ?? 0))}
                          max={500}
                          value={slot.capacity}
                          required
                          onChange={input =>
                            setSlots(current =>
                              current.map((item, i) =>
                                i === index
                                  ? { ...item, capacity: Number(input.target.value) }
                                  : item
                              )
                            )
                          }
                        />
                      </div>
                      <div className="col-md-2">
                        <Form.Label htmlFor={`reservation-slot-${index}-overbooking`}>
                          Overbooking
                        </Form.Label>
                        <Form.Control
                          id={`reservation-slot-${index}-overbooking`}
                          type="number"
                          min={0}
                          max={500}
                          value={slot.overbooking ?? 0}
                          required
                          onChange={input =>
                            setSlots(current =>
                              current.map((item, i) =>
                                i === index
                                  ? { ...item, overbooking: Number(input.target.value) }
                                  : item
                              )
                            )
                          }
                        />
                      </div>
                      <div className="col-12 d-flex justify-content-between align-items-center">
                        <small>
                          {slot.activeRequestCount} active · {slot.remaining} regular places and{' '}
                          {slot.admissionRemaining} total places remaining · {slot.lifetimeRequestCount}{' '}
                          lifetime requests
                        </small>
                        <Button
                          type="button"
                          variant="outline-danger"
                          disabled={slot.lifetimeRequestCount > 0}
                          onClick={() => setSlots(current => current.filter((_, i) => i !== index))}
                        >
                          Remove slot
                        </Button>
                      </div>
                    </div>
                  </fieldset>
                ))}
              </Card.Body>
            </Card>

            <div className="d-flex flex-wrap gap-2 mb-5">
              <Button type="submit" disabled={saving || event.sourceEventMissing}>
                {saving ? 'Saving…' : 'Save configuration'}
              </Button>
              <Link to="/calendarEvents" className="btn btn-outline-secondary">
                Back to calendar
              </Link>
            </div>
          </fieldset>
        </Form>
      )}

      {!event.sourceEventMissing && (
        <section aria-labelledby="manual-attendee-heading" className="mb-5">
          <Card>
            <Card.Body>
              <h2 id="manual-attendee-heading" className="h4">Add an attendee</h2>
              <p>
                This creates an accepted attendee entry. The answers identify the person;
                no public account is required.
              </p>
              {configurationDirty && (
                <Alert variant="warning">
                  Save or discard attendance settings before adding an attendee.
                </Alert>
              )}
              <Form onSubmit={addManualAttendee}>
                <fieldset disabled={manualSaving || configurationDirty} className="border-0 p-0 m-0">
                  <Form.Group className="mb-3">
                    <Form.Label htmlFor="manual-attendee-slot">Slot</Form.Label>
                    <Form.Select
                      id="manual-attendee-slot"
                      value={manualSlotId}
                      required
                      onChange={input => setManualSlotId(input.target.value)}
                    >
                      <option value="">Choose a future slot</option>
                      {event.slots
                        .filter(slot => Date.parse(slot.startUtc) > Date.now())
                        .map(slot => (
                          <option key={slot.id} value={slot.id}>
                            {new Intl.DateTimeFormat(undefined, {
                              dateStyle: 'medium',
                              timeStyle: 'short',
                              timeZone: event.timeZone,
                            }).format(new Date(slot.startUtc))}
                          </option>
                        ))}
                    </Form.Select>
                  </Form.Group>
                  {event.form.questions.length > 0 && (
                    <CustomFormQuestions
                      questions={event.form.questions}
                      answers={manualAnswers}
                      onAnswerChange={(question, answer) =>
                        setManualAnswers(current => ({
                          ...current,
                          [question.questionId]: answer,
                        }))
                      }
                      disabled={manualSaving}
                    />
                  )}
                  <Button type="submit" disabled={manualSaving || !manualSlotId}>
                    {manualSaving ? 'Adding attendee…' : 'Add accepted attendee'}
                  </Button>
                </fieldset>
              </Form>
            </Card.Body>
          </Card>
        </section>
      )}

      <section aria-labelledby="attendees-heading" className="mb-5">
        <h2 id="attendees-heading" className="h4">
          Attendees and requests
        </h2>
        {event.slots.length === 0 && <p>No slots have been configured.</p>}
        {event.slots.map(slot => (
          <Card key={slot.id} className="mb-3">
            <Card.Header>
              {new Intl.DateTimeFormat(undefined, {
                dateStyle: 'medium',
                timeStyle: 'short',
                timeZone: event.timeZone,
              }).format(new Date(slot.startUtc))}
              {' – '}
              {new Intl.DateTimeFormat(undefined, {
                timeStyle: 'short',
                timeZone: event.timeZone,
              }).format(new Date(slot.endUtc))}
              {' · '}
              {slot.remaining} of {slot.capacity} places remaining
            </Card.Header>
            <Card.Body>
              {slot.attendees.length === 0 ? (
                <p className="mb-0">No retained requests.</p>
              ) : (
                <Table responsive>
                  <thead>
                    <tr>
                      <th>Attendee</th>
                      <th>Email</th>
                      <th>Status</th>
                      <th>Answers</th>
                      <th>Actions</th>
                    </tr>
                  </thead>
                  <tbody>
                    {slot.attendees.map(attendee => (
                      <tr key={attendee.request.id}>
                        <td>{attendee.displayName}</td>
                        <td>{attendee.email || 'Account unavailable'}</td>
                        <td>{statusLabel(attendee.request.status)}</td>
                        <td>
                          <dl className="mb-0">
                            {attendee.request.answers.map(answer => {
                              const question = attendee.request.form.questions.find(
                                item => item.questionId === answer.questionId
                              );
                              return question ? (
                                <div key={answer.questionId}>
                                  <dt>{question.questionText}</dt>
                                  <dd>{displayAnswer(answer, question)}</dd>
                                </div>
                              ) : null;
                            })}
                          </dl>
                        </td>
                        <td>
                          {attendee.request.status === 'Pending' && (
                            <Button
                              size="sm"
                              variant="success"
                              className="me-2 mb-1"
                              disabled={saving}
                              onClick={() => void moderate(attendee.request.id, 'Accepted')}
                            >
                              Accept
                            </Button>
                          )}
                          {attendee.request.status !== 'Revoked' && (
                            <Button
                              size="sm"
                              variant="outline-danger"
                              className="mb-1"
                              disabled={saving}
                              onClick={() => void moderate(attendee.request.id, 'Revoked')}
                            >
                              Revoke
                            </Button>
                          )}
                        </td>
                      </tr>
                    ))}
                  </tbody>
                </Table>
              )}
            </Card.Body>
          </Card>
        ))}
      </section>
    </>
  );
}
