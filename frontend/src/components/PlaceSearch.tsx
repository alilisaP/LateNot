import { MapPin } from 'lucide-react'
import { useState } from 'react'
import { ApiError } from '../api/client'
import { useSearchPlaces, type PlaceCandidate } from '../api/places'
import { formatCoordinates, parseCoordinates } from '../lib/coordinates'
import { Button } from './ui/Button'
import { TextField } from './ui/Field'

type Props = {
  initialQuery?: string
  /**
   * Called with the chosen match and what was typed (nothing for pasted coordinates: numbers are not a name). Pasted coordinates
   * are chosen at once, without asking the server.
   */
  onPick: (candidate: PlaceCandidate, query: string) => void
}

/**
 * Finds a place by address or name, or takes pasted coordinates. It searches only when asked (the button or Enter), never while
 * typing: OpenStreetMap's geocoder allows about a request a second and does not permit search-as-you-type.
 */
export function PlaceSearch({ initialQuery = '', onPick }: Props) {
  const [query, setQuery] = useState(initialQuery)
  const [problem, setProblem] = useState<string | null>(null)
  const search = useSearchPlaces()

  function run() {
    const text = query.trim()
    setProblem(null)
    if (text.length < 3) {
      setProblem('Type at least 3 characters.')
      return
    }

    const coordinates = parseCoordinates(text)
    if (coordinates) {
      onPick({ displayName: `Coordinates ${formatCoordinates(coordinates)}`, name: null, ...coordinates }, '')
      return
    }
    search.mutate(text)
  }

  const results = search.data
  const failure = search.error ? (search.error instanceof ApiError ? search.error.message : 'The search failed. Try again.') : null

  return (
    <div className="flex flex-col gap-3">
      <TextField
        label="Address or place name"
        value={query}
        onChange={(e) => setQuery(e.target.value)}
        onKeyDown={(e) => {
          if (e.key === 'Enter') {
            e.preventDefault() // not a form submit: this is a search, not saving the place
            run()
          }
        }}
        error={problem ?? undefined}
        hint="Or paste coordinates, like 52.2297, 21.0122."
        autoComplete="off"
      />
      <Button variant="soft" onClick={run} disabled={search.isPending}>
        {search.isPending ? 'Searching…' : 'Search'}
      </Button>

      {failure && (
        <p role="alert" className="rounded-2xl bg-brick-soft p-3 font-bold text-brick">
          {failure}
        </p>
      )}

      {results && results.length === 0 && !search.isPending && (
        <p className="text-muted">Nothing found. Try the street and the city, or paste coordinates.</p>
      )}

      {results && results.length > 0 && (
        <ul aria-label="Matches" className="divide-y divide-line overflow-hidden rounded-2xl border border-line bg-surface">
          {results.map((r) => (
            <li key={`${r.latitude},${r.longitude},${r.displayName}`}>
              <button type="button" onClick={() => onPick(r, query.trim())} className="flex min-h-14 w-full items-start gap-3 p-3 text-left active:bg-sand">
                <MapPin aria-hidden className="mt-0.5 size-5 shrink-0 text-terracotta" />
                <span className="min-w-0">
                  {r.name && <span className="block font-extrabold">{r.name}</span>}
                  <span className="block text-sm text-muted">{r.displayName}</span>
                </span>
              </button>
            </li>
          ))}
        </ul>
      )}
    </div>
  )
}
