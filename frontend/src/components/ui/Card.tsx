import type { HTMLAttributes } from 'react'
import { cx } from '../../lib/cx'

type Tone = 'plain' | 'sand' | 'hero'

const tones: Record<Tone, string> = {
  plain: 'bg-surface shadow-card',
  sand: 'bg-sand border border-line',
  // White text on a deep terracotta gradient (contrast-checked in theme.test.ts).
  hero: 'bg-linear-to-br from-hero-from to-hero-to text-white shadow-float',
}

type Props = HTMLAttributes<HTMLDivElement> & {
  tone?: Tone
  /** No padding of its own, for lists whose rows bring theirs. */
  flush?: boolean
}

export function Card({ tone = 'plain', flush = false, className, ...rest }: Props) {
  return <div className={cx('rounded-card', !flush && 'p-5', tones[tone], className)} {...rest} />
}
