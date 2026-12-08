import { addDays, addMonths, dayLabel, formatDate, gridRange, monthGrid, monthLabel, monthOf, parseDate, shortDayLabel, weekdayIndex } from './calendar'

describe('dates as text', () => {
  it('parses and formats', () => {
    expect(parseDate('2026-12-08')).toEqual({ y: 2026, m: 12, d: 8 })
    expect(formatDate(2026, 3, 5)).toBe('2026-03-05')
    expect(monthOf('2026-12-08')).toBe('2026-12')
  })

  it('adds days across month, year and leap-day boundaries', () => {
    expect(addDays('2026-12-31', 1)).toBe('2027-01-01')
    expect(addDays('2026-03-01', -1)).toBe('2026-02-28')
    expect(addDays('2028-02-28', 1)).toBe('2028-02-29')
    expect(addDays('2026-12-08', 0)).toBe('2026-12-08')
  })

  it('adds months across the year', () => {
    expect(addMonths('2026-12', 1)).toBe('2027-01')
    expect(addMonths('2026-01', -1)).toBe('2025-12')
    expect(addMonths('2026-12', 14)).toBe('2028-02')
  })

  it('numbers the weekday from Monday', () => {
    expect(weekdayIndex('2026-12-07')).toBe(0) // a Monday
    expect(weekdayIndex('2026-12-08')).toBe(1)
    expect(weekdayIndex('2026-12-13')).toBe(6) // a Sunday
  })
})

describe('monthGrid', () => {
  it('has six whole weeks that start on a Monday', () => {
    const grid = monthGrid('2026-12')
    expect(grid).toHaveLength(42)
    expect(weekdayIndex(grid[0].date)).toBe(0)
  })

  it('starts on the Monday on or before the 1st (1 December 2026 is a Tuesday)', () => {
    const grid = monthGrid('2026-12')
    expect(grid[0]).toEqual({ date: '2026-11-30', inMonth: false })
    expect(grid[1]).toEqual({ date: '2026-12-01', inMonth: true })
  })

  it('does not add a spare week when the 1st is a Monday (1 June 2026)', () => {
    const grid = monthGrid('2026-06')
    expect(grid[0]).toEqual({ date: '2026-06-01', inMonth: true })
    expect(grid[41].date).toBe('2026-07-12')
  })

  it('marks exactly the days of the month as in the month', () => {
    expect(monthGrid('2026-12').filter((d) => d.inMonth)).toHaveLength(31)
    expect(monthGrid('2026-02').filter((d) => d.inMonth)).toHaveLength(28)
    expect(monthGrid('2028-02').filter((d) => d.inMonth)).toHaveLength(29)
  })

  it('has no repeated or missing days', () => {
    const dates = monthGrid('2026-10').map((d) => d.date)
    expect(new Set(dates).size).toBe(42)
    expect(dates.every((d, i) => i === 0 || d === addDays(dates[i - 1], 1))).toBe(true)
  })
})

describe('gridRange', () => {
  it('asks for the whole grid in Warsaw time, from midnight to midnight', () => {
    const { from, to } = gridRange('2026-12')
    expect(from).toBe('2026-11-30T00:00:00+01:00')
    expect(to).toBe('2027-01-11T00:00:00+01:00')
  })

  it('copes with a grid that spans the autumn clock change', () => {
    const { from, to } = gridRange('2026-10')
    expect(from).toBe('2026-09-28T00:00:00+02:00')
    expect(to).toBe('2026-11-09T00:00:00+01:00')
  })
})

describe('labels', () => {
  it('writes months and days the same way in every engine', () => {
    expect(monthLabel('2026-12')).toBe('December 2026')
    expect(dayLabel('2026-12-08')).toBe('Tuesday, 8 December')
    expect(dayLabel('2026-12-31')).toBe('Thursday, 31 December')
    expect(shortDayLabel('2026-12-08')).toBe('8 December')
  })
})
