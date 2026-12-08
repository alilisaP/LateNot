import { useQuery } from '@tanstack/react-query'
import { API_BASE } from './client'

/** True when the API answers its health check. Never throws: "cannot reach it" is an answer, not an error. */
export async function getHealth(signal?: AbortSignal): Promise<boolean> {
  try {
    const res = await fetch(`${API_BASE}/health`, { cache: 'no-store', signal })
    return res.ok
  } catch {
    return false
  }
}

export function useHealth() {
  return useQuery({
    queryKey: ['health'],
    queryFn: ({ signal }) => getHealth(signal),
    // Light on mobile data: a tiny request once a minute, and again when the app comes back to the front.
    refetchInterval: 60_000,
    refetchOnWindowFocus: true,
    staleTime: 15_000,
  })
}
