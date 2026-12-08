import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { apiFetch } from './client'

export type TelegramStatus = {
  /** False when the server has no bot token: nothing can be linked or sent. */
  botConfigured: boolean
  botUsername: string | null
  linked: boolean
  linkedAt: string | null
}

export type LinkCode = {
  code: string
  expiresAt: string
  sendToBot: string
  /** Opens the bot in Telegram with the code filled in; null when the bot's name is not known. */
  deepLink: string | null
}

const statusKey = ['telegram'] as const

/** @param pollMs While waiting for the user to press Start in Telegram, ask again this often; 0 = do not poll. */
export function useTelegramStatus(pollMs = 0) {
  return useQuery({
    queryKey: statusKey,
    queryFn: () => apiFetch<TelegramStatus>('/notifications/telegram'),
    refetchInterval: pollMs > 0 ? pollMs : false,
  })
}

export function useIssueLinkCode() {
  return useMutation({ mutationFn: () => apiFetch<LinkCode>('/notifications/telegram/link', { method: 'POST' }) })
}

export function useUnlinkTelegram() {
  const client = useQueryClient()
  return useMutation({
    mutationFn: () => apiFetch<void>('/notifications/telegram', { method: 'DELETE' }),
    onSuccess: () => client.invalidateQueries({ queryKey: statusKey }),
  })
}
