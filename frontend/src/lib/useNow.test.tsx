import { act, renderHook } from '@testing-library/react'
import { afterEach, beforeEach, vi } from 'vitest'
import { greetingFor } from './time'
import { useNow } from './useNow'

beforeEach(() => vi.useFakeTimers())
afterEach(() => vi.useRealTimers())

describe('useNow', () => {
  it('starts with the current time', () => {
    vi.setSystemTime(new Date('2026-12-08T10:00:00Z'))
    const { result } = renderHook(() => useNow())
    expect(result.current.toISOString()).toBe('2026-12-08T10:00:00.000Z')
  })

  it('moves on by itself, so a greeting changes when the time of day does', () => {
    vi.setSystemTime(new Date('2026-12-08T10:59:00Z'))
    const { result } = renderHook(() => useNow(30_000))
    expect(greetingFor(result.current)).toBe('Good morning')

    act(() => {
      vi.advanceTimersByTime(90_000)
    })

    expect(greetingFor(result.current)).toBe('Good afternoon')
  })

  it('refreshes at once when the app comes back to the front', () => {
    vi.setSystemTime(new Date('2026-12-08T10:00:00Z'))
    const { result } = renderHook(() => useNow(10 * 60_000))

    vi.setSystemTime(new Date('2026-12-08T15:00:00Z'))
    act(() => {
      document.dispatchEvent(new Event('visibilitychange'))
    })

    expect(result.current.toISOString()).toBe('2026-12-08T15:00:00.000Z')
  })

  it('stops ticking and listening when it goes away', () => {
    const remove = vi.spyOn(document, 'removeEventListener')
    const { unmount } = renderHook(() => useNow())

    unmount()

    expect(remove).toHaveBeenCalledWith('visibilitychange', expect.any(Function))
    expect(vi.getTimerCount()).toBe(0)
  })
})
