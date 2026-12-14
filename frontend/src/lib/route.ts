import type { RouteLegDto, RouteLeaveDto, RoutePlanDto } from '../api/route'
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

/** The rides of a journey in order, as short names: "Tram 1 → Metro M1 → Metro M2". A walk-only journey is "Walk". */
export function optionRoute(leave: RouteLeaveDto): string {
  const rides = leave.legs.filter((l) => l.mode !== 'Walk').map(legTitle)
  return rides.length > 0 ? rides.join(' → ') : 'Walk'
}

/** Tells one journey from another across refreshes (leave times shift a little): the rides and when the first one departs. */
export function optionKey(leave: RouteLeaveDto): string {
  return `${leave.firstDeparture}|${leave.legs.filter((l) => l.mode !== 'Walk').map((l) => `${l.mode}${l.route ?? ''}`).join('>')}`
}

/** How long the whole journey takes, from walking out of the door to arriving. */
export function optionMinutes(leave: RouteLeaveDto): number {
  return Math.max(1, Math.round((new Date(leave.arrivesAt).getTime() - new Date(leave.leaveAt).getTime()) / 60_000))
}

/** The journeys to offer: every option, or just the recommended one from a server that sends no list. */
export function journeyOptions(plan: RoutePlanDto): RouteLeaveDto[] {
  if (plan.options && plan.options.length > 0) return plan.options
  return plan.leave ? [plan.leave] : []
}

/** The recommended journey first (it is what the reminders use), then the rest from the quickest door to door. */
export function sortedOptions(options: RouteLeaveDto[]): RouteLeaveDto[] {
  const [recommended, ...rest] = options
  if (!recommended) return []
  return [recommended, ...rest.sort((a, b) => optionMinutes(a) - optionMinutes(b) || b.leaveAt.localeCompare(a.leaveAt))]
}

/**
 * Short labels for the cards, in the order of <paramref name="options"/> (as sortedOptions gives them): the first is
 * "Recommended"; the quickest is "Fastest" and the one with the fewest transfers "Fewest transfers", when that tells it apart.
 */
export function optionBadges(options: RouteLeaveDto[]): string[][] {
  const badges: string[][] = options.map((_, i) => (i === 0 ? ['Recommended'] : []))
  if (options.length < 2) return badges

  const quickest = Math.min(...options.map(optionMinutes))
  const fastest = options.findIndex((o) => optionMinutes(o) === quickest)
  const slowest = Math.max(...options.map(optionMinutes))
  if (quickest < slowest) badges[fastest]?.push('Fastest')

  const fewest = Math.min(...options.map((o) => o.transfers))
  const most = Math.max(...options.map((o) => o.transfers))
  if (fewest < most) badges[options.findIndex((o) => o.transfers === fewest)]?.push('Fewest transfers')
  return badges
}
