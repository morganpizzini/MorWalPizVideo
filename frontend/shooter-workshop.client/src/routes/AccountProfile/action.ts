import { acknowledgeMyFeedbackSeen } from "@morwalpizvideo/services";
import type { ActionFunctionArgs } from "react-router";
import type { FeedbackSeenRevision } from "@morwalpizvideo/models";

export interface FeedbackSeenActionResult {
  ok: boolean;
  key: string;
}

function isFeedbackSeenRevision(value: unknown): value is FeedbackSeenRevision {
  if (typeof value !== "object" || value === null) return false;
  const item = value as Record<string, unknown>;
  return typeof item.id === "string" &&
    item.id.length > 0 &&
    Number.isSafeInteger(item.displayedRevision) &&
    Number(item.displayedRevision) > 0;
}

export async function action({ request }: ActionFunctionArgs): Promise<FeedbackSeenActionResult> {
  const formData = await request.formData();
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
