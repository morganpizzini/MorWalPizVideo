import {
  getPublicReservationEvent,
  getPublicReservationEventBySlug,
} from '@morwalpizvideo/services';
import { redirect, type LoaderFunctionArgs } from 'react-router';

const calendarEventIdPattern = /^[a-f\d]{24}$/i;

export default async function loader({ params, request }: LoaderFunctionArgs) {
  const identifier = params.eventSlugOrId;
  if (!identifier) throw new Response('Event slug is required', { status: 400 });
  if (!calendarEventIdPattern.test(identifier))
    return getPublicReservationEventBySlug(identifier);

  const event = await getPublicReservationEvent(identifier);
  if (event.slug && event.slug !== identifier) {
    const currentUrl = new URL(request.url);
    throw redirect(
      `/reservations/${encodeURIComponent(event.slug)}${currentUrl.search}`,
    );
  }
  return event;
}
