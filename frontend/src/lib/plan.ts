import type { DayEvent, DayPlan, Ride } from '../api/today'
import type { StatusTone } from '../components/ui/StatusPill'

export type Pill = { tone: StatusTone; label: string }

/** The colour and words of a plan's status: both, never colour alone. */
export function planPill(plan: DayPlan): Pill {
  switch (plan.status) {
    case 'onTime':
      return { tone: 'ok', label: 'On time' }
    case 'delayed':
      return { tone: 'late', label: `+${plan.delayMinutes} min` }
    case 'late':
      return { tone: 'late', label: `${plan.lateByMinutes} min late` }
    case 'noRoute':
      return { tone: 'neutral', label: 'No route in time' }
    case 'noOrigin':
      return { tone: 'warn', label: 'Set your home place' }
    case 'stayPut':
      return { tone: 'info', label: 'Already there' }
    case 'unavailable':
      return { tone: 'neutral', label: 'Planner offline' }
  }
}

/** What people call the vehicles: "Metro", not "Subway". */
export function vehicleName(mode: string): string {
  if (mode === 'Subway') return 'Metro'
  if (mode === 'Rail') return 'Train'
  if (mode === 'Other') return 'Ride'
  return mode
}

/** "Tram 17 → Bus 181"; empty for a walk. */
export function rideSummary(rides: Ride[]): string {
  return rides.map((r) => (r.line ? `${vehicleName(r.mode)} ${r.line}` : vehicleName(r.mode))).join(' → ')
}

export type IconKind = 'tram' | 'bus' | 'metro' | 'train' | 'walk' | 'none'

/** The icon of an event's row: the first vehicle, a walk, or none. */
export function planIconKind(plan: DayPlan | null): IconKind {
  if (!plan || plan.leaveAt === null) return 'none'
  switch (plan.rides[0]?.mode) {
    case 'Tram':
      return 'tram'
    case 'Bus':
      return 'bus'
    case 'Subway':
      return 'metro'
    case 'Rail':
      return 'train'
    default:
      return 'walk'
  }
}

/** The route screen takes the event and occurrence from the address. */
export function routeLink(event: DayEvent): string {
  return `/route?event=${event.eventId}&at=${encodeURIComponent(event.start)}`
}

export function noticeText(count: number): string {
  return count === 1 ? '1 notice' : `${count} notices`
}
