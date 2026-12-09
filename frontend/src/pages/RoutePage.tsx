import { CalendarClock, MapPinOff, RefreshCw } from 'lucide-react'
import { lazy, Suspense, useMemo } from 'react'
import { useSearchParams } from 'react-router'
import { ApiError } from '../api/client'
import { useDay } from '../api/events'
import { type RouteLegDto, type RoutePlanDto, useRoutePlan } from '../api/route'
import { useToday } from '../api/today'
import { EmptyState } from '../components/EmptyState'
import { ModeIcon } from '../components/ModeIcon'
import { PageHeader } from '../components/PageHeader'
import { Button } from '../components/ui/Button'
import { ButtonLink } from '../components/ui/ButtonLink'
import { Card } from '../components/ui/Card'
import { IconButton } from '../components/ui/IconButton'
import { addDays } from '../lib/calendar'
import { cx } from '../lib/cx'
import { endpoints, legColor, legDetail, legExit, legLines, legMinutes, legTitle, rideStops } from '../lib/route'
import { formatTime, inText, minutesBetween } from '../lib/time'
import { useNow } from '../lib/useNow'

// The map library is large and only this screen needs it: it is fetched when the screen is first opened.
const RouteMap = lazy(() => import('../components/RouteMap').then((m) => ({ default: m.RouteMap })))

/** Take me there: the best journey for one event, drawn on a map. Without an event in the address, the next one coming up. */
export function RoutePage() {
  const [params] = useSearchParams()
  const eventId = params.get('event')
  return eventId ? <RouteFor eventId={eventId} at={params.get('at')} /> : <NextEventRoute />
}

function Loading({ label }: { label: string }) {
  return (
    <div aria-busy="true" aria-label={label} className="flex animate-pulse flex-col gap-4">
      <div className="h-[48dvh] rounded-card bg-sand" />
      <div className="h-32 rounded-card bg-sand" />
    </div>
  )
}

function Problem({ title, children, action }: { title: string; children: React.ReactNode; action?: React.ReactNode }) {
  return (
    <Card className="flex flex-col items-center gap-3 text-center">
      <h2 className="text-lg font-extrabold">{title}</h2>
      <p className="text-muted">{children}</p>
      {action}
    </Card>
  )
}

/** "The next event": the first one still to come today, or else tomorrow's first. */
function NextEventRoute() {
  const today = useToday()
  const nextToday = today.data?.events.find((e) => e.state === 'upcoming')
  const tomorrowDate = today.data ? addDays(today.data.date, 1) : ''
  const tomorrow = useDay(tomorrowDate, Boolean(today.data) && !nextToday)
  const next = nextToday ?? tomorrow.data?.events.find((e) => e.state === 'upcoming')

  if (next) return <RouteFor eventId={next.eventId} at={next.start} />

  const waiting = today.isPending || (Boolean(today.data) && !nextToday && tomorrow.isPending)
  const failed = today.error ?? tomorrow.error
  return (
    <>
      <PageHeader title="Take me there" />
      {waiting && !failed && <Loading label="Looking for your next event" />}
      {failed && (
        <Problem
          title="Couldn't look up your events"
          action={
            <Button variant="soft" onClick={() => void (today.error ? today.refetch() : tomorrow.refetch())}>
              Try again
            </Button>
          }
        >
          {failed instanceof ApiError ? failed.message : 'Something went wrong.'}
        </Problem>
      )}
      {!waiting && !failed && (
        <>
          <EmptyState icon={CalendarClock} title="Nothing coming up">
            There is no event today or tomorrow to go to. Add one and the best route shows up here.
          </EmptyState>
          <div className="mt-4 flex justify-center">
            <ButtonLink variant="honey" to="/calendar">
              Open calendar
            </ButtonLink>
          </div>
        </>
      )}
    </>
  )
}

function RouteFor({ eventId, at }: { eventId: string; at: string | null }) {
  const now = useNow(15_000)
  const { data: plan, error, isPending, isFetching, refetch } = useRoutePlan(eventId, at)

  return (
    <>
      <PageHeader
        title="Take me there"
        subtitle={plan ? `${plan.eventTitle} · ${formatTime(plan.eventStart)} at ${plan.destination.name}` : undefined}
        actions={
          <IconButton label="Refresh" onClick={() => void refetch()} disabled={isFetching}>
            <RefreshCw aria-hidden className={cx('size-5', isFetching && 'animate-spin')} />
          </IconButton>
        }
      />

      {isPending && <Loading label="Finding the best route" />}
      {error && !plan && <RouteProblem error={error} onRetry={() => void refetch()} />}
      {plan && <PlanView plan={plan} now={now} />}
    </>
  )
}

function RouteProblem({ error, onRetry }: { error: unknown; onRetry: () => void }) {
  const status = error instanceof ApiError ? error.status : 0
  if (status === 422)
    return (
      <Problem title="Where do you start?" action={<ButtonLink variant="honey" to="/settings">Open settings</ButtonLink>}>
        Choose a start place in Settings, and the route is planned from there.
      </Problem>
    )
  if (status === 404)
    return (
      <Problem title="That event is gone" action={<ButtonLink variant="soft" to="/">Back to today</ButtonLink>}>
        It may have been deleted or moved. Open it again from Today or the Calendar.
      </Problem>
    )
  return (
    <Problem
      title="Couldn't plan the route"
      action={
        <Button variant="soft" onClick={onRetry}>
          Try again
        </Button>
      }
    >
      {status === 502 ? 'The journey planner is not answering right now.' : error instanceof ApiError ? error.message : 'Something went wrong.'}
    </Problem>
  )
}

function PlanView({ plan, now }: { plan: RoutePlanDto; now: Date }) {
  const { leave } = plan
  const lines = useMemo(() => legLines(leave?.legs ?? []), [leave])
  const stops = useMemo(() => rideStops(leave?.legs ?? []), [leave])
  const { origin, destination } = endpoints(plan)
  const showMap = lines.length > 0 || origin !== null || destination !== null

  return (
    <div className="flex flex-col gap-4">
      {showMap && (
        <Suspense fallback={<div aria-label="Loading the map" className="h-[48dvh] animate-pulse rounded-card bg-sand" />}>
          <RouteMap
            lines={lines}
            stops={stops}
            origin={origin}
            destination={destination}
            className="relative h-[48dvh] overflow-hidden rounded-card bg-sand shadow-card"
          />
        </Suspense>
      )}

      {plan.chain?.stayPut ? (
        <Card tone="sand" className="text-center">
          <h2 className="text-lg font-extrabold">You're already there</h2>
          <p className="text-muted">Your previous event, {plan.chain.previousTitle}, is at the same place. Nothing to travel.</p>
        </Card>
      ) : leave ? (
        <>
          <Summary plan={plan} leave={leave} now={now} />
          <Legs legs={leave.legs} />
        </>
      ) : (
        <Card tone="sand" className="flex flex-col items-center gap-2 text-center">
          <MapPinOff aria-hidden className="size-8 text-muted" />
          <h2 className="text-lg font-extrabold">No journey gets you there in time</h2>
          <p className="text-muted">
            Nothing arrives by {formatTime(plan.arriveBy)} from {plan.origin.name}. Try leaving from somewhere else, or check the timetable data is fresh.
          </p>
        </Card>
      )}
    </div>
  )
}

function Summary({ plan, leave, now }: { plan: RoutePlanDto; leave: NonNullable<RoutePlanDto['leave']>; now: Date }) {
  const minutes = minutesBetween(now, new Date(leave.leaveAt))
  return (
    <Card tone="hero" className="flex flex-col gap-1" aria-label="When to leave">
      <p className="text-sm font-extrabold tracking-wide uppercase">Leave {inText(minutes)}</p>
      <p className="text-5xl font-extrabold">{formatTime(leave.leaveAt)}</p>
      <p className="font-bold">
        From {plan.origin.name}
        {plan.chain && ` · after ${plan.chain.previousTitle}`}
      </p>
      <p className="font-bold">
        Arrive {formatTime(leave.arrivesAt)} · {leave.slackMinutes} min to spare
        {leave.transfers > 0 && ` · ${leave.transfers === 1 ? '1 transfer' : `${leave.transfers} transfers`}`}
      </p>
    </Card>
  )
}

function Legs({ legs }: { legs: RouteLegDto[] }) {
  return (
    <Card flush>
      <ol aria-label="Steps" className="divide-y divide-line">
        {legs.map((leg, i) => (
          <li key={`${i}-${leg.start}`} className="flex items-center gap-3 px-4 py-3">
            <span className="grid size-10 shrink-0 place-items-center rounded-full text-white" style={{ backgroundColor: legColor(leg.mode) }}>
              <ModeIcon mode={leg.mode} className="size-5" />
            </span>
            <div className="min-w-0 flex-1">
              <p className="font-extrabold">{legTitle(leg)}</p>
              <p className="truncate text-muted">{legDetail(leg)}</p>
              {legExit(leg) && <p className="font-bold">{legExit(leg)}</p>}
            </div>
            <div className="shrink-0 text-right">
              <p className="font-extrabold">{formatTime(leg.start)}</p>
              <p className="text-muted">{legMinutes(leg)} min</p>
              {legExit(leg) && <p className="text-sm text-muted">arr. {formatTime(leg.end)}</p>}
            </div>
          </li>
        ))}
      </ol>
    </Card>
  )
}

