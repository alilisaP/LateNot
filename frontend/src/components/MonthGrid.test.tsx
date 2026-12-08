import { render, screen } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { vi } from 'vitest'
import { MonthGrid } from './MonthGrid'

const marks = new Map([['2026-12-08', 1], ['2026-12-09', 3], ['2026-12-10', 7]])

function show(selected = '2026-12-08', onSelect = vi.fn()) {
  render(<MonthGrid month="2026-12" selected={selected} today="2026-12-08" marks={marks} onSelect={onSelect} />)
  return onSelect
}

describe('MonthGrid', () => {
  it('shows six weeks of days, Monday first', () => {
    show()
    expect(screen.getAllByRole('button')).toHaveLength(42)
    expect(screen.getByText('Mon')).toBeInTheDocument()
    expect(screen.getAllByRole('button')[0]).toHaveAccessibleName(/^30 November/) // the Monday before 1 December
  })

  it('says in words how many events a day has, and which day is today', () => {
    show()
    expect(screen.getByRole('button', { name: '8 December, today, 1 event' })).toBeInTheDocument()
    expect(screen.getByRole('button', { name: '9 December, 3 events' })).toBeInTheDocument()
    expect(screen.getByRole('button', { name: '11 December, no events' })).toBeInTheDocument()
  })

  it('marks the selected day and only that one', () => {
    show('2026-12-09')
    expect(screen.getByRole('button', { name: '9 December, 3 events' })).toHaveAttribute('aria-pressed', 'true')
    expect(screen.getAllByRole('button', { pressed: true })).toHaveLength(1)
  })

  it('draws at most three dots, however busy the day', () => {
    show()
    const busy = screen.getByRole('button', { name: '10 December, 7 events' })
    expect(busy.querySelectorAll('span[aria-hidden] > span')).toHaveLength(3)
  })

  it('reports the date that was tapped, including a day from the neighbouring month', async () => {
    const onSelect = show()
    await userEvent.click(screen.getByRole('button', { name: '9 December, 3 events' }))
    await userEvent.click(screen.getByRole('button', { name: /^30 November/ }))
    expect(onSelect.mock.calls).toEqual([['2026-12-09'], ['2026-11-30']])
  })
})
