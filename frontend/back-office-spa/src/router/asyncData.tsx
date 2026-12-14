import React, { Suspense } from 'react';
import { Await, useAsyncError, useAsyncValue, useLoaderData } from 'react-router';
import { PageSkeleton } from '@components/LoadingSkeleton';
import { useDeferredRouteProgress } from '../contexts/DeferredRouteProgressContext';

export interface DeferredRouteData<T> {
  data: Promise<T>;
}

export function deferRouteData<T>(data: T | Promise<T>): DeferredRouteData<T> {
  const promise = Promise.resolve(data);
  // Await surfaces the original rejection, but may mount after the promise settles.
  void promise.catch(() => undefined);
  return { data: promise };
}

export function useResolvedLoaderData<T>(): T {
  const asyncValue = useAsyncValue();
  const loaderData = useLoaderData<T>();
  return (asyncValue === undefined ? loaderData : asyncValue) as T;
}

function AsyncRouteError() {
  const error = useAsyncError();
  const message = error instanceof Error ? error.message : 'Unable to load this page.';

  return (
    <div className="alert alert-danger" role="alert">
      {message}
    </div>
  );
}

interface AsyncRouteBoundaryProps {
  Component: React.ComponentType;
  loaderData: DeferredRouteData<unknown>;
}

export function AsyncRouteBoundary({ Component, loaderData }: AsyncRouteBoundaryProps) {
  useDeferredRouteProgress(loaderData.data);

  return (
    <Suspense fallback={<PageSkeleton />}>
      <Await resolve={loaderData.data} errorElement={<AsyncRouteError />}>
        <Component />
      </Await>
    </Suspense>
  );
}

export function createAsyncRouteComponent(Component: React.ComponentType) {
  return function AsyncRouteComponent() {
    const loaderData = useLoaderData<DeferredRouteData<unknown>>();
    return <AsyncRouteBoundary Component={Component} loaderData={loaderData} />;
  };
}
