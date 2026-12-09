import { decodePolyline } from './polyline'

describe('decodePolyline', () => {
  it("decodes Google's documented example, as longitude then latitude", () => {
    expect(decodePolyline('_p~iF~ps|U_ulLnnqC_mqNvxq`@')).toEqual([
      [-120.2, 38.5],
      [-120.95, 40.7],
      [-126.453, 43.252],
    ])
  })

  // An independent encoder, so the decoder is checked against the format and not only against itself.
  const encode = (points: [number, number][]) => {
    const value = (n: number) => {
      let v = n < 0 ? ~(n << 1) : n << 1
      let out = ''
      while (v >= 0x20) {
        out += String.fromCharCode((0x20 | (v & 0x1f)) + 63)
        v >>= 5
      }
      return out + String.fromCharCode(v + 63)
    }
    let prevLat = 0
    let prevLng = 0
    return points
      .map(([lng, lat]) => {
        const la = Math.round(lat * 1e5)
        const lo = Math.round(lng * 1e5)
        const out = value(la - prevLat) + value(lo - prevLng)
        prevLat = la
        prevLng = lo
        return out
      })
      .join('')
  }

  it('round-trips a path that moves in every direction (positive and negative steps)', () => {
    const path: [number, number][] = [
      [21.0122, 52.2297],
      [21.0102, 52.2287], // west and south
      [21.0102, 52.2287], // standing still
      [21.1, 52.3], // a long jump east and north
      [20.9, 52.1],
    ]
    expect(decodePolyline(encode(path))).toEqual(path)
  })

  it("decodes a real leg from OpenTripPlanner: it starts where the journey was asked to start", () => {
    const walk = '{|h}Hgek_CVYPs@COCCSMOQGCO@CCIQeAmBG?OJMFIDODC?CBOFI@I@E?GB??E?E?I@EM_@_AKHQS@MKQ_@q@GMEGYi@EIEACCCCu@wAIQEFCPKL{@bBKRKSCGs@tAGDOHu@|AA@C?ELu@zAGICELWCE'
    const points = decodePolyline(walk)
    expect(points.length).toBeGreaterThan(20)
    expect(points[0][1]).toBeCloseTo(52.152, 2) // asked to start at 52.1520, 21.0340
    expect(points[0][0]).toBeCloseTo(21.034, 2)
    expect(points.every(([lng, lat]) => Math.abs(lat - 52.15) < 0.05 && Math.abs(lng - 21.03) < 0.05)).toBe(true) // a short walk
  })

  it('gives nothing for nothing', () => {
    expect(decodePolyline('')).toEqual([])
  })

  it('keeps the points it could read when the text is cut off or damaged', () => {
    expect(decodePolyline('_p~iF~ps|U_ulL')).toEqual([[-120.2, 38.5]]) // second point lacks its longitude
    expect(decodePolyline('_p~iF~ps|U!!!')).toEqual([[-120.2, 38.5]]) // characters outside the alphabet
  })
})
