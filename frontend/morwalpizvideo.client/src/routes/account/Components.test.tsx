import { renderToStaticMarkup } from 'react-dom/server';
import { MemoryRouter } from 'react-router';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import { Login, Profile } from './Components';

const mocks = vi.hoisted(() => ({
  accountContext: {
    session: {
      authenticated: false,
      account: {
        id: 'account-1',
        username: 'test-user',
        email: 'test@example.test',
        displayName: 'Test User',
        emailConfirmed: true,
        emailConfirmationRequired: false,
      },
    },
    loading: false,
    sessionError: null,
    refresh: vi.fn(),
    logout: vi.fn(),
  },
}));

vi.mock('../layout/account', () => ({
  usePublicAccount: () => mocks.accountContext,
}));

vi.mock('@morwalpizvideo/services', () => ({
  getApiFieldErrors: () => ({}),
  getPublicAccountErrorMessage: () => 'Impossibile completare la richiesta.',
  loginPublicAccount: vi.fn().mockResolvedValue({ authenticated: true }),
  getPublicProfile: vi.fn(),
  registerPublicAccount: vi.fn(),
  updatePublicProfile: vi.fn(),
}));

vi.mock('./ReservationHistory', () => ({
  default: () => 'Le tue prenotazioni',
}));

beforeEach(() => {
  mocks.accountContext.loading = false;
  mocks.accountContext.session.authenticated = false;
  mocks.accountContext.sessionError = null;
});

describe('public account login', () => {
  it('does not render reservations on the anonymous login page', () => {
    const markup = renderToStaticMarkup(
      <MemoryRouter initialEntries={['/account/login']}>
        <Login />
      </MemoryRouter>
    );

    expect(markup).not.toContain('Le tue prenotazioni');
  });

  it('shows a registration success banner from navigation state', () => {
    const markup = renderToStaticMarkup(
      <MemoryRouter
        initialEntries={[
          {
            pathname: '/account/login',
            state: { registrationSuccess: true },
          },
        ]}
      >
        <Login />
      </MemoryRouter>
    );

    expect(markup).toContain('role="status">Registrazione completata. Ora puoi accedere.');
  });

  it('preserves returnUrl when moving from login to registration', () => {
    const markup = renderToStaticMarkup(
      <MemoryRouter
        initialEntries={['/account/login?returnUrl=%2Fblog%2Fstory%3Fpage%3D2%23comments']}
      >
        <Login />
      </MemoryRouter>
    );

    expect(markup).toContain(
      'href="/account/register?returnUrl=%2Fblog%2Fstory%3Fpage%3D2%23comments"'
    );
  });
});

describe('public account profile', () => {
  it('does not render reservations while the session is loading', () => {
    mocks.accountContext.loading = true;
    mocks.accountContext.session.authenticated = true;

    const markup = renderToStaticMarkup(
      <MemoryRouter initialEntries={['/account/profile']}>
        <Profile />
      </MemoryRouter>
    );

    expect(markup).not.toContain('Le tue prenotazioni');
  });

  it('does not render reservations for an anonymous session', () => {
    const markup = renderToStaticMarkup(
      <MemoryRouter initialEntries={['/account/profile']}>
        <Profile />
      </MemoryRouter>
    );

    expect(markup).not.toContain('Le tue prenotazioni');
  });

  it('renders reservations in the authenticated profile', () => {
    mocks.accountContext.session.authenticated = true;

    const markup = renderToStaticMarkup(
      <MemoryRouter initialEntries={['/account/profile']}>
        <Profile />
      </MemoryRouter>
    );

    expect(markup).toContain('Le tue prenotazioni');
    expect(markup).toContain('account-card--profile');
    expect(markup).toContain('d-block ms-auto');
    expect(markup.indexOf('>Esci</button>')).toBeLessThan(markup.indexOf('<h1>Profilo di test-user</h1>'));
  });
});
