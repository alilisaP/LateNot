import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { apiFetch } from './client'
import { todayQueryKey } from './today'

export type SyncReport = {
  created: number
  updated: number
  removed: number
  skippedNoLocation: number
  skippedPast: number
  allDaySkipped: number
  cancelledSkipped: number
  unresolved: string[]
  pending: number
}

export type CalendarDto = {
  id: string
  name: string
  /** Only the host: the full address is a secret. */
  source: string
  timeZoneId: string
  lastSyncedAt: string | null
  lastError: string | null
  eventCount: number
  unresolvedLocations: string[]
  pendingLocations: number
  report?: SyncReport | null
}

const calendarsKey = ['calendars'] as const

export function useCalendars() {
  return useQuery({ queryKey: calendarsKey, queryFn: () => apiFetch<CalendarDto[]>('/calendars') })
}

function useRefreshAfterSync() {
  const client = useQueryClient()
  return () =>
    Promise.all([
      client.invalidateQueries({ queryKey: calendarsKey }),
      client.invalidateQueries({ queryKey: ['events'] }),
      client.invalidateQueries({ queryKey: ['day'] }),
      client.invalidateQueries({ queryKey: todayQueryKey }),
    ])
}

/** Links a calendar and reads it once; slow, as new places are looked up one at a time. */
export function useLinkCalendar() {
  const refresh = useRefreshAfterSync()
  return useMutation({
    mutationFn: (input: { name: string; url: string }) =>
      apiFetch<CalendarDto>('/calendars', { method: 'POST', body: JSON.stringify(input) }),
    onSuccess: refresh,
  })
}

export function useSyncCalendar() {
  const refresh = useRefreshAfterSync()
  return useMutation({
    mutationFn: (id: string) => apiFetch<CalendarDto>(`/calendars/${id}/sync`, { method: 'POST' }),
    onSuccess: refresh,
  })
}

export function useUnlinkCalendar() {
  const refresh = useRefreshAfterSync()
  return useMutation({
    mutationFn: ({ id, keepEvents }: { id: string; keepEvents: boolean }) =>
      apiFetch<void>(`/calendars/${id}?keepEvents=${keepEvents}`, { method: 'DELETE' }),
    onSuccess: refresh,
  })
}
