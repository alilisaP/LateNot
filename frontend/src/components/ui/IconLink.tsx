import type { ReactNode } from 'react'
import { Link, type LinkProps } from 'react-router'
import { cx } from '../../lib/cx'

type Props = Omit<LinkProps, 'aria-label' | 'children'> & { label: string; children: ReactNode }

/** A round icon that goes to another screen: the link twin of IconButton. */
export function IconLink({ label, className, children, ...rest }: Props) {
  return (
    <Link
      aria-label={label}
      className={cx('grid size-11 place-items-center rounded-full border border-line bg-surface text-ink shadow-card transition active:bg-sand', className)}
      {...rest}
    >
      {children}
    </Link>
  )
}
