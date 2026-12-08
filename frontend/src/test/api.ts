import { vi } from 'vitest'
import type { Day } from '../api/today'
import { makeDay } from './fixtures'

type Options = {
  /** The health check answers OK (default), fails with 503, or never answers. */
  health?: boolean | 'hang'
  /** The body of GET /api/today; null makes it fail with a 500. */
  today?: Day | null
  /** Called for every request, to count or inspect them. */
  onRequest?: (path: string) => void
}

/** Replaces fetch with a fake API, so a screen can be tested with exactly the answers it should get. */
export function stubApi({ health = true, today = makeDay(), onRequest }: Options = {}) {
  const calls: string[] = []
  const fetchMock = vi.fn((input: RequestInfo | URL) => {
    const path = new URL(String(input), 'http://localhost').pathname
    calls.push(path)
    onRequest?.(path)

    if (path === '/api/health') {
      if (health === 'hang') return new Promise<Response>(() => {})
      return Promise.resolve(new Response(health ? 'Healthy' : 'Unhealthy', { status: health ? 200 : 503 }))
    }
    if (path === '/api/today') {
      return Promise.resolve(
        today === null
          ? new Response(JSON.stringify({ title: 'Server error', detail: 'The database is down.' }), { status: 500 })
          : new Response(JSON.stringify(today), { status: 200 }),
      )
    }
    return Promise.resolve(new Response('Not found', { status: 404 }))
  })
  vi.stubGlobal('fetch', fetchMock)
  return { fetchMock, calls }
}
