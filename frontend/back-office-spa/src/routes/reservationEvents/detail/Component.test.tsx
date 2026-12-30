import { act, cleanup, fireEvent, render, screen } from '@testing-library/react';
import { MemoryRouter } from 'react-router';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { AnswerType, QuestionType } from '@morwalpizvideo/models';
import { ToastProvider } from '@components/ToastNotification';
import ReservationEventEditor from './Component';

const mocks = vi.hoisted(() => ({
  loaderData: undefined as unknown,
  saveConfiguration: vi.fn(),
  createManualReservation: vi.fn(),
}));

vi.mock('react-router', async () => ({
  ...(await vi.importActual<typeof import('react-router')>('react-router')),
  useLoaderData: () => mocks.loaderData,
}));

vi.mock('@morwalpizvideo/services', () => ({
  getAdminReservationEvent: vi.fn(),
  createManualReservationRequest: mocks.createManualReservation,
  getPublicAccountErrorMessage: () => 'The reservation request failed.',
  moderateReservationRequest: vi.fn(),
  saveReservationEventConfiguration: mocks.saveConfiguration,
  setReservationEventPublished: vi.fn(),
}));

const loaderData = {
  reservationEvent: {
    id: 'reservation-1',
    calendarEventId: 'calendar-1',
    slug: 'community-day',
    eventTitle: 'Community day',
    sourceEventMissing: false,
    timeZone: 'Asia/Tokyo',
    published: false,
    revision: 1,
    configurationRevision: 1,
    maxActiveRequestsPerAccount: 1,
    withdrawalLimitDays: 0,
    form: {
      version: 1,
      title: 'Attendance',
      description: '',
      questions: [
        {
          _t: 'SingleChoiceQuestion',
          questionId: 'question-1',
          questionText: 'Choose one',
          questionType: QuestionType.SingleChoice,
          isRequired: false,
          order: 0,
          options: [{ optionId: 'option-1', optionText: 'First', order: 0 }],
        },
      ],
    },
    slots: [],
    lifetimeRequestCount: 0,
  },
  formSources: [],
};

describe('reservation event editor', () => {
  beforeEach(() => {
    vi.useFakeTimers();
    vi.setSystemTime(new Date('2035-01-01T04:30:00Z'));
    vi.stubGlobal('crypto', { randomUUID: () => '01234567-89ab-cdef-0123-456789abcdef' });
    mocks.loaderData = loaderData;
    mocks.saveConfiguration.mockReset().mockResolvedValue(loaderData.reservationEvent);
    mocks.createManualReservation.mockReset().mockResolvedValue(loaderData.reservationEvent);
  });

  afterEach(() => {
    cleanup();
    vi.useRealTimers();
  });

  it('creates default slot inputs in the configured time zone with associated labels', () => {
    render(
      <ToastProvider>
        <MemoryRouter>
          <ReservationEventEditor />
        </MemoryRouter>
      </ToastProvider>
    );

    fireEvent.click(screen.getByRole('button', { name: 'Add slot' }));

    expect(screen.getByLabelText('Start (Asia/Tokyo)')).toHaveValue('2035-01-08T14:00');
    expect(screen.getByLabelText('End (Asia/Tokyo)')).toHaveValue('2035-01-08T15:00');
  });

  it('keeps at least one choice in choice questions', () => {
    render(
      <ToastProvider>
        <MemoryRouter>
          <ReservationEventEditor />
        </MemoryRouter>
      </ToastProvider>
    );

    const removeButtons = screen.getAllByRole('button', { name: 'Remove choice' });
    expect(removeButtons[0]).toBeDisabled();
    fireEvent.click(screen.getByRole('button', { name: 'Add choice' }));
    expect(screen.getAllByRole('textbox', { name: /^Choice / })).toHaveLength(2);

    fireEvent.click(screen.getAllByRole('button', { name: 'Remove choice' })[0]);

    expect(screen.getAllByRole('textbox', { name: /^Choice / })).toHaveLength(1);
    expect(screen.getByRole('button', { name: 'Remove choice' })).toBeDisabled();
  });

  it('saves the withdrawal day limit with the event configuration', async () => {
    render(
      <ToastProvider>
        <MemoryRouter>
          <ReservationEventEditor />
        </MemoryRouter>
      </ToastProvider>
    );

    fireEvent.change(screen.getByLabelText('Withdrawal limit (days before slot)'), {
      target: { value: '12' },
    });
    await act(async () => {
      fireEvent.submit(screen.getByRole('button', { name: 'Save configuration' }).closest('form')!);
      await Promise.resolve();
    });

    expect(mocks.saveConfiguration).toHaveBeenCalledWith(
      'calendar-1',
      expect.objectContaining({ withdrawalLimitDays: 12 })
    );
  });

  it('saves the configured overbooking allowance', async () => {
    render(
      <ToastProvider>
        <MemoryRouter>
          <ReservationEventEditor />
        </MemoryRouter>
      </ToastProvider>
    );

    fireEvent.click(screen.getByRole('button', { name: 'Add slot' }));
    fireEvent.change(screen.getByLabelText('Overbooking'), { target: { value: '3' } });
    await act(async () => {
      fireEvent.submit(screen.getByRole('button', { name: 'Save configuration' }).closest('form')!);
      await Promise.resolve();
    });

    expect(mocks.saveConfiguration).toHaveBeenCalledWith(
      'calendar-1',
      expect.objectContaining({
        configurationRevision: 1,
        slots: [expect.objectContaining({ capacity: 1, overbooking: 3 })],
      })
    );
  });

  it('creates an accepted manual attendee using the configured question answers', async () => {
    const reservationEvent = {
      ...loaderData.reservationEvent,
      slots: [{
        id: 'slot-1',
        startUtc: '2035-02-01T10:00:00Z',
        endUtc: '2035-02-01T11:00:00Z',
        capacity: 1,
        overbooking: 0,
        remaining: 1,
        activeRequestCount: 0,
        admissionRemaining: 1,
        lifetimeRequestCount: 0,
        attendees: [],
      }],
    };
    mocks.loaderData = { ...loaderData, reservationEvent };
    mocks.createManualReservation.mockResolvedValue(reservationEvent);
    render(
      <ToastProvider>
        <MemoryRouter>
          <ReservationEventEditor />
        </MemoryRouter>
      </ToastProvider>
    );

    fireEvent.change(screen.getByLabelText('Slot'), { target: { value: 'slot-1' } });
    fireEvent.click(screen.getByRole('radio', { name: 'First' }));
    await act(async () => {
      fireEvent.click(screen.getByRole('button', { name: 'Add accepted attendee' }));
      await Promise.resolve();
    });

    expect(mocks.createManualReservation).toHaveBeenCalledWith('calendar-1', {
      slotId: 'slot-1',
      formVersion: 1,
      answers: [{
        _t: 'SingleChoiceAnswer',
        questionId: 'question-1',
        answerType: AnswerType.SingleChoice,
        selectedOptionId: 'option-1',
      }],
      idempotencyKey: '01234567-89ab-cdef-0123-456789abcdef',
    });
  });
});
