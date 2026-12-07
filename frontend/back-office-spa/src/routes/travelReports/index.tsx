import { useEffect, useState } from 'react';
import { Alert, Card, Spinner, Table } from 'react-bootstrap';
import type {
  TravelReport,
  TravelReportReviewStatus,
  TravelReportTargetKind,
} from '@morwalpizvideo/models';
import { getTravelReportPage } from '@morwalpizvideo/services';
import PageHeader from '../../components/PageHeader';

const targetKindLabels: Record<TravelReportTargetKind, string> = {
  0: 'Range',
  1: 'Tip',
  2: 'Place',
  3: 'Review',
  4: 'Match',
  5: 'Intention',
};

const reviewStatusLabels: Record<TravelReportReviewStatus, string> = {
  0: 'Open',
  1: 'Dismissed',
  2: 'Reviewed',
};

export default function TravelReports() {
  const [items, setItems] = useState<TravelReport[]>([]);
  const [error, setError] = useState('');
  const [loading, setLoading] = useState(true);

  useEffect(() => {
    let active = true;
    void getTravelReportPage(1, 20)
      .then(page => {
        if (active) setItems(page.items);
      })
      .catch(requestError => {
        if (active) {
          setError(requestError instanceof Error
            ? requestError.message
            : 'Travel reports could not be loaded.');
        }
      })
      .finally(() => {
        if (active) setLoading(false);
      });

    return () => {
      active = false;
    };
  }, []);

  return (
    <>
      <PageHeader title="Shooter Booking reports" />
      <Card>
        <Card.Body>
          {loading && <Spinner size="sm" aria-label="Loading reports" />}
          {error && <Alert variant="danger" role="alert">{error}</Alert>}
          {!loading && !error && items.length === 0 && <p>No reported Shooter Booking content.</p>}
          {!error && items.length > 0 && (
            <Table responsive hover>
              <thead><tr><th>Target</th><th>Reason</th><th>Received</th><th>Status</th><th>Triage</th></tr></thead>
              <tbody>{items.map(item => (
                <tr key={item.id}>
                  <td>{targetKindLabels[item.targetKind]}: {item.targetId}</td>
                  <td>{item.reason}</td>
                  <td>{new Date(item.createdAt).toLocaleString()}</td>
                  <td>{reviewStatusLabels[item.reviewStatus]}</td>
                  <td>{item.triage
                    ? <>{item.triage.state}{item.triage.category ? ` · ${item.triage.category}` : ''}
                      {item.triage.issueUrl ? <><br /><a href={item.triage.issueUrl} target="_blank" rel="noopener noreferrer">
                        {item.triage.issueNumber ? `GitHub issue #${item.triage.issueNumber}` : 'Open GitHub issue'}
                      </a></> : null}</>
                    : 'Not processed'}</td>
                </tr>
              ))}</tbody>
            </Table>
          )}
        </Card.Body>
      </Card>
    </>
  );
}
