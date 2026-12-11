import { getAdminReservationEvents } from '@morwalpizvideo/services';

export default function loader() {
  return getAdminReservationEvents({ pageSize: 100 });
}
