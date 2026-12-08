import { APP_TIME_ZONE } from './time'

const parts = new Intl.DateTimeFormat('en-GB', {
  timeZone: APP_TIME_ZONE,
  hourCycle: 'h23',
  year: 'numeric',
  month: '2-digit',
  day: '2-digit',
  hour: '2-digit',
  minute: '2-digit',
  second: '2-digit',
})

type Local = { y: number; mo: number; d: number; h: number; mi: number; s: number }

function localParts(ms: number): Local {
  const get = (type: Intl.DateTimeFormatPartTypes) => Number(parts.formatToParts(new Date(ms)).find((p) => p.type === type)?.value)
  return { y: get('year'), mo: get('month'), d: get('day'), h: get('hour'), mi: get('minute'), s: get('second') }
}

/** Minutes Warsaw is ahead of UTC at that instant: 60 in winter, 120 in summer. */
function offsetMinutes(ms: number): number {
  const l = localParts(ms)
  return Math.round((Date.UTC(l.y, l.mo - 1, l.d, l.h, l.mi, l.s) - Math.floor(ms / 1000) * 1000) / 60_000)
}

const two = (n: number) => String(n).padStart(2, '0')

/** An instant as Warsaw wall-clock text with its offset: "2026-12-08T10:15:00+01:00". */
export function isoInWarsaw(ms: number): string {
  const l = localParts(ms)
  const off = offsetMinutes(ms)
  const sign = off < 0 ? '-' : '+'
  const abs = Math.abs(off)
  return `${l.y}-${two(l.mo)}-${two(l.d)}T${two(l.h)}:${two(l.mi)}:${two(l.s)}${sign}${two(Math.floor(abs / 60))}:${two(abs % 60)}`
}

/**
 * The instant for a Warsaw date ("2026-12-08") and time ("10:15"), as ISO text with its offset.
 * Where the clocks go forward a time that does not exist (02:30) becomes the same moment on the new clock (03:30);
 * where they go back a time that happens twice (02:30) means the first of the two.
 */
export function toWarsawIso(date: string, time: string): string {
  const [y, mo, d] = date.split('-').map(Number)
  const [h, mi] = time.split(':').map(Number)
  const local = Date.UTC(y, mo - 1, d, h, mi)

  // The offsets in force around that day: before and after a possible clock change.
  const candidates = [...new Set([offsetMinutes(local - 86_400_000), offsetMinutes(local + 86_400_000)])]
  const valid = candidates.map((o) => local - o * 60_000).filter((utc) => offsetMinutes(utc) === (local - utc) / 60_000)

  // Two valid readings: the hour happens twice, take the first. None: the hour does not exist, move it forward.
  const utc = valid.length > 0 ? Math.min(...valid) : local - Math.min(...candidates) * 60_000
  return isoInWarsaw(utc)
}

/** The Warsaw date ("2026-12-08") of an instant. */
export function dateOf(value: string | Date): string {
  const l = localParts(typeof value === 'string' ? new Date(value).getTime() : value.getTime())
  return `${l.y}-${two(l.mo)}-${two(l.d)}`
}

/** The Warsaw time ("10:15") of an instant. */
export function timeOf(value: string | Date): string {
  const l = localParts(typeof value === 'string' ? new Date(value).getTime() : value.getTime())
  return `${two(l.h)}:${two(l.mi)}`
}

/** An instant in UTC without milliseconds, as the API likes it in addresses: "2026-12-08T09:15:00Z". */
export function toUtcZ(value: string): string {
  return new Date(value).toISOString().replace('.000Z', 'Z')
}
