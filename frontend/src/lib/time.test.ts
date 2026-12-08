import { formatDay, greetingFor, hourIn } from './time'

// 2026-12-08 is in winter: Warsaw is UTC+1.
const at = (utc: string) => new Date(`2026-12-08T${utc}:00Z`)

describe('hourIn', () => {
  it('uses Warsaw time whatever the device zone is', () => {
    expect(hourIn(at('07:30'))).toBe(8)
    expect(hourIn(at('23:30'))).toBe(0) // midnight, not 24
  })

  it('follows summer time', () => {
    expect(hourIn(new Date('2026-07-01T07:30:00Z'))).toBe(9)
  })
})

describe('greetingFor', () => {
  it.each([
    ['02:00', 'Good night'],      // 03:00 in Warsaw
    ['03:59', 'Good night'],      // 04:59: still night
    ['04:00', 'Good morning'],    // 05:00
    ['10:59', 'Good morning'],    // 11:59
    ['11:00', 'Good afternoon'],  // 12:00
    ['16:59', 'Good afternoon'],  // 17:59
    ['17:00', 'Good evening'],    // 18:00
    ['21:30', 'Good evening'],
    ['23:30', 'Good night'],      // 00:30
  ])('at %s UTC says %s', (utc, expected) => {
    expect(greetingFor(at(utc))).toBe(expected)
  })
})

describe('formatDay', () => {
  it('writes the weekday, day and month', () => {
    expect(formatDay(at('12:00'))).toBe('Tuesday, 8 December')
  })

  it('shows the Warsaw day, not the UTC day', () => {
    expect(formatDay(at('23:30'))).toBe('Wednesday, 9 December')
  })
})
