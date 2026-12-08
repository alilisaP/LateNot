import { TriangleAlert } from 'lucide-react'
import type { DayEvent } from '../api/today'
import { noticeText, planPill, rideSummary, routeLink } from '../lib/plan'
import { formatTime, inText, minutesBetween } from '../lib/time'
import { ButtonLink } from './ui/ButtonLink'
import { Card } from './ui/Card'
import { StatusPill } from './ui/StatusPill'

/** The big card at the top of Today: the next event, when to leave for it, and a button to see the route. */
export function NextUpCard({ event, now }: { event: DayEvent; now: Date }) {
  const { plan } = event
  const leaveAt = plan?.leaveAt ?? null
  const headline = leaveAt
    ? `Leave ${inText(minutesBetween(now, new Date(leaveAt)))}`
    : `Starts ${inText(minutesBetween(now, new Date(event.start)))}`
  const rides = plan ? rideSummary(plan.rides) : ''
  const pill = plan ? planPill(plan) : null

  return (
    <Card tone="hero" className="flex flex-col gap-2" aria-label="Next up">
      <p className="text-sm font-extrabold tracking-wide uppercase">Next up · {headline}</p>
      <p className="text-5xl font-extrabold">{formatTime(leaveAt ?? event.start)}</p>
      <div>
        <p className="text-xl font-extrabold">{event.title}</p>
        <p className="font-bold">
          at {event.place.name} · starts {formatTime(event.start)}
        </p>
        {plan?.chain && !plan.chain.stayPut && <p className="font-bold">From {plan.originName}, after {plan.chain.previousTitle}</p>}
        {rides && plan?.arrivesAt && (
          <p className="font-bold">
            {rides} · arrive {formatTime(plan.arrivesAt)}
          </p>
        )}
        {plan && leaveAt && !rides && <p className="font-bold">Walk {plan.walkMinutes} min</p>}
      </div>

      <div className="mt-2 flex flex-wrap items-center justify-between gap-3">
        <div className="flex flex-wrap gap-2">
          {pill && <StatusPill tone={pill.tone}>{pill.label}</StatusPill>}
          {plan && plan.alerts.length > 0 && (
            <StatusPill tone="warn">
              <TriangleAlert aria-hidden className="size-4" />
              {noticeText(plan.alerts.length)}
            </StatusPill>
          )}
        </div>

        {leaveAt && (
          <ButtonLink variant="honey" to={routeLink(event)}>
            Show route
          </ButtonLink>
        )}
        {plan?.status === 'noOrigin' && (
          <ButtonLink variant="honey" to="/places">
            Set home
          </ButtonLink>
        )}
      </div>
    </Card>
  )
}
