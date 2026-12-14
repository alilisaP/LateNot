import { CalendarClock, CalendarSync, ChevronLeft, ChevronRight, Plus } from 'lucide-react'
import { useMemo, useState } from 'react'
import { useDay, useMonthEvents, type EventDto } from '../api/events'
import type { DayEvent } from '../api/today'
import { EmptyState } from '../components/EmptyState'
import { EventDetailSheet } from '../components/EventDetailSheet'
import { EventFormSheet } from '../components/EventFormSheet'
import { EventRow } from '../components/EventRow'
import { MonthGrid } from '../components/MonthGrid'
import { PageHeader } from '../components/PageHeader'
import { Button } from '../components/ui/Button'
import { Card } from '../components/ui/Card'
import { Chip } from '../components/ui/Chip'
import { IconButton } from '../components/ui/IconButton'
import { IconLink } from '../components/ui/IconLink'
import { addMonths, countByDate, dayLabel, firstOf, monthLabel, monthOf } from '../lib/calendar'
import type { FormMode } from '../lib/eventForm'
import { useNow } from '../lib/useNow'
import { dateOf } from '../lib/zoned'
import { ApiError } from '../api/client'

export function CalendarPage() {
  const now = useNow(30_000)
  const today = dateOf(now)

  const [month, setMonth] = useState(() => monthOf(dateOf(new Date())))
  const [selected, setSelected] = useState(() => dateOf(new Date()))
  const [detail, setDetail] = useState<DayEvent | null>(null)
  const [form, setForm] = useState<FormMode | null>(null)

  const monthEvents = useMonthEvents(month)
  const day = useDay(selected)
  const marks = useMemo(() => countByDate(monthEvents.data ?? []), [monthEvents.data])

  function goToMonth(target: string) {
    setMonth(target)
    // Land on today when going to the current month, otherwise on the 1st.
    setSelected(target === monthOf(today) ? today : firstOf(target))
  }

  function select(date: string) {
    setSelected(date)
    setMonth(monthOf(date)) // a day from the next or previous month brings its month along
  }

  function edit(event: EventDto, scope: 'series' | 'occurrence', occurrence: { start: string; end: string }) {
    setDetail(null)
    setForm({ kind: 'edit', event, scope, occurrence })
  }

  const events = day.data?.events ?? []

  return (
    <>
      <PageHeader
        title="Calendar"
        actions={
          <>
            <IconLink label="Import a calendar" to="/calendar/import">
              <CalendarSync aria-hidden className="size-5" />
            </IconLink>
            <IconButton label="Add event" tone="honey" onClick={() => setForm({ kind: 'create', date: selected })}>
              <Plus aria-hidden className="size-6" strokeWidth={2.6} />
            </IconButton>
          </>
        }
      />

      <div className="flex flex-col gap-5">
        <Card className="flex flex-col gap-3 p-4">
          <div className="flex items-center justify-between gap-2">
            <IconButton label="Previous month" onClick={() => goToMonth(addMonths(month, -1))}>
              <ChevronLeft aria-hidden className="size-5" />
            </IconButton>
            <h2 className="text-xl font-extrabold" aria-live="polite">
              {monthLabel(month)}
            </h2>
            <IconButton label="Next month" onClick={() => goToMonth(addMonths(month, 1))}>
              <ChevronRight aria-hidden className="size-5" />
            </IconButton>
          </div>

          <MonthGrid month={month} selected={selected} today={today} marks={marks} onSelect={select} />

          {(selected !== today || month !== monthOf(today)) && (
            <Chip className="self-center" onClick={() => goToMonth(monthOf(today))}>
              Back to today
            </Chip>
          )}
        </Card>

        <section aria-labelledby="agenda-title">
          <h2 id="agenda-title" className="mb-2 text-xl font-extrabold">
            {dayLabel(selected)}
          </h2>

          {day.isPending && <div aria-busy="true" aria-label="Loading the day" className="h-24 animate-pulse rounded-card bg-sand" />}

          {day.error && !day.data && (
            <Card className="flex flex-col items-center gap-3 text-center">
              <p className="text-muted">{day.error instanceof ApiError ? day.error.message : 'Could not load this day.'}</p>
              <Button variant="soft" onClick={() => void day.refetch()}>
                Try again
              </Button>
            </Card>
          )}

          {day.data && events.length === 0 && (
            <div className="flex flex-col items-center gap-3">
              <EmptyState icon={CalendarClock} title="Nothing on this day">
                Add an event and it shows up here with when to leave.
              </EmptyState>
              <Button variant="honey" onClick={() => setForm({ kind: 'create', date: selected })}>
                <Plus aria-hidden className="size-5" />
                Add an event
              </Button>
            </div>
          )}

          {events.length > 0 && (
            <Card flush>
              <ul className="divide-y divide-line">
                {events.map((e) => (
                  <EventRow key={`${e.eventId}-${e.start}`} event={e} onSelect={setDetail} />
                ))}
              </ul>
            </Card>
          )}

          {events.length > 0 && (
            <div className="mt-3 flex justify-center">
              <Button variant="soft" onClick={() => setForm({ kind: 'create', date: selected })}>
                <Plus aria-hidden className="size-5" />
                Add another event
              </Button>
            </div>
          )}
        </section>
      </div>

      <EventDetailSheet event={detail} onClose={() => setDetail(null)} onEdit={edit} />
      <EventFormSheet mode={form} onClose={() => setForm(null)} />
    </>
  )
}
