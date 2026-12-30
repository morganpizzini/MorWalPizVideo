import type { AnyAnswer, AnyQuestion } from "./CustomForm";

export type ReservationStatus = "Pending" | "Accepted" | "Revoked";

export interface ReservationSlotAvailability {
  id: string;
  startUtc: string;
  endUtc: string;
  capacity: number;
  remaining: number;
}

export interface ReservationForm {
  version: number;
  title: string;
  description: string;
  questions: AnyQuestion[];
}

export interface PublicReservationEvent {
  id: string;
  slug: string;
  title: string;
  timeZone: string;
  maxActiveRequestsPerAccount: number;
  formVersion: number;
  form: ReservationForm;
  slots: ReservationSlotAvailability[];
}

export interface ReservationRequestSummary {
  id: string;
  eventId: string;
  eventTitle: string;
  slotId: string;
  slotStartUtc: string;
  slotEndUtc: string;
  timeZone: string;
  status: ReservationStatus;
  revision: number;
  answers: AnyAnswer[];
  form: ReservationForm;
  createdAtUtc: string;
  updatedAtUtc: string;
  retainedUntilUtc: string;
  withdrawalDeadlineUtc?: string | null;
}

export interface ReservationPage<T> {
  items: T[];
  nextCursor?: string;
}

export interface ReservationRequestSubmission {
  slotId: string;
  formVersion: number;
  answers: AnyAnswer[];
  idempotencyKey: string;
}

export interface ReservationAnswerUpdate {
  formVersion: number;
  revision: number;
  answers: AnyAnswer[];
}

export interface ReservationSlotConfiguration {
  id?: string;
  startLocal: string;
  endLocal: string;
  capacity: number;
  overbooking?: number;
}

export interface ReservationConfigurationRequest {
  revision: number;
  configurationRevision: number;
  slug: string;
  sourceFormId?: string;
  timeZone: string;
  maxActiveRequestsPerAccount: number;
  withdrawalLimitDays: number;
  formTitle: string;
  formDescription: string;
  questions: AnyQuestion[];
  slots: ReservationSlotConfiguration[];
}

export interface AdminReservationAttendee {
  request: ReservationRequestSummary;
  accountId: string;
  displayName: string;
  email: string;
  isManual: boolean;
  createdByAdminId?: string | null;
}

export interface AdminReservationSlot extends ReservationSlotAvailability {
  overbooking: number;
  activeRequestCount: number;
  admissionRemaining: number;
  lifetimeRequestCount: number;
  attendees: AdminReservationAttendee[];
}

export interface AdminReservationEvent {
  id: string;
  calendarEventId: string;
  slug: string;
  eventTitle: string;
  sourceEventMissing: boolean;
  timeZone: string;
  published: boolean;
  revision: number;
  configurationRevision: number;
  maxActiveRequestsPerAccount: number;
  withdrawalLimitDays: number;
  form: ReservationForm;
  slots: AdminReservationSlot[];
  lifetimeRequestCount: number;
}

export interface ReservationEventSummary {
  id: string;
  calendarEventId: string;
  slug: string;
  eventTitle: string;
  sourceEventMissing: boolean;
  published: boolean;
  revision: number;
  timeZone: string;
  slotCount: number;
  activeRequestCount: number;
  lifetimeRequestCount: number;
}

export interface AdminReservationFormSource {
  id: string;
  title: string;
}

export interface ReservationModerationRequest {
  revision: number;
  status: "Accepted" | "Revoked";
}

export interface ManualReservationSubmission {
  slotId: string;
  formVersion: number;
  answers: AnyAnswer[];
  idempotencyKey: string;
}
