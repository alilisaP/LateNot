import { ChevronRight, House, MapPin, Plus } from 'lucide-react'
import { useMemo, useState } from 'react'
import { useCalendars, useSyncCalendar } from '../api/calendars'
import { ApiError } from '../api/client'
import { usePlaces, type PlaceDto } from '../api/places'
import { useSettings } from '../api/settings'
import { EmptyState } from '../components/EmptyState'
import { PageHeader } from '../components/PageHeader'
import { PlaceFormSheet, type PlaceMode } from '../components/PlaceFormSheet'
import { Button } from '../components/ui/Button'
import { Card } from '../components/ui/Card'
import { IconButton } from '../components/ui/IconButton'
import { StatusPill } from '../components/ui/StatusPill'
import { formatCoordinates } from '../lib/coordinates'

export function PlacesPage() {
  const { data: places, error, isPending, refetch } = usePlaces()
  const { data: settings } = useSettings()
  const { data: calendars } = useCalendars()
  const sync = useSyncCalendar()
  const [mode, setMode] = useState<PlaceMode | null>(null)
  const [note, setNote] = useState<string | null>(null)

  // Locations calendars mention that could not be found on the map, once each, however many calendars have them.
  const unresolved = useMemo(() => [...new Set((calendars ?? []).flatMap((c) => c.unresolvedLocations))], [calendars])

  /** A place added for a location a calendar mentioned: read those calendars again so their events appear. */
  function afterSaved(place: PlaceDto, saved: PlaceMode) {
    const text = saved.kind === 'create' ? saved.name : undefined
    const affected = (calendars ?? []).filter((c) => text && c.unresolvedLocations.includes(text))
    if (affected.length === 0) {
      setNote(null)
      return
    }
    setNote(`Saved “${place.name}”. Reading ${affected.map((c) => `“${c.name}”`).join(', ')} again so its events appear…`)
    void Promise.allSettled(affected.map((c) => sync.mutateAsync(c.id))).then((results) =>
      setNote(
        results.every((r) => r.status === 'fulfilled')
          ? `Saved “${place.name}”. The events at this place were added to your schedule.`
          : `Saved “${place.name}”, but reading the calendar failed. Try “Sync now” on the Import screen.`,
      ),
    )
  }

  return (
    <>
      <PageHeader
        title="Places"
        actions={
          <IconButton label="Add place" tone="honey" onClick={() => setMode({ kind: 'create' })}>
            <Plus aria-hidden className="size-6" strokeWidth={2.6} />
          </IconButton>
        }
      />

      <div className="flex flex-col gap-5">
        {note && (
          <Card tone="sand" role="status" className="font-bold">
            {note}
          </Card>
        )}

        {isPending && <div aria-busy="true" aria-label="Loading places" className="h-32 animate-pulse rounded-card bg-sand" />}

        {error && !places && (
          <Card className="flex flex-col items-center gap-3 text-center">
            <p className="text-muted">{error instanceof ApiError ? error.message : 'Could not load your places.'}</p>
            <Button variant="soft" onClick={() => void refetch()}>
              Try again
            </Button>
          </Card>
        )}

        {places && places.length === 0 && (
          <div className="flex flex-col items-center gap-3">
            <EmptyState icon={MapPin} title="No places yet">
              Add the places you go to. Start with your home: trips begin there.
            </EmptyState>
            <Button variant="honey" onClick={() => setMode({ kind: 'create' })}>
              <Plus aria-hidden className="size-5" />
              Add your first place
            </Button>
          </div>
        )}

        {places && places.length > 0 && (
          <Card flush>
            <ul className="divide-y divide-line">
              {places.map((p) => {
                const isStart = settings?.defaultOriginPlaceId === p.id
                const Icon = isStart ? House : MapPin
                return (
                  <li key={p.id}>
                    <button type="button" onClick={() => setMode({ kind: 'edit', place: p })} className="flex min-h-16 w-full items-center gap-3 p-4 text-left active:bg-sand">
                      <span className="grid size-12 shrink-0 place-items-center rounded-2xl bg-terracotta-soft text-terracotta">
                        <Icon aria-hidden className="size-6" />
                      </span>
                      <span className="min-w-0 flex-1">
                        <span className="block truncate font-extrabold">{p.name}</span>
                        <span className="block truncate text-sm text-muted">{p.address ?? formatCoordinates(p)}</span>
                      </span>
                      {isStart && <StatusPill tone="ok">Start</StatusPill>}
                      <ChevronRight aria-hidden className="size-5 shrink-0 text-muted" />
                    </button>
                  </li>
                )
              })}
            </ul>
          </Card>
        )}

        {unresolved.length > 0 && (
          <section aria-labelledby="unresolved-title">
            <h2 id="unresolved-title" className="mb-1 text-xl font-extrabold">
              Not found on the map
            </h2>
            <p className="mb-2 text-sm text-muted">Your calendars mention these places, so their events were left out. Add each one, and its events are added.</p>
            <Card flush>
              <ul className="divide-y divide-line">
                {unresolved.map((text) => (
                  <li key={text} className="flex items-center gap-3 p-4">
                    <span className="min-w-0 flex-1 font-bold break-words">{text}</span>
                    <Button variant="soft" className="min-h-11 shrink-0 px-4" onClick={() => setMode({ kind: 'create', query: text, name: text })}>
                      Add
                    </Button>
                  </li>
                ))}
              </ul>
            </Card>
          </section>
        )}
      </div>

      <PlaceFormSheet mode={mode} onClose={() => setMode(null)} onSaved={afterSaved} />
    </>
  )
}
