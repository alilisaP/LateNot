import { afterEach, vi } from 'vitest'
import { ApiError, apiFetch, shouldRetry } from './client'
import { getHealth } from './health'

function respond(body: BodyInit | null, init: ResponseInit = {}) {
  const fetchMock = vi.fn().mockResolvedValue(new Response(body, init))
  vi.stubGlobal('fetch', fetchMock)
  return fetchMock
}

afterEach(() => vi.unstubAllGlobals())

describe('apiFetch', () => {
  it('asks for JSON from the /api prefix and returns the parsed body', async () => {
    const fetchMock = respond(JSON.stringify([{ id: 1 }]), { status: 200 })

    const result = await apiFetch<{ id: number }[]>('/events')

    expect(result).toEqual([{ id: 1 }])
    const [url, init] = fetchMock.mock.calls[0]
    expect(url).toBe('/api/events')
    expect(new Headers(init.headers).get('Accept')).toBe('application/json')
  })

  it('sends JSON bodies with a content type', async () => {
    const fetchMock = respond(JSON.stringify({}), { status: 201 })

    await apiFetch('/events', { method: 'POST', body: JSON.stringify({ title: 'x' }) })

    expect(new Headers(fetchMock.mock.calls[0][1].headers).get('Content-Type')).toBe('application/json')
  })

  it('returns undefined for 204 No Content', async () => {
    respond(null, { status: 204 })
    expect(await apiFetch('/events/1', { method: 'DELETE' })).toBeUndefined()
  })

  it('turns a problem-details error into an ApiError with its text and status', async () => {
    respond(JSON.stringify({ title: 'Bad Request', detail: 'Title is required.' }), { status: 400 })

    await expect(apiFetch('/events')).rejects.toMatchObject({ name: 'ApiError', status: 400, message: 'Title is required.' })
  })

  it('shows what is wrong with the form when the server lists validation errors', async () => {
    respond(JSON.stringify({ title: 'One or more validation errors occurred.', errors: { End: ['End must be after Start.'] } }), { status: 400 })

    await expect(apiFetch('/events')).rejects.toMatchObject({ status: 400, message: 'End must be after Start.' })
  })

  it('falls back to the title, then the status text, when the error has no detail', async () => {
    respond(JSON.stringify({ title: 'Not Found' }), { status: 404 })
    await expect(apiFetch('/x')).rejects.toMatchObject({ message: 'Not Found' })

    respond('<html>oops</html>', { status: 502, statusText: 'Bad Gateway' })
    await expect(apiFetch('/x')).rejects.toMatchObject({ status: 502, message: 'Bad Gateway' })
  })

  it('reports an unreachable server as a network error (status 0)', async () => {
    vi.stubGlobal('fetch', vi.fn().mockRejectedValue(new TypeError('Failed to fetch')))

    const error = await apiFetch('/events').catch((e: unknown) => e)

    expect(error).toBeInstanceOf(ApiError)
    expect((error as ApiError).isNetworkError).toBe(true)
    expect((error as ApiError).message).toBe('Cannot reach the server')
  })
})

describe('getHealth', () => {
  it('is true when the health check answers OK, and never uses a cached answer', async () => {
    const fetchMock = respond('Healthy', { status: 200 })

    expect(await getHealth()).toBe(true)
    expect(fetchMock.mock.calls[0][0]).toBe('/api/health')
    expect(fetchMock.mock.calls[0][1].cache).toBe('no-store')
  })

  it('is false when the API answers with an error', async () => {
    respond('Unhealthy', { status: 503 })
    expect(await getHealth()).toBe(false)
  })

  it('is false, not an exception, when the server cannot be reached', async () => {
    vi.stubGlobal('fetch', vi.fn().mockRejectedValue(new TypeError('Failed to fetch')))
    expect(await getHealth()).toBe(false)
  })
})

describe('shouldRetry', () => {
  it('tries a temporary failure once more: no connection, or a server error', () => {
    expect(shouldRetry(0, new ApiError('Cannot reach the server', 0))).toBe(true)
    expect(shouldRetry(0, new ApiError('Journey planner unavailable.', 502))).toBe(true)
    expect(shouldRetry(0, new Error('boom'))).toBe(true)
  })

  it('does not ask again after a definite answer, so "not found" and "no start place" show at once', () => {
    for (const status of [400, 404, 409, 422]) expect(shouldRetry(0, new ApiError('no', status))).toBe(false)
  })

  it('gives up after one retry', () => {
    expect(shouldRetry(1, new ApiError('Journey planner unavailable.', 502))).toBe(false)
  })
})
