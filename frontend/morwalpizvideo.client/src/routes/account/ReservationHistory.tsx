import { useEffect, useMemo, useState } from 'react';
import type { AnyAnswer, ReservationRequestSummary } from '@morwalpizvideo/models';
import { AnswerType } from '@morwalpizvideo/models';
import { CustomFormQuestions, emptyFormAnswer } from '@morwalpiz/layout';
import {
  getMyReservationHistory,
  getPublicAccountErrorMessage,
  updateMyReservationAnswers,
} from '@morwalpizvideo/services';
import './reservationHistory.scss';

type ReservationGroup = 'upcoming' | 'current' | 'past';

function answerText(answer: AnyAnswer): string {
  switch (answer.answerType) {
    case AnswerType.Open:
      return answer.textResponse;
    case AnswerType.Email:
      return answer.email;
    case AnswerType.Boolean:
      return answer.value ? 'Sì' : 'No';
    case AnswerType.SingleChoice:
      return answer.selectedOptionId;
    case AnswerType.MultipleChoice:
      return answer.selectedOptionIds.join(', ');
  }
}

function groupFor(request: ReservationRequestSummary, now: number): ReservationGroup {
  const start = Date.parse(request.slotStartUtc);
  const end = Date.parse(request.slotEndUtc);
  if (start > now) return 'upcoming';
  return end >= now ? 'current' : 'past';
}

function sorted(requests: ReservationRequestSummary[]): ReservationRequestSummary[] {
  return requests.slice().sort((left, right) =>
    left.slotStartUtc.localeCompare(right.slotStartUtc) || left.id.localeCompare(right.id));
}

export default function ReservationHistory() {
  const [requests, setRequests] = useState<ReservationRequestSummary[]>([]);
  const [nextCursor, setNextCursor] = useState<string>();
  const [loading, setLoading] = useState(true);
  const [loadingMore, setLoadingMore] = useState(false);
  const [error, setError] = useState('');
  const [editingId, setEditingId] = useState<string>();
  const [answers, setAnswers] = useState<Record<string, AnyAnswer>>({});
  const [saving, setSaving] = useState(false);

  useEffect(() => {
    let active = true;
    getMyReservationHistory({ pageSize: 20 })
      .then((page) => {
        if (!active) return;
        setRequests(page.items);
        setNextCursor(page.nextCursor);
      })
      .catch((requestError: unknown) => {
        if (active) setError(getPublicAccountErrorMessage(requestError));
      })
      .finally(() => {
        if (active) setLoading(false);
      });
    return () => {
      active = false;
    };
  }, []);

  const groups = useMemo(() => {
    const now = Date.now();
    return {
      upcoming: sorted(requests.filter((request) => groupFor(request, now) === 'upcoming')),
      current: sorted(requests.filter((request) => groupFor(request, now) === 'current')),
      past: sorted(requests.filter((request) => groupFor(request, now) === 'past')),
    };
  }, [requests]);

  const loadMore = async () => {
    if (!nextCursor) return;
    setLoadingMore(true);
    setError('');
    try {
      const page = await getMyReservationHistory({ cursor: nextCursor, pageSize: 20 });
      setRequests((current) => [...current, ...page.items]);
      setNextCursor(page.nextCursor);
    } catch (requestError) {
      setError(getPublicAccountErrorMessage(requestError));
    } finally {
      setLoadingMore(false);
    }
  };

  const beginEdit = (request: ReservationRequestSummary) => {
    const currentAnswers = Object.fromEntries(
      request.form.questions.map((question) => [
        question.questionId,
        request.answers.find((answer) => answer.questionId === question.questionId) ??
          emptyFormAnswer(question),
      ]),
    );
    setAnswers(currentAnswers);
    setEditingId(request.id);
    setError('');
  };

  const saveAnswers = async (request: ReservationRequestSummary) => {
    setSaving(true);
    setError('');
    try {
      const currentAnswers = request.form.questions
        .map((question) => answers[question.questionId] ?? emptyFormAnswer(question))
        .filter((answer) => {
          if (answer.answerType === AnswerType.Open) return !!answer.textResponse.trim();
          if (answer.answerType === AnswerType.Email) return !!answer.email.trim();
          if (answer.answerType === AnswerType.SingleChoice) return !!answer.selectedOptionId;
          if (answer.answerType === AnswerType.MultipleChoice) return answer.selectedOptionIds.length > 0;
          return true;
        });
      const updated = await updateMyReservationAnswers(request.id, {
        revision: request.revision,
        formVersion: request.form.version,
        answers: currentAnswers,
      });
      setRequests((current) => current.map((item) => item.id === updated.id ? updated : item));
      setEditingId(undefined);
    } catch (requestError) {
      setError(getPublicAccountErrorMessage(requestError));
    } finally {
      setSaving(false);
    }
  };

  const sections: { key: ReservationGroup; title: string; items: ReservationRequestSummary[] }[] = [
    { key: 'upcoming', title: 'Prossime', items: groups.upcoming },
    { key: 'current', title: 'In corso', items: groups.current },
    { key: 'past', title: 'Passate', items: groups.past },
  ];

  return (
    <section className="reservation-history" aria-labelledby="reservation-history-heading">
      <h2 id="reservation-history-heading">Le tue prenotazioni</h2>
      {loading && <p role="status">Caricamento delle prenotazioni…</p>}
      {error && <p className="reservation-history__error" role="alert">{error}</p>}
      {!loading && requests.length === 0 && !error && (
        <p>Non hai ancora richieste di partecipazione.</p>
      )}
      {sections.map(({ key, title, items }) => items.length > 0 && (
        <section key={key} className="reservation-history__group" aria-labelledby={`reservation-${key}`}>
          <h3 id={`reservation-${key}`}>{title}</h3>
          <ul>
            {items.map((request) => {
              const isEditing = editingId === request.id;
              const canEdit = Date.parse(request.retainedUntilUtc) > Date.now();
              const date = new Intl.DateTimeFormat('it-IT', {
                dateStyle: 'full',
                timeStyle: 'short',
                timeZone: request.timeZone,
              });
              return (
                <li key={request.id} className="reservation-history__item">
                  <div className="reservation-history__summary">
                    <h4>{request.eventTitle}</h4>
                    <p>
                      {date.format(new Date(request.slotStartUtc))} –{' '}
                      {new Intl.DateTimeFormat('it-IT', {
                        timeStyle: 'short',
                        timeZone: request.timeZone,
                      }).format(new Date(request.slotEndUtc))}
                    </p>
                    <p>
                      Stato: <strong>{request.status === 'Pending' ? 'In attesa' :
                        request.status === 'Accepted' ? 'Accettata' : 'Revocata'}</strong>
                    </p>
                    <p>Conservata fino al {date.format(new Date(request.retainedUntilUtc))}.</p>
                  </div>
                  {request.answers.length > 0 && (
                    <details>
                      <summary>Le tue risposte</summary>
                      <dl>
                        {request.answers.map((answer) => {
                          const question = request.form.questions.find((item) =>
                            item.questionId === answer.questionId);
                          return question ? (
                            <div key={answer.questionId}>
                              <dt>{question.questionText}</dt>
                              <dd>{answerText(answer)}</dd>
                            </div>
                          ) : null;
                        })}
                      </dl>
                    </details>
                  )}
                  {canEdit && !isEditing && (
                    <button type="button" className="btn btn-outline-secondary" onClick={() => beginEdit(request)}>
                      Modifica risposte
                    </button>
                  )}
                  {isEditing && (
                    <div className="reservation-history__editor">
                      <CustomFormQuestions
                        questions={request.form.questions}
                        answers={answers}
                        onAnswerChange={(question, answer) =>
                          setAnswers((current) => ({ ...current, [question.questionId]: answer }))
                        }
                        disabled={saving}
                      />
                      <div className="d-flex flex-wrap gap-2">
                        <button
                          type="button"
                          className="btn btn-primary"
                          disabled={saving}
                          onClick={() => void saveAnswers(request)}
                        >
                          {saving ? 'Salvataggio…' : 'Salva risposte'}
                        </button>
                        <button
                          type="button"
                          className="btn btn-outline-secondary"
                          disabled={saving}
                          onClick={() => setEditingId(undefined)}
                        >
                          Annulla
                        </button>
                      </div>
                    </div>
                  )}
                </li>
              );
            })}
          </ul>
        </section>
      ))}
      {nextCursor && (
        <button
          type="button"
          className="btn btn-outline-secondary"
          disabled={loadingMore}
          onClick={() => void loadMore()}
        >
          {loadingMore ? 'Caricamento…' : 'Carica altre prenotazioni'}
        </button>
      )}
    </section>
  );
}
