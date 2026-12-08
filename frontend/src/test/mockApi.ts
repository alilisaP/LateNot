import { vi } from 'vitest'

export type MockRequest = { method: string; path: string; query: URLSearchParams; body: unknown }
/** A reply: a Response as is, an object as 200 JSON, or nothing for 204. */
type Reply = Response | object | undefined | null
type Handler = Reply | ((req: MockRequest, params: Record<string, string>) => Reply | Promise<Reply>)

/** A JSON error reply in the shape the API uses (problem details). */
export const problem = (status: number, title: string, detail?: string) =>
  new Response(JSON.stringify({ title, detail }), { status, headers: { 'Content-Type': 'application/problem+json' } })

/** A reply that never arrives, for testing the "working..." state. */
export const never = () => new Promise<Reply>(() => {})

/**
 * Replaces fetch with a fake API. Routes are "METHOD /api/path", with ":name" for a changing part
 * ("GET /api/days/:date"). Anything not listed is a 404, except the health check, which answers OK.
 */
export function mockApi(routes: Record<string, Handler>) {
  const calls: MockRequest[] = []
  const table = Object.entries(routes).map(([key, handler]) => {
    const [method, pattern] = key.split(' ')
    const names: string[] = []
    const regex = new RegExp('^' + pattern.replace(/:([a-z]+)/gi, (_, n: string) => (names.push(n), '([^/]+)')) + '$')
    return { method, regex, names, handler }
  })

  const fetchMock = vi.fn(async (input: RequestInfo | URL, init?: RequestInit) => {
    const url = new URL(String(input), 'http://localhost')
    const method = (init?.method ?? 'GET').toUpperCase()
    const body = typeof init?.body === 'string' ? (JSON.parse(init.body) as unknown) : undefined
    const request: MockRequest = { method, path: url.pathname, query: url.searchParams, body }
    calls.push(request)

    for (const route of table) {
      const match = route.method === method && route.regex.exec(url.pathname)
      if (!match) continue
      const params = Object.fromEntries(route.names.map((n, i) => [n, decodeURIComponent(match[i + 1])]))
      const reply = typeof route.handler === 'function' ? await route.handler(request, params) : route.handler
      if (reply instanceof Response) return reply
      return reply == null ? new Response(null, { status: 204 }) : new Response(JSON.stringify(reply), { status: 200 })
    }
    if (url.pathname === '/api/health') return new Response('Healthy', { status: 200 })
    return new Response('Not found', { status: 404 })
  })
  vi.stubGlobal('fetch', fetchMock)

  return {
    calls,
    /** The requests made with this method to a path starting with <paramref name="prefix"/>. */
    sent: (method: string, prefix: string) => calls.filter((c) => c.method === method && c.path.startsWith(prefix)),
  }
}
