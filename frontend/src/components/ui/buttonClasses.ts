import { cx } from '../../lib/cx'

export type ButtonVariant = 'primary' | 'honey' | 'soft' | 'ghost' | 'danger'

const variants: Record<ButtonVariant, string> = {
  primary: 'bg-terracotta text-white shadow-card active:brightness-95',
  honey: 'bg-honey text-ink shadow-card active:brightness-95',
  soft: 'bg-sand text-ink border border-line active:brightness-95',
  ghost: 'bg-transparent text-terracotta active:bg-terracotta-soft',
  danger: 'bg-brick text-white shadow-card active:brightness-95',
}

/** The look of a button, shared with links that act as buttons (a pill at least 48 px tall: easy to hit with a thumb). */
export function buttonClasses(variant: ButtonVariant = 'primary', className?: string): string {
  return cx(
    'inline-flex min-h-12 items-center justify-center gap-2 rounded-full px-6 text-base font-extrabold transition disabled:opacity-50',
    variants[variant],
    className,
  )
}

