import { RefreshCw, Wifi, WifiOff } from 'lucide-react'
import { useHealth } from '../api/health'
import { Button } from './ui/Button'
import { Card } from './ui/Card'
import { StatusPill } from './ui/StatusPill'

/** Says whether the app can reach the server: the first thing to look at when something seems empty. */
/** @param hideWhenConnected Show the card only when there is something to report (the Today screen), not as a status line (Settings). */
export function ConnectionCard({ hideWhenConnected = false }: { hideWhenConnected?: boolean }) {
  const { data: connected, isPending, isFetching, refetch } = useHealth()
  if (hideWhenConnected && (connected || isPending)) return null

  return (
    <Card role="status" aria-live="polite" className="flex items-center gap-4">
      <span
        className={
          connected
            ? 'grid size-12 shrink-0 place-items-center rounded-full bg-sage-soft text-sage'
            : 'grid size-12 shrink-0 place-items-center rounded-full bg-sand text-muted'
        }
      >
        {connected === false ? <WifiOff aria-hidden className="size-6" /> : <Wifi aria-hidden className="size-6" />}
      </span>

      <div className="min-w-0 flex-1">
        <p className="font-extrabold">Server</p>
        {isPending ? (
          <StatusPill tone="neutral">Checking…</StatusPill>
        ) : connected ? (
          <StatusPill tone="ok">Connected</StatusPill>
        ) : (
          <>
            <StatusPill tone="late">Not reachable</StatusPill>
            <p className="mt-1 text-sm text-muted">Is the API running? Reminders keep working without this screen.</p>
          </>
        )}
      </div>

      {connected === false && (
        <Button variant="soft" className="min-h-11 shrink-0 px-4" disabled={isFetching} onClick={() => void refetch()}>
          <RefreshCw aria-hidden className="size-4" />
          Retry
        </Button>
      )}
    </Card>
  )
}
