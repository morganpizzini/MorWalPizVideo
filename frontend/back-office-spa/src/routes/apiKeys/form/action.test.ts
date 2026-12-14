import { beforeEach, describe, expect, it, vi } from 'vitest';
import { post, put } from '@morwalpizvideo/services';
import type { ActionFunctionArgs } from 'react-router';
import action from './action';

vi.mock('@morwalpizvideo/services', () => ({
  post: vi.fn(),
  put: vi.fn(),
  getSelectedChannelId: vi.fn(() => 'channel-1'),
  endpoints: {
    APIKEYS: '/api/apikeys',
    APIKEYS_DETAIL: '/api/apikeys/:id',
  },
  ComposeUrl: vi.fn((path: string) => path),
}));

vi.mock('../../../services/authService', () => ({
  authService: { getPermissions: vi.fn(() => []) },
}));

const makeActionArgs = (
  params: ActionFunctionArgs['params'],
  scopes: string
): ActionFunctionArgs => {
  const body = new URLSearchParams({
    name: 'Deployment key',
    description: '',
    rateLimitPerMinute: '60',
    allowedIpAddresses: '',
    scopes,
  });
  const request = new Request('http://localhost/keys/create', {
    method: 'POST',
    body,
    headers: { 'Content-Type': 'application/x-www-form-urlencoded' },
  });

  return {
    request,
    url: new URL(request.url),
    pattern: '/keys/create',
    params,
    context: {},
  };
};

describe('API key form action scopes', () => {
  beforeEach(() => {
    vi.clearAllMocks();
    vi.mocked(post).mockResolvedValue({ key: 'returned-once' });
    vi.mocked(put).mockResolvedValue({});
  });

  it('submits trimmed non-empty scopes when creating a key', async () => {
    await action(makeActionArgs({}, '  mongoindexes.initialize  \ncustom.scope\n\n'));

    expect(post).toHaveBeenCalledWith(
      '/api/apikeys',
      expect.objectContaining({ scopes: ['mongoindexes.initialize', 'custom.scope'] })
    );
  });

  it('submits an empty scope list when all scopes are cleared', async () => {
    await action(makeActionArgs({}, ' \n'));

    expect(post).toHaveBeenCalledWith('/api/apikeys', expect.objectContaining({ scopes: [] }));
  });

  it('submits edited scopes when updating a key', async () => {
    await action(makeActionArgs({ id: 'key-1' }, 'custom.scope'));

    expect(put).toHaveBeenCalledWith(
      '/api/apikeys/:id',
      expect.objectContaining({ scopes: ['custom.scope'] })
    );
  });
});
