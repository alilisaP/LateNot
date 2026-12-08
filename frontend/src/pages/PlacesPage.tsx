import { MapPin } from 'lucide-react'
import { EmptyState } from '../components/EmptyState'
import { PageHeader } from '../components/PageHeader'

export function PlacesPage() {
  return (
    <>
      <PageHeader title="Places" />
      <EmptyState icon={MapPin} title="Coming soon">
        Home, school and the other places you go to, and which one trips start from.
      </EmptyState>
    </>
  )
}
