import type { EventDto } from '../api/events'
import { formTitle, initialValues, toInput, validate, type FormMode, type FormValues } from './eventForm'

const series: EventDto = {
  id: 'e1', title: 'Lecture', placeId: 'p1', placeName: 'PJATK',
  startUtc: '2026-10-05T08:00:00+00:00', endUtc: '2026-10-05T09:30:00+00:00', // Monday 5 October, 10:00-11:30 in Warsaw
  timeZoneId: 'Europe/Warsaw', arriveEarlyMinutes: 10, notes: 'room 3', recurrenceRule: 'FREQ=WEEKLY;BYDAY=MO', sourceId: null,
}
const oneOff: EventDto = { ...series, recurrenceRule: null }
const occurrence = { start: '2026-12-07T09:00:00+00:00', end: '2026-12-07T10:30:00+00:00' } // Monday 7 December, 10:00-11:30 (winter)

const values = (overrides: Partial<FormValues> = {}): FormValues => ({
  title: 'Gym', placeId: 'p1', date: '2026-12-08', start: '18:00', end: '19:00', repeat: 'none', arriveEarly: 0, notes: '', ...overrides,
})

describe('initialValues', () => {
  it('starts a new event on the chosen day with sensible defaults and nothing chosen for the place', () => {
    expect(initialValues({ kind: 'create', date: '2026-12-08' })).toEqual({
      title: '', placeId: '', date: '2026-12-08', start: '09:00', end: '10:00', repeat: 'none', arriveEarly: 0, notes: '',
    })
  })

  it('fills in a one-off event as it is', () => {
    const v = initialValues({ kind: 'edit', event: oneOff, scope: 'series', occurrence })
    expect(v).toMatchObject({ title: 'Lecture', placeId: 'p1', date: '2026-10-05', start: '10:00', end: '11:30', repeat: 'none', arriveEarly: 10, notes: 'room 3' })
  })

  it('edits a whole series from its first date, showing its repeat', () => {
    const v = initialValues({ kind: 'edit', event: series, scope: 'series', occurrence })
    expect(v).toMatchObject({ date: '2026-10-05', start: '10:00', end: '11:30', repeat: 'weekly' })
  })

  it('edits just one date from that date, which no longer repeats', () => {
    const v = initialValues({ kind: 'edit', event: series, scope: 'occurrence', occurrence })
    expect(v).toMatchObject({ date: '2026-12-07', start: '10:00', end: '11:30', repeat: 'none' })
  })

  it('knows a repeat it cannot build itself', () => {
    const v = initialValues({ kind: 'edit', event: { ...series, recurrenceRule: 'FREQ=WEEKLY;INTERVAL=2' }, scope: 'series', occurrence })
    expect(v.repeat).toBe('custom')
  })

  it('treats missing notes as empty text', () => {
    expect(initialValues({ kind: 'edit', event: { ...oneOff, notes: null }, scope: 'series', occurrence }).notes).toBe('')
  })
})

describe('validate', () => {
  it('accepts a complete event', () => {
    expect(validate(values())).toEqual({})
  })

  it('asks for the things that are missing', () => {
    expect(validate(values({ title: '  ', placeId: '', date: '', start: '', end: '' }))).toEqual({
      title: 'Give the event a title.', placeId: 'Choose a place.', date: 'Pick a date.', start: 'Pick a start time.', end: 'Pick an end time.',
    })
  })

  it('wants the end after the start', () => {
    expect(validate(values({ start: '10:00', end: '10:00' })).end).toBe('The end must be after the start.')
    expect(validate(values({ start: '10:00', end: '09:59' })).end).toBe('The end must be after the start.')
    expect(validate(values({ start: '10:00', end: '10:01' })).end).toBeUndefined()
    expect(validate(values({ start: '09:59', end: '10:00' })).end).toBeUndefined()
  })

  it('limits the title and the notes like the server does', () => {
    expect(validate(values({ title: 'x'.repeat(200) })).title).toBeUndefined()
    expect(validate(values({ title: 'x'.repeat(201) })).title).toBe('Keep the title under 200 characters.')
    expect(validate(values({ notes: 'x'.repeat(2000) })).notes).toBeUndefined()
    expect(validate(values({ notes: 'x'.repeat(2001) })).notes).toBe('Keep the notes under 2000 characters.')
  })
})

describe('toInput', () => {
  const create: FormMode = { kind: 'create', date: '2026-12-08' }

  it('builds the request in Warsaw time with the right offset', () => {
    expect(toInput(values(), create)).toEqual({
      title: 'Gym', placeId: 'p1', start: '2026-12-08T18:00:00+01:00', end: '2026-12-08T19:00:00+01:00',
      timeZoneId: 'Europe/Warsaw', arriveEarlyMinutes: 0, notes: null, recurrenceRule: null,
    })
    expect(toInput(values({ date: '2026-07-08' }), create).start).toBe('2026-07-08T18:00:00+02:00')
  })

  it('trims the title and the notes, and sends no notes when there are none', () => {
    const input = toInput(values({ title: '  Gym  ', notes: '  bring towel \n' }), create)
    expect(input.title).toBe('Gym')
    expect(input.notes).toBe('bring towel')
    expect(toInput(values({ notes: '   ' }), create).notes).toBeNull()
  })

  it('turns the repeat choice into a rule on the date chosen', () => {
    expect(toInput(values({ repeat: 'weekly', date: '2026-12-08' }), create).recurrenceRule).toBe('FREQ=WEEKLY;BYDAY=TU')
    expect(toInput(values({ repeat: 'daily' }), create).recurrenceRule).toBe('FREQ=DAILY')
    expect(toInput(values({ repeat: 'weekdays' }), create).recurrenceRule).toBe('FREQ=WEEKLY;BYDAY=MO,TU,WE,TH,FR')
  })

  it('keeps a repeat it does not understand when the series is saved again', () => {
    const rule = 'FREQ=WEEKLY;INTERVAL=2'
    const mode: FormMode = { kind: 'edit', event: { ...series, recurrenceRule: rule }, scope: 'series', occurrence }
    expect(toInput(values({ repeat: 'custom' }), mode).recurrenceRule).toBe(rule)
  })

  it('never makes a single date repeat', () => {
    const mode: FormMode = { kind: 'edit', event: series, scope: 'occurrence', occurrence }
    expect(toInput(values({ repeat: 'weekly' }), mode).recurrenceRule).toBeNull()
  })
})

describe('formTitle', () => {
  it('says what the form is doing', () => {
    expect(formTitle({ kind: 'create', date: '2026-12-08' })).toBe('New event')
    expect(formTitle({ kind: 'edit', event: oneOff, scope: 'series', occurrence })).toBe('Edit event')
    expect(formTitle({ kind: 'edit', event: series, scope: 'occurrence', occurrence })).toBe('Edit just this one')
    expect(formTitle({ kind: 'edit', event: series, scope: 'series', occurrence })).toBe('Edit all events in the series')
  })
})
