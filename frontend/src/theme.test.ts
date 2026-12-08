/// <reference types="node" />
import { readFileSync } from 'node:fs'
import { resolve } from 'node:path'

// Read from disk, not imported: the Tailwind plugin would hand back compiled CSS. Tests run from the frontend folder.
const css = readFileSync(resolve(process.cwd(), 'src/index.css'), 'utf8')

/** The design tokens, read straight from the style sheet so this test can never drift from what is shipped. */
function tokens(): Record<string, string> {
  const found: Record<string, string> = {}
  for (const match of css.matchAll(/--color-([\w-]+):\s*(#[0-9a-fA-F]{6})/g)) found[match[1]] = match[2].toLowerCase()
  return found
}

function luminance(hex: string): number {
  const [r, g, b] = [1, 3, 5].map((i) => parseInt(hex.slice(i, i + 2), 16) / 255)
  const lin = (c: number) => (c <= 0.03928 ? c / 12.92 : ((c + 0.055) / 1.055) ** 2.4)
  return 0.2126 * lin(r) + 0.7152 * lin(g) + 0.0722 * lin(b)
}

/** WCAG contrast ratio, 1 to 21. */
export function contrast(a: string, b: string): number {
  const [light, dark] = [luminance(a), luminance(b)].sort((x, y) => y - x)
  return (light + 0.05) / (dark + 0.05)
}

const white = '#ffffff'

describe('theme', () => {
  const t = tokens()

  it('reads the tokens from the style sheet', () => {
    expect(t.cream).toBe('#fff8f0')
    expect(Object.keys(t).length).toBeGreaterThan(15)
  })

  it('computes contrast the WCAG way', () => {
    expect(contrast('#000000', white)).toBeCloseTo(21, 0)
    expect(contrast(white, white)).toBeCloseTo(1, 5)
  })

  // Text must reach 4.5:1 (WCAG AA). Pairs are [text, background, what it is].
  const textPairs: [string, string, string][] = [
    ['ink', 'cream', 'body text on the page'],
    ['ink', 'surface', 'body text on cards'],
    ['muted', 'cream', 'secondary text on the page'],
    ['muted', 'surface', 'secondary text on cards'],
    ['muted', 'sand', 'secondary text on sunken areas and chips'],
    ['ink', 'honey', 'label on the honey button and the centre button'],
    ['honey-deep', 'honey-soft', 'the active tab'],
    ['terracotta', 'cream', 'links'],
    ['terracotta', 'surface', 'links on cards'],
    ['terracotta', 'terracotta-soft', 'info pill'],
    ['sage', 'sage-soft', 'on-time pill'],
    ['brick', 'brick-soft', 'late pill'],
    ['sun', 'sun-soft', 'warning pill'],
    ['sage', 'surface', 'on-time text on cards'],
    ['brick', 'surface', 'late text on cards'],
  ]
  it.each(textPairs)('%s on %s is readable (%s)', (fg, bg) => {
    expect(contrast(t[fg], t[bg])).toBeGreaterThanOrEqual(4.5)
  })

  it('keeps white text readable on the whole hero gradient and on the primary button', () => {
    expect(contrast(white, t['hero-from'])).toBeGreaterThanOrEqual(4.5)
    expect(contrast(white, t['hero-to'])).toBeGreaterThanOrEqual(4.5)
    expect(contrast(white, t.terracotta)).toBeGreaterThanOrEqual(4.5)
  })

  it('keeps white text readable on the delete button (brick)', () => {
    expect(contrast(white, t.brick)).toBeGreaterThanOrEqual(4.5)
  })

  it('keeps the selected chip readable (white on terracotta)', () => {
    expect(contrast(white, t.terracotta)).toBeGreaterThanOrEqual(4.5)
  })
})
