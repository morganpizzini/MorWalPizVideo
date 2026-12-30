// @vitest-environment jsdom

import { cleanup, fireEvent, render, screen, waitFor } from '@testing-library/react';
import { MemoryRouter } from 'react-router';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { AnswerType, QuestionType, type PublicReservationEvent } from '@morwalpizvideo/models';
import ReservationEventPage from './Component';

const mocks = vi.hoisted(() => ({
  authenticated: false,
  getMine: vi.fn(),
  create: vi.fn(),
}));

vi.mock('../layout/account', () => ({
  usePublicAccount: () => ({
    session: { authenticated: mocks.authenticated },
    loading: false,
  }),
}));

vi.mock('@morwalpizvideo/services', async () => ({
  getMyReservationRequests: mocks.getMine,
  createReservationRequest: mocks.create,
  getPublicAccountErrorMessage: () => 'La richiesta non è riuscita.',
}));

const event: PublicReservationEvent = {
  id: '0123456789abcdef01234567',
  slug: 'giornata-al-campo',
  title: 'Giornata al campo',
  timeZone: 'Europe/Rome',
  maxActiveRequestsPerAccount: 1,
  formVersion: 1,
  form: {
    version: 1,
    title: 'Partecipa',
    description: 'Scegli un turno.',
    questions: [{
      questionId: 'question-1',
      questionText: 'Nome',
      questionType: QuestionType.TextInput,
      isRequired: true,
      order: 0,
    }],
  },
  slots: [{
    id: 'slot-1',
    startUtc: '2035-05-01T10:00:00Z',
    endUtc: '2035-05-01T11:00:00Z',
    capacity: 2,
    remaining: 2,
  }],
};

vi.mock('react-router', async () => ({
  ...(await vi.importActual<typeof import('react-router')>('react-router')),
  useLoaderData: () => event,
  useRevalidator: () => ({ revalidate: vi.fn() }),
}));

function renderPage() {
  return render(
    <MemoryRouter initialEntries={['/reservations/event-1']}>
      <ReservationEventPage />
    </MemoryRouter>,
  );
}

describe('Reservation event page', () => {
  afterEach(cleanup);

  beforeEach(() => {
    event.form.questions[0].questionType = QuestionType.TextInput;
    event.form.description = 'Scegli un turno.';
    event.slots[0].remaining = 2;
    mocks.authenticated = false;
    mocks.getMine.mockReset().mockResolvedValue([]);
    mocks.create.mockReset().mockResolvedValue({});
    vi.stubGlobal('crypto', { randomUUID: () => '01234567-89ab-cdef-0123-456789abcdef' });
  });

  it('keeps private request state out of the signed-out event view and preserves the login return path', async () => {
    renderPage();

    expect((await screen.findByRole('heading', { name: 'Giornata al campo' })).textContent).toBe('Giornata al campo');
    expect(screen.getByRole('link', { name: 'Accedi' }).getAttribute('href')).toBe(
      '/account/login?returnUrl=%2Freservations%2Fevent-1',
    );
    expect(mocks.getMine).not.toHaveBeenCalled();
  });

  it('preserves line breaks in the event description as text', async () => {
    event.form.description = 'Scegli un turno.\nPorta un documento.';
    renderPage();

    const description = await screen.findByText(/Scegli un turno/);
    expect(description.className).toContain('reservation-page__description');
    expect(description.textContent).toBe('Scegli un turno.\nPorta un documento.');
  });

  it('displays the server-reported single request during overbooking', async () => {
    event.slots[0].remaining = 1;
    renderPage();

    expect(await screen.findByText('1 richiesta ancora disponibile')).toBeTruthy();

    event.slots[0].remaining = 0;
    cleanup();
    renderPage();
    expect(await screen.findByText('Completo')).toBeTruthy();
  });

  it('validates required answers and sends an account-owned idempotent request', async () => {
    mocks.authenticated = true;
    renderPage();
    await waitFor(() => expect(mocks.getMine).toHaveBeenCalledWith(event.id));

    fireEvent.click(screen.getByRole('radio', { name: /richieste ancora disponibili/i }));
    fireEvent.click(screen.getByRole('button', { name: 'Invia richiesta' }));
    expect((await screen.findByRole('alert')).textContent).toContain('Completa tutte le domande obbligatorie.');
    expect(mocks.create).not.toHaveBeenCalled();

    fireEvent.change(screen.getByRole('textbox'), { target: { value: 'Morgan' } });
    fireEvent.click(screen.getByRole('button', { name: 'Invia richiesta' }));

    await waitFor(() => expect(mocks.create).toHaveBeenCalledWith(event.id, expect.objectContaining({
      slotId: 'slot-1',
      formVersion: 1,
      idempotencyKey: '01234567-89ab-cdef-0123-456789abcdef',
      answers: [expect.objectContaining({
        questionId: 'question-1',
        answerType: AnswerType.Open,
        textResponse: 'Morgan',
      })],
    })));
    expect((await screen.findByRole('status')).textContent).toContain('Richiesta inviata.');
  });

  it.each(['0', '-1.25'])('submits %s as a numeric-question text answer', async (value) => {
    event.form.questions[0] = {
      questionId: 'question-1',
      questionText: 'Amount',
      questionType: QuestionType.Number,
      isRequired: true,
      order: 0,
    };
    mocks.authenticated = true;
    renderPage();
    await waitFor(() => expect(mocks.getMine).toHaveBeenCalled());
    fireEvent.click(screen.getByRole('radio', { name: /richieste ancora disponibili/i }));
    const input = screen.getByRole('spinbutton', { name: 'Amount' });
    fireEvent.change(input, { target: { value } });
    fireEvent.click(screen.getByRole('button', { name: 'Invia richiesta' }));
    await waitFor(() => expect(mocks.create).toHaveBeenCalledWith(event.id, expect.objectContaining({
      answers: [expect.objectContaining({ _t: 'OpenAnswer', textResponse: value })],
    })));
  });
});
