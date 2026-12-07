import type { TravelReport, TravelReportPage } from "@morwalpizvideo/models";
import { adminApiService, ApiResponseError, requireSuccessfulResponse } from "./apiTransport";

const TRAVEL_REPORTS_ENDPOINT = "api/v1/travel-reports";
const targetKindValues = new Set<number>([0, 1, 2, 3, 4, 5]);
const reviewStatusValues = new Set<number>([0, 1, 2]);

const isRecord = (value: unknown): value is Record<string, unknown> =>
  typeof value === "object" && value !== null;

const isTriageSummary = (value: unknown): boolean =>
  isRecord(value) &&
  typeof value.state === "string" &&
  (value.category === undefined || value.category === null || typeof value.category === "string") &&
  (value.confidence === undefined || value.confidence === null ||
    (typeof value.confidence === "number" && Number.isFinite(value.confidence) &&
      value.confidence >= 0 && value.confidence <= 1)) &&
  (value.errorCode === undefined || value.errorCode === null || typeof value.errorCode === "string") &&
  (value.issueNumber === undefined || value.issueNumber === null ||
    (typeof value.issueNumber === "number" && Number.isInteger(value.issueNumber) && value.issueNumber > 0)) &&
  (value.issueUrl === undefined || value.issueUrl === null || typeof value.issueUrl === "string");

const isTravelReport = (value: unknown): value is TravelReport =>
  isRecord(value) &&
  typeof value.id === "string" &&
  typeof value.targetKind === "number" &&
  targetKindValues.has(value.targetKind) &&
  typeof value.targetId === "string" &&
  typeof value.reason === "string" &&
  typeof value.createdAt === "string" &&
  typeof value.reviewStatus === "number" &&
  reviewStatusValues.has(value.reviewStatus) &&
  typeof value.revision === "number" &&
  (value.triage === undefined || value.triage === null || isTriageSummary(value.triage));

const isTravelReportPage = (value: unknown): value is TravelReportPage =>
  isRecord(value) &&
  Array.isArray(value.items) &&
  value.items.every(isTravelReport) &&
  Number.isInteger(value.page) &&
  Number.isInteger(value.pageSize) &&
  Number.isInteger(value.total);

function normalizeTravelReportsError(error: unknown): Error {
  if (error instanceof ApiResponseError) {
    const hasHtmlError = error.errors.some(
      (message) => typeof message === "string" && /<!doctype html|<html[\s>]/i.test(message),
    );
    if (hasHtmlError) {
      return new Error(
        `Travel reports could not be loaded (HTTP ${error.status ?? "error"}). The server returned an HTML error page.`,
      );
    }
    return error;
  }

  if (error instanceof SyntaxError) {
    return new Error(
      "Travel reports could not be loaded because the server returned a non-JSON response. The server may have returned an HTML page.",
    );
  }

  if (error instanceof Error) return error;
  return new Error("Travel reports could not be loaded.");
}

export async function getTravelReportPage(page = 1, pageSize = 20): Promise<TravelReportPage> {
  const query = new URLSearchParams({ page: String(page), pageSize: String(pageSize) });
  let response: unknown;

  try {
    response = requireSuccessfulResponse(
      await adminApiService.get(`${TRAVEL_REPORTS_ENDPOINT}?${query.toString()}`),
    );
  } catch (error) {
    throw normalizeTravelReportsError(error);
  }

  if (!isTravelReportPage(response)) {
    throw new Error("The travel reports response was malformed or did not match the expected format.");
  }

  return response;
}
