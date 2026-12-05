import { type SyntheticEvent, useEffect, useState } from 'react';
import { type Account, ApiClient, ApiError, type Me } from './api';

const api = new ApiClient();

function errorText(e: unknown): string {
  return e instanceof ApiError || e instanceof Error ? e.message : 'Something went wrong.';
}

function SignIn({ onSignedIn }: { onSignedIn: () => void }) {
  const [email, setEmail] = useState('');
  const [password, setPassword] = useState('');
  const [error, setError] = useState<string | null>(null);

  async function submit(kind: 'login' | 'register') {
    setError(null);
    try {
      if (kind === 'register') {
        await api.register(email, password);
      }
      await api.login(email, password);
      setPassword('');
      onSignedIn();
    } catch (e) {
      setError(errorText(e));
    }
  }

  function onSubmit(e: SyntheticEvent) {
    e.preventDefault();
    void submit('login');
  }

  return (
    <form onSubmit={onSubmit} aria-label="Sign in">
      <h1>Sign in</h1>
      <label>
        Email
        <input type="email" value={email} onChange={(e) => { setEmail(e.target.value); }} autoComplete="username" required />
      </label>
      <label>
        Password (12 characters or more)
        <input type="password" value={password} onChange={(e) => { setPassword(e.target.value); }} autoComplete="current-password" required minLength={12} />
      </label>
      <div className="row">
        <button type="submit">Log in</button>
        <button type="button" onClick={() => void submit('register')}>Create account and log in</button>
      </div>
      {error && <p role="alert">{error}</p>}
    </form>
  );
}

function Accounts({ me, onSignedOut }: { me: Me; onSignedOut: () => void }) {
  const [accounts, setAccounts] = useState<Account[]>([]);
  const [name, setName] = useState('');
  const [deposit, setDeposit] = useState('0');
  const [error, setError] = useState<string | null>(null);
  const [version, setVersion] = useState(0);

  useEffect(() => {
    let active = true;
    api.listAccounts().then(
      (list) => { if (active) setAccounts(list); },
      (e: unknown) => { if (active) setError(errorText(e)); },
    );
    return () => { active = false; };
  }, [version]);

  async function open(e: SyntheticEvent) {
    e.preventDefault();
    setError(null);
    try {
      await api.openAccount(name, Number(deposit));
      setName('');
      setDeposit('0');
      setVersion((v) => v + 1);
    } catch (err) {
      setError(errorText(err));
    }
  }

  async function logout() {
    await api.logout();
    onSignedOut();
  }

  return (
    <main>
      <header className="row">
        <span>Signed in as {me.email}</span>
        <button type="button" onClick={() => void logout()}>Log out</button>
      </header>
      <h1>Accounts</h1>
      <ul aria-label="Accounts">
        {accounts.map((a) => (
          <li key={a.id}>
            {a.name}: {a.balance.toFixed(2)}
          </li>
        ))}
      </ul>
      <form onSubmit={(e) => void open(e)} aria-label="Open account">
        <label>
          Account name
          <input value={name} onChange={(e) => { setName(e.target.value); }} required maxLength={100} />
        </label>
        <label>
          Initial deposit
          <input type="number" min="0" step="0.01" value={deposit} onChange={(e) => { setDeposit(e.target.value); }} />
        </label>
        <button type="submit">Open account</button>
      </form>
      {error && <p role="alert">{error}</p>}
    </main>
  );
}

export function App() {
  const [me, setMe] = useState<Me | null | undefined>(undefined);
  const [version, setVersion] = useState(0);

  useEffect(() => {
    let active = true;
    api.me().then(
      (current) => { if (active) setMe(current); },
      () => { if (active) setMe(null); },
    );
    return () => { active = false; };
  }, [version]);

  if (me === undefined) {
    return <p>Loading...</p>;
  }
  return me === null ? <SignIn onSignedIn={() => { setVersion((v) => v + 1); }} /> : <Accounts me={me} onSignedOut={() => { setMe(null); }} />;
}
