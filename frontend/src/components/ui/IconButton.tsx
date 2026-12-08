import type { ButtonHTMLAttributes, ReactNode } from 'react'
import { cx } from '../../lib/cx'

type Props = Omit<ButtonHTMLAttributes<HTMLButtonElement>, 'aria-label' | 'children'> & {
  /** What the button does: read out by screen readers, since there is no text. */
  label: string
  children: ReactNode
}

/** A round icon button (44 px), like the search and settings buttons in the header. */
export function IconButton({ label, className, type = 'button', children, ...rest }: Props) {
  return (
    <button
      type={type}
      aria-label={label}
      className={cx(
        'grid size-11 place-items-center rounded-full border border-line bg-surface text-ink shadow-card transition active:bg-sand',
        className,
      )}
      {...rest}
    >
      {children}
    </button>
  )
}
