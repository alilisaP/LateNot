import { Link, type LinkProps } from 'react-router'
import { buttonClasses, type ButtonVariant } from './buttonClasses'

type Props = LinkProps & { variant?: ButtonVariant }

/** A link to another screen that looks like a button. */
export function ButtonLink({ variant = 'primary', className, ...rest }: Props) {
  return <Link className={buttonClasses(variant, className)} {...rest} />
}
