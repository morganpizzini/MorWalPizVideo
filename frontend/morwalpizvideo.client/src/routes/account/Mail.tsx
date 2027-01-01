import { useState, type FormEvent } from 'react';
import { useLocation } from 'react-router';
import { AccountForm, AccountMailPage, accountMailItalian } from '@morwalpiz/layout';
import { confirmPublicEmail, requestPublicEmailConfirmation, requestPublicPasswordReset, resetPublicPassword, getPublicAccountMailErrorMessage, restorePublicAccountDeletion } from '@morwalpizvideo/services';
import { getAccountMailLink, clearAccountMailLink } from '@morwalpizvideo/services/account-mail-link';
import type { PublicAccountTokenRequest } from '@morwalpizvideo/models';
import './style.scss';

export default function AccountMail() {
  const location = useLocation();
  const [link] = useState(getAccountMailLink);
  const mode = location.pathname === '/account/forgot-password' ? 'request-reset' : location.pathname === '/account/reset-password'
    ? 'reset' : location.pathname === '/account/check-email' ? 'check-email'
      : location.pathname === '/account/restore-deletion' ? 'restore-deletion' : 'confirm';
  const t = (message: string) => accountMailItalian[message] ?? message;
  if (mode === 'restore-deletion')
    return <RestoreDeletionPage link={link} />;
  return <AccountMailPage key={mode} mode={mode} t={t} link={link} initialEmail={typeof location.state?.email === 'string' ? location.state.email : ''}
    initiallyRequested={location.state?.confirmationEmailStatus === 'requested'}
    requestPath={mode === 'confirm' ? '/account/check-email' : '/account/forgot-password'}
    errorMessage={(error) => t(getPublicAccountMailErrorMessage(error))}
    onRequest={(email) => mode === 'request-reset'
      ? requestPublicPasswordReset({ email, site: 'public-site' })
      : requestPublicEmailConfirmation({ email, site: 'public-site' })}
    onConsume={async (token, password) => {
      if (mode === 'reset') await resetPublicPassword({ ...token, password });
      else await confirmPublicEmail(token);
      clearAccountMailLink();
    }} />;
}

function RestoreDeletionPage({ link }: { link: PublicAccountTokenRequest | null }) {
    const [pending, setPending] = useState(false);
    const [error, setError] = useState('');
    const [message, setMessage] = useState('');
    const submit = async (event: FormEvent<HTMLFormElement>) => {
      event.preventDefault();
      if (!link || pending) return;
      setError('');
      setPending(true);
      try {
        await restorePublicAccountDeletion(link);
        clearAccountMailLink();
        setMessage('La richiesta di eliminazione è stata annullata. Accedi per continuare.');
      } catch (requestError) {
        setError(getPublicAccountMailErrorMessage(requestError));
      } finally {
        setPending(false);
      }
    };

    return (
      <AccountForm
        title="Ripristina account"
        submitLabel="Annulla eliminazione"
        pendingLabel="Ripristino in corso…"
        onSubmit={(event) => void submit(event)}
        error={error || (!link ? 'Il link non è valido o è scaduto.' : '')}
        message={message}
        submitDisabled={!link || !!message}
      >
        <p>Puoi ripristinare l’account prima che inizi la cancellazione definitiva. Questa operazione non effettua automaticamente l’accesso.</p>
        {message && <a href="/account/login">Accedi</a>}
      </AccountForm>
    );
}
