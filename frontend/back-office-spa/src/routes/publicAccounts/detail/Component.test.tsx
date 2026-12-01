import { fireEvent, render, screen, waitFor } from '@testing-library/react';
import { createMemoryRouter, RouterProvider } from 'react-router';
import { describe, expect, it, vi } from 'vitest';
import type { PublicAccountInteractionDetail } from '@morwalpizvideo/models';
import { getPublicAccountInteractions, updatePublicAccountPortalAccess } from '@morwalpizvideo/services';
import { createAsyncRouteComponent, deferRouteData } from '@/router/asyncData';
import PublicAccountDetailPage from './Component';
import loader from './loader';

vi.mock('@morwalpizvideo/services', () => ({
  getPublicAccountInteractions: vi.fn(),
  updatePublicAccountPortalAccess: vi.fn(),
}));

describe('public account detail', () => {
  it.each([
    { email: 'reader@example.test', expectedEmail: 'reader@example.test' },
    { email: undefined, expectedEmail: 'Unavailable' },
  ])('renders account data and preserves restrictions with email $email', async ({ email, expectedEmail }) => {
    const detail: PublicAccountInteractionDetail = {
      account: {
        id: 'account-1',
        username: 'reader',
        displayName: 'Reader',
        email,
        isActive: true,
        createdAt: '2026-01-01T00:00:00Z',
        commentCount: 0,
        likeCount: 0,
        dislikeCount: 0,
        portalAccess: {
          channelId: 'channel-1',
          accountId: 'account-1',
          commentsBlocked: true,
          portalAccessRevoked: true,
          revision: 3,
          reason: 'Existing restriction',
          updatedBy: 'moderator',
          updatedAt: null,
        },
      },
      comments: [],
      reactions: [],
      page: 1,
      pageSize: 50,
    };
    vi.mocked(getPublicAccountInteractions).mockResolvedValue(detail);
    vi.mocked(updatePublicAccountPortalAccess).mockResolvedValue(detail.account.portalAccess);

    const router = createMemoryRouter(
      [{
        path: '/public-accounts/:id',
        loader: args => deferRouteData(loader(args)),
        Component: createAsyncRouteComponent(PublicAccountDetailPage),
      }],
      { initialEntries: ['/public-accounts/account-1'] }
    );
    try {
      render(<RouterProvider router={router} />);
      expect(await screen.findByRole('heading', { name: 'Reader' })).toBeInTheDocument();
      expect(screen.getByText(expectedEmail)).toBeInTheDocument();
      expect(screen.getByText(new Date(detail.account.createdAt).toLocaleDateString())).toBeInTheDocument();
      expect(screen.getByLabelText('Block this account from writing comments')).toBeChecked();
      expect(screen.getByLabelText('Revoke authenticated interactions on this portal')).toBeChecked();
      expect(screen.getByLabelText('Internal reason')).toHaveValue('Existing restriction');
      fireEvent.click(screen.getByRole('button', { name: 'Save restrictions' }));
      await waitFor(() => expect(updatePublicAccountPortalAccess).toHaveBeenCalledWith('account-1', {
        revision: 3,
        commentsBlocked: true,
        portalAccessRevoked: true,
        reason: 'Existing restriction',
      }));
    } finally {
      router.dispose();
    }
  });
});
