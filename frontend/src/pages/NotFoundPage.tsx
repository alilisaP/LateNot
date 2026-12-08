import { SearchX } from 'lucide-react'
import { Link } from 'react-router'
import { EmptyState } from '../components/EmptyState'
import { PageHeader } from '../components/PageHeader'

export function NotFoundPage() {
  return (
    <>
      <PageHeader title="Not found" />
      <EmptyState icon={SearchX} title="There is nothing here">
        <Link to="/" className="font-extrabold text-terracotta underline">
          Back to Today
        </Link>
      </EmptyState>
    </>
  )
}
