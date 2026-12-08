import { screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { afterEach, vi } from 'vitest'
import type { CalendarDto } from '../api/calendars'
import type { SettingsDto } from '../api/settings'
import { useToday } from '../api/today'
import { makeDay, makePlaces } from '../test/fixtures'
import { mockApi, problem } from '../test/mockApi'
import { renderApp } from '../test/render'
import { SettingsPage } from './SettingsPage'

afterEach(() => vi.unstubAllGlobals())

const calendar = (overrides: Partial<CalendarDto> = {}): CalendarDto => ({
  id: 'c1', name: 'School', source: 'calendar.google.com', timeZoneId: 'Europe/Warsaw', lastSyncedAt: null, lastError: null,
  eventCount: 3, unresolvedLocations: [], pendingLocations: 0, ...overrides,
})

type Setup = { settings?: SettingsDto; places?: ReturnType<typeof makePlaces>; calendars?: CalendarDto[]; extra?: Parameters<typeof mockApi>[0] }

function setup({ settings = { defaultOriginPlaceId: 'p2', bufferMinutes: 5 }, places = makePlaces(), calendars = [], extra = {} }: Setup = {}) {
  const api = mockApi({
    'GET /api/settings': settings,
    'GET /api/places': places,
    'GET /api/calendars': calendars,
    'GET /api/notifications/telegram': { botConfigured: true, botUsername: 'latenot_bot', linked: false, linkedAt: null },
    'GET /api/live/status': { attribution: 'Pozycje pojazdów: Miasto Stołeczne Warszawa, pobrano 2026-12-08 19:04 UTC, http://api.um.warszawa.pl' },
    ...extra,
  })
  renderApp(<SettingsPage />)
  return api
}

const tripCard = async () => (await screen.findByRole('heading', { name: 'Your trips' })).closest('form')!

describe('Settings: your trips', () => {
  it('shows the current start place and time to spare', async () => {
    setup()
    const card = await tripCard()

    expect(within(card).getByLabelText('Start place')).toHaveValue('p2')
    expect(within(card).getByRole('button', { name: '5 min' })).toHaveAttribute('aria-pressed', 'true')
    expect(within(card).getByRole('button', { name: '10 min' })).toHaveAttribute('aria-pressed', 'false')
  })

  it('has nothing to save until something changes', async () => {
    setup()
    const card = await tripCard()
    expect(within(card).getByRole('button', { name: 'Save changes' })).toBeDisabled()

    await userEvent.click(within(card).getByRole('button', { name: '15 min' }))
    expect(within(card).getByRole('button', { name: 'Save changes' })).toBeEnabled()

    await userEvent.click(within(card).getByRole('button', { name: '5 min' })) // back to what it was
    expect(within(card).getByRole('button', { name: 'Save changes' })).toBeDisabled()
  })

  it('saves both settings and says so', async () => {
    const { sent } = setup({ extra: { 'PUT /api/settings': { defaultOriginPlaceId: 'p1', bufferMinutes: 15 } } })
    const card = await tripCard()

    await userEvent.selectOptions(within(card).getByLabelText('Start place'), 'p1')
    await userEvent.click(within(card).getByRole('button', { name: '15 min' }))
    await userEvent.click(within(card).getByRole('button', { name: 'Save changes' }))

    await waitFor(() => expect(sent('PUT', '/api/settings')).toHaveLength(1))
    expect(sent('PUT', '/api/settings')[0].body).toEqual({ defaultOriginPlaceId: 'p1', bufferMinutes: 15 })
    expect(await within(card).findByRole('status')).toHaveTextContent('Saved')
    expect(within(card).getByRole('button', { name: 'Save changes' })).toBeDisabled()
  })

  it('refreshes the plans after saving, since they depend on the settings', async () => {
    // Today is open in the app too: a probe that watches the same data stands in for it.
    function TodayProbe() {
      useToday()
      return null
    }
    const { sent } = mockApi({
      'GET /api/settings': { defaultOriginPlaceId: 'p2', bufferMinutes: 5 },
      'GET /api/places': makePlaces(),
      'GET /api/calendars': [],
      'GET /api/notifications/telegram': { botConfigured: true, botUsername: 'latenot_bot', linked: false, linkedAt: null },
      'GET /api/today': makeDay([]),
      'PUT /api/settings': { defaultOriginPlaceId: 'p2', bufferMinutes: 20 },
    })
    renderApp(<><TodayProbe /><SettingsPage /></>)
    const card = await tripCard()
    await waitFor(() => expect(sent('GET', '/api/today')).toHaveLength(1))

    await userEvent.click(within(card).getByRole('button', { name: '20 min' }))
    await userEvent.click(within(card).getByRole('button', { name: 'Save changes' }))

    await waitFor(() => expect(sent('GET', '/api/today').length).toBeGreaterThan(1))
  })

  it('can clear the start place', async () => {
    const { sent } = setup({ extra: { 'PUT /api/settings': { defaultOriginPlaceId: null, bufferMinutes: 5 } } })
    const card = await tripCard()

    await userEvent.selectOptions(within(card).getByLabelText('Start place'), 'No start place')
    await userEvent.click(within(card).getByRole('button', { name: 'Save changes' }))

    await waitFor(() => expect(sent('PUT', '/api/settings')[0].body).toEqual({ defaultOriginPlaceId: null, bufferMinutes: 5 }))
  })

  it('shows a time to spare that is not one of the usual choices, selected', async () => {
    setup({ settings: { defaultOriginPlaceId: null, bufferMinutes: 7 } })
    const card = await tripCard()

    expect(within(card).getByRole('button', { name: '7 min' })).toHaveAttribute('aria-pressed', 'true')
    expect(within(card).getAllByRole('button', { pressed: true })).toHaveLength(1)
    expect(within(card).getByRole('button', { name: 'None' })).toBeInTheDocument()
  })

  it('says when there is no place to choose yet', async () => {
    setup({ places: [], settings: { defaultOriginPlaceId: null, bufferMinutes: 5 } })
    expect(await screen.findByText('Add a place first, on the Places tab.')).toBeInTheDocument()
  })

  it('shows what the server refused', async () => {
    setup({ extra: { 'PUT /api/settings': new Response(JSON.stringify({ errors: { BufferMinutes: ['Must be between 0 and 120.'] } }), { status: 400 }) } })
    const card = await tripCard()
    await userEvent.click(within(card).getByRole('button', { name: '10 min' }))

    await userEvent.click(within(card).getByRole('button', { name: 'Save changes' }))

    expect(await within(card).findByRole('alert')).toHaveTextContent('Must be between 0 and 120.')
    expect(within(card).queryByRole('status')).not.toBeInTheDocument()
  })

  it('says why the settings could not be loaded', async () => {
    setup({ extra: { 'GET /api/settings': problem(500, 'Server error', 'The database is down.') } })
    expect(await screen.findByText('The database is down.')).toBeInTheDocument()
  })
})

describe('Settings: the rest', () => {
  it('shows the Telegram card', async () => {
    setup()
    expect(await screen.findByRole('heading', { name: 'Telegram reminders' })).toBeInTheDocument()
    expect(await screen.findByText('Not linked')).toBeInTheDocument()
  })

  it('counts the linked calendars and links to managing them', async () => {
    setup({ calendars: [calendar(), calendar({ id: 'c2', name: 'Work' })] })

    expect(await screen.findByText('2 linked')).toBeInTheDocument()
    expect(screen.getByRole('link', { name: 'Manage calendars' })).toHaveAttribute('href', '/calendar/import')
  })

  it('offers to link the first calendar', async () => {
    setup({ calendars: [] })

    expect(await screen.findByText('None linked yet')).toBeInTheDocument()
    expect(screen.getByRole('link', { name: 'Link a calendar' })).toHaveAttribute('href', '/calendar/import')
  })

  it('points to Places when calendars mention places that were not found', async () => {
    setup({ calendars: [calendar({ unresolvedLocations: ['Sala 12'] }), calendar({ id: 'c2', unresolvedLocations: ['Room X', 'Hall'] })] })

    expect(await screen.findByText(/3 places from your calendars could not be found: add them on the Places tab\./)).toBeInTheDocument()
  })

  it('always shows whether the server can be reached', async () => {
    setup()
    expect(await screen.findByText('Connected')).toBeInTheDocument()
  })

  it('credits the data it uses, with the City Hall\'s wording and download time', async () => {
    setup()

    const card = (await screen.findByRole('heading', { name: 'Data sources' })).closest('div')!
    expect(within(card).getByText(/ZTM Warszawa, via mkuran\.pl\/gtfs/)).toBeInTheDocument()
    expect(await within(card).findByText(/pobrano 2026-12-08 19:04 UTC, http:\/\/api\.um\.warszawa\.pl/)).toBeInTheDocument()
    expect(within(card).getByText(/OpenStreetMap contributors/)).toBeInTheDocument()
  })

  it('still credits the City Hall when the server could not say more', async () => {
    setup({ extra: { 'GET /api/live/status': problem(500, 'Server error') } })

    const card = (await screen.findByRole('heading', { name: 'Data sources' })).closest('div')!
    expect(within(card).getByText(/Miasto Stołeczne Warszawa, http:\/\/api\.um\.warszawa\.pl/)).toBeInTheDocument()
  })
})
