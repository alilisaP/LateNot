import type { LucideIcon } from 'lucide-react'
import type { ReactNode } from 'react'
import { Card } from './ui/Card'

type Props = { icon: LucideIcon; title: string; children?: ReactNode }

export function EmptyState({ icon: Icon, title, children }: Props) {
  return (
    <Card tone="sand" className="flex flex-col items-center gap-2 py-8 text-center">
      <span className="grid size-14 place-items-center rounded-full bg-honey-soft text-honey-deep">
        <Icon aria-hidden className="size-7" />
      </span>
      <h2 className="text-lg font-extrabold">{title}</h2>
      {children && <p className="max-w-xs text-muted">{children}</p>}
    </Card>
  )
}
