import { useQuery } from '@tanstack/react-query'
import { apiFetch } from './client'

/** The credit the City Hall requires for vehicle positions; empty until the feed was read once. */
export function useAttribution() {
  return useQuery({
    queryKey: ['live', 'attribution'],
    queryFn: async () => (await apiFetch<{ attribution: string }>('/live/status')).attribution,
    staleTime: 5 * 60_000,
    retry: false,
  })
}
