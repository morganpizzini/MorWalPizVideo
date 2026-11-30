import { Alert } from 'react-bootstrap';
import { Link } from 'react-router';
import type { LoaderFunctionArgs } from 'react-router';
import type { EmailHistoryDetail } from '@morwalpizvideo/models';
import { getEmailHistory } from '@morwalpizvideo/services';
import { useResolvedLoaderData } from '@/router/asyncData';

function Loader({ params }: LoaderFunctionArgs) {
  if (!params.id) throw new Response('Email history id is required', { status: 400 });
  return getEmailHistory(params.id);
}

function Component() {
  const item = useResolvedLoaderData<EmailHistoryDetail>();
  return <main>
    <Link to="/email-history">Back to email history</Link>
    <h1 className="h3 mt-3">{item.subject}</h1>
    {item.status === 'Unknown' && <Alert variant="warning">The provider outcome is unknown. This does not mean the message was delivered or failed.</Alert>}
    {item.contentRedacted && <Alert variant="info">Credential links were removed from the archived content.</Alert>}
    {item.contentTruncated && <Alert variant="warning">This archived content was truncated.</Alert>}
    <dl>
      <dt>Status</dt><dd>{item.status === 'AcceptedByProvider' ? 'Accepted by provider (not confirmed delivered)' : item.status}</dd>
      <dt>From</dt><dd>{item.sender}</dd><dt>To</dt><dd>{item.recipient}</dd>
      <dt>Purpose</dt><dd>{item.purpose}</dd><dt>Source</dt><dd>{item.sourceHost}</dd>
      <dt>Attempted</dt><dd>{new Date(item.attemptedAtUtc).toLocaleString()}</dd>
      <dt>Completed</dt><dd>{new Date(item.completedAtUtc).toLocaleString()}</dd>
      <dt>Expires</dt><dd>{new Date(item.expiresAtUtc).toLocaleString()}</dd>
      {item.failureCategory && <><dt>Failure category</dt><dd>{item.failureCategory}</dd></>}
      {item.channelId && <><dt>Channel</dt><dd>{item.channelId}</dd></>}
      {item.workflowId && <><dt>Workflow</dt><dd>{item.workflowId}</dd></>}
      {item.providerMessageId && <><dt>Provider message ID</dt><dd>{item.providerMessageId}</dd></>}
    </dl>
    <h2 className="h5">Archived content ({item.bodyFormat})</h2>
    <pre className="p-3 border rounded" style={{ whiteSpace: 'pre-wrap', overflowWrap: 'anywhere' }}>{item.body}</pre>
  </main>;
}

export default { Component, Loader };
