import { useEffect, useRef, useState } from 'react';
import { Alert, Badge, Button, Form, Table } from 'react-bootstrap';
import { Link, useLocation, useNavigate, useNavigation, useRevalidator } from 'react-router';
import { useResolvedLoaderData } from '@/router/asyncData';
import { ApiResponseError, deleteFeedback, updateFeedbackStatus } from '@morwalpizvideo/services';
import type { FeedbackItem, FeedbackPage, FeedbackStatus } from '@morwalpizvideo/models';
import { hasPermission, permissions } from '../../../authorization/permissions';
import { useAppStore } from '../../../state/appStore';

const statuses: FeedbackStatus[] = ['New', 'Reviewing', 'Resolved', 'Dismissed'];

interface StatusUpdateState {
  pending: boolean;
  error?: string;
  conflict?: boolean;
}

interface BulkOperationState {
  action: 'status' | 'delete';
  pending: boolean;
  completed: number;
  total: number;
  succeeded: number;
  unchanged: number;
  errors: string[];
}

export default function FeedbackPageView() {
  const page = useResolvedLoaderData<FeedbackPage>();
  const [items, setItems] = useState(page.items ?? []);
  const [statusDrafts, setStatusDrafts] = useState<Record<string, FeedbackStatus>>({});
  const [updates, setUpdates] = useState<Record<string, StatusUpdateState>>({});
  const [selectedIds, setSelectedIds] = useState<string[]>([]);
  const [bulkStatus, setBulkStatus] = useState<FeedbackStatus>('Reviewing');
  const [bulkOperation, setBulkOperation] = useState<BulkOperationState>();
  const selectAllRef = useRef<HTMLInputElement>(null);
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
    setSelectedIds([]);
  }, [page.items]);

  const params = new URLSearchParams(location.search);
  const status = params.get('status') ?? '';
  const application = params.get('application') ?? '';
  const pending = navigation.state !== 'idle' || revalidator.state !== 'idle';
  const bulkPending = bulkOperation?.pending ?? false;
  const interactionPending = pending || bulkPending;
  const selectedCount = items.filter(item => selectedIds.includes(item.id)).length;
  const allSelected = items.length > 0 && selectedCount === items.length;
  const pageSizes = [10, 20, 50];
  useEffect(() => {
    if (selectAllRef.current)
      selectAllRef.current.indeterminate = selectedCount > 0 && selectedCount < items.length;
  }, [items.length, selectedCount]);

  useEffect(() => {
    const lastPage = Math.max(1, Math.ceil(page.total / page.pageSize));
    if (page.page <= lastPage || interactionPending) return;
    const next = new URLSearchParams(location.search);
    next.set('page', String(lastPage));
    navigate(`?${next.toString()}`, { replace: true });
  }, [interactionPending, location.search, navigate, page.page, page.pageSize, page.total]);

  const updateQuery = (key: string, value: string) => {
    const next = new URLSearchParams(location.search);
    if (value) next.set(key, value); else next.delete(key);
    if (key !== 'page') next.delete('page');
    setSelectedIds([]);
    setBulkOperation(undefined);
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

  const toggleAll = (checked: boolean) => {
    setSelectedIds(checked ? items.map(item => item.id) : []);
  };

  const runBulkOperation = async (action: 'status' | 'delete') => {
    const selectedItems = items.filter(item => selectedIds.includes(item.id));
    if (selectedItems.length === 0) return;
    if (action === 'delete' &&
      !window.confirm(`Permanently delete ${selectedItems.length} selected feedback item${selectedItems.length === 1 ? '' : 's'}?`))
      return;

    const result: BulkOperationState = {
      action,
      pending: true,
      completed: 0,
      total: selectedItems.length,
      succeeded: 0,
      unchanged: 0,
      errors: [],
    };
    setBulkOperation(result);

    for (const item of selectedItems) {
      try {
        if (action === 'status') {
          if (item.status === bulkStatus) {
            result.unchanged++;
          } else {
            await updateFeedbackStatus(item.id, {
              status: bulkStatus,
              expectedRevision: item.revision,
            });
            result.succeeded++;
          }
        } else {
          await deleteFeedback(item.id);
          result.succeeded++;
        }
      } catch (error) {
        const conflict = error instanceof ApiResponseError && error.status === 409;
        const missing = error instanceof ApiResponseError && error.status === 404;
        result.errors.push(`Feedback ${item.id}: ${conflict
          ? 'changed since it was loaded; reload before trying again.'
          : missing
            ? 'was already removed.'
            : action === 'delete'
              ? 'could not be deleted; check the latest list before trying again.'
              : 'status could not be updated; check the latest list before trying again.'}`);
      }
      result.completed++;
      setBulkOperation({ ...result });
    }

    setBulkOperation({ ...result, pending: false });
    setSelectedIds([]);
    revalidator.revalidate();
  };

  return <main>
    <div className="d-flex justify-content-between align-items-center mb-3">
      <div><h1 className="h3 mb-1">Feedback</h1><p className="text-secondary mb-0">Global reports from the public applications.</p></div>
      <div className="d-flex gap-2">
        <Form.Select aria-label="Filter by application" value={application} disabled={interactionPending} onChange={event => updateQuery('application', event.target.value)}>
          <option value="">All applications</option><option value="Workshop">Workshop</option><option value="System">System diagnostics</option>
        </Form.Select>
        <Form.Select aria-label="Filter by status" value={status} disabled={interactionPending} onChange={event => updateQuery('status', event.target.value)}>
          <option value="">All statuses</option>{statuses.map(value => <option key={value} value={value}>{value}</option>)}
        </Form.Select>
      </div>
    </div>
    {pending ? <p role="status">Loading feedback...</p> : null}
    {canManageFeedback && items.length > 0 ? <div className="d-flex flex-wrap align-items-center gap-2 mb-3">
      <span>{selectedCount} selected</span>
      <Form.Select
        aria-label="Bulk feedback status"
        className="w-auto"
        value={bulkStatus}
        disabled={interactionPending}
        onChange={event => setBulkStatus(event.target.value as FeedbackStatus)}
      >
        {statuses.map(value => <option key={value} value={value}>{value}</option>)}
      </Form.Select>
      <Button
        variant="outline-primary"
        disabled={interactionPending || selectedCount === 0}
        onClick={() => void runBulkOperation('status')}
      >Apply status</Button>
      <Button
        variant="outline-danger"
        disabled={interactionPending || selectedCount === 0}
        onClick={() => void runBulkOperation('delete')}
      >Delete selected</Button>
    </div> : null}
    {bulkOperation ? <div className="mb-3" aria-live="polite">
      {bulkOperation.pending
        ? <p role="status">{bulkOperation.action === 'status' ? 'Updating' : 'Deleting'} feedback: {bulkOperation.completed} of {bulkOperation.total} complete.</p>
        : <p role="status">{bulkOperation.action === 'status'
          ? `${bulkOperation.succeeded} feedback item${bulkOperation.succeeded === 1 ? '' : 's'} updated; ${bulkOperation.unchanged} unchanged.`
          : `${bulkOperation.succeeded} feedback item${bulkOperation.succeeded === 1 ? '' : 's'} deleted.`}
          {bulkOperation.errors.length > 0 ? ` ${bulkOperation.errors.length} failed.` : ''}</p>}
      {bulkOperation.errors.length > 0 ? <Alert variant="danger" className="mb-0">
        <ul className="mb-0">{bulkOperation.errors.map(error => <li key={error}>{error}</li>)}</ul>
      </Alert> : null}
    </div> : null}
    {!pending && items.length === 0 ? <p>No feedback found.</p> :
      <Table responsive hover className="align-middle"><thead><tr>
        {canManageFeedback ? <th><input
          ref={selectAllRef}
          className="form-check-input"
          type="checkbox"
          aria-label="Select all feedback on this page"
          checked={allSelected}
          disabled={interactionPending}
          onChange={event => toggleAll(event.target.checked)}
        /></th> : null}
        <th>Status</th><th>Description</th><th>Reporter</th><th>Application</th><th>Received</th><th />
      </tr></thead>
        <tbody>{items.map(item => {
          const update = updates[item.id];
          const rowClass = item.status === 'New' ? 'table-primary' : item.status === 'Resolved' ? 'table-success' : undefined;
          const statusClass = item.status === 'New'
            ? 'text-primary-emphasis bg-primary-subtle'
            : item.status === 'Resolved'
              ? 'text-success-emphasis bg-success-subtle'
              : 'text-body bg-light';

          return <tr key={item.id} className={rowClass}>
            {canManageFeedback ? <td><Form.Check
              type="checkbox"
              aria-label={`Select feedback ${item.id}`}
              checked={selectedIds.includes(item.id)}
              disabled={interactionPending}
              onChange={event => setSelectedIds(current => event.target.checked
                ? [...current, item.id]
                : current.filter(id => id !== item.id))}
            /></td> : null}
            <td>
              <span className={`badge ${statusClass}`}>{item.status}</span>
              {canManageFeedback ? <div className="d-flex gap-2 mt-2">
                <Form.Select
                  aria-label={`Status for feedback ${item.id}`}
                  value={statusDrafts[item.id] ?? item.status}
                  disabled={interactionPending || update?.pending}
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
                  disabled={interactionPending || update?.pending || (statusDrafts[item.id] ?? item.status) === item.status}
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
            <td><Link
              className={`btn btn-sm btn-outline-primary${interactionPending ? ' disabled' : ''}`}
              to={`/feedback/${item.id}`}
              aria-disabled={interactionPending}
              tabIndex={interactionPending ? -1 : undefined}
              onClick={event => {
                if (interactionPending) event.preventDefault();
              }}
            >Open</Link></td>
          </tr>;
        })}</tbody>
      </Table>}
    <nav aria-label="Feedback pages" className="d-flex justify-content-between">
      {page.page > 1 ? <button className="btn btn-link" disabled={interactionPending} onClick={() => updateQuery('page', String(page.page - 1))}>Previous</button> : <span />}
      <div className="d-flex align-items-center gap-2">
        <span className="text-secondary">Page {page.page} of {Math.max(1, Math.ceil(page.total / page.pageSize))}</span>
        <Form.Select
          aria-label="Items per page"
          className="w-auto"
          value={page.pageSize}
          disabled={interactionPending}
          onChange={event => updateQuery('pageSize', event.target.value)}
        >
          {!pageSizes.includes(page.pageSize) ? <option value={page.pageSize}>{page.pageSize}</option> : null}
          {pageSizes.map(value => <option key={value} value={value}>{value} per page</option>)}
        </Form.Select>
      </div>
      {page.page * page.pageSize < page.total ? <button className="btn btn-link" disabled={interactionPending} onClick={() => updateQuery('page', String(page.page + 1))}>Next</button> : <span />}
    </nav>
    {!interactionPending && <Alert variant="light" className="mt-3"><button className="btn btn-sm btn-outline-secondary" onClick={() => revalidator.revalidate()}>Retry latest results</button></Alert>}
  </main>;
}
