import { act, cleanup, render, screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { createMemoryRouter, RouterProvider } from 'react-router';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { AnswerType, QuestionType } from '@morwalpizvideo/models';
import type { AdminReservationEvent, ReservationEventSummary } from '@morwalpizvideo/models';
import { protectedRoutes } from '@/router/routes/lazy-index';
import { ToastProvider } from '@components/ToastNotification';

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
  slug: 'community-day',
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
  slug: summary.slug,
  eventTitle: summary.eventTitle,
  sourceEventMissing: false,
  published: false,
  revision: 1,
  configurationRevision: 1,
  timeZone: 'Europe/Rome',
  maxActiveRequestsPerAccount: 1,
  withdrawalLimitDays: 0,
  form: {
    version: 1,
    title: 'Attendance',
    description: '',
    questions: [
      {
        questionId: 'question-1',
        questionType: QuestionType.Open,
        questionText: 'Equipment?',
        isRequired: false,
        order: 0,
      },
    ],
  },
  slots: [
    {
      id: 'slot-1',
      startUtc: '2035-01-08T13:00:00Z',
      endUtc: '2035-01-08T14:00:00Z',
      capacity: 2,
      overbooking: 0,
      remaining: 1,
      activeRequestCount: 1,
      admissionRemaining: 1,
      lifetimeRequestCount: 1,
      attendees: [
        {
          isManual: false,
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
            answers: [
              {
                questionId: 'question-1',
                answerType: AnswerType.Open,
                textResponse: 'Own equipment',
              },
            ],
            form: { version: 1, title: 'Attendance', description: '', questions: [] },
            createdAtUtc: '2034-12-01T10:00:00Z',
            updatedAtUtc: '2034-12-01T10:00:00Z',
            retainedUntilUtc: '2035-02-08T14:00:00Z',
          },
        },
      ],
    },
  ],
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
  render(
    <ToastProvider>
      <RouterProvider router={router} />
    </ToastProvider>
  );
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
    api.list.mockReturnValueOnce(
      new Promise(resolve => {
        resolvePage = resolve;
      })
    );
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
      items: [
        {
          ...summary,
          id: 'reservation-2',
          calendarEventId: 'calendar-2',
          eventTitle: 'Next event',
        },
      ],
      nextCursor: null,
    });
    renderReservationRoute();

    await user.click(await screen.findByRole('button', { name: 'Load more events' }));
    expect(await screen.findByRole('link', { name: 'Next event' })).toBeInTheDocument();
    expect(api.list).toHaveBeenLastCalledWith({ cursor: 'page-2', pageSize: 100 });
    expect(screen.queryByRole('button', { name: 'Load more events' })).not.toBeInTheDocument();
    await user.click(screen.getByRole('link', { name: 'Community day' }));

    expect(
      await screen.findByRole('heading', { name: 'Attendance: Community day' })
    ).toBeInTheDocument();
    expect(api.detail).toHaveBeenCalledWith('calendar-1');
    expect(api.forms).toHaveBeenCalledTimes(1);
    expect(screen.getByRole('option', { name: 'Online form' })).toBeInTheDocument();
    expect(screen.getByText('alex@example.test')).toBeInTheDocument();
    expect(screen.getByText('Own equipment')).toBeInTheDocument();
  });

  it.each(['list', 'forms'] as const)(
    'shows a rejected %s load instead of rendering incomplete data',
    async operation => {
      api[operation].mockRejectedValueOnce(new Error('Reservation data unavailable'));
      renderReservationRoute(
        operation === 'list' ? '/reservationevents' : '/reservationevents/calendar-1'
      );

      expect(await screen.findByRole('alert')).toHaveTextContent('Reservation data unavailable');
      expect(screen.queryByRole('button', { name: 'Save configuration' })).not.toBeInTheDocument();
    }
  );

  it('saves edited configuration, a copied form and an additional slot', async () => {
    const user = userEvent.setup();
    api.save.mockResolvedValueOnce({
      ...event,
      revision: 2,
      configurationRevision: 1,
      form: { ...event.form, title: 'Updated form' },
    });
    renderReservationRoute('/reservationevents/calendar-1');
    const title = await screen.findByLabelText('Form title');
    await user.clear(title);
    await user.type(title, 'Updated form');
    await user.selectOptions(
      screen.getByLabelText('Copy questions from an online channel form'),
      'form-1'
    );
    await user.click(screen.getByRole('button', { name: 'Add slot' }));
    await user.click(screen.getByRole('button', { name: 'Save configuration' }));

    expect(await screen.findByRole('status')).toHaveTextContent('Attendance configuration saved.');
    expect(api.save).toHaveBeenCalledWith(
      'calendar-1',
      expect.objectContaining({
        revision: 1,
        configurationRevision: 1,
        slug: 'community-day',
        sourceFormId: 'form-1',
        formTitle: 'Updated form',
        withdrawalLimitDays: 0,
        timeZone: 'Europe/Rome',
        questions: event.form.questions,
        slots: [
          expect.objectContaining({
            id: 'slot-1',
            startLocal: '2035-01-08T14:00',
            endLocal: '2035-01-08T15:00',
            capacity: 2,
            overbooking: 0,
          }),
          expect.objectContaining({
            startLocal: expect.any(String),
            endLocal: expect.any(String),
            capacity: 1,
            overbooking: 0,
          }),
        ],
      })
    );
    expect(screen.getByLabelText('Form title')).toHaveValue('Updated form');
    expect(screen.getByLabelText('Copy questions from an online channel form')).toHaveValue('');
  });

  it.each([
    [QuestionType.Open, 'OpenQuestion'],
    [QuestionType.TextInput, 'TextInputQuestion'],
    [QuestionType.MultipleChoice, 'MultipleChoiceQuestion'],
    [QuestionType.SingleChoice, 'SingleChoiceQuestion'],
    [QuestionType.Boolean, 'BooleanQuestion'],
    [QuestionType.Email, 'EmailQuestion'],
    [QuestionType.Number, 'NumberQuestion'],
  ] as const)(
    'serializes question type %s with its matching discriminator',
    async (questionType, discriminator) => {
      const user = userEvent.setup();
      api.save.mockResolvedValueOnce(event);
      renderReservationRoute('/reservationevents/calendar-1');

      await user.selectOptions(await screen.findByLabelText('Type'), String(questionType));
      if (
        questionType === QuestionType.MultipleChoice ||
        questionType === QuestionType.SingleChoice
      ) {
        await user.click(screen.getByRole('button', { name: 'Add choice' }));
        await user.type(screen.getByRole('textbox', { name: 'Choice 1' }), 'Option one');
      }
      await user.click(screen.getByRole('button', { name: 'Save configuration' }));

      await waitFor(() => expect(api.save).toHaveBeenCalledTimes(1));
      expect(api.save).toHaveBeenCalledWith(
        'calendar-1',
        expect.objectContaining({
          questions: [
            expect.objectContaining({
              _t: discriminator,
              questionType,
            }),
          ],
        })
      );
    }
  );

  it('publishes and unpublishes using the latest returned revision', async () => {
    const user = userEvent.setup();
    api.publish.mockResolvedValueOnce({ ...event, published: true, revision: 2 });
    api.publish.mockResolvedValueOnce({ ...event, revision: 3 });
    renderReservationRoute('/reservationevents/calendar-1');

    await user.click(await screen.findByRole('button', { name: 'Publish' }));
    expect(await screen.findByRole('status')).toHaveTextContent('Attendance published.');
    expect(api.publish).toHaveBeenNthCalledWith(1, 'calendar-1', 1, true, 1);
    await user.click(screen.getByRole('button', { name: 'Unpublish' }));
    await waitFor(() =>
      expect(screen.getByRole('status')).toHaveTextContent('Attendance unpublished.')
    );
    expect(api.publish).toHaveBeenNthCalledWith(2, 'calendar-1', 2, false, 1)
  });

  it('accepts and revokes an attendee using the latest returned revision', async () => {
    const user = userEvent.setup();
    const accepted: AdminReservationEvent = {
      ...event,
      revision: 2,
      slots: [
        {
          ...event.slots[0],
          attendees: [
            {
              ...event.slots[0].attendees[0],
              request: { ...event.slots[0].attendees[0].request, status: 'Accepted' },
            },
          ],
        },
      ],
    };
    api.moderate.mockResolvedValueOnce(accepted);
    api.moderate.mockResolvedValueOnce({
      ...accepted,
      revision: 3,
      slots: [
        {
          ...accepted.slots[0],
          remaining: 2,
          attendees: [
            {
              ...accepted.slots[0].attendees[0],
              request: { ...accepted.slots[0].attendees[0].request, status: 'Revoked' },
            },
          ],
        },
      ],
    });
    renderReservationRoute('/reservationevents/calendar-1');

    await user.click(await screen.findByRole('button', { name: 'Accept' }));
    expect(await screen.findByText('Accepted')).toBeInTheDocument();
    expect(api.moderate).toHaveBeenNthCalledWith(1, 'calendar-1', 'request-1', {
      revision: 1,
      status: 'Accepted',
    });
    await user.click(screen.getByRole('button', { name: 'Revoke' }));
    expect(await screen.findByText('Revoked')).toBeInTheDocument();
    expect(api.moderate).toHaveBeenNthCalledWith(2, 'calendar-1', 'request-1', {
      revision: 2,
      status: 'Revoked',
    });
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

    if (operation === 'save') {
      await user.clear(await screen.findByLabelText('Form title'));
      await user.type(screen.getByLabelText('Form title'), 'Unsaved attendance');
      await user.type(screen.getByLabelText('Description'), 'Draft description');
      await user.clear(screen.getByLabelText('Question'));
      await user.type(screen.getByLabelText('Question'), 'Draft question');
      await user.selectOptions(screen.getByLabelText('Type'), String(QuestionType.TextInput));
      await user.click(screen.getByRole('checkbox', { name: 'Required' }));
      await user.clear(screen.getByLabelText('Maximum active requests per account'));
      await user.type(screen.getByLabelText('Maximum active requests per account'), '2');
      await user.clear(screen.getByLabelText('Capacity'));
      await user.type(screen.getByLabelText('Capacity'), '3');
      await user.click(screen.getByRole('button', { name: 'Add question' }));
      await user.type(screen.getAllByLabelText('Question')[1], 'Draft choice question');
      await user.selectOptions(
        screen.getAllByLabelText('Type')[1],
        String(QuestionType.SingleChoice)
      );
      await user.click(screen.getByRole('button', { name: 'Add choice' }));
      await user.type(screen.getByRole('textbox', { name: 'Choice 1' }), 'Draft option');
      await user.selectOptions(
        screen.getByLabelText('Copy questions from an online channel form'),
        'form-1'
      );
    }

    await user.click(await screen.findByRole('button', { name: button }));
    if (operation === 'save') {
      expect(screen.getByText('Attendance configuration not saved')).toBeInTheDocument();
      expect(await screen.findAllByRole('alert')).toHaveLength(3);
      expect(screen.getByLabelText('Form title')).toHaveValue('Unsaved attendance');
      expect(screen.getByLabelText('Description')).toHaveValue('Draft description');
      expect(screen.getAllByLabelText('Question')[0]).toHaveValue('Draft question');
      expect(screen.getAllByLabelText('Type')[0]).toHaveValue(String(QuestionType.TextInput));
      expect(screen.getAllByRole('checkbox', { name: 'Required' })[0]).toBeChecked();
      expect(screen.getByLabelText('Maximum active requests per account')).toHaveValue(2);
      expect(screen.getByLabelText('Capacity')).toHaveValue(3);
      expect(screen.getAllByLabelText('Question')[1]).toHaveValue('Draft choice question');
      expect(screen.getByRole('textbox', { name: 'Choice 1' })).toHaveValue('Draft option');
      expect(screen.getByLabelText('Copy questions from an online channel form')).toHaveValue(
        'form-1'
      );
      expect(api.detail).toHaveBeenCalledTimes(1);
      expect(routers.at(-1)?.state.location.pathname).toBe('/reservationevents/calendar-1');
    } else {
      expect(await screen.findByRole('alert')).not.toBeEmptyDOMElement();
      expect(screen.queryByRole('status')).not.toBeInTheDocument();
      expect(screen.getByLabelText('Form title')).toHaveValue('Attendance');
    }
  });

  it('retains a dirty configuration when route data revalidates', async () => {
    const user = userEvent.setup();
    const router = renderReservationRoute('/reservationevents/calendar-1');
    await user.clear(await screen.findByLabelText('Form title'));
    await user.type(screen.getByLabelText('Form title'), 'My unsaved title');
    api.detail.mockResolvedValueOnce({
      ...event,
      revision: 4,
      form: { ...event.form, title: 'Another administrator saved this' },
    });

    await act(async () => {
      await router.revalidate();
    });

    expect(screen.getByLabelText('Form title')).toHaveValue('My unsaved title');
    expect(router.state.location.pathname).toBe('/reservationevents/calendar-1');
  });

  it('keeps the draft revision after another reservation action changes the event', async () => {
    const user = userEvent.setup();
    api.publish.mockResolvedValueOnce({ ...event, published: true, revision: 2 });
    api.save.mockRejectedValueOnce(Object.assign(new Error('Conflict'), { status: 409 }));
    renderReservationRoute('/reservationevents/calendar-1');
    await user.clear(await screen.findByLabelText('Form title'));
    await user.type(screen.getByLabelText('Form title'), 'Unsaved title');
    await user.click(screen.getByRole('button', { name: 'Publish' }));
    await user.click(await screen.findByRole('button', { name: 'Save configuration' }));

    expect(
      await screen.findAllByText(
        'This event changed since you loaded it. Your changes are still here; reload the page only if you are ready to discard them.'
      )
    ).toHaveLength(2);
    expect(api.save).toHaveBeenCalledWith(
      'calendar-1',
      expect.objectContaining({ revision: 2, configurationRevision: 1 })
    );
    expect(screen.getByLabelText('Form title')).toHaveValue('Unsaved title');
  });

  it('shows a field-level message when the slug is already used', async () => {
    const user = userEvent.setup();
    api.save.mockRejectedValueOnce(
      Object.assign(new Error('Slug already used'), {
        status: 409,
        code: 'slug_conflict',
      }),
    );
    renderReservationRoute('/reservationevents/calendar-1');
    const slug = await screen.findByLabelText('Public URL slug');
    await user.clear(slug);
    await user.type(slug, 'another-event');
    await user.click(screen.getByRole('button', { name: 'Save configuration' }));

    expect(await screen.findByText(
      'This slug is already used by another event in this channel.',
    )).toBeInTheDocument();
    expect(screen.getByLabelText('Public URL slug')).toHaveValue('another-event');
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

    await act(async () => {
      await router.revalidate();
    });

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

    await act(async () => {
      await router.revalidate();
    });

    await waitFor(() => expect(screen.getByLabelText('Form title')).toHaveValue('Refreshed form'));
    expect(screen.getByRole('option', { name: 'Refreshed source' })).toBeInTheDocument();
    expect(screen.queryByRole('option', { name: 'Online form' })).not.toBeInTheDocument();
  });
});
