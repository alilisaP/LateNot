import { screen } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { afterEach, vi } from 'vitest'
import { stubApi } from '../test/api'
import { renderApp } from '../test/render'
import { ConnectionCard } from './ConnectionCard'

afterEach(() => vi.unstubAllGlobals())

describe('ConnectionCard', () => {
  it('says connected when the health check answers', async () => {
    stubApi({ health: true })
    renderApp(<ConnectionCard />)

    expect(await screen.findByText('Connected')).toBeInTheDocument()
    expect(screen.queryByRole('button', { name: /retry/i })).not.toBeInTheDocument()
  })

  it('says not reachable, with a retry that asks again', async () => {
    stubApi({ health: false })
    renderApp(<ConnectionCard />)

    expect(await screen.findByText('Not reachable')).toBeInTheDocument()

    stubApi({ health: true })
    await userEvent.click(screen.getByRole('button', { name: /retry/i }))

    expect(await screen.findByText('Connected')).toBeInTheDocument()
  })

  it('says checking until the first answer', () => {
    stubApi({ health: 'hang' })
    renderApp(<ConnectionCard />)

    expect(screen.getByText('Checking…')).toBeInTheDocument()
  })

  it('can stay out of the way while everything is fine', async () => {
    stubApi({ health: true })
    const { container } = renderApp(<ConnectionCard hideWhenConnected />)

    // nothing while checking, and nothing once connected
    expect(container).toBeEmptyDOMElement()
    await vi.waitFor(() => expect(globalThis.fetch).toHaveBeenCalled())
    await new Promise((r) => setTimeout(r, 20))
    expect(container).toBeEmptyDOMElement()
  })

  it('still speaks up about a problem when asked to stay quiet', async () => {
    stubApi({ health: false })
    renderApp(<ConnectionCard hideWhenConnected />)

    expect(await screen.findByText('Not reachable')).toBeInTheDocument()
  })
})
