import { fireEvent, render, screen, waitFor } from '@testing-library/react';
import { createMemoryRouter, RouterProvider } from 'react-router';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import { getPublicAccountDirectory } from '@morwalpizvideo/services';
import { createAsyncRouteComponent, deferRouteData } from '@/router/asyncData';
import PublicAccountsPage from './Component';
import loader from './loader';

vi.mock('@morwalpizvideo/services', () => ({
  getPublicAccountDirectory: vi.fn(),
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
  beforeEach(() => vi.resetAllMocks());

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
});
