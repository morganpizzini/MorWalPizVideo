export type Account = {
  id: string;
  username: string;
  firstName: string;
  lastName: string;
  status: number;
  isAdmin: boolean;
  forcePasswordChange: boolean;
};
export type AdminUser = Account & { creationDateTime: string };
export type Bay = {
  id: string;
  creationDateTime: string;
  code: string;
  description: string;
  mechanisms: { type: string; quantity: number }[];
  targets: number;
  partitions: number;
  plates: number;
  pepper: number;
  height: number | null;
  width: number | null;
  status: number;
  reservedUntilUtc: string | null;
  whitelistUserIds: string[];
};
export type FriendBooking = { bayId: string; username: string; status: number };
export type Friend = {
  id: string;
  username: string;
  firstName: string;
  lastName: string;
};
export type FriendRequest = Friend & { createdUtc: string };
export type FriendRequestLists = {
  incoming: FriendRequest[];
  outgoing: FriendRequest[];
};
export type MechanismType = { id: string; name: string };
export type Availability = {
  localDate: string;
  periodKey: string;
  startUtc: string;
  endUtc: string;
  bays: Bay[];
  friendBookings?: FriendBooking[];
};
export type Session = { periodKey: string; startUtc: string; endUtc: string };
export type Sessions = {
  localDate: string;
  timeZone: string;
  sessions: Session[];
};
export type RangeConfig = {
  id: string;
  creationDateTime: string;
  name: string;
  timeZone: string;
  sessionMode: 0 | 1 | 2 | 3;
  openingDays: number[];
  morningStart: string;
  morningEnd: string;
  afternoonStart: string;
  afternoonEnd: string;
  hourlyMinutes: number;
  continuousStart: string | null;
  continuousEnd: string | null;
  reservedReleaseDaysBefore: number;
};
export type Closure = {
  id: string;
  creationDateTime: string;
  localDate: string;
  bayId: string | null;
  isClosed: boolean;
  reason: string;
};
export type Booking = Session & {
  id: string;
  creationDateTime: string;
  userId: string;
  bayId: string;
  localDate: string;
  request: string;
  status: number;
  canCancel?: boolean;
  cancellationMessage?: string | null;
  isNoShow?: boolean;
  noShowDate?: string | null;
  bayCode?: string;
  cardCoverage?: "card-paid" | "card-unpaid" | "uncovered" | "no-show-not-counted" | "unknown";
};
export type PunchCard = {
  id: string;
  userId: string;
  entrances: number;
  remaining: number;
  isPaid: boolean;
  issuedUtc: string;
};
export type CardRequest = {
  id: string;
  userId: string;
  entrances: number;
  status: 0 | 1 | 2;
  creationDateTime: string;
};
export type CardProfile = { sizes: number[]; cards: PunchCard[]; requests: CardRequest[]; timeZone: string };
export type CardUsage = {
  bookingId: string;
  localDate: string;
  startUtc: string;
  endUtc: string;
  bayCode: string;
  status: number;
};
export type CardUsagePage = { items: CardUsage[]; page: number; pageSize: number; totalCount: number };
export type NoShowRule = {
  id: string;
  occurrenceThreshold: number;
  windowDays: number;
  label: string;
};
export type BookingPolicy = {
  revision: number;
  minimumCancellationDays: number;
  noShowRules: NoShowRule[];
};
export type BookingPage = {
  items: Booking[];
  page: number;
  pageSize: number;
  totalCount: number;
};
export type NoShowRuleAlert = {
  ruleId: string;
  label: string;
  count: number;
  threshold: number;
  windowDays: number;
};
export type NoShowAlert = { userId: string; rules: NoShowRuleAlert[] };
export type Message = {
  authorUserId: string;
  fromAdmin: boolean;
  text: string;
  createdUtc: string;
};
export type MessageThread = {
  id: string;
  creationDateTime: string;
  userId: string;
  subject: string;
  status?: number;
  messages?: Message[] | null;
};
export type MessageStatusDecision = 1 | 2 | 3;
export type BookingRequest = {
  bayId: string;
  localDate: string;
  periodKey: string;
  request: string;
  expectedStartUtc?: string;
  expectedEndUtc?: string;
};
const prefix = "/api/shooting-range";
const apiBaseUrl =
  typeof window !== "undefined"
    ? (window.ENV?.API_BASE_URL ?? import.meta.env.VITE_API_BASE_URL ?? "")
    : (import.meta.env.VITE_API_BASE_URL ?? "");
function tenantSlug(): string {
  const configured = typeof window !== "undefined"
    ? window.ENV?.SHOOTING_RANGE ?? import.meta.env.VITE_SHOOTING_RANGE
    : process.env.SHOOTING_RANGE ?? import.meta.env.VITE_SHOOTING_RANGE;
  if (!configured || !/^[a-z0-9](?:[a-z0-9-]{1,62}[a-z0-9])$/.test(configured))
    throw new Error("Shooting Range tenant is missing or invalid.");
  return configured;
}
function apiUrl(path: string) {
  return apiBaseUrl ? new URL(path, apiBaseUrl).toString() : path;
}

export class ApiError extends Error {
  constructor(
    public readonly status: number,
    message: string,
  ) {
    super(message);
  }
}

async function request<T>(path: string, init: RequestInit = {}): Promise<T> {
  const headers = new Headers(init.headers);
  headers.set("Content-Type", "application/json");
  headers.set("X-Shooting-Range", tenantSlug());
  if (init.method && init.method !== "GET") {
    headers.set("X-CSRF-TOKEN", await getCsrf());
  }
  const response = await fetch(apiUrl(path), {
    ...init,
    credentials: "include",
    headers,
  });
  if (!response.ok) {
    if (
      response.status === 401 &&
      typeof window !== "undefined" &&
      !path.includes("/auth/")
    )
      window.dispatchEvent(new Event("range-session-expired"));
    const body = await response.json().catch(() => ({}));
    throw new ApiError(
      response.status,
      body.message ?? body.title ?? `HTTP ${response.status}`,
    );
  }
  return response.status === 204 ? (undefined as T) : response.json();
}

export async function getCsrf(): Promise<string> {
  return (await request<{ token: string }>(`${prefix}/csrf`)).token;
}
export async function login(body: {
  username: string;
  password: string;
}): Promise<Account> {
  const account = await request<Account>(`${prefix}/auth/login`, {
    method: "POST",
    body: JSON.stringify(body),
  });
  await getCsrf();
  return account;
}
export async function changePassword(body: {
  currentPassword: string;
  newPassword: string;
}): Promise<void> {
  await request<void>(`${prefix}/auth/password`, {
    method: "POST",
    body: JSON.stringify(body),
  });
  await getCsrf();
}
export const getSession = (signal?: AbortSignal) =>
  request<Account>(`${prefix}/auth/session`, { signal });
export const logout = () =>
  request<void>(`${prefix}/auth/logout`, { method: "POST" });
export const sessions = (date: string, signal?: AbortSignal) =>
  request<Sessions>(`${prefix}/sessions?date=${encodeURIComponent(date)}`, {
    signal,
  });
export const getConfig = (signal?: AbortSignal) =>
  request<RangeConfig>(`${prefix}/config`, { signal });
export const availability = (
  date: string,
  period: string,
  signal?: AbortSignal,
) =>
  request<Availability>(
    `${prefix}/availability?date=${encodeURIComponent(date)}&period=${encodeURIComponent(period)}`,
    { signal },
  );
export const book = (body: BookingRequest) =>
  request<Booking>(`${prefix}/bookings`, {
    method: "POST",
    body: JSON.stringify(body),
  });
export const createAdminBooking = (body: BookingRequest & { userId: string }) =>
  request<void>(`${prefix}/admin/bookings`, {
    method: "POST",
    body: JSON.stringify(body),
  });
export const friends = (signal?: AbortSignal) =>
  request<Friend[]>(`${prefix}/friends`, { signal });
export const friendRequests = (signal?: AbortSignal) =>
  request<FriendRequestLists>(`${prefix}/friend-requests`, { signal });
export const sendFriendRequest = (username: string) =>
  request<void>(`${prefix}/friend-requests`, {
    method: "POST",
    body: JSON.stringify({ username }),
  });
export const acceptFriendRequest = (requestId: string) =>
  request<void>(`${prefix}/friend-requests/${encodeURIComponent(requestId)}/accept`, {
    method: "POST",
  });
export const declineFriendRequest = (requestId: string) =>
  request<void>(`${prefix}/friend-requests/${encodeURIComponent(requestId)}/decline`, {
    method: "POST",
  });
export const cancelFriendRequest = (requestId: string) =>
  request<void>(`${prefix}/friend-requests/${encodeURIComponent(requestId)}`, {
    method: "DELETE",
  });
export const removeFriend = (userId: string) =>
  request<void>(`${prefix}/friends/${encodeURIComponent(userId)}`, {
    method: "DELETE",
  });
export const myBookings = (signal?: AbortSignal) =>
  request<Booking[]>(`${prefix}/bookings/mine`, { signal });
export const myCards = (signal?: AbortSignal) => request<CardProfile>(`${prefix}/cards/mine`, { signal });
export const cardUsage = (id: string, page: number, signal?: AbortSignal) =>
  request<CardUsagePage>(`${prefix}/cards/${encodeURIComponent(id)}/usage?page=${page}&pageSize=25`, { signal });
export const requestCard = (entrances: number) =>
  request<void>(`${prefix}/card-requests`, { method: "POST", body: JSON.stringify({ entrances }) });
export const adminCardSizes = (signal?: AbortSignal) => request<number[]>(`${prefix}/admin/card-sizes`, { signal });
export const saveCardSizes = (sizes: number[]) =>
  request<number[]>(`${prefix}/admin/card-sizes`, { method: "PUT", body: JSON.stringify({ sizes }) });
export const adminUserCards = (id: string, signal?: AbortSignal) =>
  request<CardProfile>(`${prefix}/admin/users/${encodeURIComponent(id)}/cards`, { signal });
export const adminCardRequests = (signal?: AbortSignal) =>
  request<CardRequest[]>(`${prefix}/admin/card-requests`, { signal });
export const decideCardRequest = (id: string, approved: boolean, isPaid: boolean | null) =>
  request<void>(`${prefix}/admin/card-requests/${encodeURIComponent(id)}/decision`, {
    method: "POST", body: JSON.stringify({ approved, isPaid }),
  });
export const assignCard = (userId: string, entrances: number, isPaid: boolean) =>
  request<void>(`${prefix}/admin/cards`, { method: "POST", body: JSON.stringify({ userId, entrances, isPaid }) });
export const setCardPaid = (id: string, isPaid: boolean) =>
  request<void>(`${prefix}/admin/cards/${encodeURIComponent(id)}/paid`, { method: "POST", body: JSON.stringify({ isPaid }) });
export const cancelBooking = (id: string) =>
  request<void>(`${prefix}/bookings/${encodeURIComponent(id)}/cancel`, {
    method: "POST",
  });
export const adminCancelBooking = (
  id: string,
  body: {
    policyRevision: number;
    recordNoShow: boolean | null;
    confirmExistingNoShowRemoval: boolean;
    expectedIsNoShow: boolean;
    expectedNoShowDate: string | null;
    countCardEntrance?: boolean | null;
  },
) =>
  request<void>(`${prefix}/admin/bookings/${encodeURIComponent(id)}/cancel`, {
    method: "POST",
    body: JSON.stringify(body),
  });
export const setBookingAttendance = (id: string, isNoShow: boolean, countCardEntrance?: boolean | null) =>
  request<void>(`${prefix}/admin/bookings/${encodeURIComponent(id)}/attendance`, {
    method: "POST",
    body: JSON.stringify({ isNoShow, countCardEntrance }),
  });
export const messages = (signal?: AbortSignal) =>
  request<MessageThread[]>(`${prefix}/messages`, { signal });
export const openMessage = (body: { subject: string; text: string }) =>
  request<MessageThread>(`${prefix}/messages`, { method: "POST", body: JSON.stringify(body) });
export const decideMessageStatus = (id: string, status: MessageStatusDecision) =>
  request<MessageThread>(`${prefix}/admin/messages/${encodeURIComponent(id)}/status`, {
    method: "POST",
    body: JSON.stringify({ status }),
  });
export const adminUsers = (signal?: AbortSignal) =>
  request<AdminUser[]>(`${prefix}/admin/users`, { signal });
export const adminConfig = (signal?: AbortSignal) =>
  request<RangeConfig>(`${prefix}/admin/config`, { signal });
export const adminBookingPolicy = (signal?: AbortSignal) =>
  request<BookingPolicy>(`${prefix}/admin/booking-policy`, { signal });
export const saveBookingPolicy = (body: BookingPolicy) =>
  request<BookingPolicy>(`${prefix}/admin/booking-policy`, {
    method: "PUT",
    body: JSON.stringify(body),
  });
export const saveConfig = (body: RangeConfig) =>
  request<RangeConfig>(`${prefix}/admin/config`, {
    method: "PUT",
    body: JSON.stringify(body),
  });
export const adminBays = (signal?: AbortSignal) =>
  request<Bay[]>(`${prefix}/admin/bays`, { signal });
export const adminMechanismTypes = (signal?: AbortSignal) =>
  request<MechanismType[]>(`${prefix}/admin/mechanism-types`, { signal });
export const createMechanismType = (name: string) =>
  request<MechanismType>(`${prefix}/admin/mechanism-types`, {
    method: "POST",
    body: JSON.stringify({ name }),
  });
export const saveBay = (body: Bay) =>
  request<Bay>(`${prefix}/admin/bays/${encodeURIComponent(body.id)}`, {
    method: "PUT",
    body: JSON.stringify(body),
  });
export const adminClosures = (signal?: AbortSignal) =>
  request<Closure[]>(`${prefix}/admin/exceptions`, { signal });
export const addClosure = (body: {
  localDate: string;
  bayId: string | null;
  isClosed: boolean;
  reason: string;
}) =>
  request<Closure>(`${prefix}/admin/exceptions`, {
    method: "POST",
    body: JSON.stringify(body),
  });
export const saveClosure = (body: Closure) =>
  request<Closure>(
    `${prefix}/admin/exceptions/${encodeURIComponent(body.id)}`,
    { method: "PUT", body: JSON.stringify(body) },
  );
export const adminBookings = (signal?: AbortSignal) =>
  request<Booking[]>(`${prefix}/admin/bookings`, { signal });
export const adminBookingHistory = (
  date: string,
  page = 0,
  pageSize = 25,
  signal?: AbortSignal,
) =>
  request<BookingPage>(
    `${prefix}/admin/bookings/history?date=${encodeURIComponent(date)}&page=${page}&pageSize=${pageSize}`,
    { signal },
  );
export const adminBookingReport = (
  userId: string,
  attendance: "all" | "show" | "no-show",
  page = 0,
  pageSize = 25,
  signal?: AbortSignal,
) =>
  request<BookingPage>(
    `${prefix}/admin/reports/bookings?userId=${encodeURIComponent(userId)}&attendance=${attendance}&page=${page}&pageSize=${pageSize}`,
    { signal },
  );
export const adminNoShowAlerts = (signal?: AbortSignal) =>
  request<NoShowAlert[]>(`${prefix}/admin/bookings/no-show-alerts`, { signal });
export const adminPendingBookingCount = (signal?: AbortSignal) =>
  request<{ count: number }>(`${prefix}/admin/bookings/pending-count`, {
    signal,
  });
export const decideBooking = (id: string, approved: boolean) =>
  request<void>(`${prefix}/admin/bookings/${encodeURIComponent(id)}/decision`, {
    method: "POST",
    body: JSON.stringify({ approved }),
  });
export const approveUser = (id: string) =>
  request<void>(`${prefix}/admin/users/${encodeURIComponent(id)}/approve`, {
    method: "POST",
  });
