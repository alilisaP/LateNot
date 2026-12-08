import { screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { afterEach, vi } from 'vitest'
import type { LinkCode, TelegramStatus } from '../api/telegram'
import { mockApi, problem } from '../test/mockApi'
import { renderApp } from '../test/render'
import { TelegramCard } from './TelegramCard'

afterEach(() => vi.unstubAllGlobals())

const notLinked: TelegramStatus = { botConfigured: true, botUsername: 'latenot_bot', linked: false, linkedAt: null }
const linked: TelegramStatus = { botConfigured: true, botUsername: 'latenot_bot', linked: true, linkedAt: '2026-12-08T09:15:00+00:00' }
const code: LinkCode = { code: 'K7M2QX9D', expiresAt: '2026-12-08T09:25:00+00:00', sendToBot: '/start K7M2QX9D', deepLink: 'https://t.me/latenot_bot?start=K7M2QX9D' }

const show = (pollMs = 20) => renderApp(<TelegramCard pollMs={pollMs} />)

describe('TelegramCard: before linking', () => {
  it('says when the server has no bot, and offers nothing to link', async () => {
    mockApi({ 'GET /api/notifications/telegram': { botConfigured: false, botUsername: null, linked: false, linkedAt: null } })
    show()

    expect(await screen.findByText('Not set up')).toBeInTheDocument()
    expect(screen.getByText(/the server has no bot token yet/)).toBeInTheDocument()
    expect(screen.queryByRole('button', { name: 'Link Telegram' })).not.toBeInTheDocument()
  })

  it('offers to link, and says it is not linked yet', async () => {
    mockApi({ 'GET /api/notifications/telegram': notLinked })
    show()

    expect(await screen.findByText('Not linked')).toBeInTheDocument()
    expect(screen.getByRole('button', { name: 'Link Telegram' })).toBeInTheDocument()
  })

  it('shows what is happening while it checks', () => {
    mockApi({ 'GET /api/notifications/telegram': () => new Promise(() => {}) })
    show()
    expect(screen.getByText('Checking…')).toBeInTheDocument()
  })

  it('says so when the status cannot be read', async () => {
    mockApi({ 'GET /api/notifications/telegram': problem(500, 'Server error') })
    show()
    expect(await screen.findByText(/Could not check the link/)).toBeInTheDocument()
  })
})

describe('TelegramCard: linking', () => {
  it('opens the bot with one tap, and shows the code as a fallback', async () => {
    const { sent } = mockApi({ 'GET /api/notifications/telegram': notLinked, 'POST /api/notifications/telegram/link': code })
    show()

    await userEvent.click(await screen.findByRole('button', { name: 'Link Telegram' }))

    const open = await screen.findByRole('link', { name: 'Open Telegram' })
    expect(open).toHaveAttribute('href', 'https://t.me/latenot_bot?start=K7M2QX9D')
    expect(open).toHaveAttribute('target', '_blank')
    expect(open).toHaveAttribute('rel', expect.stringContaining('noopener'))
    expect(screen.getByText('/start K7M2QX9D')).toBeInTheDocument()
    expect(screen.getByText(/the code works until 10:25/)).toBeInTheDocument()
    expect(sent('POST', '/api/notifications/telegram/link')).toHaveLength(1)
  })

  it('gives only the message to send when the bot\'s name is not known', async () => {
    mockApi({ 'GET /api/notifications/telegram': notLinked, 'POST /api/notifications/telegram/link': { ...code, deepLink: null } })
    show()

    await userEvent.click(await screen.findByRole('button', { name: 'Link Telegram' }))

    expect(await screen.findByText('/start K7M2QX9D')).toBeInTheDocument()
    expect(screen.queryByRole('link', { name: 'Open Telegram' })).not.toBeInTheDocument()
    expect(screen.getByText('Send your bot this message in Telegram:')).toBeInTheDocument()
  })

  it('notices by itself when the link has been completed', async () => {
    let completed = false
    mockApi({
      'GET /api/notifications/telegram': () => (completed ? linked : notLinked),
      'POST /api/notifications/telegram/link': code,
    })
    show(20)
    await userEvent.click(await screen.findByRole('button', { name: 'Link Telegram' }))
    await screen.findByText(/Waiting for you/)

    completed = true // the user pressed Start in Telegram

    expect(await screen.findByText('Linked')).toBeInTheDocument()
    expect(screen.queryByText(/Waiting for you/)).not.toBeInTheDocument()
    expect(screen.getByText(/Linked on Tuesday, 8 December at 10:15/)).toBeInTheDocument()
  })

  it('asks again when the code is lost, issuing a new one', async () => {
    const { sent } = mockApi({ 'GET /api/notifications/telegram': notLinked, 'POST /api/notifications/telegram/link': code })
    show()
    await userEvent.click(await screen.findByRole('button', { name: 'Link Telegram' }))

    await userEvent.click(await screen.findByRole('button', { name: 'Get a new code' }))

    await waitFor(() => expect(sent('POST', '/api/notifications/telegram/link')).toHaveLength(2))
  })

  it('shows why linking failed', async () => {
    mockApi({ 'GET /api/notifications/telegram': notLinked, 'POST /api/notifications/telegram/link': problem(500, 'Server error', 'The database is down.') })
    show()

    await userEvent.click(await screen.findByRole('button', { name: 'Link Telegram' }))

    expect(await screen.findByRole('alert')).toHaveTextContent('The database is down.')
    expect(screen.getByRole('button', { name: 'Link Telegram' })).toBeInTheDocument()
  })

  it('does not keep asking while no code is out', async () => {
    const { sent } = mockApi({ 'GET /api/notifications/telegram': notLinked })
    show(20)
    await screen.findByText('Not linked')

    await new Promise((r) => setTimeout(r, 120))

    expect(sent('GET', '/api/notifications/telegram')).toHaveLength(1)
  })
})

describe('TelegramCard: when linked', () => {
  it('says since when, and what it is for', async () => {
    mockApi({ 'GET /api/notifications/telegram': linked })
    show()

    expect(await screen.findByText('Linked')).toBeInTheDocument()
    expect(screen.getByText(/Linked on Tuesday, 8 December at 10:15/)).toBeInTheDocument()
    expect(screen.queryByRole('button', { name: 'Link Telegram' })).not.toBeInTheDocument()
  })

  it('asks before unlinking, and then the card goes back to not linked', async () => {
    let isLinked = true
    const { sent } = mockApi({
      'GET /api/notifications/telegram': () => (isLinked ? linked : notLinked),
      'DELETE /api/notifications/telegram': () => {
        isLinked = false
        return undefined
      },
    })
    show()
    await userEvent.click(await screen.findByRole('button', { name: 'Unlink' }))
    const sheet = screen.getByRole('dialog', { name: 'Unlink Telegram?' })
    expect(within(sheet).getByText(/stop getting reminders/)).toBeInTheDocument()
    expect(sent('DELETE', '/api/notifications/telegram')).toHaveLength(0) // not yet

    await userEvent.click(within(sheet).getByRole('button', { name: 'Unlink' }))

    expect(await screen.findByText('Not linked')).toBeInTheDocument()
    expect(sent('DELETE', '/api/notifications/telegram')).toHaveLength(1)
  })

  it('can be called off', async () => {
    const { sent } = mockApi({ 'GET /api/notifications/telegram': linked })
    show()
    await userEvent.click(await screen.findByRole('button', { name: 'Unlink' }))

    await userEvent.click(within(screen.getByRole('dialog', { name: 'Unlink Telegram?' })).getByRole('button', { name: 'Cancel' }))

    expect(screen.queryByRole('dialog', { name: 'Unlink Telegram?' })).not.toBeInTheDocument()
    expect(sent('DELETE', '/api/notifications/telegram')).toHaveLength(0)
  })
})
