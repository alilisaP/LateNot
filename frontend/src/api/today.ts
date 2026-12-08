import { useQuery } from '@tanstack/react-query'
import { apiFetch } from './client'

/** What the plan for an upcoming event came to; see DayPlanner on the server. */
export type PlanStatus = 'onTime' | 'delayed' | 'late' | 'noRoute' | 'noOrigin' | 'stayPut' | 'unavailable'

export type Ride = { mode: string; line: string | null; from: string; departs: string; delayMinutes: number }
export type DayAlert = { id: string; header: string; lines: string[] }
export type Chain = { previousTitle: string; previousEndsAt: string; stayPut: boolean }

export type DayPlan = {
  status: PlanStatus
  originName: string
  leaveAt: string | null
  arriveBy: string | null
  arrivesAt: string | null
  delayMinutes: number
  lateByMinutes: number
  walkMinutes: number
  transfers: number
  rides: Ride[]
  chain: Chain | null
  alerts: DayAlert[]
}

export type EventState = 'upcoming' | 'inProgress' | 'over'

export type DayEvent = {
  eventId: string
  title: string
  start: string
  end: string | null
  place: { id: string; name: string }
  state: EventState
  plan: DayPlan | null
}

export type Day = { date: string; timeZone: string; now: string; events: DayEvent[] }

export const todayQueryKey = ['today'] as const

/** Today's events with when to leave. Refreshed every minute while the app is open, and when it comes back to the front. */
export function useToday() {
  return useQuery({
    queryKey: todayQueryKey,
    queryFn: () => apiFetch<Day>('/today'),
    refetchInterval: 60_000,
    refetchOnWindowFocus: true,
    staleTime: 20_000,
  })
}
