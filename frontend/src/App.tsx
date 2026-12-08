import { Route, Routes } from 'react-router'
import { AppShell } from './components/AppShell'
import { CalendarImportPage } from './pages/CalendarImportPage'
import { CalendarPage } from './pages/CalendarPage'
import { DesignPage } from './pages/DesignPage'
import { NotFoundPage } from './pages/NotFoundPage'
import { PlacesPage } from './pages/PlacesPage'
import { RoutePage } from './pages/RoutePage'
import { SettingsPage } from './pages/SettingsPage'
import { TodayPage } from './pages/TodayPage'

export default function App() {
  return (
    <Routes>
      <Route element={<AppShell />}>
        <Route index element={<TodayPage />} />
        <Route path="calendar" element={<CalendarPage />} />
        <Route path="calendar/import" element={<CalendarImportPage />} />
        <Route path="places" element={<PlacesPage />} />
        <Route path="settings" element={<SettingsPage />} />
        <Route path="route" element={<RoutePage />} />
        {/* A style sheet for judging the theme on a real phone; not part of the production app. */}
        {import.meta.env.DEV && <Route path="design" element={<DesignPage />} />}
        <Route path="*" element={<NotFoundPage />} />
      </Route>
    </Routes>
  )
}
