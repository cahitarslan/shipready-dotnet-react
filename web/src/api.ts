// API client for the same-origin backend. Authentication is the HttpOnly session cookie, which
// JavaScript cannot read; this file never holds a key, token or password beyond the login form
// values it forwards once. State-changing requests carry the antiforgery token in X-XSRF-TOKEN.

export interface Account {
  id: string;
  name: string;
  balance: number;
  createdAt: string;
}

export interface Me {
  id: string;
  email: string | null;
  roles: string[];
}

export class ApiError extends Error {
  readonly status: number;

  constructor(status: number, title: string) {
    super(title);
    this.status = status;
  }
}

type FetchLike = (input: string, init?: RequestInit) => Promise<Response>;

const SAFE_METHODS = new Set(['GET', 'HEAD', 'OPTIONS']);

export class ApiClient {
  private csrfToken: string | null = null;
  private readonly fetchImpl: FetchLike;

  constructor(fetchImpl: FetchLike = (input, init) => fetch(input, init)) {
    this.fetchImpl = fetchImpl;
  }

  /** The token is bound to the signed-in user, so fetch it again after login and logout. */
  async refreshCsrfToken(): Promise<void> {
    const body = (await this.send('/api/auth/antiforgery')) as { token: string };
    this.csrfToken = body.token;
  }

  async register(email: string, password: string): Promise<void> {
    await this.send('/api/auth/register', { method: 'POST', body: { email, password } });
  }

  async login(email: string, password: string): Promise<void> {
    await this.send('/api/auth/login', { method: 'POST', body: { email, password } });
    await this.refreshCsrfToken();
  }

  async logout(): Promise<void> {
    await this.send('/api/auth/logout', { method: 'POST' });
    await this.refreshCsrfToken();
  }

  async me(): Promise<Me | null> {
    try {
      return (await this.send('/api/auth/me')) as Me;
    } catch (e) {
      if (e instanceof ApiError && e.status === 401) {
        return null;
      }
      throw e;
    }
  }

  async listAccounts(): Promise<Account[]> {
    return (await this.send('/api/accounts')) as Account[];
  }

  async openAccount(name: string, initialDeposit: number): Promise<Account> {
    return (await this.send('/api/accounts', { method: 'POST', body: { name, initialDeposit } })) as Account;
  }

  private async send(path: string, options: { method?: string; body?: unknown } = {}): Promise<unknown> {
    const method = (options.method ?? 'GET').toUpperCase();
    const headers = new Headers({ Accept: 'application/json' });
    if (!SAFE_METHODS.has(method)) {
      if (this.csrfToken === null) {
        await this.refreshCsrfToken();
      }
      headers.set('X-XSRF-TOKEN', this.csrfToken ?? '');
    }

    const init: RequestInit = { method, headers, credentials: 'same-origin' };
    if (options.body !== undefined) {
      headers.set('Content-Type', 'application/json');
      init.body = JSON.stringify(options.body);
    }

    const response = await this.fetchImpl(path, init);
    if (!response.ok) {
      const problem = (await response.json().catch(() => null)) as { title?: string } | null;
      throw new ApiError(response.status, problem?.title ?? `Request failed (${String(response.status)})`);
    }

    const text = await response.text();
    return text.length > 0 ? (JSON.parse(text) as unknown) : null;
  }
}
