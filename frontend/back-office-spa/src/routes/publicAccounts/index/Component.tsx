import { useEffect, useRef, useState, type FormEvent } from 'react';
import { Alert, Button, Form, Table } from 'react-bootstrap';
import { Link, useRevalidator, useSearchParams } from 'react-router';
import { ApiResponseError, deletePublicAccount, disablePublicAccount } from '@morwalpizvideo/services';
import type { PublicAccountDirectoryItem } from '@morwalpizvideo/models';
import { useResolvedLoaderData } from '@/router/asyncData';
import { hasPermission, permissions } from '../../../authorization/permissions';
import { useAppStore } from '../../../state/appStore';
import type { PublicAccountsIndexData } from './loader';

type BulkAction = 'disable' | 'delete';

interface BulkOperationState {
  action: BulkAction;
  pending: boolean;
  completed: number;
  total: number;
  succeeded: number;
  errors: string[];
}

export default function PublicAccountsPage() {
  const { page, error } = useResolvedLoaderData<PublicAccountsIndexData>();
  const [searchParams, setSearchParams] = useSearchParams();
  const [search, setSearch] = useState(searchParams.get('search') ?? '');
  const [selectedIds, setSelectedIds] = useState<string[]>([]);
  const [bulkOperation, setBulkOperation] = useState<BulkOperationState>();
  const selectAllRef = useRef<HTMLInputElement>(null);
  const bulkPendingRef = useRef(false);
  const revalidator = useRevalidator();
  const effectivePermissions = useAppStore(state => state.effectivePermissions);
  const canDisable = hasPermission(effectivePermissions, [permissions.publicAccounts.disable]);
  const canDelete = hasPermission(effectivePermissions, [permissions.publicAccounts.delete]);
  const canSelect = canDisable || canDelete;

  useEffect(() => {
    setSelectedIds([]);
  }, [page?.items]);

  const accounts: PublicAccountDirectoryItem[] = page?.items ?? [];
  const selectedCount = accounts.filter(account => selectedIds.includes(account.id)).length;
  const allSelected = accounts.length > 0 && selectedCount === accounts.length;
  const operationPending = bulkOperation?.pending ?? false;

  useEffect(() => {
    if (selectAllRef.current)
      selectAllRef.current.indeterminate = selectedCount > 0 && selectedCount < accounts.length;
  }, [accounts.length, selectedCount]);

  const submitSearch = (event: FormEvent) => {
    event.preventDefault();
    setSelectedIds([]);
    setSearchParams({ ...(search.trim() ? { search: search.trim() } : {}), page: '1' });
  };

  const toggleAll = (checked: boolean) => {
    setSelectedIds(checked ? accounts.map(account => account.id) : []);
  };

  const runBulkOperation = async (action: BulkAction) => {
    if (bulkPendingRef.current) return;
    const selectedAccounts = accounts.filter(account => selectedIds.includes(account.id));
    if (selectedAccounts.length === 0) return;
    const actionable = action === 'disable' ? canDisable : canDelete;
    if (!actionable) return;

    const isConfirmed = window.confirm(action === 'disable'
      ? `Disable ${selectedAccounts.length} selected account${selectedAccounts.length === 1 ? '' : 's'}? Their data will be retained.`
      : `Permanently delete ${selectedAccounts.length} selected account${selectedAccounts.length === 1 ? '' : 's'} and remove linked platform data? Shared contributions will remain anonymous.`);
    if (!isConfirmed) return;

    bulkPendingRef.current = true;
    const result: BulkOperationState = {
      action,
      pending: true,
      completed: 0,
      total: selectedAccounts.length,
      succeeded: 0,
      errors: [],
    };
    setBulkOperation(result);

    for (const account of selectedAccounts) {
      try {
        if (action === 'disable') await disablePublicAccount(account.id);
        else await deletePublicAccount(account.id);
        result.succeeded++;
      } catch (operationError) {
        const notFound = operationError instanceof ApiResponseError && operationError.status === 404;
        result.errors.push(`${account.username}: ${notFound
          ? 'no longer exists; refresh the directory to verify its current state.'
          : action === 'delete'
            ? 'deletion did not complete; check the latest account list before retrying.'
            : 'could not be disabled; check the latest account list before retrying.'}`);
      }
      result.completed++;
      setBulkOperation({ ...result });
    }

    bulkPendingRef.current = false;
    setBulkOperation({ ...result, pending: false });
    setSelectedIds([]);
    revalidator.revalidate();
  };

  return (
    <main>
      <h1 className="h3 mb-3">Public accounts</h1>
      <p className="text-secondary">Shared accounts used across MorWalPiz public portals.</p>
      <Form className="d-flex gap-2 mb-3" role="search" onSubmit={submitSearch}>
        <Form.Label htmlFor="public-account-search" className="visually-hidden">
          Search accounts
        </Form.Label>
        <Form.Control
          id="public-account-search"
          value={search}
          disabled={operationPending}
          onChange={event => setSearch(event.target.value)}
          placeholder="Username or display name"
        />
        <Button type="submit" variant="outline-primary" disabled={operationPending}>
          Search
        </Button>
      </Form>
      {error && (
        <Alert variant="danger" role="alert">
          {error}
        </Alert>
      )}
      {canSelect && accounts.length > 0 && (
        <div className="d-flex flex-wrap align-items-center gap-2 mb-3">
          <span>{selectedCount} of {accounts.length} visible accounts selected</span>
          {canDisable && (
            <Button
              variant="outline-warning"
              disabled={operationPending || selectedCount === 0}
              onClick={() => void runBulkOperation('disable')}
            >
              Disable selected
            </Button>
          )}
          {canDelete && (
            <Button
              variant="outline-danger"
              disabled={operationPending || selectedCount === 0}
              onClick={() => void runBulkOperation('delete')}
            >
              Delete selected permanently
            </Button>
          )}
        </div>
      )}
      {bulkOperation && (
        <div className="mb-3" aria-live="polite">
          {bulkOperation.pending
            ? <p role="status">
                {bulkOperation.action === 'disable' ? 'Disabling' : 'Deleting'} accounts:
                {' '}{bulkOperation.completed} of {bulkOperation.total} complete.
              </p>
            : <p role="status">
                {bulkOperation.succeeded} account{bulkOperation.succeeded === 1 ? '' : 's'}{' '}
                {bulkOperation.action === 'disable' ? 'disabled' : 'deleted'}.
                {bulkOperation.errors.length > 0 ? ` ${bulkOperation.errors.length} failed.` : ''}
              </p>}
          {bulkOperation.errors.length > 0 && (
            <Alert variant="danger" className="mb-0">
              <ul className="mb-0">
                {bulkOperation.errors.map(operationError => <li key={operationError}>{operationError}</li>)}
              </ul>
            </Alert>
          )}
        </div>
      )}
      {!error && !accounts.length ? <p>No public accounts found.</p> : null}
      {accounts.length > 0 ? (
        <>
          <Table responsive hover className="align-middle">
            <thead>
              <tr>
                {canSelect && (
                  <th>
                    <input
                      ref={selectAllRef}
                      className="form-check-input"
                      type="checkbox"
                      aria-label="Select all visible accounts"
                      checked={allSelected}
                      disabled={operationPending}
                      onChange={event => toggleAll(event.target.checked)}
                    />
                  </th>
                )}
                <th>Username</th>
                <th>Name</th>
                <th>Email</th>
                <th>Status</th>
                <th>Registered</th>
                <th />
              </tr>
            </thead>
            <tbody>
              {accounts.map((account: PublicAccountDirectoryItem) => (
                <tr key={account.id}>
                  {canSelect && (
                    <td>
                      <Form.Check
                        type="checkbox"
                        aria-label={`Select account ${account.username}`}
                        checked={selectedIds.includes(account.id)}
                        disabled={operationPending}
                        onChange={event => setSelectedIds(current => event.target.checked
                          ? [...current, account.id]
                          : current.filter(id => id !== account.id))}
                      />
                    </td>
                  )}
                  <td>{account.username}</td>
                  <td>{account.displayName}</td>
                  <td>{account.email || 'Unavailable'}</td>
                  <td>{account.isActive ? 'Active' : 'Inactive'}</td>
                  <td>{new Date(account.createdAt).toLocaleDateString()}</td>
                  <td className="text-end">
                    <Link
                      className={`btn btn-sm btn-outline-primary${operationPending ? ' disabled' : ''}`}
                      to={`/public-accounts/${encodeURIComponent(account.id)}`}
                      aria-disabled={operationPending}
                      tabIndex={operationPending ? -1 : undefined}
                      onClick={event => {
                        if (operationPending) event.preventDefault();
                      }}
                    >
                      Interactions & access
                    </Link>
                  </td>
                </tr>
              ))}
            </tbody>
          </Table>
          <div className="d-flex justify-content-between align-items-center">
            <span>{page.totalCount} accounts</span>
            <div className="d-flex gap-2">
              <Button
                variant="outline-secondary"
                disabled={operationPending || page.page <= 1}
                onClick={() =>
                  setSearchParams({
                    ...Object.fromEntries(searchParams),
                    page: String(page.page - 1),
                  })
                }
              >
                Previous
              </Button>
              <span className="align-self-center">Page {page.page}</span>
              <Button
                variant="outline-secondary"
                disabled={operationPending || page.page * page.pageSize >= page.totalCount}
                onClick={() =>
                  setSearchParams({
                    ...Object.fromEntries(searchParams),
                    page: String(page.page + 1),
                  })
                }
              >
                Next
              </Button>
            </div>
          </div>
        </>
      ) : null}
    </main>
  );
}
