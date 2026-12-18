// @vitest-environment jsdom

import { cleanup, fireEvent, render, screen, waitFor } from '@testing-library/react';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { QuestionType } from '@morwalpizvideo/models';
import ReservationHistory from './ReservationHistory';

const mocks = vi.hoisted(() => ({
  getHistory: vi.fn(),
  revokeReservation: vi.fn(),
  updateAnswers: vi.fn(),
}));

vi.mock('@morwalpizvideo/services', async () => ({
  getMyReservationHistory: mocks.getHistory,
  revokeMyReservation: mocks.revokeReservation,
  updateMyReservationAnswers: mocks.updateAnswers,
  getPublicAccountErrorMessage: () => 'Impossibile salvare le risposte.',
}));

const request = {
  id: 'request-1',
  eventId: 'event-1',
  eventTitle: 'Giornata al campo',
  slotId: 'slot-1',
  slotStartUtc: '2035-05-01T10:00:00Z',
  slotEndUtc: '2035-05-01T11:00:00Z',
  timeZone: 'Europe/Rome',
  status: 'Revoked' as const,
  revision: 1,
  answers: [],
  form: {
    version: 2,
    title: 'Partecipa',
    description: '',
    questions: [{
      questionId: 'question-1',
      questionText: 'Nota aggiunta',
      questionType: QuestionType.TextInput,
      isRequired: false,
      order: 0,
    }],
  },
  createdAtUtc: '2035-04-01T10:00:00Z',
  updatedAtUtc: '2035-04-01T10:00:00Z',
  retainedUntilUtc: '2035-06-01T10:00:00Z',
  withdrawalDeadlineUtc: null,
};

describe('reservation profile history', () => {
  afterEach(() => {
    cleanup();
    vi.unstubAllGlobals();
    vi.restoreAllMocks();
  });

  beforeEach(() => {
    vi.stubGlobal('confirm', vi.fn(() => true));
    mocks.getHistory.mockReset().mockResolvedValueOnce({
      items: [request],
      nextCursor: 'next-page',
    }).mockResolvedValue({
      items: [],
      nextCursor: null,
    });
    mocks.updateAnswers.mockReset().mockResolvedValue({
      ...request,
      revision: 2,
      answers: [{
        _t: 'OpenAnswer',
        questionId: 'question-1',
        answerType: 0,
        textResponse: 'Aggiornamento',
      }],
    });
    mocks.revokeReservation.mockReset().mockResolvedValue({
      ...request,
      status: 'Revoked',
      revision: 2,
    });
  });

  it('loads private history after mount and lets the owner edit revoked requests', async () => {
    render(<ReservationHistory />);
    expect((await screen.findByText('Giornata al campo')).textContent).toBe('Giornata al campo');
    expect(screen.getByText('Revocata').textContent).toBe('Revocata');
    fireEvent.click(screen.getByRole('button', { name: 'Modifica risposte' }));
    fireEvent.change(screen.getByRole('textbox'), { target: { value: 'Aggiornamento' } });
    fireEvent.click(screen.getByRole('button', { name: 'Salva risposte' }));

    await waitFor(() => expect(mocks.updateAnswers).toHaveBeenCalledWith('request-1', {
      revision: 1,
      formVersion: 2,
      answers: [expect.objectContaining({
        questionId: 'question-1',
        textResponse: 'Aggiornamento',
      })],
    }));
    expect((await screen.findByText('Aggiornamento')).textContent).toBe('Aggiornamento');
  });

  it('loads additional account history with the opaque server cursor', async () => {
    render(<ReservationHistory />);
    await screen.findByText('Giornata al campo');
    fireEvent.click(screen.getByRole('button', { name: 'Carica altre prenotazioni' }));
    await waitFor(() => expect(mocks.getHistory).toHaveBeenLastCalledWith({
      cursor: 'next-page',
      pageSize: 20,
    }));
  });

  it('lets the owner revoke an active request and hides the action afterward', async () => {
    mocks.getHistory.mockReset().mockResolvedValue({
      items: [{ ...request, status: 'Pending' }],
      nextCursor: null,
    });
    render(<ReservationHistory />);
    await screen.findByText('Giornata al campo');
    fireEvent.click(screen.getByRole('button', { name: 'Revoca prenotazione' }));

    await waitFor(() => expect(mocks.revokeReservation).toHaveBeenCalledWith('request-1', 1));
    expect(await screen.findByText('Revocata')).toBeTruthy();
    expect(screen.queryByRole('button', { name: 'Revoca prenotazione' })).toBeNull();
  });

  it('hides revocation after its configured deadline', async () => {
    mocks.getHistory.mockReset().mockResolvedValue({
      items: [{
        ...request,
        status: 'Accepted',
        withdrawalDeadlineUtc: '2035-04-01T00:00:00Z',
      }],
      nextCursor: null,
    });
    vi.spyOn(Date, 'now').mockReturnValue(Date.parse('2035-04-01T00:00:00Z'));
    render(<ReservationHistory />);

    await screen.findByText('Giornata al campo');

    expect(screen.queryByRole('button', { name: 'Revoca prenotazione' })).toBeNull();
  });

  it('explains when a stale request misses the revocation deadline', async () => {
    mocks.getHistory.mockReset().mockResolvedValue({
      items: [{ ...request, status: 'Pending' }],
      nextCursor: null,
    });
    mocks.revokeReservation.mockRejectedValue({ code: 'withdrawal_closed' });
    render(<ReservationHistory />);
    await screen.findByText('Giornata al campo');
    fireEvent.click(screen.getByRole('button', { name: 'Revoca prenotazione' }));

    expect((await screen.findByRole('alert')).textContent).toContain(
      'Il termine per revocare questa prenotazione è passato. Ricarica la pagina per aggiornare i dati.'
    );
    expect(screen.getByText('In attesa')).toBeTruthy();
  });
});
