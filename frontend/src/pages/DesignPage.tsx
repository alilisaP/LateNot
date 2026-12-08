import { Bell, Bus, Search, TramFront } from 'lucide-react'
import { useState } from 'react'
import { PageHeader } from '../components/PageHeader'
import { Button } from '../components/ui/Button'
import { Card } from '../components/ui/Card'
import { Chip } from '../components/ui/Chip'
import { IconButton } from '../components/ui/IconButton'
import { StatusPill } from '../components/ui/StatusPill'

const swatches = [
  'cream', 'surface', 'sand', 'line', 'ink', 'muted', 'honey', 'honey-soft', 'honey-deep',
  'terracotta', 'terracotta-soft', 'hero-from', 'hero-to', 'sage', 'sage-soft', 'brick', 'brick-soft', 'sun', 'sun-soft',
]

function Swatch({ name }: { name: string }) {
  return (
    <div className="flex items-center gap-3">
      <span className="size-10 shrink-0 rounded-xl border border-line" style={{ background: `var(--color-${name})` }} />
      <div className="text-sm leading-tight">
        <p className="font-extrabold">{name}</p>
        {/* The hex value comes from the browser, so this page can never disagree with the style sheet. */}
        <p
          className="text-muted"
          ref={(el) => {
            if (el) el.textContent = getComputedStyle(document.documentElement).getPropertyValue(`--color-${name}`).trim()
          }}
        />
      </div>
    </div>
  )
}

function Section({ title, children }: { title: string; children: React.ReactNode }) {
  return (
    <section className="mb-7">
      <h2 className="mb-3 text-xl font-extrabold">{title}</h2>
      {children}
    </section>
  )
}

/** Every building block on one page, so the theme can be judged on a real phone. Development only. */
export function DesignPage() {
  const [repeat, setRepeat] = useState('none')

  return (
    <>
      <PageHeader
        title="Design"
        subtitle="Sample data, development only"
        actions={
          <>
            <IconButton label="Search"><Search aria-hidden className="size-5" /></IconButton>
            <IconButton label="Notifications"><Bell aria-hidden className="size-5" /></IconButton>
          </>
        }
      />

      <Section title="Next up (sample)">
        <Card tone="hero" className="flex flex-col gap-3">
          <p className="text-sm font-extrabold tracking-wide uppercase">Next up · leave in 23 min</p>
          <p className="text-5xl font-extrabold">08:15</p>
          <p className="text-lg font-bold">Lecture · PJATK</p>
          <div className="flex items-center justify-between gap-3">
            <StatusPill tone="ok">On time</StatusPill>
            <Button variant="honey">Show route</Button>
          </div>
        </Card>
      </Section>

      <Section title="List rows (sample)">
        <Card flush className="divide-y divide-line">
          {[
            { icon: Bus, time: '12:00', title: 'Gym', meta: 'leave 11:25 · Bus 181', tone: 'ok' as const, status: 'On time' },
            { icon: TramFront, time: '18:30', title: 'Dentist', meta: 'leave 17:40 · Tram 10', tone: 'late' as const, status: '+6 min' },
          ].map(({ icon: Icon, ...row }) => (
            <div key={row.title} className="flex items-center gap-3 p-4">
              <span className="grid size-12 shrink-0 place-items-center rounded-2xl bg-terracotta-soft text-terracotta">
                <Icon aria-hidden className="size-6" />
              </span>
              <div className="min-w-0 flex-1">
                <p className="font-extrabold">{row.time} {row.title}</p>
                <p className="text-sm text-muted">{row.meta}</p>
              </div>
              <StatusPill tone={row.tone}>{row.status}</StatusPill>
            </div>
          ))}
        </Card>
      </Section>

      <Section title="Buttons">
        <div className="flex flex-wrap gap-3">
          <Button>Primary</Button>
          <Button variant="honey">Honey</Button>
          <Button variant="soft">Soft</Button>
          <Button variant="ghost">Ghost</Button>
          <Button disabled>Disabled</Button>
        </div>
      </Section>

      <Section title="Chips and status">
        <div className="mb-3 flex flex-wrap gap-2">
          {['none', 'daily', 'weekly'].map((option) => (
            <Chip key={option} selected={repeat === option} onClick={() => setRepeat(option)}>{option}</Chip>
          ))}
        </div>
        <div className="flex flex-wrap gap-2">
          <StatusPill tone="ok">On time</StatusPill>
          <StatusPill tone="late">+8 min</StatusPill>
          <StatusPill tone="warn">2 notices</StatusPill>
          <StatusPill tone="info">Recurring</StatusPill>
          <StatusPill tone="neutral">Checking…</StatusPill>
        </div>
      </Section>

      <Section title="Colours">
        <div className="grid grid-cols-2 gap-3">
          {swatches.map((name) => <Swatch key={name} name={name} />)}
        </div>
      </Section>
    </>
  )
}
