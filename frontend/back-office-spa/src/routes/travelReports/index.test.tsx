import { render, screen } from '@testing-library/react';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import TravelReports from './index';

const { getTravelReportPage } = vi.hoisted(() => ({ getTravelReportPage: vi.fn() }));
vi.mock('@morwalpizvideo/services', () => ({ getTravelReportPage }));

describe('travel reports list', () => {
  beforeEach(() => vi.clearAllMocks());

  it('displays numeric server enum values as readable labels', async () => {
    getTravelReportPage.mockResolvedValue({
      items: [{
        id: 'report-1',
        targetKind: 0,
        targetId: 'range-1',
        reason: 'Incorrect location',
        createdAt: '2026-12-01T10:00:00Z',
        reviewStatus: 1,
        revision: 3,
        triage: {
          state: 'Created',
          category: 'CodeIssue',
          issueNumber: 42,
          issueUrl: 'https://github.com/example/repo/issues/42',
        },
      }],
      page: 1,
      pageSize: 20,
      total: 1,
    });

    render(<TravelReports />);

    expect(await screen.findByText('Range: range-1')).toBeInTheDocument();
    expect(screen.getByText('Dismissed')).toBeInTheDocument();
    expect(screen.getByRole('link', { name: 'GitHub issue #42' })).toHaveAttribute(
      'href',
      'https://github.com/example/repo/issues/42',
    );
    expect(getTravelReportPage).toHaveBeenCalledWith(1, 20);
  });

  it('shows a clear error for non-JSON and HTML responses', async () => {
    getTravelReportPage.mockRejectedValue(
      new Error('Travel reports could not be loaded because the server returned a non-JSON response. The server may have returned an HTML page.'),
    );

    render(<TravelReports />);

    expect(await screen.findByRole('alert')).toHaveTextContent(
      'non-JSON response. The server may have returned an HTML page.',
    );
    expect(screen.queryByText('<html>')).not.toBeInTheDocument();
  });
});
