import { render } from '@testing-library/react';
import { MemoryRouter } from 'react-router-dom';
import type { ApiClient } from '../api/ApiClient';
import { ApiProvider } from '../api/ApiContext';
import { App } from '../App';

/** Renders the whole app at `route` with `client` as the API. */
export function renderApp(client: ApiClient, route = '/') {
  return render(
    <ApiProvider client={client}>
      <MemoryRouter initialEntries={[route]}>
        <App />
      </MemoryRouter>
    </ApiProvider>,
  );
}

/** A fetch stub that records calls and answers from a route table ("METHOD /api/path"). */
export function fakeFetch(routes: Record<string, (init: RequestInit) => Response | Promise<Response>>) {
  const calls: { method: string; url: string; init: RequestInit }[] = [];
  const impl = async (input: RequestInfo | URL, init: RequestInit = {}) => {
    const url = String(input);
    const method = init.method ?? 'GET';
    calls.push({ method, url, init });
    const handler = routes[`${method} ${url}`];
    if (!handler) {
      return problem(404, 'not_found', `no route ${method} ${url}`);
    }
    return handler(init);
  };
  return { fetch: impl as typeof fetch, calls };
}

export function json(body: unknown, status = 200): Response {
  return new Response(JSON.stringify(body), { status, headers: { 'Content-Type': 'application/json' } });
}

export function problem(
  status: number,
  code: string,
  detail: string,
  issues: { path: string; message: string }[] = [],
  extra: Record<string, unknown> = {},
): Response {
  return new Response(
    JSON.stringify({ type: `urn:ai-interviewer:problem:${code}`, title: 'Error', status, detail, code, exitCode: 4, issues, ...extra }),
    { status, headers: { 'Content-Type': 'application/problem+json' } },
  );
}
