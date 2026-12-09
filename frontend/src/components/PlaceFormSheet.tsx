import { useState, type FormEvent } from 'react'
import { ApiError } from '../api/client'
import { useCreatePlace, useDeletePlace, useUpdatePlace, type PlaceCandidate, type PlaceDto } from '../api/places'
import { useSaveSettings, useSettings } from '../api/settings'
import { formatCoordinates, type Coordinates } from '../lib/coordinates'
import { PlaceSearch } from './PlaceSearch'
import { Sheet } from './Sheet'
import { Button } from './ui/Button'
import { TextField } from './ui/Field'
import { StatusPill } from './ui/StatusPill'

/**
 * Adding a place, or changing one. A new place can be opened with a name already in it: for a location a calendar mentions that was
 * not found, the exact text, so the next sync recognises it by name.
 */
export type PlaceMode = { kind: 'create'; query?: string; name?: string } | { kind: 'edit'; place: PlaceDto }

type Props = { mode: PlaceMode | null; onClose: () => void; onSaved?: (place: PlaceDto, mode: PlaceMode) => void }

export function PlaceFormSheet({ mode, onClose, onSaved }: Props) {
  return (
    <Sheet open={mode !== null} onClose={onClose} title={mode?.kind === 'edit' ? 'Edit place' : 'New place'}>
      {mode && <PlaceSheetContent key={mode.kind === 'edit' ? mode.place.id : `new:${mode.query ?? ''}`} mode={mode} onClose={onClose} onSaved={onSaved} />}
    </Sheet>
  )
}

function PlaceSheetContent({ mode, onClose, onSaved }: { mode: PlaceMode; onClose: () => void; onSaved: Props['onSaved'] }) {
  const [view, setView] = useState<'form' | 'delete'>('form')
  if (mode.kind === 'edit' && view === 'delete') return <DeletePlace place={mode.place} onBack={() => setView('form')} onDone={onClose} />
  return <PlaceForm mode={mode} onDone={onClose} onSaved={onSaved} onDelete={() => setView('delete')} />
}

/** The first part of what was typed ("Kolska 9B, Warszawa" becomes "Kolska 9B"): a start for the place's name. */
function nameFrom(query: string): string {
  return query.split(',')[0].trim()
}

function PlaceForm({ mode, onDone, onSaved, onDelete }: { mode: PlaceMode; onDone: () => void; onSaved: Props['onSaved']; onDelete: () => void }) {
  const editing = mode.kind === 'edit' ? mode.place : null
  const [name, setName] = useState(editing?.name ?? (mode.kind === 'create' ? (mode.name ?? '') : ''))
  const [address, setAddress] = useState(editing?.address ?? '')
  const [location, setLocation] = useState<Coordinates | null>(editing ? { latitude: editing.latitude, longitude: editing.longitude } : null)
  const [searching, setSearching] = useState(!editing)
  const [onMap, setOnMap] = useState(false)
  const [tried, setTried] = useState(false)
  const [serverError, setServerError] = useState<string | null>(null)

  const create = useCreatePlace()
  const update = useUpdatePlace()
  const saveSettings = useSaveSettings()
  const { data: settings } = useSettings()
  const saving = create.isPending || update.isPending

  const nameError = tried && !name.trim() ? 'Give the place a name.' : undefined
  const locationError = tried && !location ? 'Search for the place and choose a match.' : undefined

  function pick(candidate: PlaceCandidate, query: string) {
    setLocation({ latitude: candidate.latitude, longitude: candidate.longitude })
    setSearching(false)
    setOnMap(false)
    // Fill in the blanks only: what the user already typed (or what a calendar named) is kept.
    setName((current) => current || candidate.name || nameFrom(query))
    if (!candidate.displayName.startsWith('Coordinates')) setAddress((current) => current || candidate.displayName)
  }

  async function submit(e: FormEvent) {
    e.preventDefault()
    setTried(true)
    setServerError(null)
    if (!name.trim() || !location) return

    const input = { name: name.trim(), ...location, address: address.trim() || null }
    try {
      const saved = editing ? await update.mutateAsync({ id: editing.id, input }) : await create.mutateAsync(input)
      onSaved?.(saved, mode)
      onDone()
    } catch (error) {
      setServerError(error instanceof ApiError ? error.message : 'Something went wrong. Try again.')
    }
  }

  const isStartPlace = editing !== undefined && editing !== null && settings?.defaultOriginPlaceId === editing.id

  return (
    <form onSubmit={(e) => void submit(e)} noValidate className="flex flex-col gap-4 pb-2">
      {searching ? (
        <PlaceSearch initialQuery={mode.kind === 'create' ? (mode.query ?? '') : ''} onPick={pick} onMap={onMap} onMapChange={setOnMap} />
      ) : (
        <div className="flex flex-col gap-2 rounded-2xl bg-sand p-3">
          <p className="font-extrabold">Location</p>
          <p className="text-muted">{location && formatCoordinates(location)}</p>
          <Button variant="soft" className="self-start" onClick={() => setSearching(true)}>
            Change location
          </Button>
        </div>
      )}
      {locationError && (
        <p role="alert" className="text-sm font-bold text-brick">
          {locationError}
        </p>
      )}

      {/* While choosing on the map, the map is the whole job: the other fields come back with the chosen spot. */}
      {!(searching && onMap) && (
        <>
        <TextField label="Name" value={name} onChange={(e) => setName(e.target.value)} error={nameError} autoComplete="off" maxLength={220} />
        <TextField label="Address (optional)" value={address} onChange={(e) => setAddress(e.target.value)} autoComplete="off" maxLength={520} />

        {serverError && (
          <p role="alert" className="rounded-2xl bg-brick-soft p-3 font-bold text-brick">
            {serverError}
          </p>
        )}

        <Button type="submit" disabled={saving}>
          {saving ? 'Saving…' : 'Save'}
        </Button>

        {editing && (
          <div className="flex flex-col gap-2 border-t border-line pt-4">
            {isStartPlace ? (
              <StatusPill tone="ok" className="self-start">
                This is your start place
              </StatusPill>
            ) : (
              <Button
                variant="soft"
                disabled={!settings || saveSettings.isPending}
                onClick={() => settings && void saveSettings.mutateAsync({ ...settings, defaultOriginPlaceId: editing.id })}
              >
                {saveSettings.isPending ? 'Saving…' : 'Use as my start place'}
              </Button>
            )}
            <Button variant="ghost" onClick={onDelete}>
              Delete place
            </Button>
          </div>
        )}
        </>
      )}
    </form>
  )
}

function DeletePlace({ place, onBack, onDone }: { place: PlaceDto; onBack: () => void; onDone: () => void }) {
  const remove = useDeletePlace()
  const { data: settings } = useSettings()
  const [error, setError] = useState<string | null>(null)
  const inUse = place.eventCount > 0
  const isStartPlace = settings?.defaultOriginPlaceId === place.id

  async function run() {
    setError(null)
    try {
      await remove.mutateAsync(place.id)
      onDone()
    } catch (e) {
      setError(e instanceof ApiError ? e.message : 'Something went wrong. Try again.')
    }
  }

  return (
    <div className="flex flex-col gap-3">
      <h3 className="text-xl font-extrabold">Delete “{place.name}”?</h3>
      {inUse ? (
        <p className="text-muted">
          {place.eventCount} {place.eventCount === 1 ? 'event happens' : 'events happen'} here. Change or delete {place.eventCount === 1 ? 'it' : 'them'} first.
        </p>
      ) : (
        <p className="text-muted">
          This cannot be undone.
          {isStartPlace && ' It is your start place: until you choose another, plans will have no start.'}
        </p>
      )}
      {error && (
        <p role="alert" className="rounded-2xl bg-brick-soft p-3 font-bold text-brick">
          {error}
        </p>
      )}
      <Button variant="danger" disabled={inUse || remove.isPending} onClick={() => void run()}>
        {remove.isPending ? 'Deleting…' : 'Delete'}
      </Button>
      <Button variant="ghost" onClick={onBack}>
        Keep it
      </Button>
    </div>
  )
}
