import { CalendarClock, CalendarPlus, RefreshCw } from 'lucide-react'
import { useToday } from '../api/today'
import { ApiError } from '../api/client'
import { ConnectionCard } from '../components/ConnectionCard'
import { EmptyState } from '../components/EmptyState'
import { EventRow } from '../components/EventRow'
import { NextUpCard } from '../components/NextUpCard'
import { PageHeader } from '../components/PageHeader'
import { Button } from '../components/ui/Button'
import { ButtonLink } from '../components/ui/ButtonLink'
import { Card } from '../components/ui/Card'
import { IconButton } from '../components/ui/IconButton'
import { cx } from '../lib/cx'
import { formatDay, greetingFor } from '../lib/time'
import { useNow } from '../lib/useNow'

function Section({ title, children }: { title: string; children: React.ReactNode }) {
  return (
    <section>
      <h2 className="mb-2 text-xl font-extrabold">{title}</h2>
      <Card flush>
        <ul className="divide-y divide-line">{children}</ul>
      </Card>
    </section>
  )
}

function Loading() {
  return (
    <div aria-busy="true" aria-label="Loading your day" className="flex animate-pulse flex-col gap-4">
      <div className="h-56 rounded-card bg-sand" />
      <div className="h-24 rounded-card bg-sand" />
    </div>
  )
}

export function TodayPage() {
  const now = useNow(15_000)
  const { data: day, error, isPending, isFetching, refetch } = useToday()

  const events = day?.events ?? []
  const upcoming = events.filter((e) => e.state === 'upcoming')
  const [next, ...later] = upcoming
  const inProgress = events.filter((e) => e.state === 'inProgress')
  const over = events.filter((e) => e.state === 'over')

  return (
    <>
      <PageHeader
        title={greetingFor(now)}
        subtitle={formatDay(now)}
        actions={
          <IconButton label="Refresh" onClick={() => void refetch()} disabled={isFetching}>
            <RefreshCw aria-hidden className={cx('size-5', isFetching && 'animate-spin')} />
          </IconButton>
        }
      />

      <div className="flex flex-col gap-5">
        <ConnectionCard hideWhenConnected />

        {isPending && <Loading />}

        {error && !day && (
          <Card className="flex flex-col items-center gap-3 text-center">
            <h2 className="text-lg font-extrabold">Couldn't load your day</h2>
            <p className="text-muted">{error instanceof ApiError ? error.message : 'Something went wrong.'}</p>
            <Button variant="soft" onClick={() => void refetch()}>
              Try again
            </Button>
          </Card>
        )}

        {day && events.length === 0 && (
          <EmptyState icon={CalendarClock} title="Nothing planned today">
            Add an event and it shows up here with when to leave.
          </EmptyState>
        )}
        {day && events.length === 0 && (
          <ButtonLink variant="honey" to="/calendar" className="self-center">
            <CalendarPlus aria-hidden className="size-5" />
            Open calendar
          </ButtonLink>
        )}

        {day && events.length > 0 && !next && (
          <EmptyState icon={CalendarClock} title="That's everything for today">
            Nothing else is coming up. Have a good evening.
          </EmptyState>
        )}

        {next && <NextUpCard event={next} now={now} />}

        {inProgress.length > 0 && (
          <Section title="Happening now">
            {inProgress.map((e) => (
              <EventRow key={`${e.eventId}-${e.start}`} event={e} />
            ))}
          </Section>
        )}

        {later.length > 0 && (
          <Section title="Later today">
            {later.map((e) => (
              <EventRow key={`${e.eventId}-${e.start}`} event={e} />
            ))}
          </Section>
        )}

        {over.length > 0 && (
          <details className="group">
            <summary className="mb-2 flex min-h-11 cursor-pointer list-none items-center text-xl font-extrabold text-muted">
              Earlier today ({over.length})
            </summary>
            <Card flush>
              <ul className="divide-y divide-line">
                {over.map((e) => (
                  <EventRow key={`${e.eventId}-${e.start}`} event={e} />
                ))}
              </ul>
            </Card>
          </details>
        )}
      </div>
    </>
  )
}
