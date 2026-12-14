import { fireEvent, screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { afterEach, beforeEach, vi } from 'vitest'
import type { EventDto } from '../api/events'
import { makeDay, makeEvent, makeEventDto, makePlaces, NOW } from '../test/fixtures'
import { mockApi, problem } from '../test/mockApi'
import { renderApp } from '../test/render'
import { CalendarPage } from './CalendarPage'

// 08:52 on Tuesday 8 December 2026 in Warsaw. Only the clock is faked, so loading and clicking behave as they do for real.
beforeEach(() => {
  vi.useFakeTimers({ toFake: ['Date'] })
  vi.setSystemTime(new Date(NOW))
})
afterEach(() => {
  vi.useRealTimers()
  vi.unstubAllGlobals()
})

/** The lecture as one row of the day (an upcoming event with a plan). */
const lectureRow = makeEvent()

type Setup = { dto?: EventDto; dayEvents?: ReturnType<typeof makeEvent>[]; places?: ReturnType<typeof makePlaces>; extra?: Parameters<typeof mockApi>[0] }

function setup({ dto = makeEventDto(), dayEvents = [lectureRow], places = makePlaces(), extra = {} }: Setup = {}) {
  const api = mockApi({
    'GET /api/events': [dto],
    'GET /api/days/:date': (_req, { date }) => (date === '2026-12-08' ? makeDay(dayEvents) : { ...makeDay([]), date }),
    'GET /api/events/:id': dto,
    'GET /api/places': places,
    ...extra,
  })
  renderApp(<CalendarPage />)
  return api
}

const dialog = (name: string | RegExp) => screen.getByRole('dialog', { name })
const openLecture = async () => {
  await userEvent.click(await screen.findByRole('button', { name: /10:15 Lecture/ }))
  const sheet = dialog('Lecture')
  await waitFor(() => expect(within(sheet).getByRole('button', { name: 'Edit' })).toBeEnabled())
  return sheet
}

describe('Calendar: browsing', () => {
  it('opens on the current month with today selected and its events listed', async () => {
    setup()

    expect(screen.getByRole('heading', { name: 'December 2026' })).toBeInTheDocument()
    expect(screen.getByRole('heading', { name: 'Tuesday, 8 December' })).toBeInTheDocument()
    expect(screen.getByRole('button', { name: /^8 December, today/ })).toHaveAttribute('aria-pressed', 'true')
    expect(await screen.findByRole('button', { name: /10:15 Lecture/ })).toBeInTheDocument()
  })

  it('puts a dot on every day that has events', async () => {
    setup()
    expect(await screen.findByRole('button', { name: '8 December, today, 1 event' })).toBeInTheDocument()
    expect(screen.getByRole('button', { name: '9 December, no events' })).toBeInTheDocument()
  })

  it('asks the server for exactly the days the grid shows', async () => {
    const { sent } = setup()

    await screen.findByRole('button', { name: /10:15 Lecture/ })

    const request = sent('GET', '/api/events')[0]
    expect(request.query.get('from')).toBe('2026-11-30T00:00:00+01:00')
    expect(request.query.get('to')).toBe('2027-01-11T00:00:00+01:00')
  })

  it('moves between months and lands on the 1st, or on today when it is the current month', async () => {
    setup()

    await userEvent.click(screen.getByRole('button', { name: 'Next month' }))
    expect(screen.getByRole('heading', { name: 'January 2027' })).toBeInTheDocument()
    expect(screen.getByRole('heading', { name: 'Friday, 1 January' })).toBeInTheDocument()

    await userEvent.click(screen.getByRole('button', { name: 'Previous month' }))
    await userEvent.click(screen.getByRole('button', { name: 'Previous month' }))
    expect(screen.getByRole('heading', { name: 'November 2026' })).toBeInTheDocument()

    await userEvent.click(screen.getByRole('button', { name: 'Next month' }))
    expect(screen.getByRole('heading', { name: 'Tuesday, 8 December' })).toBeInTheDocument() // back in the current month: today
  })

  it('shows another day on tap, and asks the server for that day', async () => {
    const { sent } = setup()

    await userEvent.click(screen.getByRole('button', { name: '9 December, no events' }))

    expect(screen.getByRole('heading', { name: 'Wednesday, 9 December' })).toBeInTheDocument()
    await waitFor(() => expect(sent('GET', '/api/days/2026-12-09')).toHaveLength(1))
    expect(await screen.findByText('Nothing on this day')).toBeInTheDocument()
  })

  it('follows a tap on a day of the neighbouring month to that month', async () => {
    setup()

    await userEvent.click(screen.getByRole('button', { name: /^30 November/ }))

    expect(screen.getByRole('heading', { name: 'November 2026' })).toBeInTheDocument()
    expect(screen.getByRole('heading', { name: 'Monday, 30 November' })).toBeInTheDocument()
  })

  it('offers a way back to today only when somewhere else', async () => {
    setup()
    expect(screen.queryByRole('button', { name: 'Back to today' })).not.toBeInTheDocument()

    await userEvent.click(screen.getByRole('button', { name: '20 December, no events' }))
    await userEvent.click(screen.getByRole('button', { name: 'Back to today' }))

    expect(screen.getByRole('heading', { name: 'Tuesday, 8 December' })).toBeInTheDocument()
    expect(screen.queryByRole('button', { name: 'Back to today' })).not.toBeInTheDocument()
  })

  it('links to the import screen', () => {
    setup()
    expect(screen.getByRole('link', { name: 'Import a calendar' })).toHaveAttribute('href', '/calendar/import')
  })

  it('shows why a day could not be loaded, and tries again on request', async () => {
    setup({ extra: { 'GET /api/days/:date': problem(500, 'Server error', 'The database is down.') } })

    expect(await screen.findByText('The database is down.')).toBeInTheDocument()
    expect(screen.getByRole('button', { name: 'Try again' })).toBeInTheDocument()
  })
})

describe('Calendar: adding an event', () => {
  const choosePlace = (name: string) => userEvent.selectOptions(screen.getByLabelText('Place'), name)

  it('opens a form for the selected day from the header button, and from an empty day', async () => {
    setup()
    await userEvent.click(screen.getByRole('button', { name: '9 December, no events' }))

    await userEvent.click(screen.getByRole('button', { name: 'Add event' }))
    expect(within(dialog('New event')).getByLabelText('Date')).toHaveValue('2026-12-09')
    await userEvent.click(within(dialog('New event')).getByRole('button', { name: 'Close' }))

    await userEvent.click(await screen.findByRole('button', { name: 'Add an event' }))
    expect(within(dialog('New event')).getByLabelText('Date')).toHaveValue('2026-12-09')
  })

  it('offers another add button below the list when the day already has events', async () => {
    setup()
    await screen.findByRole('button', { name: /10:15 Lecture/ })

    await userEvent.click(screen.getByRole('button', { name: 'Add another event' }))

    expect(within(dialog('New event')).getByLabelText('Date')).toHaveValue('2026-12-08')
  })

  it('has no "add another" button on an empty day, where the big one is', async () => {
    setup()
    await userEvent.click(screen.getByRole('button', { name: '9 December, no events' }))

    await screen.findByRole('button', { name: 'Add an event' })
    expect(screen.queryByRole('button', { name: 'Add another event' })).not.toBeInTheDocument()
  })

  it('saves what was entered, in Warsaw time, and shows the event', async () => {
    const created = makeEventDto({ id: 'new', title: 'Gym' })
    const { sent } = setup({ extra: { 'POST /api/events': created } })
    await userEvent.click(screen.getByRole('button', { name: 'Add event' }))
    const form = dialog('New event')

    await userEvent.type(within(form).getByLabelText('Title'), '  Gym ')
    await choosePlace('Home')
    fireEvent.change(within(form).getByLabelText('Date'), { target: { value: '2026-12-15' } })
    fireEvent.change(within(form).getByLabelText('Starts'), { target: { value: '18:00' } })
    fireEvent.change(within(form).getByLabelText('Ends'), { target: { value: '19:30' } })
    await userEvent.click(within(form).getByRole('button', { name: 'Every week on Tuesdays' }))
    await userEvent.click(within(form).getByRole('button', { name: '10 min' }))
    await userEvent.type(within(form).getByLabelText('Notes'), 'bring towel')
    await userEvent.click(within(form).getByRole('button', { name: 'Save' }))

    await waitFor(() => expect(sent('POST', '/api/events')).toHaveLength(1))
    expect(sent('POST', '/api/events')[0].body).toEqual({
      title: 'Gym', placeId: 'p2', start: '2026-12-15T18:00:00+01:00', end: '2026-12-15T19:30:00+01:00', timeZoneId: 'Europe/Warsaw',
      arriveEarlyMinutes: 10, notes: 'bring towel', recurrenceRule: 'FREQ=WEEKLY;BYDAY=TU',
    })
    await waitFor(() => expect(screen.queryByRole('dialog', { name: 'New event' })).not.toBeInTheDocument())
  })

  it('refreshes the lists after saving', async () => {
    const { sent } = setup({ extra: { 'POST /api/events': makeEventDto() } })
    await screen.findByRole('button', { name: /10:15 Lecture/ })
    const before = sent('GET', '/api/days/2026-12-08').length

    await userEvent.click(screen.getByRole('button', { name: 'Add event' }))
    await userEvent.type(within(dialog('New event')).getByLabelText('Title'), 'Gym')
    await choosePlace('Home')
    await userEvent.click(within(dialog('New event')).getByRole('button', { name: 'Save' }))

    await waitFor(() => expect(sent('GET', '/api/days/2026-12-08').length).toBeGreaterThan(before))
  })

  it('says what is missing and sends nothing', async () => {
    const { sent } = setup()
    await userEvent.click(screen.getByRole('button', { name: 'Add event' }))
    const form = dialog('New event')

    await userEvent.click(within(form).getByRole('button', { name: 'Save' }))

    expect(within(form).getByText('Give the event a title.')).toBeInTheDocument()
    expect(within(form).getByText('Choose a place.')).toBeInTheDocument()
    expect(within(form).getByLabelText('Title')).toHaveAttribute('aria-invalid', 'true')
    expect(sent('POST', '/api/events')).toHaveLength(0)
  })

  it('refuses an end that is not after the start', async () => {
    const { sent } = setup()
    await userEvent.click(screen.getByRole('button', { name: 'Add event' }))
    const form = dialog('New event')
    await userEvent.type(within(form).getByLabelText('Title'), 'Gym')
    await choosePlace('Home')
    fireEvent.change(within(form).getByLabelText('Starts'), { target: { value: '18:00' } })
    fireEvent.change(within(form).getByLabelText('Ends'), { target: { value: '17:00' } })

    await userEvent.click(within(form).getByRole('button', { name: 'Save' }))

    expect(within(form).getByText('The end must be after the start.')).toBeInTheDocument()
    expect(sent('POST', '/api/events')).toHaveLength(0)
  })

  it('does not ask which place when there is only one', async () => {
    const { sent } = setup({ places: [makePlaces()[0]], extra: { 'POST /api/events': makeEventDto() } })
    await userEvent.click(screen.getByRole('button', { name: 'Add event' }))
    const form = dialog('New event')
    await within(form).findByRole('option', { name: 'PJATK' })

    await userEvent.type(within(form).getByLabelText('Title'), 'Gym')
    await userEvent.click(within(form).getByRole('button', { name: 'Save' }))

    await waitFor(() => expect(sent('POST', '/api/events')[0].body).toMatchObject({ placeId: 'p1' }))
  })

  it('points to Places when there is no place to choose', async () => {
    setup({ places: [] })
    await userEvent.click(screen.getByRole('button', { name: 'Add event' }))
    const form = dialog('New event')

    expect(await within(form).findByText('You have no places yet.')).toBeInTheDocument()
    expect(within(form).getByRole('link', { name: 'Go to Places' })).toHaveAttribute('href', '/places')
  })

  it('shows what the server did not like and keeps the form open', async () => {
    setup({ extra: { 'POST /api/events': new Response(JSON.stringify({ errors: { RecurrenceRule: ['Invalid recurrence rule.'] } }), { status: 400 }) } })
    await userEvent.click(screen.getByRole('button', { name: 'Add event' }))
    const form = dialog('New event')
    await userEvent.type(within(form).getByLabelText('Title'), 'Gym')
    await choosePlace('Home')

    await userEvent.click(within(form).getByRole('button', { name: 'Save' }))

    expect(await within(form).findByRole('alert')).toHaveTextContent('Invalid recurrence rule.')
    expect(within(form).getByLabelText('Title')).toHaveValue('Gym')
    expect(screen.getByRole('dialog', { name: 'New event' })).toBeInTheDocument()
  })

  it('starts empty each time, not with the last event', async () => {
    setup()
    await userEvent.click(screen.getByRole('button', { name: 'Add event' }))
    await userEvent.type(within(dialog('New event')).getByLabelText('Title'), 'Half written')
    await userEvent.click(within(dialog('New event')).getByRole('button', { name: 'Close' }))

    await userEvent.click(screen.getByRole('button', { name: 'Add event' }))

    expect(within(dialog('New event')).getByLabelText('Title')).toHaveValue('')
  })
})

describe('Calendar: an event that does not repeat', () => {
  it('shows the details, with a route button when it has one', async () => {
    setup({ dto: makeEventDto({ notes: 'room 3', arriveEarlyMinutes: 10 }) })
    const sheet = await openLecture()

    expect(within(sheet).getByText('Tuesday, 8 December')).toBeInTheDocument()
    expect(within(sheet).getByText('10:15–11:45')).toBeInTheDocument()
    expect(within(sheet).getByText('PJATK')).toBeInTheDocument()
    expect(within(sheet).getByText('room 3')).toBeInTheDocument()
    expect(within(sheet).getByText('Arrive 10 min early.')).toBeInTheDocument()
    expect(within(sheet).getByText('On time')).toBeInTheDocument()
    expect(within(sheet).getByRole('link', { name: 'Show route' })).toHaveAttribute('href', expect.stringContaining('/route?event=e1'))
    expect(within(sheet).queryByText(/Every/)).not.toBeInTheDocument()
  })

  it('edits without asking "just this one or all of them", because there is only one', async () => {
    const { sent } = setup({ extra: { 'PUT /api/events/:id': makeEventDto({ title: 'Seminar' }) } })
    const sheet = await openLecture()

    await userEvent.click(within(sheet).getByRole('button', { name: 'Edit' }))

    expect(screen.queryByText('This event repeats')).not.toBeInTheDocument()
    const form = dialog('Edit event')
    expect(within(form).getByLabelText('Title')).toHaveValue('Lecture')
    expect(within(form).getByLabelText('Place')).toHaveValue('p1')
    expect(within(form).getByLabelText('Starts')).toHaveValue('10:15')

    await userEvent.clear(within(form).getByLabelText('Title'))
    await userEvent.type(within(form).getByLabelText('Title'), 'Seminar')
    await userEvent.click(within(form).getByRole('button', { name: 'Save' }))

    await waitFor(() => expect(sent('PUT', '/api/events/e1')).toHaveLength(1))
    expect(sent('PUT', '/api/events/e1')[0].body).toMatchObject({ title: 'Seminar', start: '2026-12-08T10:15:00+01:00', recurrenceRule: null })
  })

  it('deletes after one confirmation, without asking about a series', async () => {
    const { sent } = setup({ extra: { 'DELETE /api/events/:id': undefined } })
    const sheet = await openLecture()

    await userEvent.click(within(sheet).getByRole('button', { name: 'Delete' }))

    expect(screen.queryByText('This event repeats')).not.toBeInTheDocument()
    expect(within(sheet).getByRole('heading', { name: 'Delete “Lecture”?' })).toBeInTheDocument()
    expect(sent('DELETE', '/api/events')).toHaveLength(0) // nothing yet

    await userEvent.click(within(sheet).getByRole('button', { name: 'Delete' }))

    await waitFor(() => expect(sent('DELETE', '/api/events/e1')).toHaveLength(1))
  })

  it('keeps the event when deleting is called off', async () => {
    const { sent } = setup()
    const sheet = await openLecture()
    await userEvent.click(within(sheet).getByRole('button', { name: 'Delete' }))

    await userEvent.click(within(sheet).getByRole('button', { name: 'Keep it' }))

    expect(within(sheet).getByRole('button', { name: 'Edit' })).toBeInTheDocument()
    expect(sent('DELETE', '/api/events')).toHaveLength(0)
  })

  it('shows what went wrong when deleting fails', async () => {
    setup({ extra: { 'DELETE /api/events/:id': problem(500, 'Server error', 'The database is down.') } })
    const sheet = await openLecture()
    await userEvent.click(within(sheet).getByRole('button', { name: 'Delete' }))

    await userEvent.click(within(sheet).getByRole('button', { name: 'Delete' }))

    expect(await within(sheet).findByRole('alert')).toHaveTextContent('The database is down.')
    expect(within(sheet).getByRole('button', { name: 'Edit' })).toBeInTheDocument()
  })
})

/** Every Tuesday at 10:15 since 6 October (summer time); the tapped date is 8 December (winter time). */
const weekly = makeEventDto({
  startUtc: '2026-10-06T08:15:00+00:00', endUtc: '2026-10-06T09:45:00+00:00', recurrenceRule: 'FREQ=WEEKLY;BYDAY=TU', notes: 'room 3',
})
const occurrenceUtc = '2026-12-08T09:15:00Z'

describe('Calendar: a repeating event asks "just this one, or all of them?"', () => {
  it('shows how often it repeats', async () => {
    setup({ dto: weekly })
    const sheet = await openLecture()
    expect(within(sheet).getByText('Every week on Tuesdays')).toBeInTheDocument()
  })

  it('asks before editing, naming the date', async () => {
    setup({ dto: weekly })
    const sheet = await openLecture()

    await userEvent.click(within(sheet).getByRole('button', { name: 'Edit' }))

    expect(within(sheet).getByRole('heading', { name: 'This event repeats' })).toBeInTheDocument()
    expect(within(sheet).getByRole('button', { name: 'Just this one (Tuesday, 8 December)' })).toBeInTheDocument()
    expect(within(sheet).getByRole('button', { name: 'All events in the series' })).toBeInTheDocument()
    expect(screen.queryByRole('dialog', { name: /Edit/ })).not.toBeInTheDocument() // no form until a choice is made
  })

  it('changes just this one: the form is for that date, cannot repeat, and saves to the occurrence', async () => {
    const { sent } = setup({ dto: weekly, extra: { 'PUT /api/events/:id/occurrences/:start': makeEventDto({ id: 'new' }) } })
    const sheet = await openLecture()
    await userEvent.click(within(sheet).getByRole('button', { name: 'Edit' }))

    await userEvent.click(within(sheet).getByRole('button', { name: /Just this one/ }))

    const form = dialog('Edit just this one')
    expect(within(form).getByLabelText('Date')).toHaveValue('2026-12-08')
    expect(within(form).getByLabelText('Starts')).toHaveValue('10:15')
    expect(within(form).queryByText('Repeat')).not.toBeInTheDocument()

    fireEvent.change(within(form).getByLabelText('Starts'), { target: { value: '13:00' } })
    fireEvent.change(within(form).getByLabelText('Ends'), { target: { value: '14:30' } })
    await userEvent.click(within(form).getByRole('button', { name: 'Save' }))

    await waitFor(() => expect(sent('PUT', '/api/events/e1/occurrences')).toHaveLength(1))
    const request = sent('PUT', '/api/events/e1/occurrences')[0]
    expect(decodeURIComponent(request.path)).toBe(`/api/events/e1/occurrences/${occurrenceUtc}`) // sent percent-encoded, the server decodes it
    expect(request.body).toMatchObject({ start: '2026-12-08T13:00:00+01:00', end: '2026-12-08T14:30:00+01:00', recurrenceRule: null })
  })

  it('changes all of them: the form is for the series, from its first day, with its repeat', async () => {
    const { sent } = setup({ dto: weekly, extra: { 'PUT /api/events/:id': weekly } })
    const sheet = await openLecture()
    await userEvent.click(within(sheet).getByRole('button', { name: 'Edit' }))

    await userEvent.click(within(sheet).getByRole('button', { name: 'All events in the series' }))

    const form = dialog('Edit all events in the series')
    expect(within(form).getByLabelText('First day of the series')).toHaveValue('2026-10-06')
    expect(within(form).getByRole('button', { name: 'Every week on Tuesdays' })).toHaveAttribute('aria-pressed', 'true')
    expect(within(form).getByRole('button', { name: "Doesn't repeat" })).toHaveAttribute('aria-pressed', 'false')

    fireEvent.change(within(form).getByLabelText('Starts'), { target: { value: '11:00' } })
    fireEvent.change(within(form).getByLabelText('Ends'), { target: { value: '12:30' } })
    await userEvent.click(within(form).getByRole('button', { name: 'Save' }))

    await waitFor(() => expect(sent('PUT', '/api/events/e1')).toHaveLength(1))
    expect(sent('PUT', '/api/events/e1')[0].body).toMatchObject({
      start: '2026-10-06T11:00:00+02:00', end: '2026-10-06T12:30:00+02:00', recurrenceRule: 'FREQ=WEEKLY;BYDAY=TU',
    })
    expect(sent('PUT', '/api/events/e1/occurrences')).toHaveLength(0)
  })

  it('keeps a repeat it cannot show as a choice', async () => {
    const custom = { ...weekly, recurrenceRule: 'FREQ=WEEKLY;INTERVAL=2' }
    const { sent } = setup({ dto: custom, extra: { 'PUT /api/events/:id': custom } })
    const sheet = await openLecture()
    await userEvent.click(within(sheet).getByRole('button', { name: 'Edit' }))
    await userEvent.click(within(sheet).getByRole('button', { name: 'All events in the series' }))
    const form = dialog('Edit all events in the series')

    expect(within(form).getByRole('button', { name: 'Custom (kept as is)' })).toHaveAttribute('aria-pressed', 'true')
    await userEvent.click(within(form).getByRole('button', { name: 'Save' }))

    await waitFor(() => expect(sent('PUT', '/api/events/e1')[0].body).toMatchObject({ recurrenceRule: 'FREQ=WEEKLY;INTERVAL=2' }))
  })

  it('can be called off from the question', async () => {
    setup({ dto: weekly })
    const sheet = await openLecture()
    await userEvent.click(within(sheet).getByRole('button', { name: 'Edit' }))

    await userEvent.click(within(sheet).getByRole('button', { name: 'Cancel' }))

    expect(within(sheet).getByRole('button', { name: 'Edit' })).toBeInTheDocument()
  })

  it('asks before deleting too; just this one skips that date at once', async () => {
    const { sent } = setup({ dto: weekly, extra: { 'DELETE /api/events/:id/occurrences/:start': undefined } })
    const sheet = await openLecture()

    await userEvent.click(within(sheet).getByRole('button', { name: 'Delete' }))
    expect(within(sheet).getByRole('heading', { name: 'This event repeats' })).toBeInTheDocument()
    expect(within(sheet).getByText('Do you want to delete just this one, or all of them?')).toBeInTheDocument()

    await userEvent.click(within(sheet).getByRole('button', { name: 'Just this one (Tuesday, 8 December)' }))

    await waitFor(() => expect(sent('DELETE', '/api/events/e1/occurrences')).toHaveLength(1))
    expect(decodeURIComponent(sent('DELETE', '/api/events/e1/occurrences')[0].path)).toBe(`/api/events/e1/occurrences/${occurrenceUtc}`)
    expect(sent('DELETE', '/api/events/e1').filter((c) => c.path === '/api/events/e1')).toHaveLength(0) // the series is untouched
  })

  it('asks once more before deleting the whole series', async () => {
    const { sent } = setup({ dto: weekly, extra: { 'DELETE /api/events/:id': undefined } })
    const sheet = await openLecture()
    await userEvent.click(within(sheet).getByRole('button', { name: 'Delete' }))

    await userEvent.click(within(sheet).getByRole('button', { name: 'All events in the series' }))

    expect(within(sheet).getByRole('heading', { name: 'Delete every “Lecture”?' })).toBeInTheDocument()
    expect(sent('DELETE', '/api/events')).toHaveLength(0) // nothing deleted yet

    await userEvent.click(within(sheet).getByRole('button', { name: 'Delete all' }))

    await waitFor(() => expect(sent('DELETE', '/api/events/e1').filter((c) => c.path === '/api/events/e1')).toHaveLength(1))
  })
})

describe('Calendar: an event from a linked calendar', () => {
  it('is read-only, and says why', async () => {
    setup({ dto: makeEventDto({ sourceId: 'cal1' }) })
    await userEvent.click(await screen.findByRole('button', { name: /10:15 Lecture/ }))
    const sheet = dialog('Lecture')

    expect(await within(sheet).findByText(/comes from a linked calendar/)).toBeInTheDocument()
    expect(within(sheet).queryByRole('button', { name: 'Edit' })).not.toBeInTheDocument()
    expect(within(sheet).queryByRole('button', { name: 'Delete' })).not.toBeInTheDocument()
  })
})
