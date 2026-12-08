import { MessageCircle } from 'lucide-react'
import { useState } from 'react'
import { ApiError } from '../api/client'
import { useIssueLinkCode, useTelegramStatus, useUnlinkTelegram, type LinkCode } from '../api/telegram'
import { formatDay, formatTime } from '../lib/time'
import { Sheet } from './Sheet'
import { Button } from './ui/Button'
import { ButtonAnchor } from './ui/ButtonAnchor'
import { Card } from './ui/Card'
import { StatusPill } from './ui/StatusPill'

/**
 * Reminders arrive through a Telegram bot. This links the chat: a code is issued, the user opens the bot (one tap with the link,
 * or by sending the code) and the card notices when it worked.
 * @param pollMs How often to check while waiting for the link to complete; for tests.
 */
export function TelegramCard({ pollMs = 3000 }: { pollMs?: number }) {
  const [code, setCode] = useState<LinkCode | null>(null)
  const [error, setError] = useState<string | null>(null)
  const [unlinking, setUnlinking] = useState(false)

  const status = useTelegramStatus(code ? pollMs : 0)
  const issue = useIssueLinkCode()
  const unlink = useUnlinkTelegram()
  const data = status.data

  async function link() {
    setError(null)
    try {
      setCode(await issue.mutateAsync())
    } catch (e) {
      setError(e instanceof ApiError ? e.message : 'Something went wrong. Try again.')
    }
  }

  async function confirmUnlink() {
    setError(null)
    try {
      await unlink.mutateAsync()
      setCode(null)
      setUnlinking(false)
    } catch (e) {
      setError(e instanceof ApiError ? e.message : 'Something went wrong. Try again.')
    }
  }

  return (
    <Card className="flex flex-col gap-3">
      <div className="flex items-center gap-3">
        <span className="grid size-12 shrink-0 place-items-center rounded-full bg-honey-soft text-honey-deep">
          <MessageCircle aria-hidden className="size-6" />
        </span>
        <div>
          <h2 className="text-lg font-extrabold">Telegram reminders</h2>
          {status.isPending && <StatusPill tone="neutral">Checking…</StatusPill>}
          {data?.linked && <StatusPill tone="ok">Linked</StatusPill>}
          {data && !data.linked && data.botConfigured && <StatusPill tone="warn">Not linked</StatusPill>}
          {data && !data.botConfigured && <StatusPill tone="neutral">Not set up</StatusPill>}
        </div>
      </div>

      {status.error && <p className="text-muted">Could not check the link. Is the server reachable?</p>}

      {data && !data.botConfigured && (
        <p className="text-muted">
          Reminders go through a Telegram bot, and the server has no bot token yet. Create a bot with @BotFather and set <code>Telegram:BotToken</code> on the server.
        </p>
      )}

      {data?.linked && (
        <>
          <p className="text-muted">
            {data.linkedAt
              ? `Linked on ${formatDay(new Date(data.linkedAt))} at ${formatTime(data.linkedAt)}. `
              : ''}
            Reminders and the bot's commands (/today, /next, /alerts, /here) work in that chat.
          </p>
          <Button variant="ghost" className="-ml-4 self-start" onClick={() => setUnlinking(true)}>
            Unlink
          </Button>
        </>
      )}

      {data?.botConfigured && !data.linked && !code && (
        <>
          <p className="text-muted">Link your Telegram chat to get leave-time reminders there.</p>
          <Button variant="honey" disabled={issue.isPending} onClick={() => void link()}>
            {issue.isPending ? 'Getting a code…' : 'Link Telegram'}
          </Button>
        </>
      )}

      {data?.botConfigured && !data.linked && code && (
        <div className="flex flex-col gap-3">
          {code.deepLink ? (
            <>
              <p className="text-muted">Open Telegram and press Start:</p>
              <ButtonAnchor variant="honey" href={code.deepLink}>
                Open Telegram
              </ButtonAnchor>
              <p className="text-sm text-muted">Or send the bot this message yourself:</p>
            </>
          ) : (
            <p className="text-muted">Send your bot this message in Telegram:</p>
          )}
          <p className="rounded-2xl bg-sand p-3 text-center font-mono text-xl font-extrabold tracking-wider select-all">{code.sendToBot}</p>
          <p className="text-sm text-muted" role="status">
            Waiting for you… the code works until {formatTime(code.expiresAt)}.
          </p>
          <Button variant="ghost" className="-ml-4 self-start" disabled={issue.isPending} onClick={() => void link()}>
            Get a new code
          </Button>
        </div>
      )}

      {error && (
        <p role="alert" className="rounded-2xl bg-brick-soft p-3 font-bold text-brick">
          {error}
        </p>
      )}

      <Sheet open={unlinking} onClose={() => setUnlinking(false)} title="Unlink Telegram?">
        <div className="flex flex-col gap-3">
          <p className="text-muted">You will stop getting reminders until you link again.</p>
          <Button variant="danger" disabled={unlink.isPending} onClick={() => void confirmUnlink()}>
            {unlink.isPending ? 'Unlinking…' : 'Unlink'}
          </Button>
          <Button variant="ghost" onClick={() => setUnlinking(false)}>
            Cancel
          </Button>
        </div>
      </Sheet>
    </Card>
  )
}
