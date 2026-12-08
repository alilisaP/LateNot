import { CalendarDays, House, MapPin, Navigation, Settings, type LucideIcon } from 'lucide-react'
import { Link, NavLink } from 'react-router'
import { cx } from '../lib/cx'

type Tab = { to: string; label: string; icon: LucideIcon; end?: boolean }

const left: Tab[] = [
  { to: '/', label: 'Today', icon: House, end: true },
  { to: '/calendar', label: 'Calendar', icon: CalendarDays },
]
const right: Tab[] = [
  { to: '/places', label: 'Places', icon: MapPin },
  { to: '/settings', label: 'Settings', icon: Settings },
]

function TabLink({ to, label, icon: Icon, end }: Tab) {
  return (
    <NavLink to={to} end={end} className="flex min-h-14 flex-col items-center justify-center gap-0.5 text-[11px] font-extrabold">
      {({ isActive }) => (
        <>
          <span
            className={cx(
              'grid h-8 w-14 place-items-center rounded-full transition',
              isActive ? 'bg-honey-soft text-honey-deep' : 'text-muted',
            )}
          >
            <Icon aria-hidden className="size-5" strokeWidth={isActive ? 2.6 : 2.1} />
          </span>
          <span className={isActive ? 'text-honey-deep' : 'text-muted'}>{label}</span>
        </>
      )}
    </NavLink>
  )
}

/** The floating pill at the bottom: four tabs, and the round "take me there" button standing out of the middle. */
export function TabBar() {
  return (
    <nav
      aria-label="Main"
      className="pointer-events-none fixed inset-x-0 bottom-0 z-30 flex justify-center px-4 pb-[max(0.75rem,env(safe-area-inset-bottom))]"
    >
      <div className="pointer-events-auto relative grid w-full max-w-md grid-cols-5 items-center rounded-[28px] border border-line bg-surface px-1 py-1.5 shadow-float">
        {left.map((tab) => (
          <TabLink key={tab.to} {...tab} />
        ))}
        <span aria-hidden /> {/* room for the centre button */}
        {right.map((tab) => (
          <TabLink key={tab.to} {...tab} />
        ))}

        <Link
          to="/route"
          aria-label="Take me there: the best route now"
          className="absolute -top-7 left-1/2 grid size-16 -translate-x-1/2 place-items-center rounded-full bg-honey text-ink shadow-float ring-4 ring-cream transition active:brightness-95"
        >
          <Navigation aria-hidden className="size-7" strokeWidth={2.4} />
        </Link>
      </div>
    </nav>
  )
}
