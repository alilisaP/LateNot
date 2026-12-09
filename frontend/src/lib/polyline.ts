/** [longitude, latitude], the order map libraries want. */
export type LngLat = [number, number]

/**
 * Decodes a Google-encoded polyline (precision 5), the way OpenTripPlanner sends each leg's path.
 * Malformed input yields the points that could be read before it went wrong.
 */
export function decodePolyline(encoded: string): LngLat[] {
  const points: LngLat[] = []
  let index = 0
  let lat = 0
  let lng = 0

  const nextValue = (): number | null => {
    let result = 0
    let shift = 0
    let byte: number
    do {
      if (index >= encoded.length) return null
      byte = encoded.charCodeAt(index++) - 63
      if (byte < 0 || byte > 63) return null
      result |= (byte & 0x1f) << shift
      shift += 5
    } while (byte >= 0x20)
    return result & 1 ? ~(result >> 1) : result >> 1
  }

  while (index < encoded.length) {
    const dLat = nextValue()
    const dLng = nextValue()
    if (dLat === null || dLng === null) break
    lat += dLat
    lng += dLng
    points.push([lng / 1e5, lat / 1e5])
  }
  return points
}
