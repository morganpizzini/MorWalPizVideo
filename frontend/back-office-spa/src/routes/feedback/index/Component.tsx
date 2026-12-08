import { useEffect, useState } from 'react';
import { Alert, Badge, Button, Form, Table } from 'react-bootstrap';
import { Link, useLocation, useNavigate, useNavigation, useRevalidator } from 'react-router';
import { useResolvedLoaderData } from '@/router/asyncData';
import { ApiResponseError, updateFeedbackStatus } from '@morwalpizvideo/services';
import type { FeedbackItem, FeedbackPage, FeedbackStatus } from '@morwalpizvideo/models';
import { hasPermission, permissions } from '../../../authorization/permissions';
import { useAppStore } from '../../../state/appStore';

const statuses: FeedbackStatus[] = ['New', 'Reviewing', 'Resolved', 'Dismissed'];

interface StatusUpdateState {
  pending: boolean;
  error?: string;
  conflict?: boolean;
}

export default function FeedbackPageView() {
  const page = useResolvedLoaderData<FeedbackPage>();
  const [items, setItems] = useState(page.items ?? []);
  const [statusDrafts, setStatusDrafts] = useState<Record<string, FeedbackStatus>>({});
  const [updates, setUpdates] = useState<Record<string, StatusUpdateState>>({});
  const effectivePermissions = useAppStore(state => state.effectivePermissions);
  const canManageFeedback = hasPermission(effectivePermissions, [permissions.feedback.manage]);
  const location = useLocation();
  const navigate = useNavigate();
  const navigation = useNavigation();
  const revalidator = useRevalidator();
  useEffect(() => {
    setItems(page.items ?? []);
    setStatusDrafts({});
    setUpdates({});
  }, [page.items]);

  const params = new URLSearchParams(location.search);
  const status = params.get('status') ?? '';
  const application = params.get('application') ?? '';
  const pending = navigation.state !== 'idle' || revalidator.state !== 'idle';
  const updateQuery = (key: string, value: string) => {
    const next = new URLSearchParams(location.search);
    if (value) next.set(key, value); else next.delete(key);
    if (key !== 'page') next.delete('page');
    navigate(`?${next.toString()}`);
  };

  const saveStatus = async (item: FeedbackItem) => {
    const nextStatus = statusDrafts[item.id] ?? item.status;
    if (nextStatus === item.status) return;

    setUpdates(current => ({ ...current, [item.id]: { pending: true } }));
    try {
      const updatedItem = await updateFeedbackStatus(item.id, {
        status: nextStatus,
        expectedRevision: item.revision,
      });
      setItems(current => current.map(currentItem => currentItem.id === item.id ? updatedItem : currentItem));
      setStatusDrafts(current => {
        const next = { ...current };
        delete next[item.id];
        return next;
      });
      setUpdates(current => {
        const next = { ...current };
        delete next[item.id];
        return next;
      });
    } catch (error) {
      const conflict = error instanceof ApiResponseError && error.status === 409;
      setUpdates(current => ({
        ...current,
        [item.id]: {
          pending: false,
          conflict,
          error: conflict
            ? 'This feedback changed since it was loaded. Reload the latest status before trying again.'
            : 'The status could not be updated. Check your connection and try again.',
        },
      }));
      if (conflict) revalidator.revalidate();
    }
  };

  return <main>
    <div className="d-flex justify-content-between align-items-center mb-3">
      <div><h1 className="h3 mb-1">Feedback</h1><p className="text-secondary mb-0">Global reports from the public applications.</p></div>
      <div className="d-flex gap-2">
        <Form.Select aria-label="Filter by application" value={application} onChange={event => updateQuery('application', event.target.value)}>
          <option value="">All applications</option><option value="Workshop">Workshop</option><option value="System">System diagnostics</option>
        </Form.Select>
        <Form.Select aria-label="Filter by status" value={status} onChange={event => updateQuery('status', event.target.value)}>
          <option value="">All statuses</option>{statuses.map(value => <option key={value} value={value}>{value}</option>)}
        </Form.Select>
      </div>
    </div>
    {pending ? <p role="status">Loading feedback...</p> : null}
    {!pending && items.length === 0 ? <p>No feedback found.</p> :
      <Table responsive hover className="align-middle"><thead><tr><th>Status</th><th>Description</th><th>Reporter</th><th>Application</th><th>Received</th><th /></tr></thead>
        <tbody>{items.map(item => {
          const update = updates[item.id];
          const rowClass = item.status === 'New' ? 'table-primary' : item.status === 'Resolved' ? 'table-success' : undefined;
          const statusClass = item.status === 'New'
            ? 'text-primary-emphasis bg-primary-subtle'
            : item.status === 'Resolved'
              ? 'text-success-emphasis bg-success-subtle'
              : 'text-body bg-light';

          return <tr key={item.id} className={rowClass}>
            <td>
              <span className={`badge ${statusClass}`}>{item.status}</span>
              {canManageFeedback ? <div className="d-flex gap-2 mt-2">
                <Form.Select
                  aria-label={`Status for feedback ${item.id}`}
                  value={statusDrafts[item.id] ?? item.status}
                  disabled={update?.pending}
                  onChange={event => setStatusDrafts(current => ({
                    ...current,
                    [item.id]: event.target.value as FeedbackStatus,
                  }))}
                >
                  {statuses.map(value => <option key={value} value={value}>{value}</option>)}
                </Form.Select>
                <Button
                  size="sm"
                  variant="outline-primary"
                  disabled={update?.pending || (statusDrafts[item.id] ?? item.status) === item.status}
                  onClick={() => void saveStatus(item)}
                  aria-label={`Update status for feedback ${item.id}`}
                >
                  {update?.pending ? 'Saving…' : 'Update'}
                </Button>
              </div> : null}
              {update?.error ? <div className="mt-2" role="alert">
                <span>{update.error}</span>
                {update.conflict ? <Button
                  variant="link"
                  className="p-0 ms-2"
                  onClick={() => revalidator.revalidate()}
                >Reload</Button> : null}
              </div> : null}
            </td>
            <td>
              {item.source === 'System' ? <Badge bg="secondary" className="me-2">System</Badge> : null}
              {item.description.slice(0, 120)}
            </td>
            <td>{item.source === 'System' ? 'System' : item.reporterUsername ?? 'Anonymous'}</td>
            <td>{item.application}</td>
            <td>{new Date(item.createdAtUtc).toLocaleString()}</td>
            <td><Link className="btn btn-sm btn-outline-primary" to={`/feedback/${item.id}`}>Open</Link></td>
          </tr>;
        })}</tbody>
      </Table>}
    <nav aria-label="Feedback pages" className="d-flex justify-content-between">
      {page.page > 1 ? <button className="btn btn-link" onClick={() => updateQuery('page', String(page.page - 1))}>Previous</button> : <span />}
      <span className="text-secondary">Page {page.page} of {Math.max(1, Math.ceil(page.total / page.pageSize))}</span>
      {page.page * page.pageSize < page.total ? <button className="btn btn-link" onClick={() => updateQuery('page', String(page.page + 1))}>Next</button> : <span />}
    </nav>
    {!pending && <Alert variant="light" className="mt-3"><button className="btn btn-sm btn-outline-secondary" onClick={() => revalidator.revalidate()}>Retry latest results</button></Alert>}
  </main>;
}
