import type { DayEvent } from '../api/today'
import { cx } from '../lib/cx'
import { planPill, rideSummary } from '../lib/plan'
import { formatTime } from '../lib/time'
import { PlanIcon } from './PlanIcon'
import { StatusPill } from './ui/StatusPill'

/** One event in a list: its time and title, when to leave and what to take, and the status of the plan. */
/** @param onSelect When given, the whole row is a button that opens the event. */
export function EventRow({ event, onSelect }: { event: DayEvent; onSelect?: (event: DayEvent) => void }) {
  const { plan, state } = event
  const rides = plan ? rideSummary(plan.rides) : ''

  const details = [
    plan?.leaveAt ? `leave ${formatTime(plan.leaveAt)}` : null,
    rides || null,
    event.place.name,
  ].filter(Boolean)

  const pill = plan
    ? planPill(plan)
    : state === 'inProgress'
      ? ({ tone: 'info', label: 'Now' } as const)
      : state === 'over'
        ? ({ tone: 'neutral', label: 'Done' } as const)
        : null

  const content = (
    <>
      <span className="grid size-12 shrink-0 place-items-center rounded-2xl bg-terracotta-soft text-terracotta">
        <PlanIcon plan={plan} className="size-6" />
      </span>
      <div className="min-w-0 flex-1 text-left">
        <p className="truncate font-extrabold">
          {formatTime(event.start)} {event.title}
        </p>
        <p className="text-sm text-muted">{details.join(' · ')}</p>
      </div>
      {pill && <StatusPill tone={pill.tone}>{pill.label}</StatusPill>}
    </>
  )

  return (
    <li className={cx(state === 'over' && 'opacity-70')}>
      {onSelect ? (
        <button type="button" onClick={() => onSelect(event)} className="flex min-h-16 w-full items-center gap-3 p-4 text-left active:bg-sand">
          {content}
        </button>
      ) : (
        <div className="flex items-center gap-3 p-4">{content}</div>
      )}
    </li>
  )
}
