import { useQuery } from '@tanstack/react-query'
import { API_BASE } from './client'

/** True when the health check answers; never throws. */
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
    // A tiny request once a minute, and when the app returns to the front.
    refetchInterval: 60_000,
    refetchOnWindowFocus: true,
    staleTime: 15_000,
  })
}
