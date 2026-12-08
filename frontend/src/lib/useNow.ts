import { useEffect, useState } from 'react'

/**
 * The current time, kept fresh: it ticks every <paramref name="everyMs"/> and again the moment the app comes back to the front
 * (a phone app can sit in the background for hours, and "Good morning" must not still be showing at 3 p.m.).
 */
export function useNow(everyMs = 30_000): Date {
  const [now, setNow] = useState(() => new Date())

  useEffect(() => {
    const tick = () => setNow(new Date())
    const timer = setInterval(tick, everyMs)
    const onVisible = () => {
      if (document.visibilityState === 'visible') tick()
    }
    document.addEventListener('visibilitychange', onVisible)
    return () => {
      clearInterval(timer)
      document.removeEventListener('visibilitychange', onVisible)
    }
  }, [everyMs])

  return now
}
