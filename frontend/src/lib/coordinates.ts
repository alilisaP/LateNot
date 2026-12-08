export type Coordinates = { latitude: number; longitude: number }

const DOT = String.raw`-?\d{1,3}\.\d+`
const COMMA = String.raw`-?\d{1,3},\d+`

/**
 * Reads pasted decimal coordinates, latitude first: "52.2297, 21.0122", "52.2297 21.0122", "52.2297;21.0122", or with
 * decimal commas ("52,2297 21,0122" or "52,2297; 21,0122"). A degree sign is ignored. Each number must have decimals, so a
 * street address that happens to be two numbers is not mistaken for a position. Null when it is not coordinates, or not on Earth.
 */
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

/** "52.2297, 21.0122": for showing a position, to four decimals (about 10 metres). */
export function formatCoordinates({ latitude, longitude }: Coordinates): string {
  return `${latitude.toFixed(4)}, ${longitude.toFixed(4)}`
}
