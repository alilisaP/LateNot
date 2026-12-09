import 'maplibre-gl/dist/maplibre-gl.css'
import { MapPin } from 'lucide-react'
import { useEffect, useMemo, useRef, useState } from 'react'
import { Layer, Map, Marker, Source, type MapRef } from 'react-map-gl/maplibre'
import { collapseAttribution, MAP_STYLE, WARSAW } from '../lib/mapSetup'
import { boundsOf, lineCollection, type LegLine, type StopMarker } from '../lib/route'
import type { LngLat } from '../lib/polyline'

// Room around the journey; more below, where the attribution button sits.
const FIT = { padding: { top: 56, right: 48, bottom: 72, left: 48 }, maxZoom: 16 }

type Props = {
  lines: LegLine[]
  stops: StopMarker[]
  origin: LngLat | null
  destination: LngLat | null
  className?: string
}

/** The journey drawn on a map: the legs in their colours (walking dashed), where you board, where you start and where you end up. */
export function RouteMap({ lines, stops, origin, destination, className }: Props) {
  const mapRef = useRef<MapRef>(null)
  const [failed, setFailed] = useState(false)
  const collection = useMemo(() => lineCollection(lines), [lines])

  const bounds = useMemo(
    () => boundsOf([...lines.flatMap((l) => l.coordinates), ...(origin ? [origin] : []), ...(destination ? [destination] : [])]),
    [lines, origin, destination],
  )
  const boundsKey = bounds ? bounds.flat().join(',') : ''

  // Show the whole journey at first, and again when it changes (another trip, or the plan moved).
  useEffect(() => {
    if (bounds) mapRef.current?.fitBounds(bounds, { ...FIT, duration: 0 })
    // eslint-disable-next-line react-hooks/exhaustive-deps -- boundsKey stands for the bounds' values
  }, [boundsKey])

  return (
    <div role="region" aria-label="Route map" className={className}>
      <Map
        ref={mapRef}
        mapStyle={MAP_STYLE}
        initialViewState={bounds ? { bounds, fitBoundsOptions: FIT } : WARSAW}
        // One finger scrolls the page past the map; two fingers move it.
        cooperativeGestures
        attributionControl={{ compact: true }}
        onError={() => setFailed(true)}
        onLoad={() => {
          setFailed(false)
          collapseAttribution(mapRef.current?.getContainer())
        }}
        style={{ width: '100%', height: '100%' }}
      >
        <Source id="route" type="geojson" data={collection}>
          <Layer id="route-casing" type="line" layout={{ 'line-cap': 'round', 'line-join': 'round' }} paint={{ 'line-color': '#ffffff', 'line-width': 9, 'line-opacity': 0.9 }} />
          <Layer
            id="route-ride"
            type="line"
            filter={['==', ['get', 'walk'], false]}
            layout={{ 'line-cap': 'round', 'line-join': 'round' }}
            paint={{ 'line-color': ['get', 'color'], 'line-width': 5 }}
          />
          <Layer
            id="route-walk"
            type="line"
            filter={['==', ['get', 'walk'], true]}
            layout={{ 'line-join': 'round' }}
            paint={{ 'line-color': ['get', 'color'], 'line-width': 4, 'line-dasharray': [1, 1.6] }}
          />
        </Source>

        {stops.map((s) => {
          const color = lines.find((l) => l.mode === s.mode)?.color
          return (
            <Marker key={`${s.kind}-${s.name}-${s.position.join(',')}`} longitude={s.position[0]} latitude={s.position[1]} anchor="center">
              {/* Get on: a ring. Get off: a filled dot, so the two are told apart at a glance. */}
              <span
                title={`${s.kind === 'board' ? 'Get on' : 'Get off'}: ${s.name}`}
                className="block size-4 rounded-full border-[3px]"
                style={s.kind === 'board' ? { borderColor: color, backgroundColor: '#fff' } : { borderColor: '#fff', backgroundColor: color }}
              />
            </Marker>
          )
        })}

        {origin && (
          <Marker longitude={origin[0]} latitude={origin[1]} anchor="center">
            <span title="Start" className="block size-5 rounded-full border-4 border-white bg-honey shadow-card" />
          </Marker>
        )}
        {destination && (
          <Marker longitude={destination[0]} latitude={destination[1]} anchor="bottom">
            <MapPin aria-label="Destination" className="size-9 fill-terracotta text-white drop-shadow" strokeWidth={1.5} />
          </Marker>
        )}
      </Map>

      {failed && (
        <p role="status" className="absolute inset-x-3 bottom-3 rounded-2xl bg-surface/95 px-3 py-2 text-center text-sm text-muted shadow-card">
          The map could not load. The route details below still work.
        </p>
      )}
    </div>
  )
}
