import { CalendarSync, Check } from 'lucide-react'
import { useState, type FormEvent } from 'react'
import { useCalendars } from '../api/calendars'
import { ApiError } from '../api/client'
import { useAttribution } from '../api/liveStatus'
import { usePlaces, type PlaceDto } from '../api/places'
import { MAX_BUFFER_MINUTES, useSaveSettings, useSettings, type SettingsDto } from '../api/settings'
import { ConnectionCard } from '../components/ConnectionCard'
import { PageHeader } from '../components/PageHeader'
import { TelegramCard } from '../components/TelegramCard'
import { Button } from '../components/ui/Button'
import { ButtonLink } from '../components/ui/ButtonLink'
import { Card } from '../components/ui/Card'
import { Chip } from '../components/ui/Chip'
import { SelectField } from '../components/ui/Field'

const BUFFERS = [0, 5, 10, 15, 20, 30, 45, 60]

function TripSettings({ settings, places }: { settings: SettingsDto; places: PlaceDto[] }) {
  const [origin, setOrigin] = useState(settings.defaultOriginPlaceId ?? '')
  const [buffer, setBuffer] = useState(settings.bufferMinutes)
  const [saved, setSaved] = useState(false)
  const [error, setError] = useState<string | null>(null)
  const save = useSaveSettings()

  const dirty = (origin || null) !== settings.defaultOriginPlaceId || buffer !== settings.bufferMinutes
  const choices = BUFFERS.includes(buffer) ? BUFFERS : [...BUFFERS, buffer].sort((a, b) => a - b)

  async function submit(e: FormEvent) {
    e.preventDefault()
    setError(null)
    setSaved(false)
    try {
      await save.mutateAsync({ defaultOriginPlaceId: origin || null, bufferMinutes: buffer })
      setSaved(true)
    } catch (err) {
      setError(err instanceof ApiError ? err.message : 'Something went wrong. Try again.')
    }
  }

  return (
    <Card>
      <form onSubmit={(e) => void submit(e)} className="flex flex-col gap-4">
        <h2 className="text-lg font-extrabold">Your trips</h2>

        <SelectField
          label="Start place"
          value={origin}
          onChange={(e) => {
            setOrigin(e.target.value)
            setSaved(false)
          }}
          hint="Trips start here, unless you come straight from another event."
        >
          <option value="">No start place</option>
          {places.map((p) => (
            <option key={p.id} value={p.id}>
              {p.name}
            </option>
          ))}
        </SelectField>
        {places.length === 0 && <p className="text-sm text-muted">Add a place first, on the Places tab.</p>}

        <fieldset className="flex flex-col gap-2">
          <legend className="mb-1.5 text-sm font-extrabold">Time to spare</legend>
          <div className="flex flex-wrap gap-2">
            {choices.map((minutes) => (
              <Chip
                key={minutes}
                selected={buffer === minutes}
                onClick={() => {
                  setBuffer(minutes)
                  setSaved(false)
                }}
              >
                {minutes === 0 ? 'None' : `${minutes} min`}
              </Chip>
            ))}
          </div>
          <p className="text-sm text-muted">
            Added to every trip, so a small delay does not make you late. Between 0 and {MAX_BUFFER_MINUTES} minutes.
          </p>
        </fieldset>

        {error && (
          <p role="alert" className="rounded-2xl bg-brick-soft p-3 font-bold text-brick">
            {error}
          </p>
        )}

        <div className="flex items-center gap-3">
          <Button type="submit" disabled={!dirty || save.isPending}>
            {save.isPending ? 'Saving…' : 'Save changes'}
          </Button>
          {saved && !dirty && (
            <p role="status" className="flex items-center gap-1 font-bold text-sage">
              <Check aria-hidden className="size-5" />
              Saved
            </p>
          )}
        </div>
      </form>
    </Card>
  )
}

function CalendarsCard() {
  const { data: calendars } = useCalendars()
  const count = calendars?.length ?? 0
  const missing = (calendars ?? []).reduce((n, c) => n + c.unresolvedLocations.length, 0)

  return (
    <Card className="flex flex-col gap-3">
      <div className="flex items-center gap-3">
        <span className="grid size-12 shrink-0 place-items-center rounded-full bg-honey-soft text-honey-deep">
          <CalendarSync aria-hidden className="size-6" />
        </span>
        <div>
          <h2 className="text-lg font-extrabold">Linked calendars</h2>
          <p className="text-muted">{calendars ? (count === 0 ? 'None linked yet' : `${count} linked`) : 'Checking…'}</p>
        </div>
      </div>
      {missing > 0 && (
        <p className="text-sm font-bold text-sun">
          {missing} {missing === 1 ? 'place' : 'places'} from your calendars could not be found: add {missing === 1 ? 'it' : 'them'} on the Places tab.
        </p>
      )}
      <ButtonLink variant="soft" to="/calendar/import" className="self-start">
        {count === 0 ? 'Link a calendar' : 'Manage calendars'}
      </ButtonLink>
    </Card>
  )
}

function DataSources() {
  const { data: attribution } = useAttribution()
  return (
    <Card tone="sand" className="flex flex-col gap-2 text-sm text-muted">
      <h2 className="text-lg font-extrabold text-ink">Data sources</h2>
      <p>Timetables and service notices: ZTM Warszawa, via mkuran.pl/gtfs.</p>
      <p>{attribution || 'Vehicle positions: Miasto Stołeczne Warszawa, http://api.um.warszawa.pl'}</p>
      <p>Map data and address search: © OpenStreetMap contributors, via Nominatim.</p>
    </Card>
  )
}

export function SettingsPage() {
  const { data: settings, isPending: loadingSettings, error: settingsError } = useSettings()
  const { data: places } = usePlaces()

  return (
    <>
      <PageHeader title="Settings" />
      <div className="flex flex-col gap-5">
        {loadingSettings && <div aria-busy="true" aria-label="Loading settings" className="h-48 animate-pulse rounded-card bg-sand" />}
        {settingsError && !settings && (
          <Card>
            <p className="text-muted">{settingsError instanceof ApiError ? settingsError.message : 'Could not load your settings.'}</p>
          </Card>
        )}
        {settings && places && <TripSettings settings={settings} places={places} />}

        <TelegramCard />
        <CalendarsCard />
        <ConnectionCard />
        <DataSources />
      </div>
    </>
  )
}
