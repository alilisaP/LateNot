import { Outlet } from 'react-router'
import { TabBar } from './TabBar'

/** The phone-sized column every screen lives in (centred on a big screen), with the tab bar floating over its bottom. */
export function AppShell() {
  return (
    <>
      <main className="mx-auto min-h-dvh w-full max-w-md px-4 pt-[max(1rem,env(safe-area-inset-top))] pb-[calc(8rem+env(safe-area-inset-bottom))]">
        <Outlet />
      </main>
      <TabBar />
    </>
  )
}
