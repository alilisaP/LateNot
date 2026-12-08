import type { SyncReport } from '../api/calendars'
import { reportLines } from './syncReport'

const none: SyncReport = {
  created: 0, updated: 0, removed: 0, skippedNoLocation: 0, skippedPast: 0, allDaySkipped: 0, cancelledSkipped: 0, unresolved: [], pending: 0,
}

describe('reportLines', () => {
  it('says nothing when nothing happened', () => {
    expect(reportLines(none)).toEqual([])
  })

  it('counts what was added, updated and removed', () => {
    expect(reportLines({ ...none, created: 12, updated: 1, removed: 2 })).toEqual(['12 events added', '1 event updated', '2 events removed'])
  })

  it('explains what was left out and why', () => {
    expect(reportLines({ ...none, skippedNoLocation: 3, skippedPast: 1, allDaySkipped: 2, cancelledSkipped: 1 })).toEqual([
      '3 events without a location left out',
      '1 past event left out',
      '2 all-day events left out',
      '1 cancelled event left out',
    ])
  })
})
