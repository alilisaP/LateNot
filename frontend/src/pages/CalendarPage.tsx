import { CalendarDays } from 'lucide-react'
import { EmptyState } from '../components/EmptyState'
import { PageHeader } from '../components/PageHeader'

export function CalendarPage() {
  return (
    <>
      <PageHeader title="Calendar" />
      <EmptyState icon={CalendarDays} title="Coming soon">
        A month view with the events of each day, adding events and importing a calendar.
      </EmptyState>
    </>
  )
}
