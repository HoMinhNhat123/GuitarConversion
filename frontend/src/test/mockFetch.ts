import { vi } from 'vitest'

type Handler = (init: RequestInit | undefined, url: string) => unknown

export interface Route {
  method?: string
  /** Matched against the full request path. */
  path: string | RegExp
  status?: number
  body?: unknown
  handler?: Handler
}

/** Replaces fetch with a tiny router. Unmatched requests fail the test loudly. */
export function mockFetch(routes: Route[]) {
  const calls: { method: string; url: string; init?: RequestInit }[] = []
  const fetchMock = vi.fn(async (input: RequestInfo | URL, init?: RequestInit) => {
    const url = typeof input === 'string' ? input : input.toString()
    const method = (init?.method ?? 'GET').toUpperCase()
    calls.push({ method, url, init })
    const route = routes.find(
      (r) => (r.method ?? 'GET') === method && (typeof r.path === 'string' ? r.path === url : r.path.test(url))
    )
    if (!route) throw new Error(`Unexpected request: ${method} ${url}`)
    const body = route.handler ? route.handler(init, url) : route.body
    const status = route.status ?? 200
    return new Response(status === 204 ? null : JSON.stringify(body ?? {}), {
      status,
      headers: { 'Content-Type': status >= 400 ? 'application/problem+json' : 'application/json' }
    })
  })
  vi.stubGlobal('fetch', fetchMock)
  return { fetchMock, calls }
}
