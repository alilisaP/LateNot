import type { AnchorHTMLAttributes } from 'react'
import { buttonClasses, type ButtonVariant } from './buttonClasses'

type Props = AnchorHTMLAttributes<HTMLAnchorElement> & { variant?: ButtonVariant }

/** A link to another website or app that looks like a button; opens in a new tab. */
export function ButtonAnchor({ variant = 'primary', className, ...rest }: Props) {
  return <a target="_blank" rel="noopener noreferrer" className={buttonClasses(variant, className)} {...rest} />
}
