import { render, screen } from '@testing-library/react';
import { createMemoryRouter, RouterProvider } from 'react-router';
import type { FeedbackPage } from '@morwalpizvideo/models';
import { describe, expect, it } from 'vitest';
import { createAsyncRouteComponent, deferRouteData } from '@/router/asyncData';
import FeedbackPageView from './Component';

const feedbackPage: FeedbackPage = {
  items: [{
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
  }],
  page: 1,
  pageSize: 20,
  total: 1,
};

describe('feedback index component', () => {
  it('renders rows and pagination from resolved deferred loader data', async () => {
    const router = createMemoryRouter(
      [{
        path: '/',
        loader: () => deferRouteData(Promise.resolve(feedbackPage)),
        Component: createAsyncRouteComponent(FeedbackPageView),
      }],
      { initialEntries: ['/'] },
    );
    router.initialize();

    try {
      render(<RouterProvider router={router} />);

      expect(await screen.findByText('Recipe save failed on mobile Safari')).toBeInTheDocument();
      expect(screen.getByText('Page 1 of 1')).toBeInTheDocument();
      expect(screen.queryByText('No feedback found.')).not.toBeInTheDocument();
    } finally {
      router.dispose();
    }
  });
});
