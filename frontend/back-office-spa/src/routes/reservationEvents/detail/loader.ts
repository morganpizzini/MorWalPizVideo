import {
  getAdminReservationEvent,
  getAdminReservationFormSources,
} from '@morwalpizvideo/services';
import type { LoaderFunctionArgs } from 'react-router';

export default async function loader({ params }: LoaderFunctionArgs) {
  if (!params.id) throw new Response('Calendar event id is required', { status: 400 });
  const [reservationEvent, formSources] = await Promise.all([
    getAdminReservationEvent(params.id),
    getAdminReservationFormSources(),
  ]);
  return { reservationEvent, formSources };
}
