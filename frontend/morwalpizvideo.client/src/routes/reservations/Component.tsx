import { useEffect, useMemo, useRef, useState, type FormEvent } from 'react';
import { Link, useLoaderData, useLocation, useRevalidator } from 'react-router';
import type {
  AnyAnswer,
  AnyQuestion,
  PublicReservationEvent,
  ReservationRequestSummary,
} from '@morwalpizvideo/models';
import { AnswerType } from '@morwalpizvideo/models';
import { CustomFormQuestions, emptyFormAnswer } from '@morwalpiz/layout';
import {
  createReservationRequest,
  getMyReservationRequests,
  getPublicAccountErrorMessage,
} from '@morwalpizvideo/services';
import { usePublicAccount } from '../layout/account';
import { getAccountLoginLink } from '../account/returnUrl';
import SEO from '@utils/seo';
import './style.scss';

type AnswersByQuestion = Record<string, AnyAnswer>;

function initialAnswers(questions: AnyQuestion[]): AnswersByQuestion {
  return Object.fromEntries(questions.map((question) => [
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

function isActive(request: ReservationRequestSummary): boolean {
  return request.status === 'Pending' || request.status === 'Accepted';
}

function formatSlot(event: PublicReservationEvent, start: string, end: string): string {
  const date = new Intl.DateTimeFormat('it-IT', {
    dateStyle: 'full',
    timeZone: event.timeZone,
  }).format(new Date(start));
  const time = new Intl.DateTimeFormat('it-IT', {
    hour: '2-digit',
    minute: '2-digit',
    timeZone: event.timeZone,
  });
  return `${date}, ${time.format(new Date(start))}–${time.format(new Date(end))}`;
}

export default function ReservationEventPage() {
  const event = useLoaderData() as PublicReservationEvent;
  const { pathname, search, hash } = useLocation();
  const { session, loading: sessionLoading } = usePublicAccount();
  const { revalidate } = useRevalidator();
  const [requests, setRequests] = useState<ReservationRequestSummary[] | null>(null);
  const [selectedSlotId, setSelectedSlotId] = useState('');
  const [answers, setAnswers] = useState<AnswersByQuestion>(() => initialAnswers(event.form.questions));
  const [error, setError] = useState('');
  const [message, setMessage] = useState('');
  const [pending, setPending] = useState(false);
  const [mineLoading, setMineLoading] = useState(false);
  const keyForSubmission = useRef<{ signature: string; key: string } | null>(null);
  const activeRequests = useMemo(
    () => (requests ?? []).filter(isActive),
    [requests],
  );
  const loginPath = getAccountLoginLink({ pathname, search, hash });

  useEffect(() => {
    setAnswers(initialAnswers(event.form.questions));
    setSelectedSlotId('');
  }, [event.id, event.formVersion]);

  useEffect(() => {
    if (sessionLoading || !session.authenticated) {
      setRequests(null);
      return;
    }

    let active = true;
    setMineLoading(true);
    getMyReservationRequests(event.id)
      .then((result) => {
        if (active) setRequests(result);
      })
      .catch((requestError: unknown) => {
        if (active) setError(getPublicAccountErrorMessage(requestError));
      })
      .finally(() => {
        if (active) setMineLoading(false);
      });

    return () => {
      active = false;
    };
  }, [event.id, session.authenticated, sessionLoading]);

  const now = Date.now();
  const selectedSlot = event.slots.find((slot) => slot.id === selectedSlotId);
  const activeForSelectedSlot = selectedSlot
    ? activeRequests.some((request) => request.slotId === selectedSlot.id)
    : false;
  const accountLimitReached = activeRequests.length >= event.maxActiveRequestsPerAccount;

  const submit = async (formEvent: FormEvent<HTMLFormElement>) => {
    formEvent.preventDefault();
    setError('');
    setMessage('');
    if (!selectedSlot || selectedSlot.remaining < 1 || Date.parse(selectedSlot.startUtc) <= Date.now()) {
      setError('Scegli un orario futuro con posti disponibili.');
      return;
    }
    if (accountLimitReached || activeForSelectedSlot) {
      setError('Hai già raggiunto il limite di prenotazioni per questo evento.');
      return;
    }

    const submittedAnswers = event.form.questions
      .map((question) => answers[question.questionId] ?? emptyFormAnswer(question))
      .filter((answer) => event.form.questions.some((question) =>
        question.questionId === answer.questionId && !isBlank(answer)));
    if (event.form.questions.some((question) =>
      question.isRequired && isBlank(answers[question.questionId]))) {
      setError('Completa tutte le domande obbligatorie.');
      return;
    }

    const signature = JSON.stringify([selectedSlot.id, event.formVersion, submittedAnswers]);
    if (keyForSubmission.current?.signature !== signature) {
      keyForSubmission.current = { signature, key: crypto.randomUUID() };
    }
    setPending(true);
    try {
      await createReservationRequest(event.id, {
        slotId: selectedSlot.id,
        formVersion: event.formVersion,
        answers: submittedAnswers,
        idempotencyKey: keyForSubmission.current.key,
      });
      setRequests(await getMyReservationRequests(event.id));
      setMessage('Richiesta inviata. La prenotazione è in attesa di conferma.');
      setSelectedSlotId('');
      setAnswers(initialAnswers(event.form.questions));
      keyForSubmission.current = null;
      revalidate();
    } catch (requestError) {
      setError(getPublicAccountErrorMessage(requestError));
      try {
        setRequests(await getMyReservationRequests(event.id));
      } catch {
        // Keep the original admission error visible; a later refresh can reload the account state.
      }
    } finally {
      setPending(false);
    }
  };

  return (
    <main className="reservation-page">
      <SEO
        title={`Prenotazioni · ${event.title}`}
        description={event.form.description || event.title}
        type="website"
      />
      <header className="reservation-page__header">
        <p className="reservation-page__context">EVENTO</p>
        <h1>{event.title}</h1>
        <p className="reservation-page__description">{event.form.description}</p>
        <p className="reservation-page__timezone">Orari nel fuso {event.timeZone}.</p>
      </header>

      {mineLoading && <p role="status">Caricamento delle tue richieste…</p>}
      {requests && requests.length > 0 && (
        <section className="reservation-page__mine" aria-labelledby="mine-heading">
          <h2 id="mine-heading">Le tue richieste</h2>
          <ul>
            {requests.map((request) => (
              <li key={request.id}>
                <span>{formatSlot(event, request.slotStartUtc, request.slotEndUtc)}</span>
                <strong className={`reservation-status reservation-status--${request.status.toLowerCase()}`}>
                  {request.status === 'Pending' ? 'In attesa' : request.status === 'Accepted' ? 'Accettata' : 'Revocata'}
                </strong>
              </li>
            ))}
          </ul>
          <Link to="/account/profile">Gestisci le risposte dal tuo profilo</Link>
        </section>
      )}

      {error && <p className="reservation-page__feedback" role="alert">{error}</p>}
      {message && <p className="reservation-page__feedback" role="status">{message}</p>}

      <section className="reservation-page__content" aria-labelledby="reservation-form-heading">
        <div>
          <h2 id="reservation-form-heading">{event.form.title}</h2>
          <p>
            Seleziona un turno e invia la richiesta. Le richieste restano in attesa di conferma;
            il numero indica le richieste ancora accettate per quel turno.
          </p>
          <div className="reservation-page__slots" role="radiogroup" aria-label="Scegli un turno">
            {event.slots.map((slot) => {
              const started = Date.parse(slot.startUtc) <= now;
              const alreadyRequested = activeRequests.some((request) => request.slotId === slot.id);
              const disabled = slot.remaining < 1 || started || alreadyRequested;
              return (
                <label key={slot.id} className={selectedSlotId === slot.id ? 'is-selected' : ''}>
                  <input
                    type="radio"
                    name="reservation-slot"
                    value={slot.id}
                    checked={selectedSlotId === slot.id}
                    disabled={disabled || pending}
                    onChange={() => setSelectedSlotId(slot.id)}
                  />
                  <span>{formatSlot(event, slot.startUtc, slot.endUtc)}</span>
                  <small>
                    {alreadyRequested ? 'Richiesta già inviata' :
                      started ? 'Turno iniziato' :
                        slot.remaining > 0
                        ? slot.remaining === 1
                          ? '1 richiesta ancora disponibile'
                          : `${slot.remaining} richieste ancora disponibili`
                          : 'Completo'}
                  </small>
                </label>
              );
            })}
          </div>
        </div>

        {!sessionLoading && !session.authenticated ? (
          <div className="reservation-page__signin">
            <p>Accedi per richiedere un posto e seguire lo stato della tua richiesta.</p>
            <Link className="editorial-button" to={loginPath}>Accedi</Link>
          </div>
        ) : session.authenticated ? (
          <form onSubmit={submit} noValidate>
            {event.form.questions.length > 0 && (
              <CustomFormQuestions
                questions={event.form.questions}
                answers={answers}
                onAnswerChange={(question, answer) =>
                  setAnswers((current) => ({ ...current, [question.questionId]: answer }))
                }
                disabled={pending}
              />
            )}
            {accountLimitReached && (
              <p className="reservation-page__limit" role="status">
                Hai già raggiunto il limite di {event.maxActiveRequestsPerAccount} richieste attive.
              </p>
            )}
            <button
              type="submit"
              className="editorial-button"
              disabled={
                pending ||
                mineLoading ||
                !selectedSlot ||
                selectedSlot.remaining < 1 ||
                activeForSelectedSlot ||
                accountLimitReached ||
                !requests
              }
            >
              {pending ? 'Invio in corso…' : 'Invia richiesta'}
            </button>
          </form>
        ) : null}
      </section>
    </main>
  );
}
