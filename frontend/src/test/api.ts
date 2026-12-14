import { vi } from 'vitest'
import type { Day } from '../api/today'
import { makeDay } from './fixtures'

type Options = {
  health?: boolean | 'hang'
  today?: Day | null
  onRequest?: (path: string) => void
}

/** Replaces fetch with a fake API. */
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
