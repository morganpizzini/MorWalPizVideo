import { useEffect, useState } from 'react';
import { Alert, Button, Form, Modal, Table } from 'react-bootstrap';
import { Link, useFetcher, useLocation, useNavigate, useNavigation } from 'react-router';
import type { ActionFunctionArgs, LoaderFunctionArgs } from 'react-router';
import { Send } from 'lucide-react';
import type { EmailHistoryPage, SendTestEmailRequest } from '@morwalpizvideo/models';
import { getEmailHistoryPage, sendTestEmail } from '@morwalpizvideo/services';
import { useResolvedLoaderData } from '@/router/asyncData';

const purposes = ['AccountPasswordReset', 'AccountConfirmation', 'NewsletterConfirmation', 'NewsletterCampaign', 'FormResponse'];
const statuses = ['AcceptedByProvider', 'Failed', 'Unknown'];

interface TestEmailActionResult {
  sent?: boolean;
  error?: string;
}

async function Loader({ request }: LoaderFunctionArgs) {
  const params = new URL(request.url).searchParams;
  const query = new URLSearchParams();
  for (const key of ['page', 'status', 'purpose', 'fromUtc', 'toUtc']) {
    const value = params.get(key);
    if (value) query.set(key, value);
  }
  return getEmailHistoryPage(query);
}

async function Action({ request }: ActionFunctionArgs): Promise<TestEmailActionResult> {
  const form = await request.formData();
  const testEmail: SendTestEmailRequest = {
    recipient: String(form.get('recipient') ?? ''),
    subject: String(form.get('subject') ?? ''),
    content: String(form.get('content') ?? ''),
  };
  try {
    await sendTestEmail(testEmail);
    return { sent: true };
  } catch (error) {
    return { error: error instanceof Error ? error.message : 'The test email could not be sent.' };
  }
}

function Component() {
  const data = useResolvedLoaderData<EmailHistoryPage>();
  const location = useLocation();
  const navigate = useNavigate();
  const navigation = useNavigation();
  const fetcher = useFetcher<TestEmailActionResult>();
  const [showTestEmail, setShowTestEmail] = useState(false);
  const [testEmailResult, setTestEmailResult] = useState<TestEmailActionResult | null>(null);
  const params = new URLSearchParams(location.search);
  const sending = fetcher.state !== 'idle';
  useEffect(() => {
    if (!sending && fetcher.data) setTestEmailResult(fetcher.data);
  }, [fetcher.data, sending]);
  const update = (key: string, value: string) => {
    const next = new URLSearchParams(location.search);
    if (value) next.set(key, value); else next.delete(key);
    if (key !== 'page') next.delete('page');
    navigate(`?${next.toString()}`);
  };
  return <main>
    <div className="d-flex flex-wrap justify-content-between align-items-start gap-2">
      <div>
        <h1 className="h3">Email history</h1>
        <p className="text-secondary">Provider acceptance is not delivery. History is best-effort and may have gaps; records expire after 90 days.</p>
      </div>
      <Button variant="outline-primary" onClick={() => {
        setTestEmailResult(null);
        setShowTestEmail(true);
      }}>
        <Send size={16} aria-hidden="true" className="me-2" />
        Send test email
      </Button>
    </div>
    <div className="d-flex flex-wrap gap-3 mb-3">
      <Form.Group><Form.Label htmlFor="email-status">Status</Form.Label><Form.Select id="email-status" value={params.get('status') ?? ''} onChange={event => update('status', event.target.value)}>
        <option value="">All statuses</option>{statuses.map(value => <option key={value} value={value}>{value === 'AcceptedByProvider' ? 'Accepted by provider' : value}</option>)}
      </Form.Select></Form.Group>
      <Form.Group><Form.Label htmlFor="email-purpose">Purpose</Form.Label><Form.Select id="email-purpose" value={params.get('purpose') ?? ''} onChange={event => update('purpose', event.target.value)}>
        <option value="">All purposes</option>{purposes.map(value => <option key={value} value={value}>{value.replace(/([a-z])([A-Z])/g, '$1 $2')}</option>)}
      </Form.Select></Form.Group>
      <Form.Group><Form.Label htmlFor="email-from">From (UTC)</Form.Label><Form.Control id="email-from" type="date" value={(params.get('fromUtc') ?? '').slice(0, 10)} onChange={event => update('fromUtc', event.target.value ? `${event.target.value}T00:00:00Z` : '')} /></Form.Group>
      <Form.Group><Form.Label htmlFor="email-to">Through (UTC)</Form.Label><Form.Control id="email-to" type="date" value={(params.get('toUtc') ?? '').slice(0, 10)} onChange={event => update('toUtc', event.target.value ? `${event.target.value}T23:59:59.999Z` : '')} /></Form.Group>
    </div>
    {navigation.state !== 'idle' && <p role="status">Loading email history...</p>}
    {data.items.length === 0 ? <Alert variant="light">No email history found for these filters.</Alert> :
      <Table responsive hover><thead><tr><th>Status</th><th>Purpose</th><th>Recipient</th><th>Subject</th><th>Attempted</th><th /></tr></thead>
        <tbody>{data.items.map(item => <tr key={item.id}><td>{item.status === 'AcceptedByProvider' ? 'Accepted by provider' : item.status}</td><td>{item.purpose.replace(/([a-z])([A-Z])/g, '$1 $2')}</td><td>{item.recipient}</td><td>{item.subject}</td><td>{new Date(item.attemptedAtUtc).toLocaleString()}</td><td><Link to={`/email-history/${item.id}`}>View</Link></td></tr>)}</tbody></Table>}
    <nav aria-label="Email history pages" className="d-flex justify-content-between">
      {data.page > 1 ? <button className="btn btn-link" onClick={() => update('page', String(data.page - 1))}>Previous</button> : <span />}
      <span>Page {data.page} of {Math.max(1, Math.ceil(data.total / data.pageSize))}</span>
      {data.page * data.pageSize < data.total ? <button className="btn btn-link" onClick={() => update('page', String(data.page + 1))}>Next</button> : <span />}
    </nav>
    <Modal show={showTestEmail} onHide={() => {
      if (!sending) setShowTestEmail(false);
    }} aria-labelledby="test-email-modal-title">
      <fetcher.Form method="post">
        <Modal.Header closeButton={!sending}>
          <Modal.Title id="test-email-modal-title">Send a test email</Modal.Title>
        </Modal.Header>
        <Modal.Body>
          <p>Send a message through the configured email service. This utility email is not recorded in email history.</p>
          <Form.Group className="mb-3" controlId="test-email-recipient">
            <Form.Label>Recipient</Form.Label>
            <Form.Control name="recipient" type="email" autoComplete="email" maxLength={254} required disabled={sending} />
          </Form.Group>
          <Form.Group className="mb-3" controlId="test-email-subject">
            <Form.Label>Subject</Form.Label>
            <Form.Control name="subject" maxLength={200} required disabled={sending} />
          </Form.Group>
          <Form.Group className="mb-3" controlId="test-email-content">
            <Form.Label>Content</Form.Label>
            <Form.Control as="textarea" name="content" rows={6} maxLength={10000} required disabled={sending} />
          </Form.Group>
          {testEmailResult?.error && <Alert variant="danger" role="alert">{testEmailResult.error}</Alert>}
          {testEmailResult?.sent && <Alert variant="success" role="status">The provider accepted the test email. This does not confirm delivery to the recipient.</Alert>}
        </Modal.Body>
        <Modal.Footer>
          <Button variant="secondary" onClick={() => setShowTestEmail(false)} disabled={sending}>Close</Button>
          <Button type="submit" disabled={sending}>
            {sending ? 'Sending…' : 'Send email'}
          </Button>
        </Modal.Footer>
      </fetcher.Form>
    </Modal>
  </main>;
}

export default { Component, Loader, Action };
