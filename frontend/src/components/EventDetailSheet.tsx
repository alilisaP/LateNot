import { CalendarDays, Clock, MapPin, Repeat as RepeatIcon, StickyNote } from 'lucide-react'
import { useState } from 'react'
import { ApiError } from '../api/client'
import { useDeleteEvent, useEvent, useSkipOccurrence, type EventDto } from '../api/events'
import type { DayEvent } from '../api/today'
import { dayLabel } from '../lib/calendar'
import { planPill, rideSummary, routeLink } from '../lib/plan'
import { repeatLabel } from '../lib/repeat'
import { dateOf, timeOf } from '../lib/zoned'
import { ScopeQuestion } from './ScopeQuestion'
import { Sheet } from './Sheet'
import { Button } from './ui/Button'
import { ButtonLink } from './ui/ButtonLink'
import { StatusPill } from './ui/StatusPill'

type Props = {
  event: DayEvent | null
  onClose: () => void
  /** Open the form. For a repeating event the scope says whether it is just this date or the whole series. */
  onEdit: (event: EventDto, scope: 'series' | 'occurrence', occurrence: { start: string; end: string }) => void
}

export function EventDetailSheet({ event, onClose, onEdit }: Props) {
  return (
    <Sheet open={event !== null} onClose={onClose} title={event?.title ?? ''}>
      {event && <Details event={event} onClose={onClose} onEdit={onEdit} />}
    </Sheet>
  )
}

type View = 'details' | 'editScope' | 'deleteScope' | 'deleteAll' | 'deleteOne'

function Details({ event, onClose, onEdit }: { event: DayEvent; onClose: () => void; onEdit: Props['onEdit'] }) {
  const [view, setView] = useState<View>('details')
  const [error, setError] = useState<string | null>(null)
  const { data: full, isPending } = useEvent(event.eventId)
  const skip = useSkipOccurrence()
  const remove = useDeleteEvent()
  const busy = skip.isPending || remove.isPending

  const recurring = !!full?.recurrenceRule
  const imported = !!full?.sourceId
  const occurrence = { start: event.start, end: event.end ?? full?.endUtc ?? event.start }
  const date = dayLabel(dateOf(event.start))
  const plan = event.plan

  async function run(action: () => Promise<unknown>) {
    setError(null)
    try {
      await action()
      onClose()
    } catch (e) {
      setError(e instanceof ApiError ? e.message : 'Something went wrong. Try again.')
      setView('details')
    }
  }

  if (view === 'editScope' && full) {
    return (
      <ScopeQuestion
        title="This event repeats"
        question="Do you want to change just this one, or all of them?"
        thisLabel={`Just this one (${date})`}
        onThis={() => onEdit(full, 'occurrence', occurrence)}
        onAll={() => onEdit(full, 'series', occurrence)}
        onCancel={() => setView('details')}
      />
    )
  }

  if (view === 'deleteScope') {
    return (
      <ScopeQuestion
        title="This event repeats"
        question="Do you want to delete just this one, or all of them?"
        thisLabel={`Just this one (${date})`}
        onThis={() => void run(() => skip.mutateAsync({ id: event.eventId, start: event.start }))}
        onAll={() => setView('deleteAll')}
        onCancel={() => setView('details')}
        busy={busy}
      />
    )
  }

  if (view === 'deleteAll' || view === 'deleteOne') {
    return (
      <div className="flex flex-col gap-3">
        <h3 className="text-xl font-extrabold">{view === 'deleteAll' ? `Delete every “${event.title}”?` : `Delete “${event.title}”?`}</h3>
        <p className="text-muted">{view === 'deleteAll' ? 'Every date of this series will be removed.' : 'This cannot be undone.'}</p>
        <Button variant="danger" disabled={busy} onClick={() => void run(() => remove.mutateAsync(event.eventId))}>
          {busy ? 'Deleting…' : view === 'deleteAll' ? 'Delete all' : 'Delete'}
        </Button>
        <Button variant="ghost" disabled={busy} onClick={() => setView('details')}>
          Keep {view === 'deleteAll' ? 'them' : 'it'}
        </Button>
      </div>
    )
  }

  return (
    <div className="flex flex-col gap-4">
      <ul className="flex flex-col gap-2.5 font-bold">
        <li className="flex items-center gap-3">
          <CalendarDays aria-hidden className="size-5 shrink-0 text-terracotta" />
          {date}
        </li>
        <li className="flex items-center gap-3">
          <Clock aria-hidden className="size-5 shrink-0 text-terracotta" />
          {timeOf(occurrence.start)}–{timeOf(occurrence.end)}
        </li>
        <li className="flex items-center gap-3">
          <MapPin aria-hidden className="size-5 shrink-0 text-terracotta" />
          {event.place.name}
        </li>
        {recurring && (
          <li className="flex items-center gap-3">
            <RepeatIcon aria-hidden className="size-5 shrink-0 text-terracotta" />
            {repeatLabel(full.recurrenceRule)}
          </li>
        )}
        {full?.notes && (
          <li className="flex items-start gap-3">
            <StickyNote aria-hidden className="mt-0.5 size-5 shrink-0 text-terracotta" />
            <span className="font-normal whitespace-pre-wrap">{full.notes}</span>
          </li>
        )}
      </ul>

      {full && full.arriveEarlyMinutes > 0 && <p className="text-muted">Arrive {full.arriveEarlyMinutes} min early.</p>}

      {plan && (
        <div className="flex flex-wrap items-center gap-2">
          <StatusPill tone={planPill(plan).tone}>{planPill(plan).label}</StatusPill>
          {plan.leaveAt && (
            <span className="font-bold">
              Leave at {timeOf(plan.leaveAt)}
              {plan.rides.length > 0 && ` · ${rideSummary(plan.rides)}`}
            </span>
          )}
        </div>
      )}

      {imported && (
        <p className="rounded-2xl bg-sand p-3 text-muted">
          This event comes from a linked calendar. Change it there: an edit here would be undone by the next sync.
        </p>
      )}

      {error && (
        <p role="alert" className="rounded-2xl bg-brick-soft p-3 font-bold text-brick">
          {error}
        </p>
      )}

      <div className="flex flex-col gap-2">
        {event.state === 'upcoming' && plan?.leaveAt && (
          <ButtonLink variant="honey" to={routeLink(event)}>
            Show route
          </ButtonLink>
        )}
        {!imported && (
          <div className="grid grid-cols-2 gap-2">
            <Button variant="soft" disabled={isPending || !full} onClick={() => (recurring ? setView('editScope') : full && onEdit(full, 'series', occurrence))}>
              Edit
            </Button>
            <Button variant="soft" disabled={isPending || !full} onClick={() => setView(recurring ? 'deleteScope' : 'deleteOne')}>
              Delete
            </Button>
          </div>
        )}
      </div>
    </div>
  )
}
