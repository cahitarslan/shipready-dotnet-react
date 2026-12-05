import { describe, expect, test } from 'vitest';
import { ApiClient, ApiError } from './api';

interface Call {
  url: string;
  init: RequestInit | undefined;
}

function fakeBackend(): { calls: Call[]; fetch: (url: string, init?: RequestInit) => Promise<Response> } {
  const calls: Call[] = [];
  return {
    calls,
    fetch: (url, init) => {
      calls.push({ url, init });
      if (url === '/api/auth/antiforgery') {
        return Promise.resolve(Response.json({ token: `csrf-${String(calls.length)}` }));
      }
      if (url === '/api/auth/me') {
        return Promise.resolve(Response.json({ title: 'Unauthorized' }, { status: 401 }));
      }
      return Promise.resolve(Response.json({ id: '1', name: 'Main', balance: 5, createdAt: '' }, { status: 201 }));
    },
  };
}

function header(call: Call | undefined, name: string): string | null {
  return new Headers(call?.init?.headers).get(name);
}

describe('ApiClient', () => {
  test('state-changing requests send the antiforgery token and the same-origin cookie only', async () => {
    const backend = fakeBackend();
    const api = new ApiClient(backend.fetch);

    await api.openAccount('Main', 5);

    const post = backend.calls.find((c) => c.init?.method === 'POST');
    expect(header(post, 'X-XSRF-TOKEN')).toBe('csrf-1');
    expect(post?.init?.credentials).toBe('same-origin');
    expect(header(post, 'Authorization')).toBeNull();
    expect(header(post, 'X-Api-Key')).toBeNull();
  });

  test('reads do not fetch or send a token', async () => {
    const backend = fakeBackend();
    const api = new ApiClient(backend.fetch);

    await api.listAccounts();

    expect(backend.calls).toHaveLength(1);
    expect(header(backend.calls[0], 'X-XSRF-TOKEN')).toBeNull();
  });

  test('login refreshes the token for the new identity', async () => {
    const backend = fakeBackend();
    const api = new ApiClient(backend.fetch);

    await api.login('a@example.test', 'correct horse battery');
    await api.openAccount('Main', 1);

    const posts = backend.calls.filter((c) => c.init?.method === 'POST');
    expect(header(posts[0], 'X-XSRF-TOKEN')).toBe('csrf-1');
    expect(header(posts[1], 'X-XSRF-TOKEN')).toBe('csrf-3');
  });

  test('me returns null when signed out and errors carry the status', async () => {
    const api = new ApiClient(fakeBackend().fetch);
    expect(await api.me()).toBeNull();
    expect(new ApiError(429, 'Too many requests').status).toBe(429);
  });
});
