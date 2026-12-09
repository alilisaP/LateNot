import { Bus, Footprints, Train, TrainFront, TramFront } from 'lucide-react'

/** The icon for one leg of a journey, by the planner's mode name. */
export function ModeIcon({ mode, className }: { mode: string; className?: string }) {
  switch (mode) {
    case 'Tram':
      return <TramFront aria-hidden className={className} />
    case 'Bus':
      return <Bus aria-hidden className={className} />
    case 'Subway':
      return <TrainFront aria-hidden className={className} />
    case 'Rail':
      return <Train aria-hidden className={className} />
    default:
      return <Footprints aria-hidden className={className} />
  }
}
