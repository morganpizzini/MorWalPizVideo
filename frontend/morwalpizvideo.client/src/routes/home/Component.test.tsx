// @vitest-environment jsdom
import { renderToStaticMarkup } from 'react-dom/server';
import { cleanup, fireEvent, render, screen, waitFor, within } from '@testing-library/react';
import { MemoryRouter, useLocation } from 'react-router';
import { afterEach, describe, expect, it, vi } from 'vitest';
import type { BlogSummary } from '@morwalpizvideo/models';
import Index, { ContentCard, createEditorialFeed, filterEditorialFeed, getMatchDestination, WorkshopBanner, WorkshopCard, type IndexData, type IndexMatch } from './Component';

const routerMocks = vi.hoisted(() => ({
  loaderData: vi.fn(),
  revalidate: vi.fn(),
}));

vi.mock('../../components/SocialLinks', () => ({ default: () => null }));
vi.mock('react-router', async (importOriginal) => ({
  ...(await importOriginal<typeof import('react-router')>()),
  useLoaderData: routerMocks.loaderData,
  useRevalidator: () => ({ revalidate: routerMocks.revalidate }),
}));

afterEach(cleanup);

const video: IndexMatch = {
  contentId: 'video-id',
  title: 'Gara IPSC',
  description: 'Sul campo',
  categories: [{ title: 'Gare' }, { title: 'IPSC' }],
  tags: ['Training', 'Gear'],
  videoRefs: [{ youtubeId: 'video-id' }],
  shortLinks: [],
  creationDateTime: '2026-10-01T10:00:00Z',
};
const series: IndexMatch = {
  ...video,
  contentId: 'series-id',
  title: 'La serie',
  url: 'la-serie',
  videoRefs: [{ youtubeId: 'one' }, { youtubeId: 'two' }],
  tags: ['Training'],
};
const article: BlogSummary = {
  slug: 'sul-campo', title: 'Diario dal campo', summary: 'Un articolo', author: 'Morgan',
  tags: ['Training'], coverUrl: 'https://cdn.test/article.jpg', coverAlt: 'Campo di gara',
  publishedAt: '2026-10-02T10:00:00Z',
};

function makeHomeData(): IndexData {
  const matches = Array.from({ length: 6 }, (_, index): IndexMatch => ({
    ...video,
    contentId: `video-${index + 1}`,
    title: `Video ${index + 1}`,
    categories: [{ title: index === 5 ? 'Altro' : 'Gare' }],
    tags: [index === 5 ? 'Exclusive' : 'Training'],
    videoRefs: [{ youtubeId: `video-${index + 1}` }],
    creationDateTime: new Date(Date.UTC(2026, 9, 6 - index)).toISOString(),
  }));
  return {
    matches,
    articles: [],
    articlesUnavailable: false,
    configuration: {},
    surveys: [],
    reservationEvents: [],
    reservationEventsUnavailable: false,
    channelNews: [],
    sponsors: [],
    error: false,
  };
}

function renderHome(initialEntry = '/', data = makeHomeData()) {
  routerMocks.loaderData.mockReturnValue(data);
  render(<MemoryRouter initialEntries={[initialEntry]}><Index /><LocationProbe /></MemoryRouter>);
}

function LocationProbe() {
  const location = useLocation();
  return <output data-testid="current-url">{location.search}{location.hash}</output>;
}

describe('editorial homepage', () => {
  it('shows total availability across all available event slots', async () => {
    const data = makeHomeData();
    renderHome('/', {
      ...data,
      reservationEvents: [{
        id: 'event-1',
        slug: 'event-1',
        title: 'Evento con più turni',
        timeZone: 'UTC',
        maxActiveRequestsPerAccount: 1,
        formVersion: 1,
        form: { version: 1, title: '', description: '', questions: [] },
        slots: [
          { id: 'slot-1', startUtc: '2027-01-02T10:00:00Z', endUtc: '2027-01-02T11:00:00Z', capacity: 5, remaining: 2 },
          { id: 'slot-2', startUtc: '2027-01-03T10:00:00Z', endUtc: '2027-01-03T11:00:00Z', capacity: 5, remaining: 4 },
          { id: 'slot-3', startUtc: '2027-01-04T10:00:00Z', endUtc: '2027-01-04T11:00:00Z', capacity: 5, remaining: 0 },
        ],
      }],
    });

    const events = await screen.findByRole('region', { name: 'Prossimi eventi aperti' });
    expect(within(events).getByText(/6 richieste disponibili/)).toBeTruthy();
  });

  it('keeps latest content independent and shows the complete filtered feed in discovery', async () => {
    renderHome();

    const latest = await screen.findByRole('region', { name: 'Ultimi contenuti' });
    const discovery = screen.getByRole('region', { name: 'Ancora da scoprire' });
    expect(latest.querySelectorAll('.editorial-card h3')).toHaveLength(4);
    expect(within(latest).getByRole('heading', { name: 'Video 1' })).toBeTruthy();
    expect(within(discovery).getByRole('heading', { name: 'Video 5' })).toBeTruthy();
    expect(within(discovery).queryByRole('heading', { name: 'Video 1' })).toBeNull();

    fireEvent.click(within(discovery).getByRole('button', { name: 'Gare' }));

    expect(within(latest).getByRole('heading', { name: 'Video 1' })).toBeTruthy();
    expect(within(latest).queryByRole('heading', { name: 'Video 5' })).toBeNull();
    expect(within(discovery).getByRole('heading', { name: 'Video 1' })).toBeTruthy();
    expect(within(discovery).getByRole('heading', { name: 'Video 5' })).toBeTruthy();
    expect(within(discovery).queryByRole('heading', { name: 'Video 6' })).toBeNull();
  });

  it('explains when there are no older items or no published items', async () => {
    const data = makeHomeData();
    renderHome('/', { ...data, matches: data.matches.slice(0, 4) });
    const discovery = await screen.findByRole('region', { name: 'Ancora da scoprire' });
    expect(within(discovery).getByRole('heading', { name: 'Non ci sono altri contenuti da scoprire.' })).toBeTruthy();

    cleanup();
    renderHome('/', { ...makeHomeData(), matches: [] });
    const emptyDiscovery = await screen.findByRole('region', { name: 'Ancora da scoprire' });
    expect(within(emptyDiscovery).getByRole('heading', { name: 'Nessun contenuto pubblicato.' })).toBeTruthy();
  });

  it('keeps tag filtering secondary and preserves unrelated URL state when clearing filters', async () => {
    renderHome('/?type=video&q=Video&source=campaign#latest-content');
    const discovery = await screen.findByRole('region', { name: 'Ancora da scoprire' });

    const tagDisclosure = discovery.querySelector('.tag-filter') as HTMLDetailsElement;
    expect(tagDisclosure.open).toBe(false);
    fireEvent.click(within(discovery).getByText('Filtra per tag'));
    expect(tagDisclosure.open).toBe(true);
    fireEvent.click(within(discovery).getByRole('button', { name: '#Training' }));

    expect(within(discovery).getByText('1 selezionati')).toBeTruthy();
    expect(within(discovery).getByRole('heading', { name: 'Video 5' })).toBeTruthy();
    expect(within(discovery).queryByRole('heading', { name: 'Video 6' })).toBeNull();
    fireEvent.click(within(discovery).getByRole('button', { name: /Rimuovi filtri/ }));

    await waitFor(() => expect(screen.getByTestId('current-url').textContent).toBe('?source=campaign#latest-content'));
    expect(within(discovery).getByRole('heading', { name: 'Video 5' })).toBeTruthy();
  });

  it('mixes real articles and matches by publication date without mutating input', () => {
    const matches = [video, series];
    const feed = createEditorialFeed(matches, [article]);
    expect(feed.map((item) => item.type)).toEqual(['article', 'video', 'collection']);
    expect(matches).toEqual([video, series]);
  });

  it('preserves AND semantics across categories and tags, with type and text filters', () => {
    const feed = createEditorialFeed([video, series], [article]);
    expect(filterEditorialFeed(feed, 'all', ['Gare', 'IPSC'], ['Training', 'Gear'], '')).toEqual([{ type: 'video', match: video }]);
    expect(filterEditorialFeed(feed, 'article', [], ['Training'], 'DIARIO')).toEqual([{ type: 'article', article }]);
    expect(filterEditorialFeed(feed, 'all', ['Missing'], [], '')).toEqual([]);
    expect(filterEditorialFeed(feed, 'collection', [], [], '')).toEqual([{ type: 'collection', match: series }]);
  });

  it('preserves branded and absolute short links and video fallback URLs', () => {
    expect(getMatchDestination(video)).toBe('https://youtu.be/video-id');
    expect(getMatchDestination({ ...video, shortLinks: [{ target: 'video-id', code: 'tracked' }] })).toBe('https://shorts.morwalpiz.com/tracked');
    expect(getMatchDestination({ ...video, shortLinks: [{ target: 'video-id', code: 'https://short.test/tracked' }] })).toBe('https://short.test/tracked');
    expect(getMatchDestination(series)).toBe('/matches/la-serie');
  });

  it('server-renders series episode badges and an internal CTA, without external targets', () => {
    const html = renderToStaticMarkup(<MemoryRouter><ContentCard item={{ type: 'collection', match: series }} /></MemoryRouter>);
    expect(html).toContain('href="/matches/la-serie"');
    expect(html).toContain('2 episodi');
    expect(html).toContain('Esplora la serie');
    expect(html).toContain('episode-count');
    expect(html).not.toContain('target="_blank"');
    expect(html).toContain('aria-expanded="false"');
  });

  it('server-renders clickable videos and articles with the correct destinations', () => {
    const html = renderToStaticMarkup(<MemoryRouter><ContentCard item={{ type: 'video', match: video }} /><ContentCard item={{ type: 'article', article }} /></MemoryRouter>);
    expect(html).toContain('href="https://youtu.be/video-id"');
    expect(html).toContain('target="_blank"');
    expect(html).toContain('href="/blog/sul-campo"');
    expect(html).toContain('alt="Campo di gara"');
    expect(html).toContain('loading="lazy"');
  });

  it('opens the Workshop app in a new tab safely', () => {
    const html = renderToStaticMarkup(<WorkshopCard />);
    expect(html).toContain('href="https://workshop.morwalpiz.com"');
    expect(html).toContain('target="_blank"');
    expect(html).toContain('rel="noopener noreferrer"');
  });

  it('renders the Workshop banner with the community banner layout and destination', () => {
    const html = renderToStaticMarkup(<WorkshopBanner />);
    expect(html).toContain('class="community-banner workshop-banner"');
    expect(html).toContain('Scopri il Workshop');
    expect(html).toContain('href="https://workshop.morwalpiz.com"');
    expect(html).toContain('target="_blank"');
    expect(html).toContain('rel="noopener noreferrer"');
  });
});