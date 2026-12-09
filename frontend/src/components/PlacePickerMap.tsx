import 'maplibre-gl/dist/maplibre-gl.css'
import { MapPin } from 'lucide-react'
import { useRef, useState } from 'react'
import { Map, type MapRef } from 'react-map-gl/maplibre'
import { formatCoordinates } from '../lib/coordinates'
import { collapseAttribution, MAP_STYLE, WARSAW } from '../lib/mapSetup'
import { Button } from './ui/Button'

export type PickedPoint = { latitude: number; longitude: number }

type Props = { onPick: (point: PickedPoint) => void; onCancel: () => void }

/** About a metre; a map cannot tell a place apart more finely than that. */
const round5 = (n: number) => Math.round(n * 1e5) / 1e5

/**
 * Choose a spot by moving the map under a fixed pin. A pin in the middle is easier on a phone than tapping a tiny target
 * with a fingertip that hides it, and the spot can be adjusted before it is accepted.
 */
export function PlacePickerMap({ onPick, onCancel }: Props) {
  const mapRef = useRef<MapRef>(null)
  const [center, setCenter] = useState<PickedPoint>({ latitude: WARSAW.latitude, longitude: WARSAW.longitude })
  const picked = { latitude: round5(center.latitude), longitude: round5(center.longitude) }

  return (
    <div className="flex flex-col gap-3">
      <div role="region" aria-label="Map to choose a place on" className="relative h-[46dvh] overflow-hidden rounded-card bg-sand">
        <Map
          ref={mapRef}
          mapStyle={MAP_STYLE}
          initialViewState={WARSAW}
          attributionControl={{ compact: true }}
          onLoad={() => collapseAttribution(mapRef.current?.getContainer())}
          onMove={(e) => setCenter({ latitude: e.viewState.latitude, longitude: e.viewState.longitude })}
          style={{ width: '100%', height: '100%' }}
        />
        {/* The pin's tip is the middle of the map. */}
        <MapPin
          aria-hidden
          className="pointer-events-none absolute top-1/2 left-1/2 size-10 -translate-x-1/2 -translate-y-full fill-terracotta text-white drop-shadow"
          strokeWidth={1.5}
        />
      </div>
      <p className="text-muted">
        Move the map until the pin is on the place. <span className="font-bold">{formatCoordinates(picked)}</span>
      </p>
      <Button onClick={() => onPick(picked)}>Use this spot</Button>
      <Button variant="ghost" onClick={onCancel}>
        Back to search
      </Button>
    </div>
  )
}
