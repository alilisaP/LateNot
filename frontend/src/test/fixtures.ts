import type { EventDto } from '../api/events'
import type { PlaceDto } from '../api/places'
import type { Day, DayEvent, DayPlan } from '../api/today'

/** Tuesday 8 December 2026, 08:52 in Warsaw (UTC+1): the "now" most screen tests run at. */
export const NOW = '2026-12-08T07:52:00Z'

export function makePlan(overrides: Partial<DayPlan> = {}): DayPlan {
  return {
    status: 'onTime', originName: 'Home', leaveAt: '2026-12-08T09:15:00+01:00', arriveBy: '2026-12-08T10:05:00+01:00',
    arrivesAt: '2026-12-08T09:55:00+01:00', delayMinutes: 0, lateByMinutes: 0, walkMinutes: 10, transfers: 0,
    rides: [{ mode: 'Tram', line: '17', from: 'Stawki', departs: '2026-12-08T09:30:00+01:00', delayMinutes: 0 }],
    chain: null, alerts: [], ...overrides,
  }
}

export function makeEvent(overrides: Partial<DayEvent> = {}): DayEvent {
  return {
    eventId: 'e1', title: 'Lecture', start: '2026-12-08T10:15:00+01:00', end: '2026-12-08T11:45:00+01:00',
    place: { id: 'p1', name: 'PJATK' }, state: 'upcoming', plan: makePlan(), ...overrides,
  }
}

export function makeDay(events: DayEvent[] = [makeEvent()]): Day {
  return { date: '2026-12-08', timeZone: 'Europe/Warsaw', now: '2026-12-08T08:52:00+01:00', events }
}

/** A one-off lecture on 8 December 2026, 10:15-11:45 Warsaw time (09:15-10:45 UTC), as the events API returns it. */
export function makeEventDto(overrides: Partial<EventDto> = {}): EventDto {
  return {
    id: 'e1', title: 'Lecture', placeId: 'p1', placeName: 'PJATK', startUtc: '2026-12-08T09:15:00+00:00', endUtc: '2026-12-08T10:45:00+00:00',
    timeZoneId: 'Europe/Warsaw', arriveEarlyMinutes: 10, notes: null, recurrenceRule: null, sourceId: null, ...overrides,
  }
}

export function makePlaces(): PlaceDto[] {
  return [
    { id: 'p1', name: 'PJATK', latitude: 52.22, longitude: 21.01, address: null, eventCount: 2 },
    { id: 'p2', name: 'Home', latitude: 52.25, longitude: 20.97, address: 'Kolska 9B', eventCount: 0 },
  ]
}
