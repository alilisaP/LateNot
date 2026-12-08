import { dateOf, toWarsawIso } from './zoned'

/** Dates are plain "YYYY-MM-DD" text and months "YYYY-MM": a calendar day has no time zone, and text never shifts by an hour. */

const two = (n: number) => String(n).padStart(2, '0')

export function parseDate(date: string): { y: number; m: number; d: number } {
  const [y, m, d] = date.split('-').map(Number)
  return { y, m, d }
}

export function formatDate(y: number, m: number, d: number): string {
  return `${y}-${two(m)}-${two(d)}`
}

export function addDays(date: string, days: number): string {
  const { y, m, d } = parseDate(date)
  const moved = new Date(Date.UTC(y, m - 1, d + days))
  return formatDate(moved.getUTCFullYear(), moved.getUTCMonth() + 1, moved.getUTCDate())
}

export function monthOf(date: string): string {
  return date.slice(0, 7)
}

export function firstOf(month: string): string {
  return `${month}-01`
}

export function addMonths(month: string, months: number): string {
  const [y, m] = month.split('-').map(Number)
  const moved = new Date(Date.UTC(y, m - 1 + months, 1))
  return `${moved.getUTCFullYear()}-${two(moved.getUTCMonth() + 1)}`
}

/** 0 for Monday ... 6 for Sunday: weeks start on Monday in Poland. */
export function weekdayIndex(date: string): number {
  const { y, m, d } = parseDate(date)
  return (new Date(Date.UTC(y, m - 1, d)).getUTCDay() + 6) % 7
}

export const WEEKDAYS = ['Mon', 'Tue', 'Wed', 'Thu', 'Fri', 'Sat', 'Sun'] as const

export type GridDay = { date: string; inMonth: boolean }

/** Six weeks starting on the Monday on or before the 1st, so the grid never changes height from month to month. */
export function monthGrid(month: string): GridDay[] {
  const first = firstOf(month)
  const start = addDays(first, -weekdayIndex(first))
  return Array.from({ length: 42 }, (_, i) => {
    const date = addDays(start, i)
    return { date, inMonth: monthOf(date) === month }
  })
}

/** From the start of the grid's first day to the start of the day after its last: what to ask the server for. */
export function gridRange(month: string): { from: string; to: string } {
  const grid = monthGrid(month)
  return { from: toWarsawIso(grid[0].date, '00:00'), to: toWarsawIso(addDays(grid[41].date, 1), '00:00') }
}

function atNoon(date: string): Date {
  const { y, m, d } = parseDate(date)
  return new Date(Date.UTC(y, m - 1, d, 12)) // noon is the same calendar day in every zone Warsaw is near
}

/** "December 2026" */
export function monthLabel(month: string): string {
  return new Intl.DateTimeFormat('en-GB', { month: 'long', year: 'numeric', timeZone: 'UTC' }).format(atNoon(firstOf(month)))
}

/** "Tuesday, 8 December": built from parts so every engine writes it the same way. */
export function dayLabel(date: string): string {
  const p = new Intl.DateTimeFormat('en-GB', { weekday: 'long', day: 'numeric', month: 'long', timeZone: 'UTC' }).formatToParts(atNoon(date))
  const get = (t: Intl.DateTimeFormatPartTypes) => p.find((x) => x.type === t)?.value ?? ''
  return `${get('weekday')}, ${get('day')} ${get('month')}`
}

/** "8 December", for a button's spoken name. */
export function shortDayLabel(date: string): string {
  const p = new Intl.DateTimeFormat('en-GB', { day: 'numeric', month: 'long', timeZone: 'UTC' }).formatToParts(atNoon(date))
  return `${p.find((x) => x.type === 'day')?.value} ${p.find((x) => x.type === 'month')?.value}`
}

/** How many events start on each date, for the dots under the month grid's days. */
export function countByDate(events: { startUtc: string }[]): Map<string, number> {
  const counts = new Map<string, number>()
  for (const e of events) {
    const date = dateOf(e.startUtc)
    counts.set(date, (counts.get(date) ?? 0) + 1)
  }
  return counts
}
