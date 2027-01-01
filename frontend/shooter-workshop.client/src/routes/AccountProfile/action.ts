import {
  ApiResponseError,
  acknowledgeMyFeedbackSeen,
  getPublicAccountMailErrorMessage,
  requestPublicAccountDeletion,
} from "@morwalpizvideo/services";
import type { ActionFunctionArgs } from "react-router";
import type { FeedbackSeenRevision } from "@morwalpizvideo/models";

export interface FeedbackSeenActionResult {
  ok: boolean;
  key: string;
}

export type AccountDeletionActionResult =
  | {
      ok: true;
      intent: "request-account-deletion";
      deletionScheduledAtUtc: string | null;
    }
  | {
      ok: false;
      intent: "request-account-deletion";
      error: string;
    };

export type AccountProfileActionResult =
  | FeedbackSeenActionResult
  | AccountDeletionActionResult;

function isFeedbackSeenRevision(value: unknown): value is FeedbackSeenRevision {
  if (typeof value !== "object" || value === null) return false;
  const item = value as Record<string, unknown>;
  return typeof item.id === "string" &&
    item.id.length > 0 &&
    Number.isSafeInteger(item.displayedRevision) &&
    Number(item.displayedRevision) > 0;
}

export async function action({ request }: ActionFunctionArgs): Promise<AccountProfileActionResult> {
  const formData = await request.formData();
  if (formData.get("intent") === "request-account-deletion") {
    const intent = "request-account-deletion" as const;
    if (typeof navigator === "undefined" || !navigator.onLine) {
      return {
        ok: false,
        intent,
        error: "Account deletion requests are only available while online.",
      };
    }

    try {
      const response = await requestPublicAccountDeletion({ site: "workshop" });
      return {
        ok: true,
        intent,
        deletionScheduledAtUtc: response.deletionScheduledAtUtc,
      };
    } catch (error) {
      return {
        ok: false,
        intent,
        error: error instanceof ApiResponseError && error.status === 409
          ? "The account deletion request could not be accepted. Reload and try again."
          : getPublicAccountMailErrorMessage(error),
      };
    }
  }

  const key = formData.get("key");
  const rawItems = formData.get("items");
  if (typeof key !== "string" || key.length > 1000 || typeof rawItems !== "string") {
    return { ok: false, key: typeof key === "string" ? key : "" };
  }

  let items: unknown;
  try {
    items = JSON.parse(rawItems) as unknown;
  } catch {
    return { ok: false, key };
  }

  if (
    !Array.isArray(items) ||
    items.length < 1 ||
    items.length > 50 ||
    !items.every(isFeedbackSeenRevision)
  ) {
    return { ok: false, key };
  }

  try {
    await acknowledgeMyFeedbackSeen({ items });
    return { ok: true, key };
  } catch {
    return { ok: false, key };
  }
}
