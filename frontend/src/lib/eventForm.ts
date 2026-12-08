import type { EventDto, EventInput } from '../api/events'
import { repeatOf, ruleFor, type Repeat } from './repeat'
import { APP_TIME_ZONE } from './time'
import { dateOf, timeOf, toWarsawIso } from './zoned'

export type FormValues = {
  title: string
  placeId: string
  date: string
  start: string
  end: string
  repeat: Repeat
  arriveEarly: number
  notes: string
}

/**
 * What the form is doing: adding an event on a date, or changing one. Changing a repeating event is either the whole series
 * or just one date of it, which becomes its own one-off event.
 */
export type FormMode =
  | { kind: 'create'; date: string }
  | { kind: 'edit'; event: EventDto; scope: 'series' | 'occurrence'; occurrence: { start: string; end: string } }

export function initialValues(mode: FormMode): FormValues {
  if (mode.kind === 'create') {
    return { title: '', placeId: '', date: mode.date, start: '09:00', end: '10:00', repeat: 'none', arriveEarly: 0, notes: '' }
  }

  const { event, scope, occurrence } = mode
  // The series is edited from its first date; one date from that date's own times.
  const start = scope === 'series' ? event.startUtc : occurrence.start
  const end = scope === 'series' ? event.endUtc : occurrence.end
  return {
    title: event.title,
    placeId: event.placeId,
    date: dateOf(start),
    start: timeOf(start),
    end: timeOf(end),
    repeat: scope === 'occurrence' ? 'none' : repeatOf(event.recurrenceRule),
    arriveEarly: event.arriveEarlyMinutes,
    notes: event.notes ?? '',
  }
}

export type FormErrors = Partial<Record<'title' | 'placeId' | 'date' | 'start' | 'end' | 'notes', string>>

export function validate(v: FormValues): FormErrors {
  const errors: FormErrors = {}
  if (!v.title.trim()) errors.title = 'Give the event a title.'
  else if (v.title.trim().length > 200) errors.title = 'Keep the title under 200 characters.'
  if (!v.placeId) errors.placeId = 'Choose a place.'
  if (!v.date) errors.date = 'Pick a date.'
  if (!v.start) errors.start = 'Pick a start time.'
  if (!v.end) errors.end = 'Pick an end time.'
  else if (v.start && v.end <= v.start) errors.end = 'The end must be after the start.' // "HH:mm" sorts like the time
  if (v.notes.length > 2000) errors.notes = 'Keep the notes under 2000 characters.'
  return errors
}

export function toInput(v: FormValues, mode: FormMode): EventInput {
  const existingRule = mode.kind === 'edit' ? mode.event.recurrenceRule : null
  return {
    title: v.title.trim(),
    placeId: v.placeId,
    start: toWarsawIso(v.date, v.start),
    end: toWarsawIso(v.date, v.end),
    timeZoneId: APP_TIME_ZONE,
    arriveEarlyMinutes: v.arriveEarly,
    notes: v.notes.trim() || null,
    // One date of a series cannot repeat; everything else keeps or sets its rule.
    recurrenceRule: mode.kind === 'edit' && mode.scope === 'occurrence' ? null : ruleFor(v.repeat, v.date, existingRule),
  }
}

export function formTitle(mode: FormMode): string {
  if (mode.kind === 'create') return 'New event'
  if (!mode.event.recurrenceRule) return 'Edit event'
  return mode.scope === 'occurrence' ? 'Edit just this one' : 'Edit all events in the series'
}
