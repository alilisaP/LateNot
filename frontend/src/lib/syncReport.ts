import type { SyncReport } from '../api/calendars'

/** "12 events added, 3 skipped": what a sync did, in words. */
export function reportLines(r: SyncReport): string[] {
  const plural = (n: number, one: string, many = `${one}s`) => `${n} ${n === 1 ? one : many}`
  const lines = [
    r.created > 0 && `${plural(r.created, 'event')} added`,
    r.updated > 0 && `${plural(r.updated, 'event')} updated`,
    r.removed > 0 && `${plural(r.removed, 'event')} removed`,
    r.skippedNoLocation > 0 && `${plural(r.skippedNoLocation, 'event')} without a location left out`,
    r.skippedPast > 0 && `${plural(r.skippedPast, 'past event')} left out`,
    r.allDaySkipped > 0 && `${plural(r.allDaySkipped, 'all-day event')} left out`,
    r.cancelledSkipped > 0 && `${plural(r.cancelledSkipped, 'cancelled event')} left out`,
  ]
  return lines.filter((l): l is string => !!l)
}
