import { getPublicReservationEvent } from '@morwalpizvideo/services';
import type { LoaderFunctionArgs } from 'react-router';

export default function loader({ params }: LoaderFunctionArgs) {
  if (!params.eventId) throw new Response('Event id is required', { status: 400 });
  return getPublicReservationEvent(params.eventId);
}
