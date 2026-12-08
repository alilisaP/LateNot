import { dateOf, isoInWarsaw, timeOf, toUtcZ, toWarsawIso } from './zoned'

describe('toWarsawIso', () => {
  it('uses the winter offset in winter and the summer offset in summer', () => {
    expect(toWarsawIso('2026-12-08', '10:15')).toBe('2026-12-08T10:15:00+01:00')
    expect(toWarsawIso('2026-07-08', '10:15')).toBe('2026-07-08T10:15:00+02:00')
  })

  it('names the right instant', () => {
    expect(new Date(toWarsawIso('2026-12-08', '10:15')).toISOString()).toBe('2026-12-08T09:15:00.000Z')
    expect(new Date(toWarsawIso('2026-07-08', '10:15')).toISOString()).toBe('2026-07-08T08:15:00.000Z')
    expect(new Date(toWarsawIso('2026-12-08', '00:00')).toISOString()).toBe('2026-12-07T23:00:00.000Z')
  })

  it('handles the day the clocks go forward (29 March 2026): the missing hour moves forward', () => {
    expect(toWarsawIso('2026-03-29', '01:30')).toBe('2026-03-29T01:30:00+01:00')
    expect(toWarsawIso('2026-03-29', '02:30')).toBe('2026-03-29T03:30:00+02:00') // does not exist: same moment as 03:30
    expect(toWarsawIso('2026-03-29', '03:30')).toBe('2026-03-29T03:30:00+02:00')
    expect(toWarsawIso('2026-03-29', '12:00')).toBe('2026-03-29T12:00:00+02:00')
  })

  it('handles the day the clocks go back (25 October 2026): the doubled hour means the first one', () => {
    expect(toWarsawIso('2026-10-25', '01:30')).toBe('2026-10-25T01:30:00+02:00')
    expect(toWarsawIso('2026-10-25', '02:30')).toBe('2026-10-25T02:30:00+02:00') // happens twice; the first
    expect(toWarsawIso('2026-10-25', '03:30')).toBe('2026-10-25T03:30:00+01:00')
  })

  it('makes midnight at the start of the short and long days', () => {
    expect(new Date(toWarsawIso('2026-03-29', '00:00')).toISOString()).toBe('2026-03-28T23:00:00.000Z')
    expect(new Date(toWarsawIso('2026-03-30', '00:00')).toISOString()).toBe('2026-03-29T22:00:00.000Z') // a 23-hour day
    expect(new Date(toWarsawIso('2026-10-26', '00:00')).toISOString()).toBe('2026-10-25T23:00:00.000Z') // after a 25-hour day
  })

  it('round-trips every quarter hour of an ordinary day', () => {
    for (let h = 0; h < 24; h++)
      for (const m of [0, 15, 30, 45]) {
        const time = `${String(h).padStart(2, '0')}:${String(m).padStart(2, '0')}`
        const iso = toWarsawIso('2026-12-08', time)
        expect(timeOf(iso)).toBe(time)
        expect(dateOf(iso)).toBe('2026-12-08')
      }
  })
})

describe('reading an instant back', () => {
  it('gives the Warsaw date and time whatever offset the text came with', () => {
    expect(dateOf('2026-12-08T23:30:00Z')).toBe('2026-12-09')
    expect(timeOf('2026-12-08T23:30:00Z')).toBe('00:30')
    expect(dateOf('2026-07-08T21:59:00Z')).toBe('2026-07-08')
    expect(dateOf('2026-07-08T22:00:00Z')).toBe('2026-07-09')
    expect(timeOf(new Date('2026-12-08T09:15:00Z'))).toBe('10:15')
  })

  it('writes an instant as Warsaw wall-clock text', () => {
    expect(isoInWarsaw(Date.UTC(2026, 11, 8, 9, 15))).toBe('2026-12-08T10:15:00+01:00')
    expect(isoInWarsaw(Date.UTC(2026, 6, 8, 8, 15))).toBe('2026-07-08T10:15:00+02:00')
  })
})

describe('toUtcZ', () => {
  it('writes the UTC form used in addresses', () => {
    expect(toUtcZ('2026-12-08T10:15:00+01:00')).toBe('2026-12-08T09:15:00Z')
    expect(toUtcZ('2026-12-08T09:15:00.000Z')).toBe('2026-12-08T09:15:00Z')
  })
})
