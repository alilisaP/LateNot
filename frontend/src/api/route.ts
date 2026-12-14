import { useQuery } from '@tanstack/react-query'
import { apiFetch } from './client'

export type PointDto = { latitude: number; longitude: number }

/** One stretch of the journey; geometry is an encoded polyline (precision 5). */
export type RouteLegDto = {
  mode: string
  start: string
  end: string
  from: string
  to: string
  route: string | null
  headsign: string | null
  geometry: string | null
  fromPoint: PointDto | null
  toPoint: PointDto | null
}

export type RouteLeaveDto = {
  leaveAt: string
  firstDeparture: string
  arrivesAt: string
  walkToStopMinutes: number
  bufferMinutes: number
  slackMinutes: number
  transfers: number
  legs: RouteLegDto[]
}

export type RoutePlaceDto = { id: string; name: string; latitude: number | null; longitude: number | null }

/** The answer of GET /events/{id}/plan; leave is null when no journey arrives in time. */
export type RoutePlanDto = {
  eventId: string
  eventTitle: string
  eventStart: string
  arriveBy: string
  origin: RoutePlaceDto
  destination: RoutePlaceDto
  leave: RouteLeaveDto | null
  /** Every journey that arrives in time, recommended first. */
  options?: RouteLeaveDto[]
  chain: { previousTitle: string; previousEndsAt: string; stayPut: boolean } | null
}

/** The best journey for one occurrence of an event. */
export function useRoutePlan(eventId: string | null, at: string | null) {
  return useQuery({
    queryKey: ['route', eventId, at],
    enabled: eventId !== null,
    queryFn: () => apiFetch<RoutePlanDto>(`/events/${eventId}/plan${at ? `?at=${encodeURIComponent(at)}` : ''}`),
    // Timetables and delays move: look again on return.
    refetchOnWindowFocus: true,
    staleTime: 30_000,
  })
}
