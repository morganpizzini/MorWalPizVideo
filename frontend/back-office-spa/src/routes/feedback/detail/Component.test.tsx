import { screen } from '@testing-library/react';
import type { FeedbackItem } from '@morwalpizvideo/models';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import { useResolvedLoaderData } from '@/router/asyncData';
import { render } from '../../../test/test-utils';
import FeedbackDetailPage from './Component';

vi.mock('@/router/asyncData', () => ({
  useResolvedLoaderData: vi.fn(),
}));

const feedback: FeedbackItem = {
  id: 'feedback-1',
  requestId: 'request-1',
  application: 'Workshop',
  description: 'Saving fails on the page.',
  pagePath: '/workshop',
  status: 'New',
  revision: 1,
  createdAtUtc: '2026-12-01T10:00:00Z',
  updatedAtUtc: '2026-12-01T10:00:00Z',
  expiresAtUtc: '2027-03-01T10:00:00Z',
  triage: {
    state: 'Created',
    category: 'CodeIssue',
    issueNumber: 42,
    issueUrl: 'https://github.com/example/repo/issues/42',
  },
};

describe('feedback detail triage summary', () => {
  beforeEach(() => {
    vi.clearAllMocks();
    vi.mocked(useResolvedLoaderData).mockReturnValue(feedback);
  });

  it('shows the classification and confirmed GitHub issue link', () => {
    render(<FeedbackDetailPage />);

    expect(screen.getByText('Status: Created · CodeIssue')).toBeInTheDocument();
    expect(screen.getByRole('link', { name: 'GitHub issue #42' })).toHaveAttribute(
      'href',
      'https://github.com/example/repo/issues/42',
    );
  });
});

describe('system feedback diagnostics', () => {
  it('shows the failed Mongo index context and omits the automated triage section', () => {
    vi.mocked(useResolvedLoaderData).mockReturnValue({
      ...feedback,
      source: 'System',
      application: 'System',
      reporterUsername: undefined,
      diagnostic: {
        kind: 'BackOfficeMongoIndex',
        indexKey: 'recipejournal.account_recipe_date',
        indexCollection: 'workshopRecipeJournalEntries',
        indexName: 'ix_workshop_recipejournal_account_recipe_date',
        indexDefinition: '{ "accountId" : 1 }',
        phase: 'verification',
        outcome: 'index_not_verified',
        attemptId: 'attempt-123',
      },
    });

    render(<FeedbackDetailPage />);

    expect(screen.getByText('System diagnostic')).toBeInTheDocument();
    expect(screen.getByText('recipejournal.account_recipe_date')).toBeInTheDocument();
    expect(screen.getByText('workshopRecipeJournalEntries')).toBeInTheDocument();
    expect(screen.getByText('verification · index_not_verified')).toBeInTheDocument();
    expect(screen.queryByText('Automated triage')).not.toBeInTheDocument();
  });
});
