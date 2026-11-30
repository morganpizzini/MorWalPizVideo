import { Alert, Form, Table } from 'react-bootstrap';
import { Link, useLocation, useNavigate, useNavigation } from 'react-router';
import type { LoaderFunctionArgs } from 'react-router';
import type { EmailHistoryPage } from '@morwalpizvideo/models';
import { getEmailHistoryPage } from '@morwalpizvideo/services';
import { useResolvedLoaderData } from '@/router/asyncData';

const purposes = ['AccountPasswordReset', 'AccountConfirmation', 'NewsletterConfirmation', 'NewsletterCampaign', 'FormResponse'];
const statuses = ['AcceptedByProvider', 'Failed', 'Unknown'];

async function Loader({ request }: LoaderFunctionArgs) {
  const params = new URL(request.url).searchParams;
  const query = new URLSearchParams();
  for (const key of ['page', 'status', 'purpose', 'fromUtc', 'toUtc']) {
    const value = params.get(key);
    if (value) query.set(key, value);
  }
  return getEmailHistoryPage(query);
}

function Component() {
  const data = useResolvedLoaderData<EmailHistoryPage>();
  const location = useLocation();
  const navigate = useNavigate();
  const navigation = useNavigation();
  const params = new URLSearchParams(location.search);
  const update = (key: string, value: string) => {
    const next = new URLSearchParams(location.search);
    if (value) next.set(key, value); else next.delete(key);
    if (key !== 'page') next.delete('page');
    navigate(`?${next.toString()}`);
  };
  return <main>
    <h1 className="h3">Email history</h1>
    <p className="text-secondary">Provider acceptance is not delivery. History is best-effort and may have gaps; records expire after 90 days.</p>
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
  </main>;
}

export default { Component, Loader };
