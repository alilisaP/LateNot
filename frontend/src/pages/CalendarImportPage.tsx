import { CalendarSync, ChevronLeft, TriangleAlert } from 'lucide-react'
import { useState, type FormEvent } from 'react'
import { ApiError } from '../api/client'
import { useCalendars, useLinkCalendar, useSyncCalendar, useUnlinkCalendar, type CalendarDto } from '../api/calendars'
import { EmptyState } from '../components/EmptyState'
import { PageHeader } from '../components/PageHeader'
import { Sheet } from '../components/Sheet'
import { Button } from '../components/ui/Button'
import { Card } from '../components/ui/Card'
import { TextField } from '../components/ui/Field'
import { IconLink } from '../components/ui/IconLink'
import { StatusPill } from '../components/ui/StatusPill'
import { reportLines } from '../lib/syncReport'
import { agoText } from '../lib/time'
import { useNow } from '../lib/useNow'

function Unresolved({ locations, pending }: { locations: string[]; pending: number }) {
  if (locations.length === 0 && pending === 0) return null
  return (
    <div className="flex flex-col gap-2">
      {locations.length > 0 && (
        <details>
          <summary className="flex min-h-11 cursor-pointer items-center gap-2 font-extrabold text-sun">
            <TriangleAlert aria-hidden className="size-5" />
            {locations.length} {locations.length === 1 ? 'place' : 'places'} not found on the map
          </summary>
          <p className="mb-2 text-sm text-muted">
            Their events were not added. Fix the location in the calendar, or add a place with exactly this name.
          </p>
          <ul className="list-inside list-disc text-sm">
            {locations.map((l) => (
              <li key={l}>{l}</li>
            ))}
          </ul>
        </details>
      )}
      {pending > 0 && <p className="text-sm text-muted">{pending} more places are still being looked up; they are added automatically.</p>}
    </div>
  )
}

function Linked({ calendar }: { calendar: CalendarDto }) {
  const report = calendar.report
  return (
    <Card tone="sand" role="status" className="flex flex-col gap-2">
      <h2 className="text-lg font-extrabold">Linked “{calendar.name}”</h2>
      {report && reportLines(report).length > 0 ? (
        <ul className="list-inside list-disc">
          {reportLines(report).map((l) => (
            <li key={l}>{l}</li>
          ))}
        </ul>
      ) : (
        <p>Nothing to add yet: it has no upcoming events with a location.</p>
      )}
      <Unresolved locations={calendar.unresolvedLocations} pending={calendar.pendingLocations} />
    </Card>
  )
}

function CalendarCard({ calendar, now }: { calendar: CalendarDto; now: Date }) {
  const sync = useSyncCalendar()
  const unlink = useUnlinkCalendar()
  const [confirming, setConfirming] = useState(false)
  const [error, setError] = useState<string | null>(null)

  async function run(action: () => Promise<unknown>) {
    setError(null)
    try {
      await action()
      setConfirming(false)
    } catch (e) {
      setError(e instanceof ApiError ? e.message : 'Something went wrong. Try again.')
    }
  }

  return (
    <Card className="flex flex-col gap-3">
      <div>
        <h3 className="text-lg font-extrabold">{calendar.name}</h3>
        <p className="text-sm text-muted">
          {calendar.source} · {calendar.eventCount} {calendar.eventCount === 1 ? 'event' : 'events'} ·{' '}
          {calendar.lastSyncedAt ? `synced ${agoText(new Date(calendar.lastSyncedAt), now)}` : 'not synced yet'}
        </p>
      </div>

      {calendar.lastError && <StatusPill tone="late">Last sync failed: {calendar.lastError}</StatusPill>}
      <Unresolved locations={calendar.unresolvedLocations} pending={calendar.pendingLocations} />

      {error && (
        <p role="alert" className="rounded-2xl bg-brick-soft p-3 font-bold text-brick">
          {error}
        </p>
      )}

      <div className="grid grid-cols-2 gap-2">
        <Button variant="soft" disabled={sync.isPending} onClick={() => void run(() => sync.mutateAsync(calendar.id))}>
          {sync.isPending ? 'Syncing…' : 'Sync now'}
        </Button>
        <Button variant="ghost" onClick={() => setConfirming(true)}>
          Unlink
        </Button>
      </div>

      <Sheet open={confirming} onClose={() => setConfirming(false)} title={`Unlink “${calendar.name}”?`}>
        <div className="flex flex-col gap-3">
          <p className="text-muted">What should happen to the {calendar.eventCount} events that came from it?</p>
          <Button variant="soft" disabled={unlink.isPending} onClick={() => void run(() => unlink.mutateAsync({ id: calendar.id, keepEvents: true }))}>
            Keep them as normal events
          </Button>
          <Button variant="danger" disabled={unlink.isPending} onClick={() => void run(() => unlink.mutateAsync({ id: calendar.id, keepEvents: false }))}>
            Delete them
          </Button>
          <Button variant="ghost" onClick={() => setConfirming(false)}>
            Cancel
          </Button>
        </div>
      </Sheet>
    </Card>
  )
}

export function CalendarImportPage() {
  const now = useNow(30_000)
  const { data: calendars, isPending } = useCalendars()
  const link = useLinkCalendar()
  const [name, setName] = useState('')
  const [url, setUrl] = useState('')
  const [tried, setTried] = useState(false)
  const [linked, setLinked] = useState<CalendarDto | null>(null)
  const [error, setError] = useState<string | null>(null)

  const nameError = tried && !name.trim() ? 'Give the calendar a name.' : undefined
  const urlError = tried && !url.trim() ? 'Paste the calendar address.' : undefined

  async function submit(e: FormEvent) {
    e.preventDefault()
    setTried(true)
    setError(null)
    setLinked(null)
    if (!name.trim() || !url.trim()) return
    try {
      const calendar = await link.mutateAsync({ name: name.trim(), url: url.trim() })
      setLinked(calendar)
      setName('')
      setUrl('')
      setTried(false)
    } catch (err) {
      setError(err instanceof ApiError ? err.message : 'Something went wrong. Try again.')
    }
  }

  return (
    <>
      <PageHeader
        title="Import"
        subtitle="Link a calendar"
        actions={
          <IconLink label="Back to the calendar" to="/calendar">
            <ChevronLeft aria-hidden className="size-5" />
          </IconLink>
        }
      />

      <div className="flex flex-col gap-5">
        <Card>
          <form onSubmit={(e) => void submit(e)} noValidate className="flex flex-col gap-4">
            <p className="text-muted">
              Paste the calendar's private iCalendar address. Events with a location are added to your schedule and kept up to date.
            </p>
            <details>
              <summary className="min-h-11 cursor-pointer py-2 font-extrabold text-terracotta">Where do I find the address?</summary>
              <ul className="list-inside list-disc space-y-1 text-sm text-muted">
                <li>Google Calendar: Settings, your calendar, “Secret address in iCal format”.</li>
                <li>Apple Calendar (iCloud): share the calendar publicly and copy its link.</li>
                <li>Outlook: Settings, Calendar, Shared calendars, publish a calendar and copy the ICS link.</li>
              </ul>
              <p className="mt-2 text-sm text-muted">Anyone with this address can read the calendar, so keep it private. It is stored on your server and never shown again.</p>
            </details>

            <TextField label="Name" value={name} onChange={(e) => setName(e.target.value)} error={nameError} placeholder="e.g. School" autoComplete="off" disabled={link.isPending} />
            <TextField
              label="Calendar address"
              type="url"
              inputMode="url"
              value={url}
              onChange={(e) => setUrl(e.target.value)}
              error={urlError}
              placeholder="https://…"
              autoComplete="off"
              disabled={link.isPending}
            />

            {error && (
              <p role="alert" className="rounded-2xl bg-brick-soft p-3 font-bold text-brick">
                {error}
              </p>
            )}

            <Button type="submit" disabled={link.isPending}>
              {link.isPending ? 'Linking…' : 'Link calendar'}
            </Button>
            {link.isPending && <p className="text-sm text-muted">New places are looked up one at a time, so this can take a minute.</p>}
          </form>
        </Card>

        {linked && <Linked calendar={linked} />}

        <section>
          <h2 className="mb-2 text-xl font-extrabold">Your calendars</h2>
          {isPending && <div aria-busy="true" aria-label="Loading calendars" className="h-24 animate-pulse rounded-card bg-sand" />}
          {calendars?.length === 0 && (
            <EmptyState icon={CalendarSync} title="No calendars linked">
              Link one above and its events appear in your schedule.
            </EmptyState>
          )}
          <div className="flex flex-col gap-3">
            {calendars?.map((c) => (
              <CalendarCard key={c.id} calendar={c} now={now} />
            ))}
          </div>
        </section>
      </div>
    </>
  )
}
