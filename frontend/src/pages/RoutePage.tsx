import { Navigation } from 'lucide-react'
import { EmptyState } from '../components/EmptyState'
import { PageHeader } from '../components/PageHeader'

export function RoutePage() {
  return (
    <>
      <PageHeader title="Take me there" />
      <EmptyState icon={Navigation} title="Coming soon">
        The best route for your next trip, drawn on the map, will be here.
      </EmptyState>
    </>
  )
}
