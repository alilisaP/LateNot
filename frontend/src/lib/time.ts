/** Times are shown in Warsaw, whatever the phone's setting. */
export const APP_TIME_ZONE = 'Europe/Warsaw'

/** The hour (0-23) in Warsaw. */
export function hourIn(date: Date, timeZone = APP_TIME_ZONE): number {
  const hour = new Intl.DateTimeFormat('en-GB', { hour: 'numeric', hourCycle: 'h23', timeZone }).format(date)
  return Number.parseInt(hour, 10)
}

export function greetingFor(date: Date): string {
  const hour = hourIn(date)
  if (hour < 5) return 'Good night'
  if (hour < 12) return 'Good morning'
  if (hour < 18) return 'Good afternoon'
  return 'Good evening'
}

/** "Tuesday, 8 December", built from parts because engines punctuate the ready-made string differently. */
export function formatDay(date: Date, timeZone = APP_TIME_ZONE): string {
  const parts = new Intl.DateTimeFormat('en-GB', { weekday: 'long', day: 'numeric', month: 'long', timeZone }).formatToParts(date)
  const get = (type: Intl.DateTimeFormatPartTypes) => parts.find((p) => p.type === type)?.value ?? ''
  return `${get('weekday')}, ${get('day')} ${get('month')}`
}

export function formatTime(value: string | Date, timeZone = APP_TIME_ZONE): string {
  const date = typeof value === 'string' ? new Date(value) : value
  return new Intl.DateTimeFormat('en-GB', { hour: '2-digit', minute: '2-digit', hourCycle: 'h23', timeZone }).format(date)
}

/** Whole minutes from one time to another, rounded; negative in the past. */
export function minutesBetween(from: Date, to: Date): number {
  return Math.round((to.getTime() - from.getTime()) / 60_000)
}

/** "in 23 min", "in 1 h 5 min"; "now" once due. */
export function inText(minutes: number): string {
  if (minutes <= 0) return 'now'
  if (minutes < 60) return `in ${minutes} min`
  const hours = Math.floor(minutes / 60)
  const rest = minutes % 60
  return rest === 0 ? `in ${hours} h` : `in ${hours} h ${rest} min`
}

/** "just now", "12 min ago", "2 days ago". */
export function agoText(from: Date, now: Date): string {
  const minutes = Math.max(0, minutesBetween(from, now))
  if (minutes < 1) return 'just now'
  if (minutes < 60) return `${minutes} min ago`
  if (minutes < 24 * 60) return `${Math.floor(minutes / 60)} h ago`
  const days = Math.floor(minutes / (24 * 60))
  return days === 1 ? 'yesterday' : `${days} days ago`
}
