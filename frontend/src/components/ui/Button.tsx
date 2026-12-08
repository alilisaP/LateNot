import type { ButtonHTMLAttributes } from 'react'
import { buttonClasses } from './buttonClasses'

import type { ButtonVariant } from './buttonClasses'

type Props = ButtonHTMLAttributes<HTMLButtonElement> & { variant?: ButtonVariant }

export function Button({ variant = 'primary', className, type = 'button', ...rest }: Props) {
  return <button type={type} className={buttonClasses(variant, className)} {...rest} />
}
