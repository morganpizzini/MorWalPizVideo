import { act, cleanup, render, screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { createMemoryRouter, RouterProvider } from 'react-router';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { AnswerType, QuestionType } from '@morwalpizvideo/models';
import type { AdminReservationEvent, ReservationEventSummary } from '@morwalpizvideo/models';
import { protectedRoutes } from '@/router/routes/lazy-index';

const api = vi.hoisted(() => ({
  list: vi.fn(),
  detail: vi.fn(),
  forms: vi.fn(),
  save: vi.fn(),
  publish: vi.fn(),
  moderate: vi.fn(),
}));

vi.mock('@morwalpizvideo/services', async importOriginal => ({
  ...(await importOriginal<typeof import('@morwalpizvideo/services')>()),
  getAdminReservationEvents: api.list,
  getAdminReservationEvent: api.detail,
  getAdminReservationFormSources: api.forms,
  saveReservationEventConfiguration: api.save,
  setReservationEventPublished: api.publish,
  moderateReservationRequest: api.moderate,
}));

vi.mock('@/services/authService', () => ({
  authService: {
    validateSession: async () => ({
      userId: 'admin',
      effectivePermissions: ['backoffice.manageall'],
    }),
  },
}));

const summary: ReservationEventSummary = {
  id: 'reservation-1',
  calendarEventId: 'calendar-1',
  eventTitle: 'Community day',
  sourceEventMissing: false,
  published: false,
  revision: 1,
  timeZone: 'Europe/Rome',
  slotCount: 1,
  activeRequestCount: 1,
  lifetimeRequestCount: 1,
};

const event: AdminReservationEvent = {
  id: summary.id,
  calendarEventId: summary.calendarEventId,
  eventTitle: summary.eventTitle,
  sourceEventMissing: false,
  published: false,
  revision: 1,
  timeZone: 'Europe/Rome',
  maxActiveRequestsPerAccount: 1,
  form: {
    version: 1,
    title: 'Attendance',
    description: '',
    questions: [{
      questionId: 'question-1',
      questionType: QuestionType.Open,
      questionText: 'Equipment?',
      isRequired: false,
      order: 0,
    }],
  },
  slots: [{
    id: 'slot-1',
    startUtc: '2035-01-08T13:00:00Z',
    endUtc: '2035-01-08T14:00:00Z',
    capacity: 2,
    remaining: 1,
    lifetimeRequestCount: 1,
    attendees: [{
      accountId: 'account-1',
      displayName: 'Alex',
      email: 'alex@example.test',
      request: {
        id: 'request-1',
        eventId: summary.calendarEventId,
        eventTitle: summary.eventTitle,
        slotId: 'slot-1',
        slotStartUtc: '2035-01-08T13:00:00Z',
        slotEndUtc: '2035-01-08T14:00:00Z',
        timeZone: 'Europe/Rome',
        status: 'Pending',
        revision: 1,
        answers: [{
          questionId: 'question-1',
          answerType: AnswerType.Open,
          textResponse: 'Own equipment',
        }],
        form: { version: 1, title: 'Attendance', description: '', questions: [] },
        createdAtUtc: '2034-12-01T10:00:00Z',
        updatedAtUtc: '2034-12-01T10:00:00Z',
        retainedUntilUtc: '2035-02-08T14:00:00Z',
      },
    }],
  }],
  lifetimeRequestCount: 1,
};
event.slots[0].attendees[0].request.form = event.form;

const routers: ReturnType<typeof createMemoryRouter>[] = [];

function renderReservationRoute(path = '/reservationevents') {
  const route = protectedRoutes.find(item => item.path === 'reservationevents');
  if (!route) throw new Error('Reservation routes are not registered.');
  const router = createMemoryRouter([{ ...route, hydrateFallbackElement: <p>Loading route</p> }], {
    initialEntries: [path],
  });
  routers.push(router);
  render(<RouterProvider router={router} />);
  return router;
}

beforeEach(() => {
  vi.resetAllMocks();
  api.list.mockResolvedValue({ items: [summary], nextCursor: null });
  api.detail.mockResolvedValue(event);
  api.forms.mockResolvedValue([{ id: 'form-1', title: 'Online form' }]);
});

afterEach(() => {
  cleanup();
  routers.splice(0).forEach(router => router.dispose());
});

describe('reservation routes through the deferred loading boundary', () => {
  it('shows loading and then the exact empty API response without crashing', async () => {
    let resolvePage!: (page: { items: []; nextCursor: null }) => void;
    api.list.mockReturnValueOnce(new Promise(resolve => { resolvePage = resolve; }));
    renderReservationRoute();

    expect(await screen.findByRole('status')).toHaveTextContent('Page content is loading');
    await act(async () => resolvePage({ items: [], nextCursor: null }));

    expect(await screen.findByText(/No reservation events are configured/)).toBeInTheDocument();
    expect(api.list).toHaveBeenCalledWith({ pageSize: 100 });
    expect(screen.queryByRole('button', { name: 'Load more events' })).not.toBeInTheDocument();
    expect(screen.queryByRole('alert')).not.toBeInTheDocument();
  });

  it('paginates the list and opens the event editor with forms and attendee answers', async () => {
    const user = userEvent.setup();
    api.list.mockResolvedValueOnce({ items: [summary], nextCursor: 'page-2' });
    api.list.mockResolvedValueOnce({
      items: [{ ...summary, id: 'reservation-2', calendarEventId: 'calendar-2', eventTitle: 'Next event' }],
      nextCursor: null,
    });
    renderReservationRoute();

    await user.click(await screen.findByRole('button', { name: 'Load more events' }));
    expect(await screen.findByRole('link', { name: 'Next event' })).toBeInTheDocument();
    expect(api.list).toHaveBeenLastCalledWith({ cursor: 'page-2', pageSize: 100 });
    expect(screen.queryByRole('button', { name: 'Load more events' })).not.toBeInTheDocument();
    await user.click(screen.getByRole('link', { name: 'Community day' }));

    expect(await screen.findByRole('heading', { name: 'Attendance: Community day' })).toBeInTheDocument();
    expect(api.detail).toHaveBeenCalledWith('calendar-1');
    expect(api.forms).toHaveBeenCalledTimes(1);
    expect(screen.getByRole('option', { name: 'Online form' })).toBeInTheDocument();
    expect(screen.getByText('alex@example.test')).toBeInTheDocument();
    expect(screen.getByText('Own equipment')).toBeInTheDocument();
  });

  it.each(['list', 'forms'] as const)('shows a rejected %s load instead of rendering incomplete data', async operation => {
    api[operation].mockRejectedValueOnce(new Error('Reservation data unavailable'));
    renderReservationRoute(operation === 'list' ? '/reservationevents' : '/reservationevents/calendar-1');

    expect(await screen.findByRole('alert')).toHaveTextContent('Reservation data unavailable');
    expect(screen.queryByRole('button', { name: 'Save configuration' })).not.toBeInTheDocument();
  });

  it('saves edited configuration, a copied form and an additional slot', async () => {
    const user = userEvent.setup();
    api.save.mockResolvedValueOnce({ ...event, revision: 2, form: { ...event.form, title: 'Updated form' } });
    renderReservationRoute('/reservationevents/calendar-1');
    const title = await screen.findByLabelText('Form title');
    await user.clear(title);
    await user.type(title, 'Updated form');
    await user.selectOptions(screen.getByLabelText('Copy questions from an online channel form'), 'form-1');
    await user.click(screen.getByRole('button', { name: 'Add slot' }));
    await user.click(screen.getByRole('button', { name: 'Save configuration' }));

    expect(await screen.findByRole('status')).toHaveTextContent('Attendance configuration saved.');
    expect(api.save).toHaveBeenCalledWith('calendar-1', expect.objectContaining({
      revision: 1,
      sourceFormId: 'form-1',
      formTitle: 'Updated form',
      timeZone: 'Europe/Rome',
      questions: event.form.questions,
      slots: [
        { id: 'slot-1', startLocal: '2035-01-08T14:00', endLocal: '2035-01-08T15:00', capacity: 2 },
        { startLocal: expect.any(String), endLocal: expect.any(String), capacity: 1 },
      ],
    }));
    expect(screen.getByLabelText('Form title')).toHaveValue('Updated form');
    expect(screen.getByLabelText('Copy questions from an online channel form')).toHaveValue('');
  });

  it('publishes and unpublishes using the latest returned revision', async () => {
    const user = userEvent.setup();
    api.publish.mockResolvedValueOnce({ ...event, published: true, revision: 2 });
    api.publish.mockResolvedValueOnce({ ...event, revision: 3 });
    renderReservationRoute('/reservationevents/calendar-1');

    await user.click(await screen.findByRole('button', { name: 'Publish' }));
    expect(await screen.findByRole('status')).toHaveTextContent('Attendance published.');
    expect(api.publish).toHaveBeenNthCalledWith(1, 'calendar-1', 1, true);
    await user.click(screen.getByRole('button', { name: 'Unpublish' }));
    await waitFor(() => expect(screen.getByRole('status')).toHaveTextContent('Attendance unpublished.'));
    expect(api.publish).toHaveBeenNthCalledWith(2, 'calendar-1', 2, false);
  });

  it('accepts and revokes an attendee using the latest returned revision', async () => {
    const user = userEvent.setup();
    const accepted: AdminReservationEvent = {
      ...event,
      revision: 2,
      slots: [{
        ...event.slots[0],
        attendees: [{
          ...event.slots[0].attendees[0],
          request: { ...event.slots[0].attendees[0].request, status: 'Accepted' },
        }],
      }],
    };
    api.moderate.mockResolvedValueOnce(accepted);
    api.moderate.mockResolvedValueOnce({
      ...accepted,
      revision: 3,
      slots: [{
        ...accepted.slots[0],
        remaining: 2,
        attendees: [{
          ...accepted.slots[0].attendees[0],
          request: { ...accepted.slots[0].attendees[0].request, status: 'Revoked' },
        }],
      }],
    });
    renderReservationRoute('/reservationevents/calendar-1');

    await user.click(await screen.findByRole('button', { name: 'Accept' }));
    expect(await screen.findByText('Accepted')).toBeInTheDocument();
    expect(api.moderate).toHaveBeenNthCalledWith(1, 'calendar-1', 'request-1', { revision: 1, status: 'Accepted' });
    await user.click(screen.getByRole('button', { name: 'Revoke' }));
    expect(await screen.findByText('Revoked')).toBeInTheDocument();
    expect(api.moderate).toHaveBeenNthCalledWith(2, 'calendar-1', 'request-1', { revision: 2, status: 'Revoked' });
    expect(screen.queryByRole('button', { name: 'Revoke' })).not.toBeInTheDocument();
    expect(screen.getByText(/2 of 2 places remaining/)).toBeInTheDocument();
  });

  it.each([
    ['save', 'Save configuration'],
    ['publish', 'Publish'],
    ['moderate', 'Accept'],
  ] as const)('shows %s errors without claiming success', async (operation, button) => {
    const user = userEvent.setup();
    api[operation].mockRejectedValueOnce(new Error('Request rejected'));
    renderReservationRoute('/reservationevents/calendar-1');

    await user.click(await screen.findByRole('button', { name: button }));
    expect(await screen.findByRole('alert')).not.toBeEmptyDOMElement();
    expect(screen.queryByRole('status')).not.toBeInTheDocument();
    expect(screen.getByLabelText('Form title')).toHaveValue('Attendance');
  });

  it('retains orphaned attendees for moderation without offering publication or configuration', async () => {
    api.detail.mockResolvedValueOnce({ ...event, sourceEventMissing: true });
    renderReservationRoute('/reservationevents/calendar-1');

    expect(await screen.findByText(/The calendar event was deleted/)).toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Accept' })).toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'Publish' })).not.toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'Save configuration' })).not.toBeInTheDocument();
  });

  it('replaces list data after route revalidation', async () => {
    const router = renderReservationRoute();
    await screen.findByRole('link', { name: 'Community day' });
    api.list.mockResolvedValueOnce({ items: [], nextCursor: null });

    await act(async () => { await router.revalidate(); });

    expect(await screen.findByText(/No reservation events are configured/)).toBeInTheDocument();
    expect(screen.queryByRole('link', { name: 'Community day' })).not.toBeInTheDocument();
  });

  it('refreshes editor state and form sources after route revalidation', async () => {
    const router = renderReservationRoute('/reservationevents/calendar-1');
    await screen.findByLabelText('Form title');
    api.detail.mockResolvedValueOnce({
      ...event,
      revision: 4,
      form: { ...event.form, title: 'Refreshed form' },
    });
    api.forms.mockResolvedValueOnce([{ id: 'form-2', title: 'Refreshed source' }]);

    await act(async () => { await router.revalidate(); });

    await waitFor(() => expect(screen.getByLabelText('Form title')).toHaveValue('Refreshed form'));
    expect(screen.getByRole('option', { name: 'Refreshed source' })).toBeInTheDocument();
    expect(screen.queryByRole('option', { name: 'Online form' })).not.toBeInTheDocument();
  });
});
