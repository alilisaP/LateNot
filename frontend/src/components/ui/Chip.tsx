import type { ButtonHTMLAttributes } from 'react'
import { cx } from '../../lib/cx'

type Props = ButtonHTMLAttributes<HTMLButtonElement> & { selected?: boolean }

/** A filter/choice chip, e.g. "none / daily / weekly" when adding an event. */
export function Chip({ selected = false, className, type = 'button', ...rest }: Props) {
  return (
    <button
      type={type}
      aria-pressed={selected}
      className={cx(
        'inline-flex min-h-11 items-center gap-2 rounded-full border px-4 text-sm font-bold transition',
        selected ? 'border-terracotta bg-terracotta text-white' : 'border-line bg-surface text-ink active:bg-sand',
        className,
      )}
      {...rest}
    />
  )
}
