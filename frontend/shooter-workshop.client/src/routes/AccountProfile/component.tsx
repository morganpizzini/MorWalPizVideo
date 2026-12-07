import { EmptyState, PageTitle } from "@morwalpiz/layout";
import type { WorkshopFeedbackPage, WorkshopFeedbackStatusItem } from "@morwalpizvideo/models";
import { useCallback, useEffect, useRef, useState } from "react";
import { Link, useAsyncError, useFetcher, useLoaderData, useRevalidator } from "react-router";
import { ApiResponseError } from "@morwalpizvideo/services";
import type { action } from "./action";
import { useWorkshopAuth } from "../../auth/AuthProvider";
import { ErrorState } from "../../components/States";
import { formatDateTime } from "../../i18n-formatters";
import { useI18n } from "../../i18n";
import { DeferredRoute, DeferredRouteError, type DeferredRouteData } from "../shared";
import type { FeedbackSeenRevision } from "@morwalpizvideo/models";

export default function AccountProfile() {
  const { session } = useWorkshopAuth();
  const { t } = useI18n();
  const { data } = useLoaderData() as DeferredRouteData<WorkshopFeedbackPage>;
  return (
    <div>
      <PageTitle title={t("Account")} subtitle={t("Shared MorWalPiz account identity")} />
      <section className="panel">
        <dl className="definition-list">
          <dt>{t("Username")}</dt>
          <dd>{session.account?.username}</dd>
          <dt>{t("Email")}</dt>
          <dd>{session.account?.email}</dd>
          <dt>{t("Display name")}</dt>
          <dd>{session.account?.displayName}</dd>
        </dl>
      </section>
      <DeferredRoute
        data={data}
        errorElement={<FeedbackLoadError />}
        fallback={<section className="panel" aria-busy="true">{t("Loading feedback…")}</section>}
      >
        {(page) => <FeedbackSection page={page} />}
      </DeferredRoute>
    </div>
  );
}

function FeedbackLoadError() {
  const error = useAsyncError();
  const revalidator = useRevalidator();
  if (error instanceof ApiResponseError && error.status === 401) {
    return <DeferredRouteError />;
  }
  return (
    <section className="panel">
      <ErrorState error={error} onRetry={() => revalidator.revalidate()} />
    </section>
  );
}

function FeedbackSection({ page }: { page: WorkshopFeedbackPage }) {
  const { culture, t } = useI18n();
  const fetcher = useFetcher<typeof action>();
  const listRef = useRef<HTMLUListElement>(null);
  const lastAttemptedKey = useRef("");
  const submittedItems = useRef(new Map<string, FeedbackSeenRevision[]>());
  const [visibleTokens, setVisibleTokens] = useState<string[]>([]);
  const [acknowledgedTokens, setAcknowledgedTokens] = useState<string[]>([]);
  const visibleUnacknowledgedItems = page.items.filter((item) => {
    const token = `${item.id}:${item.revision}`;
    return visibleTokens.includes(token) && !acknowledgedTokens.includes(token);
  });
  const currentKey = visibleUnacknowledgedItems
    .map((item) => `${item.id}:${item.revision}`)
    .join("|");

  useEffect(() => {
    const list = listRef.current;
    if (!list || !page.items.length) return;
    const entries = Array.from(
      list.querySelectorAll<HTMLElement>("[data-feedback-token]"),
    );
    const markVisible = (element: HTMLElement) => {
      const token = element.dataset.feedbackToken;
      if (!token) return;
      setVisibleTokens((current) => current.includes(token) ? current : [...current, token]);
    };

    if (typeof IntersectionObserver === "undefined") {
      entries.forEach((element) => {
        const bounds = element.getBoundingClientRect();
        if (bounds.bottom > 0 && bounds.top < window.innerHeight) markVisible(element);
      });
      return;
    }

    const observer = new IntersectionObserver((observedEntries) => {
      if (document.visibilityState !== "visible") return;
      observedEntries.forEach((entry) => {
        if (entry.isIntersecting && entry.target instanceof HTMLElement) {
          markVisible(entry.target);
        }
      });
    }, { threshold: 0.1 });
    entries.forEach((element) => observer.observe(element));
    return () => observer.disconnect();
  }, [page.items]);

  const acknowledgeDisplayedItems = useCallback(() => {
    if (
      !currentKey ||
      document.visibilityState !== "visible" ||
      fetcher.state !== "idle" ||
      lastAttemptedKey.current === currentKey
    ) {
      return;
    }

    lastAttemptedKey.current = currentKey;
    const items = visibleUnacknowledgedItems.map((item) => ({
      id: item.id,
      displayedRevision: item.revision,
    }));
    submittedItems.current.set(currentKey, items);
    fetcher.submit(
      { key: currentKey, items: JSON.stringify(items) },
      { method: "post" },
    );
  }, [currentKey, fetcher, visibleUnacknowledgedItems]);

  useEffect(() => {
    acknowledgeDisplayedItems();
  }, [acknowledgeDisplayedItems]);

  useEffect(() => {
    const handleVisibilityChange = () => {
      if (document.visibilityState === "visible") acknowledgeDisplayedItems();
    };
    document.addEventListener("visibilitychange", handleVisibilityChange);
    return () => document.removeEventListener("visibilitychange", handleVisibilityChange);
  }, [acknowledgeDisplayedItems]);

  useEffect(() => {
    const result = fetcher.data;
    if (fetcher.state !== "idle" || !result || !result.ok) return;
    const acknowledged = submittedItems.current.get(result.key);
    if (!acknowledged) return;
    const tokens = acknowledged.map((item) => `${item.id}:${item.displayedRevision}`);
    submittedItems.current.delete(result.key);
    setAcknowledgedTokens((current) => [...new Set([...current, ...tokens])]);
    window.dispatchEvent(new Event("workshop-feedback-seen"));
  }, [fetcher.data, fetcher.state]);

  const result = fetcher.data;
  const acknowledgementFailed = fetcher.state === "idle" &&
    !!result && !result.ok && submittedItems.current.has(result.key);
  const retryAcknowledgement = () => {
    lastAttemptedKey.current = "";
    acknowledgeDisplayedItems();
  };
  const totalPages = Math.max(1, Math.ceil(page.total / page.pageSize));
  const pageUrl = (pageNumber: number) => `?page=${pageNumber}`;

  return (
    <section className="panel account-feedback">
      <h2>{t("Your feedback")}</h2>
      <p className="account-feedback__intro">{t("Feedback from Workshop")}</p>
      {fetcher.state !== "idle" && <p role="status">{t("Marking feedback updates as viewed…")}</p>}
      {acknowledgementFailed && (
        <p className="form-error" role="alert">
          {t("Feedback updates could not be marked as viewed.")}
          <button type="button" className="button button-quiet" onClick={retryAcknowledgement}>
            {t("Try again")}
          </button>
        </p>
      )}
      {!page.items.length ? (
        <EmptyState title={t("No feedback submitted yet")} />
      ) : (
        <ul className="account-feedback__list" ref={listRef}>
          {page.items.map((item) => (
            <FeedbackEntry
              key={item.id}
              item={item}
              culture={culture}
              t={t}
              feedbackToken={`${item.id}:${item.revision}`}
            />
          ))}
        </ul>
      )}
      {page.total > page.pageSize && (
        <nav className="account-feedback__pagination" aria-label={t("Feedback pages")}>
          {page.page > 1
            ? <Link className="button button-quiet" to={pageUrl(page.page - 1)}>{t("Previous")}</Link>
            : <span />}
          <span>{t("Page {value} of {total}", { value: page.page, total: totalPages })}</span>
          {page.page < totalPages
            ? <Link className="button button-quiet" to={pageUrl(page.page + 1)}>{t("Next")}</Link>
            : <span />}
        </nav>
      )}
    </section>
  );
}

function FeedbackEntry({
  item,
  culture,
  t,
  feedbackToken,
}: {
  item: WorkshopFeedbackStatusItem;
  culture: Parameters<typeof formatDateTime>[1];
  t: (key: string) => string;
  feedbackToken?: string;
}) {
  return (
    <li className="account-feedback__item" data-feedback-token={feedbackToken}>
      <div className="account-feedback__heading">
        <strong>{t(item.status)}</strong>
        <span>
          {t("Submitted")}{" "}
          <time dateTime={item.createdAtUtc}>{formatDateTime(item.createdAtUtc, culture)}</time>
        </span>
      </div>
      {item.updatedAtUtc !== item.createdAtUtc && (
        <p className="account-feedback__updated">
          {t("Updated")}{" "}
          <time dateTime={item.updatedAtUtc}>{formatDateTime(item.updatedAtUtc, culture)}</time>
        </p>
      )}
      <p className="account-feedback__description">{item.description}</p>
    </li>
  );
}
