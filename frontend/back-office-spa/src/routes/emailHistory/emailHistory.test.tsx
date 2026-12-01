import { fireEvent, render, screen } from '@testing-library/react';
import { createMemoryRouter, RouterProvider } from 'react-router';
import { afterEach, describe, expect, it, vi } from 'vitest';
import type { ActionFunctionArgs } from 'react-router';
import type { EmailHistoryDetail, EmailHistoryPage } from '@morwalpizvideo/models';
import { createAsyncRouteComponent, deferRouteData } from '@/router/asyncData';
import list from './index';
import detail from './detail';

afterEach(() => {
  vi.unstubAllGlobals();
});

function renderPage(
  Component: React.ComponentType,
  data: EmailHistoryDetail | EmailHistoryPage,
  action?: (args: ActionFunctionArgs) => Promise<unknown>,
) {
  const router = createMemoryRouter([{
    path: '/',
    loader: () => deferRouteData(Promise.resolve(data)),
    action,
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

  it('sends a test email from the modal and explains that acceptance is not delivery', async () => {
    const fetchMock = vi.fn((input: RequestInfo | URL, _init?: RequestInit) =>
      Promise.resolve(String(input).includes('/api/auth/csrf')
        ? Response.json({ token: 'test-csrf' })
        : new Response(null, { status: 204 }))
    );
    vi.stubGlobal('fetch', fetchMock);
    const router = renderPage(list.Component, { items: [], page: 1, pageSize: 20, total: 0 }, list.Action);
    fireEvent.click(await screen.findByRole('button', { name: /send test email/i }));
    fireEvent.change(screen.getByLabelText('Recipient'), { target: { value: 'test@example.test' } });
    fireEvent.change(screen.getByLabelText('Subject'), { target: { value: 'Diagnostic test' } });
    fireEvent.change(screen.getByLabelText('Content'), { target: { value: 'Test content' } });
    fireEvent.click(screen.getByRole('button', { name: 'Send email' }));

    expect(await screen.findByRole('status')).toHaveTextContent(/does not confirm delivery/i);
    const submission = fetchMock.mock.calls.find(call => !String(call[0]).includes('/api/auth/csrf'));
    expect(JSON.parse(String(submission?.[1]?.body))).toEqual({
      recipient: 'test@example.test', subject: 'Diagnostic test', content: 'Test content',
    });
    router.dispose();
  });

  it('shows provider errors in the modal and keeps the message available to correct', async () => {
    vi.stubGlobal('fetch', vi.fn((input: RequestInfo | URL) =>
      Promise.resolve(String(input).includes('/api/auth/csrf')
        ? Response.json({ token: 'test-csrf' })
        : Response.json({
            title: 'Test email could not be sent',
            detail: 'SMTP authentication failed',
          }, { status: 502 }))
    ));
    const router = renderPage(list.Component, { items: [], page: 1, pageSize: 20, total: 0 }, list.Action);
    fireEvent.click(await screen.findByRole('button', { name: /send test email/i }));
    fireEvent.change(screen.getByLabelText('Recipient'), { target: { value: 'test@example.test' } });
    fireEvent.change(screen.getByLabelText('Subject'), { target: { value: 'Diagnostic test' } });
    fireEvent.change(screen.getByLabelText('Content'), { target: { value: 'Test content' } });
    fireEvent.click(screen.getByRole('button', { name: 'Send email' }));

    expect(await screen.findByText('SMTP authentication failed')).toBeInTheDocument();
    expect(screen.getByLabelText('Recipient')).toHaveValue('test@example.test');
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
