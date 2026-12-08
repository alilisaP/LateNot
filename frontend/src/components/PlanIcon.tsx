import { Bus, CalendarClock, Footprints, Train, TrainFront, TramFront } from 'lucide-react'
import type { DayPlan } from '../api/today'
import { planIconKind } from '../lib/plan'

/** The small icon for an event: the first vehicle of its journey. */
export function PlanIcon({ plan, className }: { plan: DayPlan | null; className?: string }) {
  switch (planIconKind(plan)) {
    case 'tram':
      return <TramFront aria-hidden className={className} />
    case 'bus':
      return <Bus aria-hidden className={className} />
    case 'metro':
      return <TrainFront aria-hidden className={className} />
    case 'train':
      return <Train aria-hidden className={className} />
    case 'walk':
      return <Footprints aria-hidden className={className} />
    default:
      return <CalendarClock aria-hidden className={className} />
  }
}
