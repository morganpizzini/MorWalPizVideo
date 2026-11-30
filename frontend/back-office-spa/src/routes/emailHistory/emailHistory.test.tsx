import { render, screen } from '@testing-library/react';
import { createMemoryRouter, RouterProvider } from 'react-router';
import { describe, expect, it } from 'vitest';
import type { EmailHistoryDetail, EmailHistoryPage } from '@morwalpizvideo/models';
import { createAsyncRouteComponent, deferRouteData } from '@/router/asyncData';
import list from './index';
import detail from './detail';

function renderPage(Component: React.ComponentType, data: EmailHistoryDetail | EmailHistoryPage) {
  const router = createMemoryRouter([{
    path: '/',
    loader: () => deferRouteData(Promise.resolve(data)),
    Component: createAsyncRouteComponent(Component),
  }]);
  render(<RouterProvider router={router} />);
  return router;
}

describe('email history', () => {
  it('displays the best-effort warning and empty state', async () => {
    const router = renderPage(list.Component, { items: [], page: 1, pageSize: 20, total: 0 });
    expect(await screen.findByText(/history is best-effort/i)).toBeInTheDocument();
    expect(screen.getByText(/no email history found/i)).toBeInTheDocument();
    router.dispose();
  });

  it('renders archived HTML as inert text and explains unknown and redacted content', async () => {
    const body = '<img src="https://example.test/track"><script>alert(1)</script><a href="https://example.test">link</a>';
    const router = renderPage(detail.Component, {
      id: '1', sender: 'sender@example.test', recipient: 'recipient@example.test', subject: 'Subject',
      purpose: 'AccountConfirmation', sourceHost: 'ServerAPI', status: 'Unknown', body, bodyFormat: 'html',
      attemptedAtUtc: '2026-01-01T00:00:00Z', completedAtUtc: '2026-01-01T00:00:00Z',
      expiresAtUtc: '2026-04-01T00:00:00Z', failureCategory: null, channelId: null, workflowId: null,
      providerMessageId: null, contentRedacted: true, contentTruncated: true,
    });
    expect(await screen.findByText(body)).toBeInTheDocument();
    expect(screen.getByText(/provider outcome is unknown/i)).toBeInTheDocument();
    expect(screen.getByText(/credential links were removed/i)).toBeInTheDocument();
    expect(screen.getByText(/content was truncated/i)).toBeInTheDocument();
    expect(document.querySelector('img')).toBeNull();
    expect(screen.queryByRole('link', { name: 'link' })).not.toBeInTheDocument();
    router.dispose();
  });
});
