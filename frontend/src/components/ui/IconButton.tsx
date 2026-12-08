import type { ButtonHTMLAttributes, ReactNode } from 'react'
import { cx } from '../../lib/cx'

type Props = Omit<ButtonHTMLAttributes<HTMLButtonElement>, 'aria-label' | 'children'> & {
  /** "honey" is the primary action of a screen, like adding an event. */
  tone?: 'plain' | 'honey'
  /** What the button does: read out by screen readers, since there is no text. */
  label: string
  children: ReactNode
}

/** A round icon button (44 px), like the search and settings buttons in the header. */
export function IconButton({ label, tone = 'plain', className, type = 'button', children, ...rest }: Props) {
  return (
    <button
      type={type}
      aria-label={label}
      className={cx(
        'grid size-11 place-items-center rounded-full border shadow-card transition',
        tone === 'honey' ? 'border-honey bg-honey text-ink active:brightness-95' : 'border-line bg-surface text-ink active:bg-sand',
        className,
      )}
      {...rest}
    >
      {children}
    </button>
  )
}
