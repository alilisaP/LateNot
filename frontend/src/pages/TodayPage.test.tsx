import { screen, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { afterEach, beforeEach, vi } from 'vitest'
import { TodayPage } from './TodayPage'
import { stubApi } from '../test/api'
import { makeDay, makeEvent, makePlan, NOW } from '../test/fixtures'
import { renderApp } from '../test/render'

// Only the clock is faked (08:52 in Warsaw): timers and promises stay real, so loading behaves as it does in the app.
beforeEach(() => {
  vi.useFakeTimers({ toFake: ['Date'] })
  vi.setSystemTime(new Date(NOW))
})
afterEach(() => {
  vi.useRealTimers()
  vi.unstubAllGlobals()
})

const render = () => renderApp(<TodayPage />)

describe('Today: the next event', () => {
  it('shows when to leave, with the event, the journey and a button to the route', async () => {
    stubApi({ today: makeDay() })
    render()

    const card = await screen.findByLabelText('Next up')
    expect(within(card).getByText(/Next up · Leave in 23 min/)).toBeInTheDocument()
    expect(within(card).getByText('09:15')).toBeInTheDocument()                       // the leave time, large
    expect(within(card).getByText('Lecture')).toBeInTheDocument()
    expect(within(card).getByText('at PJATK · starts 10:15')).toBeInTheDocument()
    expect(within(card).getByText('Tram 17 · arrive 09:55')).toBeInTheDocument()
    expect(within(card).getByText('On time')).toBeInTheDocument()
    expect(within(card).getByRole('link', { name: 'Show route' })).toHaveAttribute(
      'href', '/route?event=e1&at=2026-12-08T10%3A15%3A00%2B01%3A00')
  })

  it('shows several rides in order, and a walk for a journey on foot', async () => {
    const rides = [
      { mode: 'Tram', line: '17', from: 'A', departs: '2026-12-08T09:20:00+01:00', delayMinutes: 0 },
      { mode: 'Bus', line: '181', from: 'B', departs: '2026-12-08T09:40:00+01:00', delayMinutes: 0 },
    ]
    stubApi({ today: makeDay([makeEvent({ plan: makePlan({ rides }) })]) })
    const { unmount } = render()
    expect(await screen.findByText('Tram 17 → Bus 181 · arrive 09:55')).toBeInTheDocument()
    unmount()

    stubApi({ today: makeDay([makeEvent({ plan: makePlan({ rides: [], walkMinutes: 25 }) })]) })
    render()
    expect(await screen.findByText('Walk 25 min')).toBeInTheDocument()
  })

  it('says leave now once the time has come, and counts hours for far-off departures', async () => {
    stubApi({ today: makeDay([makeEvent({ plan: makePlan({ leaveAt: '2026-12-08T08:52:00+01:00' }) })]) })
    const { unmount } = render()
    expect(await screen.findByText(/Next up · Leave now/)).toBeInTheDocument()
    unmount()

    stubApi({ today: makeDay([makeEvent({ plan: makePlan({ leaveAt: '2026-12-08T11:00:00+01:00' }) })]) })
    render()
    expect(await screen.findByText(/Next up · Leave in 2 h 8 min/)).toBeInTheDocument()
  })

  it('shows a delay in the pill and the notices on the line', async () => {
    const plan = makePlan({
      status: 'delayed', delayMinutes: 6,
      alerts: [{ id: 'a1', header: 'Objazd', lines: ['17'] }, { id: 'a2', header: 'Remont', lines: ['17'] }],
    })
    stubApi({ today: makeDay([makeEvent({ plan })]) })
    render()

    const card = await screen.findByLabelText('Next up')
    expect(within(card).getByText('+6 min')).toBeInTheDocument()
    expect(within(card).getByText('2 notices')).toBeInTheDocument()
  })

  it('says how late when every journey is late', async () => {
    stubApi({ today: makeDay([makeEvent({ plan: makePlan({ status: 'late', lateByMinutes: 7 }) })]) })
    render()

    expect(await screen.findByText('7 min late')).toBeInTheDocument()
  })

  it('shows the event without a route button when nothing arrives in time', async () => {
    stubApi({ today: makeDay([makeEvent({ plan: makePlan({ status: 'noRoute', leaveAt: null, arriveBy: null, arrivesAt: null, rides: [] }) })]) })
    render()

    const card = await screen.findByLabelText('Next up')
    expect(within(card).getByText(/Next up · Starts in 1 h 23 min/)).toBeInTheDocument()
    expect(within(card).getByText('10:15')).toBeInTheDocument()
    expect(within(card).getByText('No route in time')).toBeInTheDocument()
    expect(within(card).queryByRole('link', { name: 'Show route' })).not.toBeInTheDocument()
  })

  it('points to Places when there is no home to start from', async () => {
    stubApi({ today: makeDay([makeEvent({ plan: makePlan({ status: 'noOrigin', leaveAt: null, rides: [] }) })]) })
    render()

    const card = await screen.findByLabelText('Next up')
    expect(within(card).getByText('Set your home place')).toBeInTheDocument()
    expect(within(card).getByRole('link', { name: 'Set home' })).toHaveAttribute('href', '/places')
  })

  it('names the event it follows when the journey starts from there', async () => {
    const chain = { previousTitle: 'Gym', previousEndsAt: '2026-12-08T09:00:00+01:00', stayPut: false }
    stubApi({ today: makeDay([makeEvent({ plan: makePlan({ originName: 'Gym', chain }) })]) })
    render()

    expect(await screen.findByText('From Gym, after Gym')).toBeInTheDocument()
  })

  it('says there is nowhere to travel straight after an event at the same place', async () => {
    const chain = { previousTitle: 'Lecture 1', previousEndsAt: '2026-12-08T09:45:00+01:00', stayPut: true }
    stubApi({ today: makeDay([makeEvent({ plan: makePlan({ status: 'stayPut', leaveAt: null, rides: [], chain }) })]) })
    render()

    expect(await screen.findByText('Already there')).toBeInTheDocument()
  })
})

describe('Today: the rest of the day', () => {
  const day = makeDay([
    makeEvent({ eventId: 'old', title: 'Breakfast', start: '2026-12-08T07:00:00+01:00', end: '2026-12-08T07:30:00+01:00', state: 'over', plan: null }),
    makeEvent({ eventId: 'now', title: 'Workshop', start: '2026-12-08T08:00:00+01:00', end: '2026-12-08T10:00:00+01:00', state: 'inProgress', plan: null }),
    makeEvent({ eventId: 'next', title: 'Lecture' }),
    makeEvent({
      eventId: 'gym', title: 'Gym', start: '2026-12-08T18:00:00+01:00', place: { id: 'p2', name: 'Fit Club' },
      plan: makePlan({ leaveAt: '2026-12-08T17:25:00+01:00', rides: [{ mode: 'Bus', line: '181', from: 'X', departs: '2026-12-08T17:35:00+01:00', delayMinutes: 0 }] }),
    }),
  ])

  it('puts the first upcoming event on the big card and the others under "Later today"', async () => {
    stubApi({ today: day })
    render()

    const card = await screen.findByLabelText('Next up')
    expect(within(card).getByText('Lecture')).toBeInTheDocument()

    const later = screen.getByRole('heading', { name: 'Later today' }).closest('section')!
    expect(within(later).getByText('18:00 Gym')).toBeInTheDocument()
    expect(within(later).getByText('leave 17:25 · Bus 181 · Fit Club')).toBeInTheDocument()
    expect(within(later).queryByText(/Lecture/)).not.toBeInTheDocument()
  })

  it('lists what is happening now', async () => {
    stubApi({ today: day })
    render()

    const now = (await screen.findByRole('heading', { name: 'Happening now' })).closest('section')!
    expect(within(now).getByText('08:00 Workshop')).toBeInTheDocument()
    expect(within(now).getByText('Now')).toBeInTheDocument()
  })

  it('keeps finished events out of the way, one tap away', async () => {
    stubApi({ today: day })
    render()

    const summary = await screen.findByText('Earlier today (1)')
    const details = summary.closest('details')!
    expect(details).not.toHaveAttribute('open')
    expect(within(details).getByText('07:00 Breakfast')).not.toBeVisible()

    await userEvent.click(summary)

    expect(details).toHaveAttribute('open')
    expect(within(details).getByText('07:00 Breakfast')).toBeVisible()
    expect(within(details).getByText('Done')).toBeInTheDocument()
  })

  it('says everything is done when only finished events are left', async () => {
    stubApi({ today: makeDay([makeEvent({ state: 'over', plan: null })]) })
    render()

    expect(await screen.findByText("That's everything for today")).toBeInTheDocument()
    expect(screen.queryByLabelText('Next up')).not.toBeInTheDocument()
  })

  it('invites you to add something on an empty day', async () => {
    stubApi({ today: makeDay([]) })
    render()

    expect(await screen.findByText('Nothing planned today')).toBeInTheDocument()
    expect(screen.getByRole('link', { name: /Open calendar/ })).toHaveAttribute('href', '/calendar')
  })

  it('gives two events at the same time their own rows', async () => {
    const twins = makeDay([makeEvent({ eventId: 'a', title: 'Next' }), makeEvent({ eventId: 'b', title: 'Same time' }), makeEvent({ eventId: 'c', title: 'Same time' })])
    stubApi({ today: twins })
    render()

    expect(await screen.findAllByText('10:15 Same time')).toHaveLength(2)
  })
})

describe('Today: loading, errors and refreshing', () => {
  it('shows a placeholder while the day loads', async () => {
    stubApi({ today: makeDay() })
    render()

    expect(screen.getByLabelText('Loading your day')).toHaveAttribute('aria-busy', 'true')
    expect(await screen.findByLabelText('Next up')).toBeInTheDocument()
    expect(screen.queryByLabelText('Loading your day')).not.toBeInTheDocument()
  })

  it('shows why the day could not be loaded, and tries again on request', async () => {
    stubApi({ today: null })
    render()

    expect(await screen.findByText("Couldn't load your day")).toBeInTheDocument()
    expect(screen.getByText('The database is down.')).toBeInTheDocument()

    stubApi({ today: makeDay() })
    await userEvent.click(screen.getByRole('button', { name: 'Try again' }))

    expect(await screen.findByLabelText('Next up')).toBeInTheDocument()
    expect(screen.queryByText("Couldn't load your day")).not.toBeInTheDocument()
  })

  it('speaks up about an unreachable server, but stays quiet when connected', async () => {
    stubApi({ today: makeDay(), health: true })
    const { unmount } = render()
    await screen.findByLabelText('Next up')
    expect(screen.queryByText('Server')).not.toBeInTheDocument()
    unmount()

    stubApi({ today: makeDay(), health: false })
    render()
    expect(await screen.findByText('Not reachable')).toBeInTheDocument()
  })

  it('refreshes on request', async () => {
    const { calls } = stubApi({ today: makeDay() })
    render()
    await screen.findByLabelText('Next up')
    const before = calls.filter((c) => c === '/api/today').length

    await userEvent.click(screen.getByRole('button', { name: 'Refresh' }))

    await vi.waitFor(() => expect(calls.filter((c) => c === '/api/today').length).toBe(before + 1))
  })

  it('greets by the time of day', async () => {
    stubApi({ today: makeDay([]) })
    render()

    expect(screen.getByRole('heading', { level: 1, name: 'Good morning' })).toBeInTheDocument()
    expect(screen.getByText('Tuesday, 8 December')).toBeInTheDocument()
  })
})
