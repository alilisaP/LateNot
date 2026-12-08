import { screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { afterEach, beforeEach, vi } from 'vitest'
import type { CalendarDto } from '../api/calendars'
import { NOW } from '../test/fixtures'
import { mockApi, problem } from '../test/mockApi'
import { renderApp } from '../test/render'
import { CalendarImportPage } from './CalendarImportPage'

beforeEach(() => {
  vi.useFakeTimers({ toFake: ['Date'] })
  vi.setSystemTime(new Date(NOW)) // 08:52 on 8 December 2026, Warsaw
})
afterEach(() => {
  vi.useRealTimers()
  vi.unstubAllGlobals()
})

const calendar = (overrides: Partial<CalendarDto> = {}): CalendarDto => ({
  id: 'c1', name: 'School', source: 'calendar.google.com', timeZoneId: 'Europe/Warsaw',
  lastSyncedAt: '2026-12-08T07:47:00Z', lastError: null, eventCount: 12, unresolvedLocations: [], pendingLocations: 0, report: null, ...overrides,
})

const report = { created: 12, updated: 0, removed: 0, skippedNoLocation: 3, skippedPast: 0, allDaySkipped: 0, cancelledSkipped: 0, unresolved: [], pending: 0 }

function setup(calendars: CalendarDto[] = [], extra: Parameters<typeof mockApi>[0] = {}) {
  const api = mockApi({ 'GET /api/calendars': calendars, ...extra })
  renderApp(<CalendarImportPage />)
  return api
}

async function fillForm(name: string, url: string) {
  await userEvent.type(screen.getByLabelText('Name'), name)
  await userEvent.type(screen.getByLabelText('Calendar address'), url)
}

describe('Import: your calendars', () => {
  it('lists each calendar with where it lives, how many events, and when it was last read', async () => {
    setup([calendar()])

    const card = (await screen.findByRole('heading', { name: 'School' })).closest('div')!.parentElement!
    expect(within(card).getByText(/calendar\.google\.com · 12 events · synced 5 min ago/)).toBeInTheDocument()
  })

  it('says when a calendar has never been read or has one event', async () => {
    setup([calendar({ lastSyncedAt: null, eventCount: 1 })])
    expect(await screen.findByText(/1 event · not synced yet/)).toBeInTheDocument()
  })

  it('invites you to link one when there are none', async () => {
    setup([])
    expect(await screen.findByText('No calendars linked')).toBeInTheDocument()
  })

  it('shows why the last sync failed', async () => {
    setup([calendar({ lastError: 'The calendar could not be fetched.' })])
    expect(await screen.findByText(/Last sync failed: The calendar could not be fetched\./)).toBeInTheDocument()
  })

  it('lists the places that could not be found and what to do about them', async () => {
    setup([calendar({ unresolvedLocations: ['Sala 12, Nowhere St', 'Room X'], pendingLocations: 4 })])

    const summary = await screen.findByText('2 places not found on the map')
    await userEvent.click(summary)

    const details = summary.closest('details')!
    expect(within(details).getByText('Sala 12, Nowhere St')).toBeVisible()
    expect(within(details).getByText(/add a place with exactly this name/)).toBeVisible()
    expect(screen.getByText(/4 more places are still being looked up/)).toBeInTheDocument()
  })

  it('goes back to the calendar', () => {
    setup()
    expect(screen.getByRole('link', { name: 'Back to the calendar' })).toHaveAttribute('href', '/calendar')
  })
})

describe('Import: linking a calendar', () => {
  it('sends the name and address, shows what was added, and clears the form', async () => {
    const { sent } = setup([], { 'POST /api/calendars': calendar({ report }) })
    await fillForm('  School  ', ' https://calendar.google.com/secret/basic.ics ')

    await userEvent.click(screen.getByRole('button', { name: 'Link calendar' }))

    const status = await screen.findByRole('status')
    expect(within(status).getByRole('heading', { name: 'Linked “School”' })).toBeInTheDocument()
    expect(within(status).getByText('12 events added')).toBeInTheDocument()
    expect(within(status).getByText('3 events without a location left out')).toBeInTheDocument()
    expect(sent('POST', '/api/calendars')[0].body).toEqual({ name: 'School', url: 'https://calendar.google.com/secret/basic.ics' })
    expect(screen.getByLabelText('Name')).toHaveValue('')
    expect(screen.getByLabelText('Calendar address')).toHaveValue('')
  })

  it('refreshes the list of calendars afterwards', async () => {
    const { sent } = setup([], { 'POST /api/calendars': calendar({ report }) })
    await screen.findByText('No calendars linked')
    await fillForm('School', 'https://example.com/a.ics')

    await userEvent.click(screen.getByRole('button', { name: 'Link calendar' }))

    await waitFor(() => expect(sent('GET', '/api/calendars').length).toBeGreaterThan(1))
  })

  it('shows progress while it works, since looking up places takes time', async () => {
    let finish: (c: CalendarDto) => void = () => {}
    setup([], { 'POST /api/calendars': () => new Promise<CalendarDto>((resolve) => (finish = resolve)) })
    await fillForm('School', 'https://example.com/a.ics')

    await userEvent.click(screen.getByRole('button', { name: 'Link calendar' }))

    expect(await screen.findByRole('button', { name: 'Linking…' })).toBeDisabled()
    expect(screen.getByText(/this can take a minute/)).toBeInTheDocument()
    expect(screen.getByLabelText('Name')).toBeDisabled()

    finish(calendar({ report }))
    expect(await screen.findByRole('heading', { name: 'Linked “School”' })).toBeInTheDocument()
  })

  it('lists locations it could not place, right after linking', async () => {
    setup([], { 'POST /api/calendars': calendar({ report, unresolvedLocations: ['Sala 12'] }) })
    await fillForm('School', 'https://example.com/a.ics')

    await userEvent.click(screen.getByRole('button', { name: 'Link calendar' }))

    expect(await screen.findByText('1 place not found on the map')).toBeInTheDocument()
  })

  it('says so when a calendar has nothing to add', async () => {
    setup([], { 'POST /api/calendars': calendar({ report: { ...report, created: 0, skippedNoLocation: 0 } }) })
    await fillForm('School', 'https://example.com/a.ics')

    await userEvent.click(screen.getByRole('button', { name: 'Link calendar' }))

    expect(await screen.findByText(/Nothing to add yet/)).toBeInTheDocument()
  })

  it('asks for what is missing and sends nothing', async () => {
    const { sent } = setup()

    await userEvent.click(screen.getByRole('button', { name: 'Link calendar' }))

    expect(screen.getByText('Give the calendar a name.')).toBeInTheDocument()
    expect(screen.getByText('Paste the calendar address.')).toBeInTheDocument()
    expect(sent('POST', '/api/calendars')).toHaveLength(0)
  })

  it('shows what the server said when the address is no good, and keeps what was typed', async () => {
    setup([], { 'POST /api/calendars': problem(422, 'The calendar could not be read.', 'That address does not lead to a calendar.') })
    await fillForm('School', 'https://example.com/page.html')

    await userEvent.click(screen.getByRole('button', { name: 'Link calendar' }))

    expect(await screen.findByRole('alert')).toHaveTextContent('That address does not lead to a calendar.')
    expect(screen.getByLabelText('Calendar address')).toHaveValue('https://example.com/page.html')
  })

  it('shows the server\'s reason for refusing an address, such as one that is not allowed', async () => {
    setup([], {
      'POST /api/calendars': new Response(JSON.stringify({ errors: { url: ['Only https addresses to public websites are allowed.'] } }), { status: 400 }),
    })
    await fillForm('School', 'http://localhost/a.ics')

    await userEvent.click(screen.getByRole('button', { name: 'Link calendar' }))

    expect(await screen.findByRole('alert')).toHaveTextContent('Only https addresses to public websites are allowed.')
  })

  it('explains where to find the private address and that it stays private', () => {
    setup()
    expect(screen.getByText('Where do I find the address?')).toBeInTheDocument()
    expect(screen.getByText(/Secret address in iCal format/)).toBeInTheDocument()
    expect(screen.getByText(/never shown again/)).toBeInTheDocument()
  })
})

describe('Import: syncing and unlinking', () => {
  it('reads a calendar again on request and refreshes the list', async () => {
    const { sent } = setup([calendar()], { 'POST /api/calendars/:id/sync': calendar({ report }) })

    await userEvent.click(await screen.findByRole('button', { name: 'Sync now' }))

    await waitFor(() => expect(sent('POST', '/api/calendars/c1/sync')).toHaveLength(1))
    await waitFor(() => expect(sent('GET', '/api/calendars').length).toBeGreaterThan(1))
  })

  it('shows why a sync failed', async () => {
    setup([calendar()], { 'POST /api/calendars/:id/sync': problem(502, 'The calendar could not be fetched.', 'The server did not answer.') })

    await userEvent.click(await screen.findByRole('button', { name: 'Sync now' }))

    expect(await screen.findByRole('alert')).toHaveTextContent('The server did not answer.')
  })

  it('asks what to do with the events before unlinking, and can keep them', async () => {
    const { sent } = setup([calendar()], { 'DELETE /api/calendars/:id': undefined })
    await userEvent.click(await screen.findByRole('button', { name: 'Unlink' }))

    const sheet = screen.getByRole('dialog', { name: 'Unlink “School”?' })
    expect(within(sheet).getByText(/what should happen to the 12 events/i)).toBeInTheDocument()
    expect(sent('DELETE', '/api/calendars')).toHaveLength(0) // nothing yet

    await userEvent.click(within(sheet).getByRole('button', { name: 'Keep them as normal events' }))

    await waitFor(() => expect(sent('DELETE', '/api/calendars/c1')).toHaveLength(1))
    expect(sent('DELETE', '/api/calendars/c1')[0].query.get('keepEvents')).toBe('true')
  })

  it('can delete the events along with the link', async () => {
    const { sent } = setup([calendar()], { 'DELETE /api/calendars/:id': undefined })
    await userEvent.click(await screen.findByRole('button', { name: 'Unlink' }))

    await userEvent.click(within(screen.getByRole('dialog', { name: 'Unlink “School”?' })).getByRole('button', { name: 'Delete them' }))

    await waitFor(() => expect(sent('DELETE', '/api/calendars/c1')[0].query.get('keepEvents')).toBe('false'))
  })

  it('does nothing when unlinking is called off', async () => {
    const { sent } = setup([calendar()])
    await userEvent.click(await screen.findByRole('button', { name: 'Unlink' }))

    await userEvent.click(within(screen.getByRole('dialog', { name: 'Unlink “School”?' })).getByRole('button', { name: 'Cancel' }))

    expect(screen.queryByRole('dialog', { name: /Unlink/ })).not.toBeInTheDocument()
    expect(sent('DELETE', '/api/calendars')).toHaveLength(0)
  })
})
