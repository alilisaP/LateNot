import { formatCoordinates, parseCoordinates } from './coordinates'

describe('parseCoordinates', () => {
  it.each([
    ['52.2297, 21.0122', 52.2297, 21.0122],
    ['52.2297,21.0122', 52.2297, 21.0122],
    ['52.2297 21.0122', 52.2297, 21.0122],
    ['52.2297;21.0122', 52.2297, 21.0122],
    ['  52.2297 ,  21.0122  ', 52.2297, 21.0122],
    ['52.2297° , 21.0122°', 52.2297, 21.0122],
    ['52,2297 21,0122', 52.2297, 21.0122],
    ['52,2297; 21,0122', 52.2297, 21.0122],
    ['-33.8688, 151.2093', -33.8688, 151.2093],
    ['52.2297, -21.0122', 52.2297, -21.0122],
  ])('reads "%s"', (text, latitude, longitude) => {
    expect(parseCoordinates(text)).toEqual({ latitude, longitude })
  })

  it.each([
    'Twarda 18',
    '12 34',                 // two whole numbers: an address, not a position
    '12, 34',
    '52.2297',
    '52.2297, 21.0122, 5.0',
    '52.2297 N, 21.0122 E',
    'lat 52.2297 lon 21.0122',
    '',
    '   ',
    '52,2297, 21,0122',      // ambiguous: not guessed
  ])('does not take "%s" for coordinates', (text) => {
    expect(parseCoordinates(text)).toBeNull()
  })

  it('refuses positions that are not on Earth', () => {
    expect(parseCoordinates('91.0, 21.0')).toBeNull()
    expect(parseCoordinates('-90.5, 21.0')).toBeNull()
    expect(parseCoordinates('52.0, 181.0')).toBeNull()
    expect(parseCoordinates('90.0, 180.0')).toEqual({ latitude: 90, longitude: 180 })
  })
})

describe('formatCoordinates', () => {
  it('writes four decimals', () => {
    expect(formatCoordinates({ latitude: 52.25026660225914, longitude: 20.977930881871938 })).toBe('52.2503, 20.9779')
    expect(formatCoordinates({ latitude: 52, longitude: -21.5 })).toBe('52.0000, -21.5000')
  })
})
