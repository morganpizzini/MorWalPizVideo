import { useEffect, useState } from 'react';
import { Link } from 'react-router';
import { useResolvedLoaderData } from '@/router/asyncData';
import type { ReservationEventSummary } from '@morwalpizvideo/models';
import type { ReservationPage } from '@morwalpizvideo/models';
import { getAdminReservationEvents, getPublicAccountErrorMessage } from '@morwalpizvideo/services';
import PageHeader from '@components/PageHeader';

export default function ReservationEventsIndex() {
  const page = useResolvedLoaderData<ReservationPage<ReservationEventSummary>>();
  const [items, setItems] = useState(page.items);
  const [cursor, setCursor] = useState(page.nextCursor);
  const [loading, setLoading] = useState(false);
  const [error, setError] = useState('');
  useEffect(() => {
    setItems(page.items);
    setCursor(page.nextCursor);
  }, [page]);

  const loadMore = async () => {
    if (!cursor) return;
    setLoading(true);
    setError('');
    try {
      const next = await getAdminReservationEvents({ cursor, pageSize: 100 });
      setItems((current) => [...current, ...next.items]);
      setCursor(next.nextCursor);
    } catch (requestError) {
      setError(getPublicAccountErrorMessage(requestError));
    } finally {
      setLoading(false);
    }
  };

  return (
    <>
      <PageHeader title="Event attendance" backLink="/calendarEvents" />
      {error && <p role="alert" className="text-danger">{error}</p>}
      {items.length === 0 ? (
        <p>No reservation events are configured. Open a calendar event to configure attendance.</p>
      ) : (
        <div className="table-responsive">
          <table className="table align-middle">
            <thead>
              <tr>
                <th scope="col">Event</th>
                <th scope="col">Publication</th>
                <th scope="col">Slots</th>
                <th scope="col">Active requests</th>
                <th scope="col">Lifetime requests</th>
                <th scope="col"><span className="visually-hidden">Actions</span></th>
              </tr>
            </thead>
            <tbody>
              {items.map((event) => (
                <tr key={event.id}>
                  <th scope="row">
                    <Link to={`/reservationevents/${encodeURIComponent(event.calendarEventId)}`}>
                      {event.eventTitle}
                    </Link>
                    {event.sourceEventMissing && (
                      <span className="badge text-bg-warning ms-2">Calendar event deleted</span>
                    )}
                  </th>
                  <td>{event.published ? 'Published' : 'Unpublished'}</td>
                  <td>{event.slotCount}</td>
                  <td>{event.activeRequestCount}</td>
                  <td>{event.lifetimeRequestCount}</td>
                  <td className="text-end">
                    <Link
                      className="btn btn-sm btn-outline-primary"
                      to={`/reservationevents/${encodeURIComponent(event.calendarEventId)}`}
                    >
                      Manage
                    </Link>
                  </td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      )}
      {cursor && (
        <button type="button" className="btn btn-outline-secondary" disabled={loading} onClick={() => void loadMore()}>
          {loading ? 'Loading…' : 'Load more events'}
        </button>
      )}
    </>
  );
}
