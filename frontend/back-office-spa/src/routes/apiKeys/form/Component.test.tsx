import { fireEvent, screen } from '@testing-library/react';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import { render } from '../../../test/test-utils';
import type { ApiKeyDto } from '../../../models';
import ApiKeyForm from './Component';

const mocks = vi.hoisted(() => ({
  submit: vi.fn(),
  navigate: vi.fn(),
  loaderData: null as ApiKeyDto | null,
}));

vi.mock('@/router/asyncData', () => ({
  useResolvedLoaderData: () => mocks.loaderData,
}));

vi.mock('react-router', async () => {
  const actual = await vi.importActual<typeof import('react-router')>('react-router');
  return {
    ...actual,
    useFetcher: () => ({ state: 'idle', data: undefined, submit: mocks.submit }),
    useNavigate: () => mocks.navigate,
    useParams: () => ({ id: 'key-1' }),
  };
});

vi.mock('../../../contexts/ChannelContext', () => ({
  useChannelContext: () => ({ channels: [], selectedChannelId: 'channel-1' }),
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

describe('API key form scopes', () => {
  beforeEach(() => {
    vi.clearAllMocks();
    mocks.loaderData = apiKey;
  });

  it('loads the existing scopes and submits the edited values', () => {
    render(<ApiKeyForm />);

    const scopesField = screen.getByRole('textbox', { name: 'Scopes' });
    expect(scopesField).toHaveValue('mongoindexes.initialize\ncustom.scope');
    fireEvent.change(scopesField, { target: { value: 'custom.scope\nnew.scope' } });
    fireEvent.click(screen.getByRole('button', { name: 'Update API Key' }));

    const submittedForm = mocks.submit.mock.calls[0]?.[0] as FormData | undefined;
    expect(submittedForm?.get('scopes')).toBe('custom.scope\nnew.scope');
  });
});
