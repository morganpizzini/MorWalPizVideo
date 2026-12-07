import type { FeedbackTriageSummary } from "./feedback";

export type TravelPlaceType = "Lodging" | "Food";
export type TravelTipType = "Improve" | "Bring" | "GoodToKnow" | "Positive";
export type TravelIntentionRole = "Drive" | "Ride" | "Either";
// These enums use their default numeric values in the BackOffice API JSON contract.
export type TravelReportTargetKind = 0 | 1 | 2 | 3 | 4 | 5;
export type TravelReportReviewStatus = 0 | 1 | 2;

export interface TravelRange {
  id: string;
  name: string;
  normalizedName: string;
  address: string;
  region: string;
  revision: number;
}
export interface TravelPlace {
  id: string;
  type: TravelPlaceType;
  name: string;
  address: string;
  websiteUrl?: string;
  averageRating: number;
  reviewCount: number;
  revision: number;
}
export interface TravelMatch {
  id: string;
  rangeId: string;
  name: string;
  startDate: string;
  endDate: string;
  timeZone: string;
  revision: number;
}
export interface TravelIntention {
  id: string;
  matchId: string;
  accountId: string;
  role: TravelIntentionRole;
  turnDate: string;
  turnStart: string;
  turnEnd: string;
  arriveBy: string;
  leaveAfter: string;
  startArea: string;
  notes: string;
  status: "Active" | "Organized";
  expiresAt: string;
}
export interface TravelDashboard {
  rangeCount: number;
  placeCount: number;
  matchCount: number;
  intentionCount: number;
  nextIntention?: TravelIntention;
}

export interface TravelReport {
  id: string;
  targetKind: TravelReportTargetKind;
  targetId: string;
  reason: string;
  createdAt: string;
  reviewStatus: TravelReportReviewStatus;
  revision: number;
  triage?: FeedbackTriageSummary | null;
}

export interface TravelReportPage {
  items: TravelReport[];
  page: number;
  pageSize: number;
  total: number;
}
