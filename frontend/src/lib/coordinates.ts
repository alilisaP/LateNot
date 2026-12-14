export type Coordinates = { latitude: number; longitude: number }

const DOT = String.raw`-?\d{1,3}\.\d+`
const COMMA = String.raw`-?\d{1,3},\d+`

/** Reads pasted decimal coordinates, latitude first ("52.2297, 21.0122", decimal commas too). Each number needs decimals, so a street address is not mistaken for a position. Null otherwise. */
export function parseCoordinates(text: string): Coordinates | null {
  const clean = text.replace(/°/g, '').trim()
  const match =
    new RegExp(`^(${DOT})\\s*[,;]\\s*(${DOT})$`).exec(clean) ??
    new RegExp(`^(${DOT})\\s+(${DOT})$`).exec(clean) ??
    new RegExp(`^(${COMMA})\\s*;\\s*(${COMMA})$`).exec(clean) ??
    new RegExp(`^(${COMMA})\\s+(${COMMA})$`).exec(clean)
  if (!match) return null

  const latitude = Number(match[1].replace(',', '.'))
  const longitude = Number(match[2].replace(',', '.'))
  if (Math.abs(latitude) > 90 || Math.abs(longitude) > 180) return null
  return { latitude, longitude }
}

/** For showing a position, to four decimals (about 10 metres). */
export function formatCoordinates({ latitude, longitude }: Coordinates): string {
  return `${latitude.toFixed(4)}, ${longitude.toFixed(4)}`
}
