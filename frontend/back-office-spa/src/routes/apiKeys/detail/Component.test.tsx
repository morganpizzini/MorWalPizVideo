import { screen } from '@testing-library/react';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import { useResolvedLoaderData } from '@/router/asyncData';
import type { ApiKeyDto } from '../../../models';
import { render } from '../../../test/test-utils';
import ApiKeyDetail from './Component';

vi.mock('@/router/asyncData', () => ({
  useResolvedLoaderData: vi.fn(),
}));

vi.mock('@morwalpizvideo/services', () => ({
  post: vi.fn(),
  ComposeUrl: vi.fn(),
  endpoints: {},
}));

const apiKey: ApiKeyDto = {
  id: 'key-1',
  name: 'Deployment key',
  description: '',
  isActive: true,
  rateLimitPerMinute: 60,
  allowedIpAddresses: [],
  lastUsedAt: null,
  expiresAt: null,
  createdAt: '2026-12-01T10:00:00Z',
  channelId: 'channel-1',
  scopes: ['mongoindexes.initialize', 'custom.scope'],
};

describe('API key detail scopes', () => {
  beforeEach(() => {
    vi.clearAllMocks();
    vi.mocked(useResolvedLoaderData).mockReturnValue(apiKey);
  });

  it('displays assigned scopes and handles keys without scopes', () => {
    render(<ApiKeyDetail />);

    expect(screen.getByText('mongoindexes.initialize')).toBeInTheDocument();
    expect(screen.getByText('custom.scope')).toBeInTheDocument();

    vi.mocked(useResolvedLoaderData).mockReturnValue({ ...apiKey, scopes: [] });
    render(<ApiKeyDetail />);

    expect(screen.getByText('No scopes assigned')).toBeInTheDocument();
  });
});
