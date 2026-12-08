import { monthGrid, shortDayLabel, WEEKDAYS } from '../lib/calendar'
import { cx } from '../lib/cx'

type Props = {
  month: string
  selected: string
  today: string
  /** Events per date, for the dots. */
  marks: Map<string, number>
  onSelect: (date: string) => void
}

/** A month as a grid of days, Monday first. Each day says how many events it has, in dots and in words. */
export function MonthGrid({ month, selected, today, marks, onSelect }: Props) {
  return (
    <div>
      <div className="mb-1 grid grid-cols-7 text-center text-xs font-extrabold text-muted" aria-hidden>
        {WEEKDAYS.map((d) => (
          <span key={d}>{d}</span>
        ))}
      </div>

      <div className="grid grid-cols-7 gap-y-1">
        {monthGrid(month).map(({ date, inMonth }) => {
          const count = marks.get(date) ?? 0
          const isSelected = date === selected
          const isToday = date === today
          const label = `${shortDayLabel(date)}${isToday ? ', today' : ''}, ${count === 0 ? 'no events' : count === 1 ? '1 event' : `${count} events`}`

          return (
            <button
              key={date}
              type="button"
              aria-label={label}
              aria-pressed={isSelected}
              onClick={() => onSelect(date)}
              className="mx-auto flex h-12 w-11 flex-col items-center justify-center gap-0.5 rounded-2xl"
            >
              <span
                className={cx(
                  'grid size-8 place-items-center rounded-full text-base font-extrabold transition',
                  isSelected ? 'bg-terracotta text-white' : isToday ? 'bg-honey-soft text-honey-deep' : inMonth ? 'text-ink' : 'text-muted/70',
                )}
              >
                {Number(date.slice(8))}
              </span>
              <span className="flex h-1.5 gap-0.5" aria-hidden>
                {Array.from({ length: Math.min(count, 3) }, (_, i) => (
                  <span key={i} className={cx('size-1.5 rounded-full', isSelected ? 'bg-terracotta' : 'bg-honey')} />
                ))}
              </span>
            </button>
          )
        })}
      </div>
    </div>
  )
}
