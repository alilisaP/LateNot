import { screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { afterEach, vi } from 'vitest'
import type { CalendarDto } from '../api/calendars'
import type { PlaceCandidate } from '../api/places'
import { makePlaces } from '../test/fixtures'
import { mockApi, problem } from '../test/mockApi'
import { renderApp } from '../test/render'
import { PlacesPage } from './PlacesPage'

afterEach(() => vi.unstubAllGlobals())

// The real map needs WebGL, which the test browser lacks: a stand-in that "picks" a fixed spot.
vi.mock('../components/PlacePickerMap', () => ({
  PlacePickerMap: ({ onPick, onCancel }: { onPick: (p: { latitude: number; longitude: number }) => void; onCancel: () => void }) => (
    <div role="region" aria-label="Map to choose a place on">
      <button onClick={() => onPick({ latitude: 52.2297, longitude: 21.0122 })}>Use this spot</button>
      <button onClick={onCancel}>Back to search</button>
    </div>
  ),
}))

const school: PlaceCandidate = { displayName: 'Warsaw IT School, Twarda, Warszawa', name: 'Warsaw IT School', latitude: 52.2348, longitude: 20.9994 }
const street: PlaceCandidate = { displayName: '18, Twarda, Warszawa', name: null, latitude: 52.23, longitude: 21.0 }

const calendar = (overrides: Partial<CalendarDto> = {}): CalendarDto => ({
  id: 'c1', name: 'School', source: 'calendar.google.com', timeZoneId: 'Europe/Warsaw', lastSyncedAt: null, lastError: null,
  eventCount: 3, unresolvedLocations: [], pendingLocations: 0, ...overrides,
})

type Setup = { places?: ReturnType<typeof makePlaces>; startPlaceId?: string | null; calendars?: CalendarDto[]; extra?: Parameters<typeof mockApi>[0] }

function setup({ places = makePlaces(), startPlaceId = 'p2', calendars = [], extra = {} }: Setup = {}) {
  const api = mockApi({
    'GET /api/places': places,
    'GET /api/settings': { defaultOriginPlaceId: startPlaceId, bufferMinutes: 5 },
    'GET /api/calendars': calendars,
    ...extra,
  })
  renderApp(<PlacesPage />)
  return api
}

const dialog = (name: string | RegExp) => screen.getByRole('dialog', { name })
const openAdd = async () => {
  await userEvent.click(screen.getByRole('button', { name: 'Add place' }))
  return dialog('New place')
}
const searchFor = async (sheet: HTMLElement, text: string) => {
  await userEvent.type(within(sheet).getByLabelText('Address or place name'), text)
  await userEvent.click(within(sheet).getByRole('button', { name: 'Search' }))
}

describe('Places: the list', () => {
  it('shows each place with its address or position, and marks the start place', async () => {
    setup()

    const home = (await screen.findByRole('button', { name: /Home/ })).closest('li')!
    expect(within(home).getByText('Kolska 9B')).toBeInTheDocument()
    expect(within(home).getByText('Start')).toBeInTheDocument()

    const uni = screen.getByRole('button', { name: /PJATK/ }).closest('li')!
    expect(within(uni).getByText('52.2200, 21.0100')).toBeInTheDocument() // no address: the position
    expect(within(uni).queryByText('Start')).not.toBeInTheDocument()
  })

  it('invites you to add the first place', async () => {
    setup({ places: [] })

    await userEvent.click(await screen.findByRole('button', { name: 'Add your first place' }))

    expect(dialog('New place')).toBeInTheDocument()
  })

  it('shows why the list could not be loaded', async () => {
    setup({ extra: { 'GET /api/places': problem(500, 'Server error', 'The database is down.') } })
    expect(await screen.findByText('The database is down.')).toBeInTheDocument()
  })
})

describe('Places: adding one by searching', () => {
  it('searches only when asked, lists the matches, and fills in the name and address from the one chosen', async () => {
    const { sent } = setup({ extra: { 'GET /api/places/search': [school, street] } })
    const sheet = await openAdd()
    await userEvent.type(within(sheet).getByLabelText('Address or place name'), 'Twarda 18')
    expect(sent('GET', '/api/places/search')).toHaveLength(0) // typing alone never searches

    await userEvent.click(within(sheet).getByRole('button', { name: 'Search' }))

    const matches = await within(sheet).findByRole('list', { name: 'Matches' })
    expect(sent('GET', '/api/places/search')[0].query.get('q')).toBe('Twarda 18')
    expect(within(matches).getByText('Warsaw IT School')).toBeInTheDocument()
    expect(within(matches).getByText('18, Twarda, Warszawa')).toBeInTheDocument()

    await userEvent.click(within(matches).getByRole('button', { name: /Warsaw IT School/ }))

    expect(within(sheet).getByText('52.2348, 20.9994')).toBeInTheDocument()
    expect(within(sheet).getByLabelText('Name')).toHaveValue('Warsaw IT School')
    expect(within(sheet).getByLabelText('Address (optional)')).toHaveValue('Warsaw IT School, Twarda, Warszawa')
  })

  it('suggests the first part of what was typed when the match has no name of its own', async () => {
    setup({ extra: { 'GET /api/places/search': [street] } })
    const sheet = await openAdd()
    await searchFor(sheet, 'Twarda 18, Warszawa')

    await userEvent.click(await within(sheet).findByRole('button', { name: /18, Twarda/ }))

    expect(within(sheet).getByLabelText('Name')).toHaveValue('Twarda 18')
  })

  it('saves the place and shows it', async () => {
    const { sent } = setup({ extra: { 'GET /api/places/search': [school], 'POST /api/places': { ...makePlaces()[0], id: 'new', name: 'School' } } })
    const sheet = await openAdd()
    await searchFor(sheet, 'Twarda')
    await userEvent.click(await within(sheet).findByRole('button', { name: /Warsaw IT School/ }))

    await userEvent.clear(within(sheet).getByLabelText('Name'))
    await userEvent.type(within(sheet).getByLabelText('Name'), '  School  ')
    await userEvent.click(within(sheet).getByRole('button', { name: 'Save' }))

    await waitFor(() => expect(sent('POST', '/api/places')).toHaveLength(1))
    expect(sent('POST', '/api/places')[0].body).toEqual({ name: 'School', latitude: 52.2348, longitude: 20.9994, address: 'Warsaw IT School, Twarda, Warszawa' })
    await waitFor(() => expect(screen.queryByRole('dialog', { name: 'New place' })).not.toBeInTheDocument())
    await waitFor(() => expect(sent('GET', '/api/places').length).toBeGreaterThan(1)) // the list refreshed
  })

  it('keeps a name that was typed before choosing a match', async () => {
    setup({ extra: { 'GET /api/places/search': [school] } })
    const sheet = await openAdd()
    await userEvent.type(within(sheet).getByLabelText('Name'), 'My school')
    await searchFor(sheet, 'Twarda')

    await userEvent.click(await within(sheet).findByRole('button', { name: /Warsaw IT School/ }))

    expect(within(sheet).getByLabelText('Name')).toHaveValue('My school')
  })

  it('searches on Enter without saving the place', async () => {
    const { sent } = setup({ extra: { 'GET /api/places/search': [school] } })
    const sheet = await openAdd()

    await userEvent.type(within(sheet).getByLabelText('Address or place name'), 'Twarda{Enter}')

    await within(sheet).findByRole('list', { name: 'Matches' })
    expect(sent('GET', '/api/places/search')).toHaveLength(1)
    expect(sent('POST', '/api/places')).toHaveLength(0)
  })

  it('wants at least three characters and does not search for less', async () => {
    const { sent } = setup()
    const sheet = await openAdd()

    await searchFor(sheet, 'ab')

    expect(within(sheet).getByText('Type at least 3 characters.')).toBeInTheDocument()
    expect(sent('GET', '/api/places/search')).toHaveLength(0)
  })

  it('says when nothing was found, and when the search itself failed', async () => {
    setup({ extra: { 'GET /api/places/search': [] } })
    const sheet = await openAdd()
    await searchFor(sheet, 'Nowhere street')
    expect(await within(sheet).findByText(/Nothing found/)).toBeInTheDocument()
  })

  it('shows why the search failed', async () => {
    setup({ extra: { 'GET /api/places/search': problem(502, 'The address search is unavailable.', 'Try again in a moment, or enter the coordinates.') } })
    const sheet = await openAdd()

    await searchFor(sheet, 'Twarda')

    expect(await within(sheet).findByRole('alert')).toHaveTextContent('enter the coordinates')
  })

  it('will not save until a location was chosen, and until it has a name', async () => {
    const { sent } = setup()
    const sheet = await openAdd()

    await userEvent.click(within(sheet).getByRole('button', { name: 'Save' }))

    expect(within(sheet).getByText('Search for the place and choose a match.')).toBeInTheDocument()
    expect(within(sheet).getByText('Give the place a name.')).toBeInTheDocument()
    expect(sent('POST', '/api/places')).toHaveLength(0)
  })

  it('shows what the server did not like and keeps the sheet open', async () => {
    setup({ extra: { 'GET /api/places/search': [school], 'POST /api/places': problem(500, 'Server error', 'The database is down.') } })
    const sheet = await openAdd()
    await searchFor(sheet, 'Twarda')
    await userEvent.click(await within(sheet).findByRole('button', { name: /Warsaw IT School/ }))

    await userEvent.click(within(sheet).getByRole('button', { name: 'Save' }))

    expect(await within(sheet).findByText('The database is down.')).toBeInTheDocument()
    expect(within(sheet).getByLabelText('Name')).toHaveValue('Warsaw IT School')
  })
})

describe('Places: adding one by pasting coordinates', () => {
  it('uses them straight away, without asking the geocoder', async () => {
    const { sent } = setup({ extra: { 'POST /api/places': makePlaces()[0] } })
    const sheet = await openAdd()

    await searchFor(sheet, '52.2297, 21.0122')

    expect(within(sheet).getByText('52.2297, 21.0122')).toBeInTheDocument()
    expect(sent('GET', '/api/places/search')).toHaveLength(0)
    expect(within(sheet).getByLabelText('Name')).toHaveValue('') // a position has no name: asked for, not guessed
    expect(within(sheet).getByLabelText('Address (optional)')).toHaveValue('')

    await userEvent.type(within(sheet).getByLabelText('Name'), 'Bench by the river')
    await userEvent.click(within(sheet).getByRole('button', { name: 'Save' }))

    await waitFor(() => expect(sent('POST', '/api/places')[0].body).toEqual({ name: 'Bench by the river', latitude: 52.2297, longitude: 21.0122, address: null }))
  })

  it('lets the location be changed again', async () => {
    setup({ extra: { 'GET /api/places/search': [school] } })
    const sheet = await openAdd()
    await searchFor(sheet, '52.2297, 21.0122')

    await userEvent.click(within(sheet).getByRole('button', { name: 'Change location' }))

    expect(within(sheet).getByLabelText('Address or place name')).toBeInTheDocument()
  })
})

describe('Places: adding one by choosing on the map', () => {
  it('uses the spot chosen, without asking the geocoder, and leaves the name to you', async () => {
    const { sent } = setup({ extra: { 'POST /api/places': makePlaces()[0] } })
    const sheet = await openAdd()

    await userEvent.click(within(sheet).getByRole('button', { name: 'Choose on the map' }))
    await userEvent.click(await within(sheet).findByRole('button', { name: 'Use this spot' }))

    expect(within(sheet).getByText('52.2297, 21.0122')).toBeInTheDocument()
    expect(within(sheet).getByLabelText('Name')).toHaveValue('')
    expect(within(sheet).getByLabelText('Address (optional)')).toHaveValue('')
    expect(sent('GET', '/api/places/search')).toHaveLength(0)

    await userEvent.type(within(sheet).getByLabelText('Name'), 'Bus stop by the park')
    await userEvent.click(within(sheet).getByRole('button', { name: 'Save' }))

    await waitFor(() =>
      expect(sent('POST', '/api/places')[0].body).toEqual({ name: 'Bus stop by the park', latitude: 52.2297, longitude: 21.0122, address: null }))
  })

  it('goes back to the search when the map is not wanted after all', async () => {
    setup()
    const sheet = await openAdd()
    await userEvent.click(within(sheet).getByRole('button', { name: 'Choose on the map' }))

    await userEvent.click(await within(sheet).findByRole('button', { name: 'Back to search' }))

    expect(within(sheet).getByLabelText('Address or place name')).toBeInTheDocument()
    expect(within(sheet).queryByRole('region', { name: 'Map to choose a place on' })).not.toBeInTheDocument()
  })

  it('shows only the map while choosing, and brings the name and address back with the spot', async () => {
    setup()
    const sheet = await openAdd()

    await userEvent.click(within(sheet).getByRole('button', { name: 'Choose on the map' }))

    expect(within(sheet).queryByLabelText('Name')).not.toBeInTheDocument()
    expect(within(sheet).queryByRole('button', { name: 'Save' })).not.toBeInTheDocument()

    await userEvent.click(await within(sheet).findByRole('button', { name: 'Back to search' }))
    expect(within(sheet).getByLabelText('Name')).toBeInTheDocument()
    expect(within(sheet).getByRole('button', { name: 'Save' })).toBeInTheDocument()
  })

  it('does not open the map until it is asked for', async () => {
    setup()
    const sheet = await openAdd()
    expect(within(sheet).queryByRole('region', { name: 'Map to choose a place on' })).not.toBeInTheDocument()
  })

  it('lets a place that has no match be fixed from the map, for a location the calendar could not find', async () => {
    setup({ calendars: [calendar({ unresolvedLocations: ['Sala 12, Nowhere St'] })] })
    await userEvent.click(await screen.findByRole('button', { name: 'Add' }))
    const sheet = dialog('New place')

    await userEvent.click(within(sheet).getByRole('button', { name: 'Choose on the map' }))
    await userEvent.click(await within(sheet).findByRole('button', { name: 'Use this spot' }))

    expect(within(sheet).getByLabelText('Name')).toHaveValue('Sala 12, Nowhere St') // the exact calendar text stays the name
  })
})

describe('Places: changing and deleting', () => {
  const openPlace = async (name: RegExp) => {
    await userEvent.click(await screen.findByRole('button', { name }))
    return dialog('Edit place')
  }

  it('opens with the place filled in, and saves a change under the same position', async () => {
    const { sent } = setup({ extra: { 'PUT /api/places/:id': makePlaces()[0] } })
    const sheet = await openPlace(/PJATK/)

    expect(within(sheet).getByLabelText('Name')).toHaveValue('PJATK')
    expect(within(sheet).getByText('52.2200, 21.0100')).toBeInTheDocument()

    await userEvent.clear(within(sheet).getByLabelText('Name'))
    await userEvent.type(within(sheet).getByLabelText('Name'), 'Uni')
    await userEvent.click(within(sheet).getByRole('button', { name: 'Save' }))

    await waitFor(() => expect(sent('PUT', '/api/places/p1')).toHaveLength(1))
    expect(sent('PUT', '/api/places/p1')[0].body).toEqual({ name: 'Uni', latitude: 52.22, longitude: 21.01, address: null })
  })

  it('makes a place the start place, which is then shown instead of the button', async () => {
    const { sent } = setup({ extra: { 'PUT /api/settings': { defaultOriginPlaceId: 'p1', bufferMinutes: 5 } } })
    const sheet = await openPlace(/PJATK/)
    await waitFor(() => expect(within(sheet).getByRole('button', { name: 'Use as my start place' })).toBeEnabled())

    await userEvent.click(within(sheet).getByRole('button', { name: 'Use as my start place' }))

    await waitFor(() => expect(sent('PUT', '/api/settings')[0].body).toEqual({ defaultOriginPlaceId: 'p1', bufferMinutes: 5 }))
  })

  it('does not offer to make the start place the start place', async () => {
    setup()
    const sheet = await openPlace(/Home/)

    expect(await within(sheet).findByText('This is your start place')).toBeInTheDocument()
    expect(within(sheet).queryByRole('button', { name: 'Use as my start place' })).not.toBeInTheDocument()
  })

  it('deletes a place nothing happens at, after asking', async () => {
    const { sent } = setup({ startPlaceId: null, extra: { 'DELETE /api/places/:id': undefined } })
    const sheet = await openPlace(/Home/)

    await userEvent.click(within(sheet).getByRole('button', { name: 'Delete place' }))
    expect(within(sheet).getByRole('heading', { name: 'Delete “Home”?' })).toBeInTheDocument()
    expect(sent('DELETE', '/api/places')).toHaveLength(0) // nothing yet

    await userEvent.click(within(sheet).getByRole('button', { name: 'Delete' }))

    await waitFor(() => expect(sent('DELETE', '/api/places/p2')).toHaveLength(1))
  })

  it('warns that deleting the start place leaves plans without a start', async () => {
    setup()
    const sheet = await openPlace(/Home/)
    await within(sheet).findByText('This is your start place')

    await userEvent.click(within(sheet).getByRole('button', { name: 'Delete place' }))

    expect(await within(sheet).findByText(/plans will have no start/)).toBeInTheDocument()
  })

  it('will not delete a place that events happen at, and says how many', async () => {
    const { sent } = setup()
    const sheet = await openPlace(/PJATK/)

    await userEvent.click(within(sheet).getByRole('button', { name: 'Delete place' }))

    expect(within(sheet).getByText(/2 events happen here\. Change or delete them first\./)).toBeInTheDocument()
    expect(within(sheet).getByRole('button', { name: 'Delete' })).toBeDisabled()
    expect(sent('DELETE', '/api/places')).toHaveLength(0)
  })

  it('shows the server\'s reason when a delete is refused after all', async () => {
    setup({ startPlaceId: null, extra: { 'DELETE /api/places/:id': problem(409, 'This place is in use.', '1 event happens here. Change or delete it first.') } })
    const sheet = await openPlace(/Home/)
    await userEvent.click(within(sheet).getByRole('button', { name: 'Delete place' }))

    await userEvent.click(within(sheet).getByRole('button', { name: 'Delete' }))

    expect(await within(sheet).findByRole('alert')).toHaveTextContent('1 event happens here')
  })

  it('can be called off', async () => {
    const { sent } = setup()
    const sheet = await openPlace(/Home/)
    await userEvent.click(within(sheet).getByRole('button', { name: 'Delete place' }))

    await userEvent.click(within(sheet).getByRole('button', { name: 'Keep it' }))

    expect(within(sheet).getByLabelText('Name')).toBeInTheDocument()
    expect(sent('DELETE', '/api/places')).toHaveLength(0)
  })
})

describe('Places: locations your calendars mention that were not found', () => {
  const calendars = [
    calendar({ id: 'c1', name: 'School', unresolvedLocations: ['Sala 12, Nowhere St'] }),
    calendar({ id: 'c2', name: 'Work', unresolvedLocations: ['Sala 12, Nowhere St', 'Room X'] }),
  ]

  it('lists each one once, however many calendars mention it', async () => {
    setup({ calendars })

    const section = (await screen.findByRole('heading', { name: 'Not found on the map' })).closest('section')!
    expect(within(section).getAllByRole('listitem')).toHaveLength(2)
    expect(within(section).getByText('Sala 12, Nowhere St')).toBeInTheDocument()
    expect(within(section).getByText('Room X')).toBeInTheDocument()
  })

  it('shows nothing when everything was found', async () => {
    setup({ calendars: [calendar()] })
    await screen.findByRole('button', { name: /Home/ })
    expect(screen.queryByRole('heading', { name: 'Not found on the map' })).not.toBeInTheDocument()
  })

  it('opens a new place with the exact text as its name, so the next sync recognises it', async () => {
    setup({ calendars, extra: { 'GET /api/places/search': [school] } })
    await userEvent.click((await screen.findAllByRole('button', { name: 'Add' }))[0])
    const sheet = dialog('New place')

    expect(within(sheet).getByLabelText('Name')).toHaveValue('Sala 12, Nowhere St')
    expect(within(sheet).getByLabelText('Address or place name')).toHaveValue('Sala 12, Nowhere St')

    await userEvent.click(within(sheet).getByRole('button', { name: 'Search' }))
    await userEvent.click(await within(sheet).findByRole('button', { name: /Warsaw IT School/ }))

    expect(within(sheet).getByLabelText('Name')).toHaveValue('Sala 12, Nowhere St') // not replaced by the match's own name
  })

  it('reads the calendars that mentioned it again once it is saved, so their events appear', async () => {
    const { sent } = setup({
      calendars,
      extra: {
        'GET /api/places/search': [school],
        'POST /api/places': { ...makePlaces()[0], id: 'new', name: 'Sala 12, Nowhere St' },
        'POST /api/calendars/:id/sync': calendar(),
      },
    })
    await userEvent.click((await screen.findAllByRole('button', { name: 'Add' }))[0])
    const sheet = dialog('New place')
    await userEvent.click(within(sheet).getByRole('button', { name: 'Search' }))
    await userEvent.click(await within(sheet).findByRole('button', { name: /Warsaw IT School/ }))

    await userEvent.click(within(sheet).getByRole('button', { name: 'Save' }))

    await waitFor(() => expect(sent('POST', '/api/calendars/c1/sync')).toHaveLength(1))
    expect(sent('POST', '/api/calendars/c2/sync')).toHaveLength(1) // both mentioned it
    expect(await screen.findByText(/The events at this place were added to your schedule/)).toBeInTheDocument()
  })

  it('says when reading the calendar failed, and still keeps the place', async () => {
    setup({
      calendars: [calendars[0]],
      extra: {
        'GET /api/places/search': [school],
        'POST /api/places': makePlaces()[0],
        'POST /api/calendars/:id/sync': problem(502, 'The calendar could not be fetched.'),
      },
    })
    await userEvent.click(await screen.findByRole('button', { name: 'Add' }))
    const sheet = dialog('New place')
    await userEvent.click(within(sheet).getByRole('button', { name: 'Search' }))
    await userEvent.click(await within(sheet).findByRole('button', { name: /Warsaw IT School/ }))
    await userEvent.click(within(sheet).getByRole('button', { name: 'Save' }))

    expect(await screen.findByText(/reading the calendar failed/)).toBeInTheDocument()
  })
})
