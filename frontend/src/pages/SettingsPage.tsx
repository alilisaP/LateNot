import { Settings } from 'lucide-react'
import { EmptyState } from '../components/EmptyState'
import { PageHeader } from '../components/PageHeader'

export function SettingsPage() {
  return (
    <>
      <PageHeader title="Settings" />
      <EmptyState icon={Settings} title="Coming soon">
        How much time to leave as a buffer, your Telegram link and your calendar links.
      </EmptyState>
    </>
  )
}
