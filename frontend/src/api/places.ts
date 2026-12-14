import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { apiFetch } from './client'
import { todayQueryKey } from './today'

export type PlaceDto = {
  id: string
  name: string
  latitude: number
  longitude: number
  address: string | null
  /** Events at this place (list only); a place with events cannot be deleted. */
  eventCount: number
}

export type PlaceInput = { name: string; latitude: number; longitude: number; address: string | null }

/** One match for an address; name is the place's own name, if any. */
export type PlaceCandidate = { displayName: string; name: string | null; latitude: number; longitude: number }

export const placesKey = ['places'] as const

export function usePlaces() {
  return useQuery({ queryKey: placesKey, queryFn: () => apiFetch<PlaceDto[]>('/places'), staleTime: 60_000 })
}

/** Places show up in lists and plans, so everything refreshes. */
function useRefreshPlaces() {
  const client = useQueryClient()
  return () =>
    Promise.all([
      client.invalidateQueries({ queryKey: placesKey }),
      client.invalidateQueries({ queryKey: ['events'] }),
      client.invalidateQueries({ queryKey: ['day'] }),
      client.invalidateQueries({ queryKey: todayQueryKey }),
    ])
}

export function useCreatePlace() {
  const refresh = useRefreshPlaces()
  return useMutation({
    mutationFn: (input: PlaceInput) => apiFetch<PlaceDto>('/places', { method: 'POST', body: JSON.stringify(input) }),
    onSuccess: refresh,
  })
}

export function useUpdatePlace() {
  const refresh = useRefreshPlaces()
  return useMutation({
    mutationFn: ({ id, input }: { id: string; input: PlaceInput }) =>
      apiFetch<PlaceDto>(`/places/${id}`, { method: 'PUT', body: JSON.stringify(input) }),
    onSuccess: refresh,
  })
}

export function useDeletePlace() {
  const refresh = useRefreshPlaces()
  return useMutation({
    mutationFn: (id: string) => apiFetch<void>(`/places/${id}`, { method: 'DELETE' }),
    onSuccess: refresh,
  })
}

/** Looks an address up, only when asked: no search-as-you-type. */
export function useSearchPlaces() {
  return useMutation({
    mutationFn: (query: string) => apiFetch<PlaceCandidate[]>(`/places/search?q=${encodeURIComponent(query)}`),
  })
}
