import type { RouteLegDto, RoutePlanDto } from '../api/route'
import { vehicleName } from './plan'
import { decodePolyline, type LngLat } from './polyline'

/** Line colours on the map, one per kind of ride so a transfer is visible at a glance; walking is a quiet brown dashed line. */
const MODE_COLORS: Record<string, string> = {
  Walk: '#7a5d4a',
  Tram: '#b4472a',
  Bus: '#c26a0a',
  Subway: '#3f6b34',
  Rail: '#3b5b9a',
}
const OTHER_COLOR = '#6b5a4c'

export const legColor = (mode: string): string => MODE_COLORS[mode] ?? OTHER_COLOR

/** One leg as something to draw. */
export type LegLine = { index: number; mode: string; walk: boolean; color: string; coordinates: LngLat[] }

/**
 * The path of each leg. A leg the planner sent no line for is drawn straight from where it starts to where it ends
 * (better a rough line than a hole in the route); one with no positions at all is left out.
 */
export function legLines(legs: RouteLegDto[]): LegLine[] {
  const lines: LegLine[] = []
  legs.forEach((leg, index) => {
    let coordinates = leg.geometry ? decodePolyline(leg.geometry) : []
    if (coordinates.length < 2 && leg.fromPoint && leg.toPoint) {
      coordinates = [
        [leg.fromPoint.longitude, leg.fromPoint.latitude],
        [leg.toPoint.longitude, leg.toPoint.latitude],
      ]
    }
    if (coordinates.length >= 2) lines.push({ index, mode: leg.mode, walk: leg.mode === 'Walk', color: legColor(leg.mode), coordinates })
  })
  return lines
}

export type LineFeatureCollection = {
  type: 'FeatureCollection'
  features: {
    type: 'Feature'
    properties: { color: string; walk: boolean; index: number }
    geometry: { type: 'LineString'; coordinates: LngLat[] }
  }[]
}

export function lineCollection(lines: LegLine[]): LineFeatureCollection {
  return {
    type: 'FeatureCollection',
    features: lines.map((l) => ({
      type: 'Feature',
      properties: { color: l.color, walk: l.walk, index: l.index },
      geometry: { type: 'LineString', coordinates: l.coordinates },
    })),
  }
}

/** A stop worth a marker: where you get on a vehicle, or where you get off it. */
export type StopMarker = { name: string; position: LngLat; mode: string; kind: 'board' | 'exit' }

/** Where you board and where you get off each vehicle (walks have none). */
export function rideStops(legs: RouteLegDto[]): StopMarker[] {
  return legs.flatMap((leg) => {
    if (leg.mode === 'Walk') return []
    const stops: StopMarker[] = []
    if (leg.fromPoint) stops.push({ name: leg.from, position: [leg.fromPoint.longitude, leg.fromPoint.latitude], mode: leg.mode, kind: 'board' })
    if (leg.toPoint) stops.push({ name: leg.to, position: [leg.toPoint.longitude, leg.toPoint.latitude], mode: leg.mode, kind: 'exit' })
    return stops
  })
}

/** The two ends of the journey as map positions; a place without coordinates (should not happen) is left out. */
export function endpoints(plan: RoutePlanDto): { origin: LngLat | null; destination: LngLat | null } {
  const at = (p: { latitude: number | null; longitude: number | null }): LngLat | null =>
    p.latitude === null || p.longitude === null ? null : [p.longitude, p.latitude]
  return { origin: at(plan.origin), destination: at(plan.destination) }
}

/** The smallest box that holds every point, as [southwest, northeast]; null when there is nothing to show. */
export function boundsOf(points: LngLat[]): [LngLat, LngLat] | null {
  if (points.length === 0) return null
  let west = Infinity
  let south = Infinity
  let east = -Infinity
  let north = -Infinity
  for (const [lng, lat] of points) {
    west = Math.min(west, lng)
    east = Math.max(east, lng)
    south = Math.min(south, lat)
    north = Math.max(north, lat)
  }
  return [
    [west, south],
    [east, north],
  ]
}

/** "Walk", "Tram 17", "Metro M1". */
export function legTitle(leg: RouteLegDto): string {
  if (leg.mode === 'Walk') return 'Walk'
  return leg.route ? `${vehicleName(leg.mode)} ${leg.route}` : vehicleName(leg.mode)
}

/**
 * The line under the title: where to, or for a ride where it boards and which way it runs. The direction is the vehicle's
 * terminus, as shown on its front: it identifies the vehicle and is NOT where you get off (see legExit).
 */
export function legDetail(leg: RouteLegDto): string {
  if (leg.mode === 'Walk') return `to ${leg.to}`
  const direction = leg.headsign ? ` · towards ${leg.headsign}` : ''
  return `from ${leg.from}${direction}`
}

/** Where to get off a ride; null for a walk. */
export function legExit(leg: RouteLegDto): string | null {
  return leg.mode === 'Walk' ? null : `Get off at ${leg.to}`
}

/** How long a leg takes, never shown as 0. */
export function legMinutes(leg: RouteLegDto): number {
  return Math.max(1, Math.round((new Date(leg.end).getTime() - new Date(leg.start).getTime()) / 60_000))
}
