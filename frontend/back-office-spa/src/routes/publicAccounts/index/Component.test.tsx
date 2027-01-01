import { fireEvent, render, screen, waitFor } from '@testing-library/react';
import { createMemoryRouter, RouterProvider } from 'react-router';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import { deletePublicAccount, disablePublicAccount, getPublicAccountDirectory } from '@morwalpizvideo/services';
import { createAsyncRouteComponent, deferRouteData } from '@/router/asyncData';
import { useAppStore } from '../../../state/appStore';
import PublicAccountsPage from './Component';
import loader from './loader';

vi.mock('@morwalpizvideo/services', () => ({
  ApiResponseError: class ApiResponseError extends Error {
    status?: number;
  },
  getPublicAccountDirectory: vi.fn(),
  disablePublicAccount: vi.fn(),
  deletePublicAccount: vi.fn(),
}));

function renderPage() {
  const router = createMemoryRouter([
    {
      path: '/',
      loader: args => deferRouteData(loader(args)),
      Component: createAsyncRouteComponent(PublicAccountsPage),
    },
  ]);
  render(<RouterProvider router={router} />);
  return router;
}

describe('public accounts index', () => {
  beforeEach(() => {
    vi.resetAllMocks();
    useAppStore.setState({ effectivePermissions: [] });
  });

  it('renders deferred accounts and loads the next page', async () => {
    vi.mocked(getPublicAccountDirectory).mockImplementation(async (_search, page = 1) => ({
      items: [{
        id: `account-${page}`,
        username: `user${page}`,
        displayName: `User ${page}`,
        email: page === 1 ? 'user1@example.test' : null,
        isActive: page === 1,
        createdAt: '2026-01-01T00:00:00Z',
      }],
      page,
      pageSize: 1,
      totalCount: 2,
    }));

    const router = renderPage();
    try {
      expect(await screen.findByText('user1')).toBeInTheDocument();
      expect(screen.getByText('user1@example.test')).toBeInTheDocument();
      expect(screen.getByText('2 accounts')).toBeInTheDocument();
      expect(screen.getByRole('link', { name: 'Interactions & access' })).toHaveAttribute(
        'href', '/public-accounts/account-1'
      );
      expect(screen.queryByText('No public accounts found.')).not.toBeInTheDocument();
      fireEvent.click(screen.getByRole('button', { name: 'Next' }));
      expect(await screen.findByText('user2')).toBeInTheDocument();
      expect(screen.getByText('Unavailable')).toBeInTheDocument();
      expect(screen.getByRole('button', { name: 'Next' })).toBeDisabled();
      expect(getPublicAccountDirectory).toHaveBeenLastCalledWith('', 2);
    } finally {
      router.dispose();
    }
  });

  it('shows the empty state only for an empty response', async () => {
    vi.mocked(getPublicAccountDirectory).mockResolvedValue({
      items: [], page: 1, pageSize: 50, totalCount: 0,
    });
    const router = renderPage();
    try {
      expect(await screen.findByText('No public accounts found.')).toBeInTheDocument();
    } finally {
      router.dispose();
    }
  });

  it('shows loader errors instead of the empty state', async () => {
    vi.mocked(getPublicAccountDirectory).mockRejectedValue(new Error('Accounts unavailable'));
    const router = renderPage();
    try {
      await waitFor(() => expect(screen.getByRole('alert')).toHaveTextContent('Accounts unavailable'));
      expect(screen.queryByText('No public accounts found.')).not.toBeInTheDocument();
    } finally {
      router.dispose();
    }
  });

  it('selects only visible accounts and reports partial disable failures', async () => {
    useAppStore.setState({ effectivePermissions: ['publicaccounts.disable'] });
    vi.mocked(getPublicAccountDirectory).mockResolvedValue({
      items: [
        { id: 'account-1', username: 'user1', displayName: 'User One', email: null, isActive: true, createdAt: '2026-01-01T00:00:00Z' },
        { id: 'account-2', username: 'user2', displayName: 'User Two', email: null, isActive: true, createdAt: '2026-01-01T00:00:00Z' },
      ],
      page: 1,
      pageSize: 2,
      totalCount: 2,
    });
    vi.mocked(disablePublicAccount)
      .mockResolvedValueOnce(undefined)
      .mockRejectedValueOnce(new Error('request failed'));
    vi.spyOn(window, 'confirm').mockReturnValue(true);

    const router = renderPage();
    try {
      await screen.findByText('user1');
      fireEvent.click(screen.getByRole('checkbox', { name: 'Select account user1' }));
      expect(screen.getByText('1 of 2 visible accounts selected')).toBeInTheDocument();
      fireEvent.click(screen.getByRole('checkbox', { name: 'Select account user2' }));
      expect(screen.getByText('2 of 2 visible accounts selected')).toBeInTheDocument();
      fireEvent.click(screen.getByRole('button', { name: 'Disable selected' }));

      await waitFor(() => expect(screen.getByRole('status')).toHaveTextContent('1 account disabled. 1 failed.'));
      expect(screen.getByRole('alert')).toHaveTextContent('user2: could not be disabled');
      expect(disablePublicAccount).toHaveBeenNthCalledWith(1, 'account-1');
      expect(disablePublicAccount).toHaveBeenNthCalledWith(2, 'account-2');
      expect(deletePublicAccount).not.toHaveBeenCalled();
    } finally {
      router.dispose();
    }
  });

  it('deletes selected accounts with delete permission without granting disable permission', async () => {
    useAppStore.setState({ effectivePermissions: ['publicaccounts.delete'] });
    vi.mocked(getPublicAccountDirectory).mockResolvedValue({
      items: [
        { id: 'account-1', username: 'user1', displayName: 'User One', email: null, isActive: true, createdAt: '2026-01-01T00:00:00Z' },
      ],
      page: 1,
      pageSize: 1,
      totalCount: 1,
    });
    vi.mocked(deletePublicAccount).mockResolvedValue(undefined);
    vi.spyOn(window, 'confirm').mockReturnValue(true);

    const router = renderPage();
    try {
      await screen.findByText('user1');
      expect(screen.queryByRole('button', { name: 'Disable selected' })).not.toBeInTheDocument();
      fireEvent.click(screen.getByRole('checkbox', { name: 'Select all visible accounts' }));
      const deleteButton = screen.getByRole('button', { name: 'Delete selected permanently' });
      expect(deleteButton).toBeEnabled();
      fireEvent.click(deleteButton);
      await waitFor(() => expect(screen.getByRole('status')).toHaveTextContent('1 account deleted.'));
      expect(deletePublicAccount).toHaveBeenCalledExactlyOnceWith('account-1');
      expect(disablePublicAccount).not.toHaveBeenCalled();
    } finally {
      router.dispose();
    }
  });
});
