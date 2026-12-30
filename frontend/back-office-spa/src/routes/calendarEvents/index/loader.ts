import { CalendarEvent } from '@morwalpizvideo/models';
import { get, endpoints, getReservationCalendarEventIds } from '@morwalpizvideo/services';

export default async function loader() {
  const events: CalendarEvent[] = await get(endpoints.CALENDAREVENTS);
  const batches: string[][] = [];
  for (let index = 0; index < events.length; index += 100) {
    batches.push(events.slice(index, index + 100).map(event => event.id));
  }
  const configuredIds = new Set(
    (await Promise.all(batches.map(getReservationCalendarEventIds))).flat()
  );
  return events.map(event => ({
    ...event,
    hasAttendance: configuredIds.has(event.id),
  }));
}
