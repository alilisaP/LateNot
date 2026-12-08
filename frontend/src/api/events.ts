import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { gridRange } from '../lib/calendar'
import { toUtcZ } from '../lib/zoned'
import { apiFetch } from './client'
import { todayQueryKey, type Day } from './today'

/** An event as the API describes it. For one date of a series (from the list) the times are that date's; from GET /events/{id} they are the first occurrence's. */
export type EventDto = {
  id: string
  title: string
  placeId: string
  placeName: string
  startUtc: string
  endUtc: string
  timeZoneId: string
  arriveEarlyMinutes: number
  notes: string | null
  recurrenceRule: string | null
  /** Set for events that come from a linked calendar: they are read-only here. */
  sourceId: string | null
}

export type PlaceDto = { id: string; name: string; latitude: number; longitude: number; address: string | null }

/** What is sent to create or change an event. Times are ISO text with an offset. */
export type EventInput = {
  title: string
  placeId: string
  start: string
  end: string
  timeZoneId: string
  arriveEarlyMinutes: number
  notes: string | null
  recurrenceRule: string | null
}

/** One entry per date, for the month grid's dots. */
export function useMonthEvents(month: string) {
  return useQuery({
    queryKey: ['events', 'month', month],
    queryFn: () => {
      const { from, to } = gridRange(month)
      return apiFetch<EventDto[]>(`/events?from=${encodeURIComponent(from)}&to=${encodeURIComponent(to)}`)
    },
  })
}

/** A day's events with when to leave for each (the same view as Today, for any date). */
export function useDay(date: string) {
  return useQuery({
    queryKey: ['day', date],
    queryFn: () => apiFetch<Day>(`/days/${date}`),
    refetchInterval: 60_000,
    refetchOnWindowFocus: true,
    staleTime: 20_000,
  })
}

export function useEvent(id: string | null) {
  return useQuery({
    queryKey: ['events', 'one', id],
    queryFn: () => apiFetch<EventDto>(`/events/${id}`),
    enabled: id !== null,
  })
}

export function usePlaces() {
  return useQuery({ queryKey: ['places'], queryFn: () => apiFetch<PlaceDto[]>('/places'), staleTime: 5 * 60_000 })
}

/** After any change, everything that shows events is out of date. */
function useRefreshSchedule() {
  const client = useQueryClient()
  return () =>
    Promise.all([
      client.invalidateQueries({ queryKey: ['events'] }),
      client.invalidateQueries({ queryKey: ['day'] }),
      client.invalidateQueries({ queryKey: todayQueryKey }),
    ])
}

const occurrencePath = (id: string, start: string) => `/events/${id}/occurrences/${encodeURIComponent(toUtcZ(start))}`

export function useCreateEvent() {
  const refresh = useRefreshSchedule()
  return useMutation({
    mutationFn: (input: EventInput) => apiFetch<EventDto>('/events', { method: 'POST', body: JSON.stringify(input) }),
    onSuccess: refresh,
  })
}

/** Change the event itself: a one-off, or every date of a series. */
export function useUpdateEvent() {
  const refresh = useRefreshSchedule()
  return useMutation({
    mutationFn: ({ id, input }: { id: string; input: EventInput }) =>
      apiFetch<EventDto>(`/events/${id}`, { method: 'PUT', body: JSON.stringify(input) }),
    onSuccess: refresh,
  })
}

/** Just this one: the date is skipped in the series and a one-off event with these details takes its place. */
export function useEditOccurrence() {
  const refresh = useRefreshSchedule()
  return useMutation({
    mutationFn: ({ id, start, input }: { id: string; start: string; input: EventInput }) =>
      apiFetch<EventDto>(occurrencePath(id, start), { method: 'PUT', body: JSON.stringify(input) }),
    onSuccess: refresh,
  })
}

export function useDeleteEvent() {
  const refresh = useRefreshSchedule()
  return useMutation({
    mutationFn: (id: string) => apiFetch<void>(`/events/${id}`, { method: 'DELETE' }),
    onSuccess: refresh,
  })
}

/** Just this one: skip a single date of a series (for an event that does not repeat this deletes it). */
export function useSkipOccurrence() {
  const refresh = useRefreshSchedule()
  return useMutation({
    mutationFn: ({ id, start }: { id: string; start: string }) => apiFetch<void>(occurrencePath(id, start), { method: 'DELETE' }),
    onSuccess: refresh,
  })
}
