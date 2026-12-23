import { act, render, screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { createMemoryRouter, RouterProvider } from 'react-router';
import type { FeedbackItem, FeedbackPage } from '@morwalpizvideo/models';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { useAppStore } from '@/state/appStore';
import { createAsyncRouteComponent, deferRouteData } from '@/router/asyncData';
import FeedbackPageView from './Component';

const { deleteFeedback, updateFeedbackStatus } = vi.hoisted(() => ({
  deleteFeedback: vi.fn(),
  updateFeedbackStatus: vi.fn(),
}));
vi.mock('@morwalpizvideo/services', () => {
  class ApiResponseError extends Error {
    readonly status?: number;
    constructor(response: { status?: number; errors?: unknown[] }) {
      super(response.errors?.join('\n') ?? 'The request failed.');
      this.status = response.status;
      this.name = 'ApiResponseError';
    }
  }
  return { ApiResponseError, deleteFeedback, updateFeedbackStatus };
});

import { ApiResponseError } from '@morwalpizvideo/services';

const feedbackItem: FeedbackItem = {
  id: 'feedback-1',
  requestId: 'request-1',
  application: 'Workshop',
  description: 'Recipe save failed on mobile Safari',
  pagePath: 'https://workshop.morwalpiz.com/ammunition',
  status: 'New',
  revision: 1,
  createdAtUtc: '2026-11-17T20:41:28.013Z',
  updatedAtUtc: '2026-11-17T20:41:28.013Z',
  expiresAtUtc: '2027-02-15T20:41:28.013Z',
};

const feedbackPage: FeedbackPage = {
  items: [feedbackItem],
  page: 1,
  pageSize: 20,
  total: 1,
};

const routers: ReturnType<typeof createMemoryRouter>[] = [];

function renderFeedbackPage(entry = '/?status=New&application=Workshop', loaderData = feedbackPage) {
  const router = createMemoryRouter(
    [{
      path: '/',
      loader: () => deferRouteData(Promise.resolve(loaderData)),
      Component: createAsyncRouteComponent(FeedbackPageView),
    }],
    { initialEntries: [entry] },
  );
  routers.push(router);
  router.initialize();
  render(<RouterProvider router={router} />);
  return router;
}

describe('feedback index component', () => {
  beforeEach(() => {
    vi.clearAllMocks();
    useAppStore.setState({ effectivePermissions: [] });
  });
  afterEach(() => {
    routers.splice(0).forEach(router => router.dispose());
    vi.unstubAllGlobals();
  });

  it('renders rows and pagination from resolved deferred loader data', async () => {
    renderFeedbackPage('/');

    expect(await screen.findByText('Recipe save failed on mobile Safari')).toBeInTheDocument();
    expect(screen.getByText('Page 1 of 1')).toBeInTheDocument();
    expect(screen.queryByText('No feedback found.')).not.toBeInTheDocument();
    expect(screen.getByText('New', { selector: 'span' })).toHaveClass('bg-primary-subtle');
  });

  it('labels automatic diagnostics as system reports rather than anonymous user feedback', async () => {
    renderFeedbackPage('/', {
      ...feedbackPage,
      items: [{
        ...feedbackItem,
        source: 'System',
        application: 'System',
        diagnostic: {
          kind: 'BackOfficeMongoIndex',
          indexKey: 'recipejournal.account_recipe_date',
        },
      }],
    });

    expect(await screen.findByText('System', { selector: 'span' })).toHaveClass('badge');
    expect(screen.getAllByText('System', { selector: 'td' })).toHaveLength(2);
    expect(screen.getByRole('option', { name: 'System diagnostics' })).toHaveValue('System');
    expect(screen.queryByText('Anonymous')).not.toBeInTheDocument();
  });

  it('lets managers update status with the loaded revision and keeps active filters', async () => {
    useAppStore.setState({ effectivePermissions: ['feedback.manage'] });
    const updatedItem = { ...feedbackItem, status: 'Resolved' as const, revision: 2 };
    let resolveUpdate!: (item: FeedbackItem) => void;
    vi.mocked(updateFeedbackStatus).mockImplementation(
      () => new Promise(resolve => { resolveUpdate = resolve; }),
    );
    const user = userEvent.setup();
    const router = renderFeedbackPage();

    await user.selectOptions(await screen.findByRole('combobox', { name: 'Status for feedback feedback-1' }), 'Resolved');
    await user.click(screen.getByRole('button', { name: 'Update status for feedback feedback-1' }));

    expect(screen.getByRole('button', { name: 'Update status for feedback feedback-1' })).toBeDisabled();
    expect(screen.getByText('Saving…')).toBeInTheDocument();
    expect(updateFeedbackStatus).toHaveBeenCalledWith('feedback-1', {
      status: 'Resolved',
      expectedRevision: 1,
    });

    await act(async () => resolveUpdate(updatedItem));
    await waitFor(() => expect(screen.getByText('Resolved', { selector: 'span' })).toBeInTheDocument());
    expect(screen.getByText('Resolved', { selector: 'span' })).toHaveClass('bg-success-subtle');
    expect(router.state.location.search).toBe('?status=New&application=Workshop');
  });

  it('changes page size, returns to page one, and preserves filters', async () => {
    const user = userEvent.setup();
    const router = renderFeedbackPage('/?page=3&status=New&application=Workshop', {
      ...feedbackPage,
      page: 3,
      total: 100,
    });

    await user.selectOptions(await screen.findByRole('combobox', { name: 'Items per page' }), '50');

    expect(router.state.location.search).toBe('?status=New&application=Workshop&pageSize=50');
  });

  it('applies a bulk status to selected visible feedback using each loaded revision', async () => {
    useAppStore.setState({ effectivePermissions: ['feedback.manage'] });
    const secondItem = { ...feedbackItem, id: 'feedback-2', revision: 4 };
    vi.mocked(updateFeedbackStatus).mockResolvedValue(feedbackItem);
    const user = userEvent.setup();
    renderFeedbackPage('/', { ...feedbackPage, items: [feedbackItem, secondItem], total: 2 });

    await user.click(await screen.findByRole('checkbox', { name: 'Select all feedback on this page' }));
    await user.selectOptions(screen.getByRole('combobox', { name: 'Bulk feedback status' }), 'Resolved');
    await user.click(screen.getByRole('button', { name: 'Apply status' }));

    await screen.findByText('2 feedback items updated; 0 unchanged.');
    expect(updateFeedbackStatus).toHaveBeenNthCalledWith(1, 'feedback-1', {
      status: 'Resolved',
      expectedRevision: 1,
    });
    expect(updateFeedbackStatus).toHaveBeenNthCalledWith(2, 'feedback-2', {
      status: 'Resolved',
      expectedRevision: 4,
    });
    expect(screen.getByText('0 selected')).toBeInTheDocument();
  });

  it('blocks detail navigation while a bulk update is in progress', async () => {
    useAppStore.setState({ effectivePermissions: ['feedback.manage'] });
    let resolveUpdate!: (item: FeedbackItem) => void;
    vi.mocked(updateFeedbackStatus).mockImplementation(
      () => new Promise(resolve => { resolveUpdate = resolve; }),
    );
    const user = userEvent.setup();
    const router = renderFeedbackPage('/');

    await user.click(await screen.findByRole('checkbox', { name: 'Select feedback feedback-1' }));
    await user.click(screen.getByRole('button', { name: 'Apply status' }));

    const openLink = screen.getByRole('link', { name: 'Open' });
    expect(openLink).toHaveAttribute('aria-disabled', 'true');
    await user.click(openLink);
    expect(router.state.location.pathname).toBe('/');

    await act(async () => resolveUpdate({ ...feedbackItem, status: 'Reviewing', revision: 2 }));
    await screen.findByText('1 feedback item updated; 0 unchanged.');
  });

  it('confirms bulk deletion and reports partial failures without retrying', async () => {
    useAppStore.setState({ effectivePermissions: ['feedback.manage'] });
    const secondItem = { ...feedbackItem, id: 'feedback-2' };
    vi.stubGlobal('confirm', vi.fn().mockReturnValue(true));
    vi.mocked(deleteFeedback)
      .mockResolvedValueOnce(undefined)
      .mockRejectedValueOnce(new Error('Network unavailable'));
    const user = userEvent.setup();
    renderFeedbackPage('/', { ...feedbackPage, items: [feedbackItem, secondItem], total: 2 });

    await user.click(await screen.findByRole('checkbox', { name: 'Select all feedback on this page' }));
    await user.click(screen.getByRole('button', { name: 'Delete selected' }));

    expect(window.confirm).toHaveBeenCalledWith('Permanently delete 2 selected feedback items?');
    await screen.findByText('1 feedback item deleted. 1 failed.');
    expect(deleteFeedback).toHaveBeenCalledTimes(2);
    expect(await screen.findByText(/Feedback feedback-2: could not be deleted/)).toBeInTheDocument();
  });

  it('keeps view-only users read-only', async () => {
    useAppStore.setState({ effectivePermissions: ['feedback.view'] });
    renderFeedbackPage();

    await screen.findByText('Recipe save failed on mobile Safari');
    expect(screen.queryByRole('combobox', { name: 'Status for feedback feedback-1' })).not.toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'Update status for feedback feedback-1' })).not.toBeInTheDocument();
    expect(screen.getByRole('combobox', { name: 'Items per page' })).toBeInTheDocument();
    expect(screen.queryByRole('checkbox', { name: 'Select feedback feedback-1' })).not.toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'Delete selected' })).not.toBeInTheDocument();
  });

  it('shows a recoverable error when a status update fails', async () => {
    useAppStore.setState({ effectivePermissions: ['feedback.manage'] });
    vi.mocked(updateFeedbackStatus).mockRejectedValue(new Error('Network unavailable'));
    const user = userEvent.setup();
    renderFeedbackPage();

    await user.selectOptions(await screen.findByRole('combobox', { name: 'Status for feedback feedback-1' }), 'Resolved');
    await user.click(screen.getByRole('button', { name: 'Update status for feedback feedback-1' }));

    expect(await screen.findByText('The status could not be updated. Check your connection and try again.')).toBeInTheDocument();
    expect(screen.getByRole('combobox', { name: 'Status for feedback feedback-1' })).toBeEnabled();
  });

  it('reports revision conflicts and offers a reload', async () => {
    useAppStore.setState({ effectivePermissions: ['feedback.manage'] });
    vi.mocked(updateFeedbackStatus).mockRejectedValue(
      new ApiResponseError({ status: 409, errors: ['Conflict'] }),
    );
    const user = userEvent.setup();
    renderFeedbackPage();

    await user.selectOptions(await screen.findByRole('combobox', { name: 'Status for feedback feedback-1' }), 'Resolved');
    await user.click(screen.getByRole('button', { name: 'Update status for feedback feedback-1' }));

    const conflictMessage = await screen.findByText(
      'This feedback changed since it was loaded. Reload the latest status before trying again.',
    );
    expect(conflictMessage.parentElement).toHaveAttribute('role', 'alert');
    expect(screen.getByRole('button', { name: 'Reload' })).toBeInTheDocument();
  });
});
