import { screen } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { afterEach, vi } from 'vitest'
import App from './App'
import { stubApi } from './test/api'
import { renderApp } from './test/render'

const stubHealth = (ok: boolean) => stubApi({ health: ok })

afterEach(() => vi.unstubAllGlobals())

describe('navigation', () => {
  it('opens on Today with a greeting and the date', async () => {
    stubHealth(true)
    renderApp(<App />)

    expect(await screen.findByRole('heading', { level: 1, name: /Good (night|morning|afternoon|evening)/ })).toBeInTheDocument()
    expect(screen.getByText(/^\w+, \d{1,2} \w+$/)).toBeInTheDocument()
  })

  it.each([
    ['Calendar', 'Calendar'],
    ['Places', 'Places'],
    ['Settings', 'Settings'],
  ])('the %s tab opens its screen', async (tab, heading) => {
    stubHealth(true)
    renderApp(<App />)

    await userEvent.click(screen.getByRole('link', { name: tab }))

    expect(screen.getByRole('heading', { level: 1, name: heading })).toBeInTheDocument()
  })

  it('keeps the Calendar tab marked on the import screen, which belongs to it', () => {
    stubHealth(true)
    renderApp(<App />, { route: '/calendar/import' })

    expect(screen.getByRole('heading', { level: 1, name: 'Import' })).toBeInTheDocument()
    expect(screen.getByRole('link', { name: 'Calendar' })).toHaveAttribute('aria-current', 'page')
  })

  it('the centre button opens the route screen', async () => {
    stubHealth(true)
    renderApp(<App />)

    await userEvent.click(screen.getByRole('link', { name: /take me there/i }))

    expect(screen.getByRole('heading', { level: 1, name: 'Take me there' })).toBeInTheDocument()
  })

  it('marks the current tab, and only it', async () => {
    stubHealth(true)
    renderApp(<App />, { route: '/calendar' })

    expect(screen.getByRole('link', { name: 'Calendar' })).toHaveAttribute('aria-current', 'page')
    expect(screen.getByRole('link', { name: 'Today' })).not.toHaveAttribute('aria-current')
    expect(screen.getByRole('link', { name: 'Places' })).not.toHaveAttribute('aria-current')
  })

  it('shows a way back from an unknown address', () => {
    stubHealth(true)
    renderApp(<App />, { route: '/nowhere' })

    expect(screen.getByRole('heading', { level: 1, name: 'Not found' })).toBeInTheDocument()
    expect(screen.getByRole('link', { name: 'Back to Today' })).toHaveAttribute('href', '/')
  })

  it('keeps the tab bar on every screen', () => {
    stubHealth(true)
    renderApp(<App />, { route: '/settings' })

    expect(screen.getByRole('navigation', { name: 'Main' })).toBeInTheDocument()
    expect(screen.getAllByRole('link')).toHaveLength(5) // four tabs and the centre button
  })
})
