import { Button } from './ui/Button'

type Props = {
  title: string
  question: string
  /** Names the date, so the choice is clear: "Just this one (Tuesday, 8 December)". */
  thisLabel: string
  onThis: () => void
  onAll: () => void
  onCancel: () => void
  busy?: boolean
}

/** The question every repeating event asks before it is changed or deleted: just this one, or all of them? */
export function ScopeQuestion({ title, question, thisLabel, onThis, onAll, onCancel, busy }: Props) {
  return (
    <div className="flex flex-col gap-3">
      <h3 className="text-xl font-extrabold">{title}</h3>
      <p className="text-muted">{question}</p>
      <Button variant="soft" onClick={onThis} disabled={busy}>
        {thisLabel}
      </Button>
      <Button variant="soft" onClick={onAll} disabled={busy}>
        All events in the series
      </Button>
      <Button variant="ghost" onClick={onCancel} disabled={busy}>
        Cancel
      </Button>
    </div>
  )
}
