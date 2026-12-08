import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { apiFetch } from './client'
import { todayQueryKey } from './today'

export type SettingsDto = {
  /** Where trips start unless you come straight from another event. */
  defaultOriginPlaceId: string | null
  bufferMinutes: number
}

export const settingsKey = ['settings'] as const

/** The server limits the buffer to this many minutes. */
export const MAX_BUFFER_MINUTES = 120

export function useSettings() {
  return useQuery({ queryKey: settingsKey, queryFn: () => apiFetch<SettingsDto>('/settings') })
}

/** Settings change every plan (the start, the time to spare), so the day views refresh too. */
export function useSaveSettings() {
  const client = useQueryClient()
  return useMutation({
    mutationFn: (settings: SettingsDto) => apiFetch<SettingsDto>('/settings', { method: 'PUT', body: JSON.stringify(settings) }),
    onSuccess: (saved) => {
      client.setQueryData(settingsKey, saved)
      return Promise.all([client.invalidateQueries({ queryKey: ['day'] }), client.invalidateQueries({ queryKey: todayQueryKey })])
    },
  })
}
