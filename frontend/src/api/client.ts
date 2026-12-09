/** Where the API lives. The browser talks to its own origin ("/api"); the dev/preview server (and later the host) forwards it. */
export const API_BASE: string = import.meta.env.VITE_API_URL ?? '/api'

/** The API answered with an error, or could not be reached at all (status 0). */
export class ApiError extends Error {
  status: number

  constructor(message: string, status: number) {
    super(message)
    this.name = 'ApiError'
    this.status = status
  }

  get isNetworkError(): boolean {
    return this.status === 0
  }
}

/** The API reports errors as RFC 7807 problem details; show their text when there is some, and the first thing wrong with a form. */
async function messageOf(res: Response): Promise<string> {
  try {
    const problem = (await res.json()) as { detail?: string; title?: string; errors?: Record<string, string[]> }
    const firstValidation = problem.errors ? Object.values(problem.errors).flat()[0] : undefined
    return firstValidation ?? problem.detail ?? problem.title ?? res.statusText
  } catch {
    return res.statusText || `Request failed (${res.status})`
  }
}

export async function apiFetch<T>(path: string, init: RequestInit = {}): Promise<T> {
  const headers = new Headers(init.headers)
  headers.set('Accept', 'application/json')
  if (init.body !== undefined && !headers.has('Content-Type')) headers.set('Content-Type', 'application/json')

  let res: Response
  try {
    res = await fetch(`${API_BASE}${path}`, { ...init, headers })
  } catch {
    throw new ApiError('Cannot reach the server', 0)
  }

  if (!res.ok) throw new ApiError(await messageOf(res), res.status)
  if (res.status === 204) return undefined as T
  return (await res.json()) as T
}

/**
 * The app's retry rule for queries: one more try, but only when the failure may be temporary (no connection, or a server
 * error). A definite answer such as "not found" or "no start place" will not change by asking again, so it shows at once.
 */
export function shouldRetry(failureCount: number, error: unknown): boolean {
  if (failureCount >= 1) return false
  return !(error instanceof ApiError) || error.status === 0 || error.status >= 500
}
