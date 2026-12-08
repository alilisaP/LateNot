import type { ReactNode } from 'react'
import { cx } from '../../lib/cx'

export type StatusTone = 'ok' | 'late' | 'warn' | 'info' | 'neutral'

const tones: Record<StatusTone, string> = {
  ok: 'bg-sage-soft text-sage',
  late: 'bg-brick-soft text-brick',
  warn: 'bg-sun-soft text-sun',
  info: 'bg-terracotta-soft text-terracotta',
  neutral: 'bg-sand text-muted',
}

/** "● on time", "● +6 min", "● 2 notices": a colour and a word, never colour alone. */
export function StatusPill({ tone, children, className }: { tone: StatusTone; children: ReactNode; className?: string }) {
  return (
    <span className={cx('inline-flex items-center gap-1.5 rounded-full px-3 py-1 text-sm font-bold', tones[tone], className)}>
      <span aria-hidden className="size-2 rounded-full bg-current" />
      {children}
    </span>
  )
}
