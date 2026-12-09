import type { RouteLegDto, RoutePlanDto } from '../api/route'
import { boundsOf, endpoints, legColor, legDetail, legExit, legLines, legMinutes, legTitle, lineCollection, rideStops } from './route'

const leg = (over: Partial<RouteLegDto> = {}): RouteLegDto => ({
  mode: 'Tram', start: '2026-12-08T08:40:00+01:00', end: '2026-12-08T09:05:00+01:00', from: 'Rondo ONZ', to: 'PJATK stop',
  route: '17', headsign: 'Wilanów', geometry: null, fromPoint: { latitude: 52.23, longitude: 21.0 }, toPoint: { latitude: 52.22, longitude: 21.01 }, ...over,
})

describe('legLines', () => {
  it("draws each leg along the planner's path when it sent one", () => {
    const [line] = legLines([leg({ geometry: '_p~iF~ps|U_ulLnnqC' })])

    expect(line.coordinates).toEqual([[-120.2, 38.5], [-120.95, 40.7]])
    expect(line).toMatchObject({ index: 0, mode: 'Tram', walk: false, color: legColor('Tram') })
  })

  it('draws a straight line from start to end when there is no path, so the route has no hole', () => {
    const [line] = legLines([leg({ geometry: null })])
    expect(line.coordinates).toEqual([[21.0, 52.23], [21.01, 52.22]])
  })

  it('does the same when the path is a single point or unreadable', () => {
    expect(legLines([leg({ geometry: '_p~iF~ps|U' })])[0].coordinates).toHaveLength(2)
    expect(legLines([leg({ geometry: '!!!' })])[0].coordinates).toHaveLength(2)
  })

  it('leaves out a leg it knows nothing about, and keeps the numbering of the others', () => {
    const lines = legLines([leg({ mode: 'Walk' }), leg({ geometry: null, fromPoint: null, toPoint: null }), leg({ mode: 'Bus' })])
    expect(lines.map((l) => [l.index, l.mode])).toEqual([[0, 'Walk'], [2, 'Bus']])
    expect(lines[0].walk).toBe(true)
  })

  it('gives each kind of vehicle its own colour, and walking its own', () => {
    const colors = ['Walk', 'Tram', 'Bus', 'Subway', 'Rail'].map(legColor)
    expect(new Set(colors).size).toBe(5)
    expect(legColor('Other')).toBe(legColor('Funicular'))
  })
})

describe('lineCollection', () => {
  it('is a GeoJSON collection with the colour and walk flag for the style to use', () => {
    const lines = legLines([leg({ mode: 'Walk' }), leg()])

    const collection = lineCollection(lines)

    expect(collection.type).toBe('FeatureCollection')
    expect(collection.features).toHaveLength(2)
    expect(collection.features[0].properties).toEqual({ color: legColor('Walk'), walk: true, index: 0 })
    expect(collection.features[1].geometry).toEqual({ type: 'LineString', coordinates: lines[1].coordinates })
  })
})

describe('rideStops', () => {
  it('marks where you board and where you get off each vehicle, not the walks', () => {
    const stops = rideStops([
      leg({ mode: 'Walk', from: 'Home', to: 'Rondo ONZ' }),
      leg({ from: 'Rondo ONZ', to: 'PJATK stop' }),
      leg({ mode: 'Bus', from: 'Metro Centrum', to: 'Uni', fromPoint: { latitude: 52.2, longitude: 21.0 }, toPoint: { latitude: 52.1, longitude: 21.1 } }),
    ])
    expect(stops).toEqual([
      { name: 'Rondo ONZ', position: [21.0, 52.23], mode: 'Tram', kind: 'board' },
      { name: 'PJATK stop', position: [21.01, 52.22], mode: 'Tram', kind: 'exit' },
      { name: 'Metro Centrum', position: [21.0, 52.2], mode: 'Bus', kind: 'board' },
      { name: 'Uni', position: [21.1, 52.1], mode: 'Bus', kind: 'exit' },
    ])
  })

  it('skips a stop with no position', () => {
    expect(rideStops([leg({ fromPoint: null })]).map((s) => s.kind)).toEqual(['exit'])
    expect(rideStops([leg({ fromPoint: null, toPoint: null })])).toEqual([])
  })
})

describe('boundsOf', () => {
  it('is the box around every point', () => {
    expect(boundsOf([[21.0, 52.2], [21.1, 52.3], [20.9, 52.25]])).toEqual([[20.9, 52.2], [21.1, 52.3]])
  })

  it('is a point for one position, and nothing for none', () => {
    expect(boundsOf([[21, 52]])).toEqual([[21, 52], [21, 52]])
    expect(boundsOf([])).toBeNull()
  })
})

describe('endpoints', () => {
  const place = (latitude: number | null, longitude: number | null) => ({ id: 'p', name: 'X', latitude, longitude })
  const plan = (origin: ReturnType<typeof place>, destination: ReturnType<typeof place>) =>
    ({ origin, destination }) as unknown as RoutePlanDto

  it('gives longitude then latitude', () => {
    expect(endpoints(plan(place(52.25, 20.97), place(52.22, 21.01)))).toEqual({ origin: [20.97, 52.25], destination: [21.01, 52.22] })
  })

  it('says null for a place without a position', () => {
    expect(endpoints(plan(place(null, null), place(52.22, 21.01))).origin).toBeNull()
  })
})

describe('leg text', () => {
  it('names the vehicle the way people do', () => {
    expect(legTitle(leg())).toBe('Tram 17')
    expect(legTitle(leg({ mode: 'Subway', route: 'M1' }))).toBe('Metro M1')
    expect(legTitle(leg({ mode: 'Rail', route: null }))).toBe('Train')
    expect(legTitle(leg({ mode: 'Walk' }))).toBe('Walk')
  })

  it('says where a ride is going, and where a walk ends', () => {
    expect(legDetail(leg())).toBe('from Rondo ONZ · towards Wilanów')
    expect(legDetail(leg({ headsign: null }))).toBe('from Rondo ONZ')
    expect(legDetail(leg({ mode: 'Walk', to: 'PJATK' }))).toBe('to PJATK')
  })

  it('says where to get off a ride, which is not where it is headed', () => {
    const ride = leg({ from: 'Stawki', to: 'Rondo Daszyńskiego', headsign: 'Kielecka' })
    expect(legExit(ride)).toBe('Get off at Rondo Daszyńskiego')
    expect(legExit(ride)).not.toContain('Kielecka')
    expect(legExit(leg({ mode: 'Walk' }))).toBeNull()
  })

  it('counts minutes, never showing a leg as 0', () => {
    expect(legMinutes(leg())).toBe(25)
    expect(legMinutes(leg({ end: '2026-12-08T08:40:10+01:00' }))).toBe(1)
  })
})
