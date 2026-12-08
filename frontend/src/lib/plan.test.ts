import { makeEvent, makePlan as plan } from '../test/fixtures'
import { noticeText, planIconKind, planPill, rideSummary, routeLink, vehicleName } from './plan'
import { formatTime, inText, minutesBetween } from './time'

describe('planPill', () => {
  it.each([
    [{ status: 'onTime' as const }, 'ok', 'On time'],
    [{ status: 'delayed' as const, delayMinutes: 6 }, 'late', '+6 min'],
    [{ status: 'late' as const, lateByMinutes: 4 }, 'late', '4 min late'],
    [{ status: 'noRoute' as const }, 'neutral', 'No route in time'],
    [{ status: 'noOrigin' as const }, 'warn', 'Set your home place'],
    [{ status: 'stayPut' as const }, 'info', 'Already there'],
    [{ status: 'unavailable' as const }, 'neutral', 'Planner offline'],
  ])('%j is %s "%s"', (overrides, tone, label) => {
    expect(planPill(plan(overrides))).toEqual({ tone, label })
  })
})

describe('vehicle names and ride summary', () => {
  it('uses everyday words', () => {
    expect(vehicleName('Subway')).toBe('Metro')
    expect(vehicleName('Rail')).toBe('Train')
    expect(vehicleName('Tram')).toBe('Tram')
    expect(vehicleName('Other')).toBe('Ride')
  })

  it('joins the rides with arrows', () => {
    const rides = [
      { mode: 'Tram', line: '17', from: 'A', departs: '', delayMinutes: 0 },
      { mode: 'Bus', line: '181', from: 'B', departs: '', delayMinutes: 0 },
      { mode: 'Subway', line: 'M1', from: 'C', departs: '', delayMinutes: 0 },
    ]
    expect(rideSummary(rides)).toBe('Tram 17 → Bus 181 → Metro M1')
  })

  it('copes with a ride that has no line and with no rides at all', () => {
    expect(rideSummary([{ mode: 'Rail', line: null, from: 'A', departs: '', delayMinutes: 0 }])).toBe('Train')
    expect(rideSummary([])).toBe('')
  })
})

describe('planIconKind', () => {
  it('shows the first vehicle', () => {
    expect(planIconKind(plan())).toBe('tram')
    expect(planIconKind(plan({ rides: [{ mode: 'Bus', line: '1', from: '', departs: '', delayMinutes: 0 }] }))).toBe('bus')
    expect(planIconKind(plan({ rides: [{ mode: 'Subway', line: 'M1', from: '', departs: '', delayMinutes: 0 }] }))).toBe('metro')
    expect(planIconKind(plan({ rides: [{ mode: 'Rail', line: 'S3', from: '', departs: '', delayMinutes: 0 }] }))).toBe('train')
  })

  it('shows a walk for a journey without rides, and nothing when there is no journey', () => {
    expect(planIconKind(plan({ rides: [] }))).toBe('walk')
    expect(planIconKind(null)).toBe('none')
    expect(planIconKind(plan({ status: 'noRoute', leaveAt: null, rides: [] }))).toBe('none')
  })
})

describe('routeLink', () => {
  it('names the event and the occurrence, safely encoded', () => {
    expect(routeLink(makeEvent({ eventId: 'abc', start: '2026-12-08T10:15:00+01:00' })))
      .toBe('/route?event=abc&at=2026-12-08T10%3A15%3A00%2B01%3A00')
  })
})

describe('noticeText', () => {
  it('counts', () => {
    expect(noticeText(1)).toBe('1 notice')
    expect(noticeText(3)).toBe('3 notices')
  })
})

describe('time helpers', () => {
  it('formats a time in Warsaw whatever offset it came with', () => {
    expect(formatTime('2026-12-08T09:15:00+01:00')).toBe('09:15')
    expect(formatTime('2026-12-08T08:15:00Z')).toBe('09:15')
    expect(formatTime('2026-07-08T08:15:00Z')).toBe('10:15') // summer time
    expect(formatTime(new Date('2026-12-08T22:59:00Z'))).toBe('23:59')
    expect(formatTime('2026-12-08T23:00:00Z')).toBe('00:00')
  })

  it('measures minutes both ways, rounded', () => {
    const a = new Date('2026-12-08T08:00:00Z')
    expect(minutesBetween(a, new Date('2026-12-08T08:23:00Z'))).toBe(23)
    expect(minutesBetween(a, new Date('2026-12-08T08:23:40Z'))).toBe(24)
    expect(minutesBetween(a, new Date('2026-12-08T07:50:00Z'))).toBe(-10)
  })

  it.each([
    [-5, 'now'],
    [0, 'now'],
    [1, 'in 1 min'],
    [23, 'in 23 min'],
    [59, 'in 59 min'],
    [60, 'in 1 h'],
    [65, 'in 1 h 5 min'],
    [120, 'in 2 h'],
  ])('%i minutes reads "%s"', (minutes, text) => {
    expect(inText(minutes)).toBe(text)
  })
})
