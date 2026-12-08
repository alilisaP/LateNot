import { useQuery } from '@tanstack/react-query'
import { apiFetch } from './client'

/**
 * The credit the City Hall requires for its vehicle positions (its name, the download date, a link), as the server words it.
 * Empty until the server has read the feed once.
 */
export function useAttribution() {
  return useQuery({
    queryKey: ['live', 'attribution'],
    queryFn: async () => (await apiFetch<{ attribution: string }>('/live/status')).attribution,
    staleTime: 5 * 60_000,
    retry: false,
  })
}
