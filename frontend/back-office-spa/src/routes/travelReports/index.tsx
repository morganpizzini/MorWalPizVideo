import { useEffect, useState } from 'react';
import { Card, Table, Alert, Spinner } from 'react-bootstrap';
import PageHeader from '../../components/PageHeader';

interface TravelReport {
  id: string;
  targetKind: string;
  targetId: string;
  reason: string;
  createdAt: string;
  reviewStatus: string;
  revision: number;
}

export default function TravelReports() {
  const [items, setItems] = useState<TravelReport[]>([]);
  const [error, setError] = useState('');
  const [loading, setLoading] = useState(true);
  useEffect(() => {
    void fetch('/api/v1/travel-reports?page=1&pageSize=20', { credentials: 'include', cache: 'no-store' })
      .then(async response => {
        if (!response.ok) throw new Error('Reports could not be loaded.');
        const data = await response.json();
        setItems(data.items ?? []);
      })
      .catch(requestError => setError(requestError instanceof Error ? requestError.message : 'Reports could not be loaded.'))
      .finally(() => setLoading(false));
  }, []);
  return (
    <>
      <PageHeader title="Shooter Booking reports" />
      <Card>
        <Card.Body>
          {loading && <Spinner size="sm" aria-label="Loading reports" />}
          {error && <Alert variant="danger">{error}</Alert>}
          {!loading && !error && items.length === 0 && <p>No reported Shooter Booking content.</p>}
          {items.length > 0 && (
            <Table responsive hover>
              <thead><tr><th>Target</th><th>Reason</th><th>Received</th><th>Status</th></tr></thead>
              <tbody>{items.map(item => (
                <tr key={item.id}>
                  <td>{item.targetKind}: {item.targetId}</td>
                  <td>{item.reason}</td>
                  <td>{new Date(item.createdAt).toLocaleString()}</td>
                  <td>{item.reviewStatus}</td>
                </tr>
              ))}</tbody>
            </Table>
          )}
        </Card.Body>
      </Card>
    </>
  );
}
