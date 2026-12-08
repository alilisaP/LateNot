import { weekdayIndex } from './calendar'

/** The repeat choices offered when adding an event. Anything else the server accepts is kept as "custom" and left alone. */
export type Repeat = 'none' | 'daily' | 'weekdays' | 'weekly' | 'monthly' | 'custom'

const CODES = ['MO', 'TU', 'WE', 'TH', 'FR', 'SA', 'SU']
const NAMES = ['Mondays', 'Tuesdays', 'Wednesdays', 'Thursdays', 'Fridays', 'Saturdays', 'Sundays']
const WEEKDAYS = new Set(['MO', 'TU', 'WE', 'TH', 'FR'])

function parse(rule: string): Map<string, string> {
  const body = rule.trim().replace(/^RRULE:/i, '')
  return new Map(body.split(';').filter(Boolean).map((p) => {
    const [k, v = ''] = p.split('=')
    return [k.toUpperCase(), v.toUpperCase()] as const
  }))
}

/** The iCalendar rule for a choice, evaluated on the event's first date. <paramref name="existing"/> is kept for "custom". */
export function ruleFor(repeat: Repeat, firstDate: string, existing: string | null = null): string | null {
  switch (repeat) {
    case 'none':
      return null
    case 'daily':
      return 'FREQ=DAILY'
    case 'weekdays':
      return 'FREQ=WEEKLY;BYDAY=MO,TU,WE,TH,FR'
    case 'weekly':
      return `FREQ=WEEKLY;BYDAY=${CODES[weekdayIndex(firstDate)]}`
    case 'monthly':
      return 'FREQ=MONTHLY'
    case 'custom':
      return existing
  }
}

/** Which choice a rule is, or "custom" when it is something this app does not build itself (an interval, an end date...). */
export function repeatOf(rule: string | null): Repeat {
  if (!rule) return 'none'
  const p = parse(rule)
  const freq = p.get('FREQ')
  const extra = [...p.keys()].filter((k) => k !== 'FREQ' && k !== 'BYDAY')
  if (extra.length > 0) return 'custom'

  const days = (p.get('BYDAY') ?? '').split(',').filter(Boolean)
  if (freq === 'DAILY' && days.length === 0) return 'daily'
  if (freq === 'MONTHLY' && days.length === 0) return 'monthly'
  if (freq === 'WEEKLY') {
    if (days.length === 0 || days.length === 1) return 'weekly'
    if (days.length === 5 && days.every((d) => WEEKDAYS.has(d))) return 'weekdays'
  }
  return 'custom'
}

/** "Every week on Mondays" */
export function repeatLabel(rule: string | null): string {
  switch (repeatOf(rule)) {
    case 'none':
      return "Doesn't repeat"
    case 'daily':
      return 'Every day'
    case 'weekdays':
      return 'Every weekday'
    case 'monthly':
      return 'Every month'
    case 'weekly': {
      const day = rule ? parse(rule).get('BYDAY') : ''
      const index = CODES.indexOf(day ?? '')
      return index >= 0 ? `Every week on ${NAMES[index]}` : 'Every week'
    }
    case 'custom':
      return 'Custom repeat'
  }
}
