import { useEffect, useState } from 'react';
import { Alert, Button, Form } from 'react-bootstrap';
import { Link, useFetcher, useNavigate } from 'react-router';
import { useResolvedLoaderData } from '@/router/asyncData';
import type { FeedbackItem, FeedbackStatus } from '@morwalpizvideo/models';

const statuses: FeedbackStatus[] = ['New', 'Reviewing', 'Resolved', 'Dismissed'];

type ActionData = {
  item?: FeedbackItem;
  deleted?: boolean;
  conflict?: boolean;
  error?: string;
};

export default function FeedbackDetailPage() {
  const loadedItem = useResolvedLoaderData<FeedbackItem>();
  const fetcher = useFetcher<ActionData>();
  const navigate = useNavigate();
  const [item, setItem] = useState(loadedItem);
  const [status, setStatus] = useState<FeedbackStatus>(loadedItem.status);
  const pending = fetcher.state !== 'idle';
  const result = fetcher.data;

  useEffect(() => {
    if (result?.item) {
      setItem(result.item);
      setStatus(result.item.status);
    } else if (result?.deleted) {
      navigate('/feedback');
    }
  }, [navigate, result]);

  const submit = (intent: 'save' | 'delete') => {
    if (intent === 'delete' && !window.confirm('Delete this feedback permanently?')) return;
    fetcher.submit(
      { intent, id: item.id, status, expectedRevision: String(item.revision) },
      { method: 'post' },
    );
  };

  const diagnostic = item.diagnostic;
  const reporter = item.source === 'System' ? 'System' : item.reporterUsername ?? 'Anonymous';

  return <main><div className="d-flex justify-content-between align-items-center mb-3"><h1 className="h3">Feedback report</h1><Link to="/feedback">Back to feedback</Link></div>
    {result?.error ? <Alert variant="danger" role="alert">{result.error}{result.conflict ? <Button variant="link" className="p-0 ms-2 align-baseline" onClick={() => navigate('.', { replace: true })}>Reload feedback</Button> : null}</Alert> : null}
    <dl className="row"><dt className="col-sm-3">Reporter</dt><dd className="col-sm-9">{reporter}</dd><dt className="col-sm-3">Page</dt><dd className="col-sm-9 text-break">{item.pagePath}</dd><dt className="col-sm-3">Component</dt><dd className="col-sm-9">{item.componentKey ?? '—'}</dd><dt className="col-sm-3">Description</dt><dd className="col-sm-9" style={{ whiteSpace: 'pre-wrap' }}>{item.description}</dd></dl>
    {diagnostic ? <section className="mb-3" aria-labelledby="feedback-diagnostic-heading">
      <h2 id="feedback-diagnostic-heading" className="h5">System diagnostic</h2>
      <dl className="row">
        <dt className="col-sm-3">Kind</dt><dd className="col-sm-9">{diagnostic.kind}</dd>
        {diagnostic.exceptionType ? <><dt className="col-sm-3">Exception</dt><dd className="col-sm-9">{diagnostic.exceptionType}</dd></> : null}
        {diagnostic.errorCode !== null && diagnostic.errorCode !== undefined
          ? <><dt className="col-sm-3">Mongo error code</dt><dd className="col-sm-9">{diagnostic.errorCode}</dd></> : null}
        {diagnostic.httpMethod || diagnostic.routeTemplate
          ? <><dt className="col-sm-3">Request</dt><dd className="col-sm-9">{[diagnostic.httpMethod, diagnostic.routeTemplate].filter(Boolean).join(' ')}</dd></> : null}
        {diagnostic.indexKey ? <><dt className="col-sm-3">Index key</dt><dd className="col-sm-9">{diagnostic.indexKey}</dd></> : null}
        {diagnostic.indexCollection ? <><dt className="col-sm-3">Collection</dt><dd className="col-sm-9">{diagnostic.indexCollection}</dd></> : null}
        {diagnostic.indexName ? <><dt className="col-sm-3">Index name</dt><dd className="col-sm-9">{diagnostic.indexName}</dd></> : null}
        {diagnostic.indexDefinition ? <><dt className="col-sm-3">Expected definition</dt><dd className="col-sm-9 text-break"><code>{diagnostic.indexDefinition}</code></dd></> : null}
        {diagnostic.phase || diagnostic.outcome
          ? <><dt className="col-sm-3">Index result</dt><dd className="col-sm-9">{[diagnostic.phase, diagnostic.outcome].filter(Boolean).join(' · ')}</dd></> : null}
        {diagnostic.attemptId ? <><dt className="col-sm-3">Attempt</dt><dd className="col-sm-9">{diagnostic.attemptId}</dd></> : null}
        {diagnostic.traceId ? <><dt className="col-sm-3">Trace</dt><dd className="col-sm-9">{diagnostic.traceId}</dd></> : null}
      </dl>
    </section> : null}
    {item.source !== 'System' ? <section className="mb-3" aria-labelledby="feedback-triage-heading">
      <h2 id="feedback-triage-heading" className="h5">Automated triage</h2>
      <p className="mb-1">Status: {item.triage
        ? `${item.triage.state}${item.triage.category ? ` · ${item.triage.category}` : ''}`
        : 'Not processed'}</p>
      {item.triage?.issueUrl ? <a href={item.triage.issueUrl} target="_blank" rel="noopener noreferrer">
        {item.triage.issueNumber ? `GitHub issue #${item.triage.issueNumber}` : 'Open GitHub issue'}
      </a> : null}
    </section> : null}
    <div className="d-flex gap-2 align-items-center"><Form.Select aria-label="Feedback status" value={status} onChange={event => setStatus(event.target.value as FeedbackStatus)} disabled={pending}>{statuses.map(value => <option key={value}>{value}</option>)}</Form.Select><Button onClick={() => submit('save')} disabled={pending}>{pending ? 'Saving…' : 'Save status'}</Button><Button variant="outline-danger" onClick={() => submit('delete')} disabled={pending}>Delete</Button></div>
  </main>;
}
