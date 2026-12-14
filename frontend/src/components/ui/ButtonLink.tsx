import { Link, type LinkProps } from 'react-router'
import { buttonClasses, type ButtonVariant } from './buttonClasses'

type Props = LinkProps & { variant?: ButtonVariant }

export function ButtonLink({ variant = 'primary', className, ...rest }: Props) {
  return <Link className={buttonClasses(variant, className)} {...rest} />
}
