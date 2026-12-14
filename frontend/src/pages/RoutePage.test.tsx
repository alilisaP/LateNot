import { screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { afterEach, beforeEach, vi } from 'vitest'
import type { RouteLegDto, RouteLeaveDto, RoutePlanDto } from '../api/route'
import { makeDay, makeEvent, NOW } from '../test/fixtures'
import { mockApi, problem } from '../test/mockApi'
import { renderApp } from '../test/render'
import { RoutePage } from './RoutePage'

// The real map needs WebGL, which the test browser lacks: a stand-in shows what it was asked to draw.
vi.mock('../components/RouteMap', () => ({
  RouteMap: (props: { lines: { mode: string }[]; stops: { name: string }[]; origin: unknown; destination: unknown }) => (
    <div role="region" aria-label="Route map">
      lines: {props.lines.map((l) => l.mode).join(',')}; stops: {props.stops.map((s) => s.name).join(',')}; origin: {props.origin ? 'yes' : 'no'}; destination: {props.destination ? 'yes' : 'no'}
    </div>
  ),
}))

// Only the clock is faked (08:52 in Warsaw): timers and promises stay real.
beforeEach(() => {
  vi.useFakeTimers({ toFake: ['Date'] })
  vi.setSystemTime(new Date(NOW))
})
afterEach(() => {
  vi.useRealTimers()
  vi.unstubAllGlobals()
})

const walk: RouteLegDto = {
  mode: 'Walk', start: '2026-12-08T09:15:00+01:00', end: '2026-12-08T09:30:00+01:00', from: 'Home', to: 'Stawki', route: null, headsign: null,
  geometry: '_p~iF~ps|U_ulLnnqC', fromPoint: { latitude: 52.25, longitude: 20.97 }, toPoint: { latitude: 52.24, longitude: 20.98 },
}
const tram: RouteLegDto = {
  mode: 'Tram', start: '2026-12-08T09:30:00+01:00', end: '2026-12-08T09:55:00+01:00', from: 'Stawki', to: 'PJATK stop', route: '17', headsign: 'Wilanów',
  geometry: null, fromPoint: { latitude: 52.24, longitude: 20.98 }, toPoint: { latitude: 52.22, longitude: 21.01 },
}

const leave = (over: Partial<RouteLeaveDto> = {}): RouteLeaveDto => ({
  leaveAt: '2026-12-08T09:15:00+01:00', firstDeparture: '2026-12-08T09:30:00+01:00', arrivesAt: '2026-12-08T09:55:00+01:00',
  walkToStopMinutes: 15, bufferMinutes: 5, slackMinutes: 10, transfers: 0, legs: [walk, tram], ...over,
})

const planDto = (over: Partial<RoutePlanDto> = {}): RoutePlanDto => ({
  eventId: 'e1', eventTitle: 'Lecture', eventStart: '2026-12-08T10:15:00+01:00', arriveBy: '2026-12-08T10:05:00+01:00',
  origin: { id: 'p2', name: 'Home', latitude: 52.25, longitude: 20.97 }, destination: { id: 'p1', name: 'PJATK', latitude: 52.22, longitude: 21.01 },
  leave: leave(), chain: null, ...over,
})

const AT = '2026-12-08T10:15:00+01:00'
const explicit = `/route?event=e1&at=${encodeURIComponent(AT)}`

describe('Route: a given event', () => {
  it('asks for that occurrence of that event', async () => {
    const { sent } = mockApi({ 'GET /api/events/:id/plan': planDto() })
    renderApp(<RoutePage />, { route: explicit })

    await screen.findByLabelText('When to leave')

    const [call] = sent('GET', '/api/events/e1/plan')
    expect(call.query.get('at')).toBe(AT)
  })

  it('shows when to leave, where from, when you arrive and how much time is spare', async () => {
    mockApi({ 'GET /api/events/:id/plan': planDto() })
    renderApp(<RoutePage />, { route: explicit })

    const card = await screen.findByLabelText('When to leave')
    expect(within(card).getByText('Leave in 23 min')).toBeInTheDocument()
    expect(within(card).getByText('09:15')).toBeInTheDocument()
    expect(within(card).getByText('From Home')).toBeInTheDocument()
    expect(within(card).getByText('Arrive 09:55 · 10 min to spare')).toBeInTheDocument()
    expect(screen.getByText('Lecture · 10:15 at PJATK')).toBeInTheDocument()
  })

  it('lists each step with its vehicle, direction, start time and length', async () => {
    mockApi({ 'GET /api/events/:id/plan': planDto() })
    renderApp(<RoutePage />, { route: explicit })

    const steps = await screen.findByRole('list', { name: 'Steps' })
    const [first, second] = within(steps).getAllByRole('listitem')
    expect(within(first).getByText('Walk')).toBeInTheDocument()
    expect(within(first).getByText('to Stawki')).toBeInTheDocument()
    expect(within(first).getByText('09:15')).toBeInTheDocument()
    expect(within(first).getByText('15 min')).toBeInTheDocument()
    expect(within(second).getByText('Tram 17')).toBeInTheDocument()
    expect(within(second).getByText('from Stawki · towards Wilanów')).toBeInTheDocument()
    // The headsign is where the tram ends up, not where you get off: your stop is said on its own line.
    expect(within(second).getByText('Get off at PJATK stop')).toBeInTheDocument()
    expect(within(second).getByText('arr. 09:55')).toBeInTheDocument()
    expect(within(first).queryByText(/Get off/)).not.toBeInTheDocument()
    expect(within(second).getByText('25 min')).toBeInTheDocument()
  })

  it('draws the journey: every leg, where you board, and both ends', async () => {
    mockApi({ 'GET /api/events/:id/plan': planDto() })
    renderApp(<RoutePage />, { route: explicit })

    const map = await screen.findByRole('region', { name: 'Route map' })
    expect(map).toHaveTextContent('lines: Walk,Tram; stops: Stawki,PJATK stop; origin: yes; destination: yes')
  })

  it('offers every journey as a choice and switches the map and steps when one is picked', async () => {
    const bus: RouteLegDto = { ...tram, mode: 'Bus', route: '160', headsign: 'Centrum', from: 'Stawki bus', to: 'PJATK bus stop' }
    const recommended = leave()
    const alternative = leave({
      leaveAt: '2026-12-08T09:05:00+01:00', firstDeparture: '2026-12-08T09:20:00+01:00', slackMinutes: 4, transfers: 1, legs: [walk, bus, tram],
    })
    mockApi({ 'GET /api/events/:id/plan': planDto({ leave: recommended, options: [recommended, alternative] }) })
    renderApp(<RoutePage />, { route: explicit })

    const list = await screen.findByRole('list', { name: 'Route options' })
    const [first, second] = within(list).getAllByRole('button')
    expect(first).toHaveTextContent('Tram 17')
    expect(first).toHaveTextContent('Recommended')
    expect(first).toHaveAttribute('aria-pressed', 'true')
    expect(second).toHaveTextContent('Bus 160 → Tram 17')
    expect(second).toHaveTextContent('1 transfer')
    expect(second).toHaveAttribute('aria-pressed', 'false')

    await userEvent.click(second)

    expect(second).toHaveAttribute('aria-pressed', 'true')
    expect(first).toHaveAttribute('aria-pressed', 'false')
    expect(within(screen.getByLabelText('When to leave')).getByText('09:05')).toBeInTheDocument()
    expect(screen.getByRole('region', { name: 'Route map' })).toHaveTextContent('lines: Walk,Bus,Tram')
    expect(within(screen.getByRole('list', { name: 'Steps' })).getAllByRole('listitem')).toHaveLength(3)
  })

  it('shows no choice when there is only one journey', async () => {
    mockApi({ 'GET /api/events/:id/plan': planDto({ options: [leave()] }) })
    renderApp(<RoutePage />, { route: explicit })

    await screen.findByLabelText('When to leave')
    expect(screen.queryByRole('list', { name: 'Route options' })).not.toBeInTheDocument()
  })

  it('counts transfers, and says "now" once the leave time has come', async () => {
    mockApi({ 'GET /api/events/:id/plan': planDto({ leave: leave({ transfers: 2, leaveAt: '2026-12-08T08:40:00+01:00' }) }) })
    renderApp(<RoutePage />, { route: explicit })

    const card = await screen.findByLabelText('When to leave')
    expect(within(card).getByText(/2 transfers/)).toBeInTheDocument()
    expect(within(card).getByText('Leave now')).toBeInTheDocument()
  })

  it('says which event you come from when the journey is chained', async () => {
    mockApi({ 'GET /api/events/:id/plan': planDto({ chain: { previousTitle: 'Seminar', previousEndsAt: '2026-12-08T09:00:00+01:00', stayPut: false } }) })
    renderApp(<RoutePage />, { route: explicit })

    expect(await screen.findByText('From Home · after Seminar')).toBeInTheDocument()
  })

  it('says there is nothing to travel when the previous event is at the same place', async () => {
    mockApi({ 'GET /api/events/:id/plan': planDto({ leave: null, chain: { previousTitle: 'Seminar', previousEndsAt: '2026-12-08T09:50:00+01:00', stayPut: true } }) })
    renderApp(<RoutePage />, { route: explicit })

    expect(await screen.findByText("You're already there")).toBeInTheDocument()
    expect(screen.getByText(/Seminar, is at the same place/)).toBeInTheDocument()
    expect(screen.queryByLabelText('When to leave')).not.toBeInTheDocument()
  })

  it('says when no journey arrives in time, and still shows where the two places are', async () => {
    mockApi({ 'GET /api/events/:id/plan': planDto({ leave: null }) })
    renderApp(<RoutePage />, { route: explicit })

    expect(await screen.findByText('No journey gets you there in time')).toBeInTheDocument()
    expect(screen.getByText(/Nothing arrives by 10:05 from Home/)).toBeInTheDocument()
    expect(screen.getByRole('region', { name: 'Route map' })).toHaveTextContent('lines: ; stops: ; origin: yes; destination: yes')
  })

  it('plans again on Refresh', async () => {
    const { sent } = mockApi({ 'GET /api/events/:id/plan': planDto() })
    renderApp(<RoutePage />, { route: explicit })
    await screen.findByLabelText('When to leave')

    await userEvent.click(screen.getByRole('button', { name: 'Refresh' }))

    await waitFor(() => expect(sent('GET', '/api/events/e1/plan')).toHaveLength(2))
  })
})

describe('Route: when it cannot be planned', () => {
  it('asks for a start place when there is none (and links to Settings)', async () => {
    mockApi({ 'GET /api/events/:id/plan': problem(422, 'No origin to start from.', 'Pass fromPlaceId, or set a default origin with PUT /settings.') })
    renderApp(<RoutePage />, { route: explicit })

    expect(await screen.findByText('Where do you start?')).toBeInTheDocument()
    expect(screen.getByRole('link', { name: 'Open settings' })).toHaveAttribute('href', '/settings')
  })

  it('says the event is gone when it was deleted', async () => {
    mockApi({ 'GET /api/events/:id/plan': problem(404, 'Event not found.') })
    renderApp(<RoutePage />, { route: explicit })

    expect(await screen.findByText('That event is gone')).toBeInTheDocument()
    expect(screen.getByRole('link', { name: 'Back to today' })).toHaveAttribute('href', '/')
  })

  it('says the planner is not answering, and tries again on request', async () => {
    let calls = 0
    mockApi({ 'GET /api/events/:id/plan': () => (++calls === 1 ? problem(502, 'Journey planner unavailable.') : planDto()) })
    renderApp(<RoutePage />, { route: explicit })

    expect(await screen.findByText('The journey planner is not answering right now.')).toBeInTheDocument()
    await userEvent.click(screen.getByRole('button', { name: 'Try again' }))

    expect(await screen.findByLabelText('When to leave')).toBeInTheDocument()
  })

  it('shows while it is working', () => {
    mockApi({ 'GET /api/events/:id/plan': () => new Promise(() => {}) })
    renderApp(<RoutePage />, { route: explicit })

    expect(screen.getByLabelText('Finding the best route')).toBeInTheDocument()
  })
})

describe('Route: the centre button, with no event given', () => {
  const upcoming = (id: string, title: string, start: string) => makeEvent({ eventId: id, title, start, state: 'upcoming' })

  it('goes to the next event that has not started, skipping the ones that are over or under way', async () => {
    const { sent } = mockApi({
      'GET /api/today': makeDay([
        makeEvent({ eventId: 'old', state: 'over' }),
        makeEvent({ eventId: 'now', state: 'inProgress' }),
        upcoming('e2', 'Dentist', '2026-12-08T14:00:00+01:00'),
        upcoming('e3', 'Dinner', '2026-12-08T19:00:00+01:00'),
      ]),
      'GET /api/events/:id/plan': planDto({ eventId: 'e2', eventTitle: 'Dentist' }),
    })
    renderApp(<RoutePage />, { route: '/route' })

    expect(await screen.findByText(/Dentist · 10:15/)).toBeInTheDocument()
    expect(sent('GET', '/api/events/')).toHaveLength(1)
    expect(sent('GET', '/api/events/e2/plan')[0].query.get('at')).toBe('2026-12-08T14:00:00+01:00')
    expect(sent('GET', '/api/days/')).toHaveLength(0) // today had one, so tomorrow was never looked at
  })

  it("looks at tomorrow when nothing is left today", async () => {
    const { sent } = mockApi({
      'GET /api/today': makeDay([makeEvent({ state: 'over' })]),
      'GET /api/days/:date': { ...makeDay([upcoming('e9', 'Lab', '2026-12-09T08:00:00+01:00')]), date: '2026-12-09' },
      'GET /api/events/:id/plan': planDto({ eventId: 'e9', eventTitle: 'Lab' }),
    })
    renderApp(<RoutePage />, { route: '/route' })

    await screen.findByLabelText('When to leave')
    expect(sent('GET', '/api/days/')[0].path).toBe('/api/days/2026-12-09')
    expect(sent('GET', '/api/events/e9/plan')).toHaveLength(1)
  })

  it('says so when there is nothing today or tomorrow, and offers the calendar', async () => {
    mockApi({ 'GET /api/today': makeDay([]), 'GET /api/days/:date': { ...makeDay([]), date: '2026-12-09' } })
    renderApp(<RoutePage />, { route: '/route' })

    expect(await screen.findByText('Nothing coming up')).toBeInTheDocument()
    expect(screen.getByRole('link', { name: 'Open calendar' })).toHaveAttribute('href', '/calendar')
  })

  it('says so when the events could not be loaded, and tries again', async () => {
    let calls = 0
    mockApi({
      'GET /api/today': () => (++calls === 1 ? problem(500, 'Server error', 'The database is down.') : makeDay([])),
      'GET /api/days/:date': { ...makeDay([]), date: '2026-12-09' },
    })
    renderApp(<RoutePage />, { route: '/route' })

    expect(await screen.findByText('The database is down.')).toBeInTheDocument()
    await userEvent.click(screen.getByRole('button', { name: 'Try again' }))

    expect(await screen.findByText('Nothing coming up')).toBeInTheDocument()
  })
})
