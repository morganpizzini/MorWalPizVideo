import { beforeEach, describe, expect, it, vi } from 'vitest';
import type { PublicReservationEvent } from '@morwalpizvideo/models';
import loader from './loader';

const mocks = vi.hoisted(() => ({
  getById: vi.fn(),
  getBySlug: vi.fn(),
}));

vi.mock('@morwalpizvideo/services', () => ({
  getPublicReservationEvent: mocks.getById,
  getPublicReservationEventBySlug: mocks.getBySlug,
}));

const event: PublicReservationEvent = {
  id: '0123456789abcdef01234567',
  slug: 'giornata-al-campo',
  title: 'Giornata al campo',
  timeZone: 'Europe/Rome',
  maxActiveRequestsPerAccount: 1,
  formVersion: 1,
  form: { version: 1, title: 'Partecipa', description: '', questions: [] },
  slots: [],
};

function args(identifier: string, url = `https://public.test/reservations/${identifier}`) {
  const request = new Request(url);
  return {
    params: { eventSlugOrId: identifier },
    request,
    context: {},
    url: new URL(request.url),
    pattern: '/reservations/:eventSlugOrId',
  } satisfies Parameters<typeof loader>[0];
}

describe('reservation event loader', () => {
  beforeEach(() => {
    vi.resetAllMocks();
  });

  it('loads reservation events by slug', async () => {
    mocks.getBySlug.mockResolvedValue(event);

    await expect(loader(args('giornata-al-campo'))).resolves.toBe(event);

    expect(mocks.getBySlug).toHaveBeenCalledWith('giornata-al-campo');
    expect(mocks.getById).not.toHaveBeenCalled();
  });

  it('redirects legacy ID URLs to the slug and preserves the query string', async () => {
    mocks.getById.mockResolvedValue(event);

    let response: unknown;
    try {
      await loader(args(event.id, `https://public.test/reservations/${event.id}?source=home`));
    } catch (error) {
      response = error;
    }

    expect(response).toBeInstanceOf(Response);
    expect((response as Response).status).toBe(302);
    expect((response as Response).headers.get('Location')).toBe(
      '/reservations/giornata-al-campo?source=home',
    );
    expect(mocks.getById).toHaveBeenCalledWith(event.id);
  });

  it('keeps legacy ID URLs when the event has no assigned slug', async () => {
    mocks.getById.mockResolvedValue({ ...event, slug: event.id });

    await expect(loader(args(event.id))).resolves.toMatchObject({ slug: event.id });
  });
});
