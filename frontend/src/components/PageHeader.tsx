import type { ReactNode } from 'react'

type Props = { title: string; subtitle?: string; actions?: ReactNode }

/** The big title at the top of each tab, with optional round buttons on the right. */
export function PageHeader({ title, subtitle, actions }: Props) {
  return (
    <header className="mb-5 flex items-start justify-between gap-3 pt-2">
      <div>
        <h1 className="text-3xl leading-tight font-extrabold">{title}</h1>
        {subtitle && <p className="text-muted">{subtitle}</p>}
      </div>
      {actions && <div className="flex gap-2">{actions}</div>}
    </header>
  )
}
