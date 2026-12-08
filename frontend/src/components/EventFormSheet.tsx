import { useState, type FormEvent } from 'react'
import { ApiError } from '../api/client'
import { useCreateEvent, useEditOccurrence, useUpdateEvent } from '../api/events'
import { usePlaces } from '../api/places'
import { formTitle, initialValues, toInput, validate, type FormMode, type FormValues } from '../lib/eventForm'
import { repeatLabel, repeatOf, ruleFor, type Repeat } from '../lib/repeat'
import { Sheet } from './Sheet'
import { Button } from './ui/Button'
import { ButtonLink } from './ui/ButtonLink'
import { Chip } from './ui/Chip'
import { SelectField, TextAreaField, TextField } from './ui/Field'

const ARRIVE_EARLY = [0, 5, 10, 15, 30]

/** "Every week on Tuesdays" names the weekday of the chosen date, so the choice says what it will do. */
function chipLabel(choice: Repeat, date: string): string {
  if (choice === 'custom') return 'Custom (kept as is)'
  if (choice === 'weekdays') return 'Weekdays'
  return repeatLabel(ruleFor(choice, date))
}

type Props = { mode: FormMode | null; onClose: () => void }

/** Add an event, or change one. The form is rebuilt each time the sheet opens, so it never shows the last event's values. */
export function EventFormSheet({ mode, onClose }: Props) {
  return (
    <Sheet open={mode !== null} onClose={onClose} title={mode ? formTitle(mode) : ''}>
      {mode && <EventForm mode={mode} onDone={onClose} />}
    </Sheet>
  )
}

function EventForm({ mode, onDone }: { mode: FormMode; onDone: () => void }) {
  const [values, setValues] = useState<FormValues>(() => initialValues(mode))
  const [tried, setTried] = useState(false)
  const [serverError, setServerError] = useState<string | null>(null)

  const { data: places, isPending: placesLoading } = usePlaces()
  const create = useCreateEvent()
  const update = useUpdateEvent()
  const editOccurrence = useEditOccurrence()
  const saving = create.isPending || update.isPending || editOccurrence.isPending

  // With a single place to choose from there is nothing to choose.
  const effective: FormValues = { ...values, placeId: values.placeId || (places?.length === 1 ? places[0].id : '') }
  const errors = tried ? validate(effective) : {}

  const set = <K extends keyof FormValues>(key: K, value: FormValues[K]) => setValues((v) => ({ ...v, [key]: value }))

  const isSeriesEdit = mode.kind === 'edit' && mode.scope === 'series' && !!mode.event.recurrenceRule
  const canRepeat = mode.kind === 'create' || (mode.kind === 'edit' && mode.scope === 'series')
  const customRule = mode.kind === 'edit' && repeatOf(mode.event.recurrenceRule) === 'custom'
  const repeatChoices: Repeat[] = ['none', 'daily', 'weekdays', 'weekly', 'monthly', ...(customRule ? (['custom'] as const) : [])]
  const arriveChoices = ARRIVE_EARLY.includes(values.arriveEarly) ? ARRIVE_EARLY : [...ARRIVE_EARLY, values.arriveEarly].sort((a, b) => a - b)

  async function submit(e: FormEvent) {
    e.preventDefault()
    setTried(true)
    setServerError(null)
    if (Object.keys(validate(effective)).length > 0) return

    const input = toInput(effective, mode)
    try {
      if (mode.kind === 'create') await create.mutateAsync(input)
      else if (mode.scope === 'occurrence') await editOccurrence.mutateAsync({ id: mode.event.id, start: mode.occurrence.start, input })
      else await update.mutateAsync({ id: mode.event.id, input })
      onDone()
    } catch (error) {
      setServerError(error instanceof ApiError ? error.message : 'Something went wrong. Try again.')
    }
  }

  return (
    <form onSubmit={(e) => void submit(e)} noValidate className="flex flex-col gap-4 pb-2">
      <TextField label="Title" value={values.title} onChange={(e) => set('title', e.target.value)} error={errors.title} autoComplete="off" maxLength={220} />

      <SelectField
        label="Place"
        value={effective.placeId}
        onChange={(e) => set('placeId', e.target.value)}
        error={errors.placeId}
        disabled={placesLoading}
        hint={places && places.length === 0 ? 'You have no places yet.' : undefined}
      >
        <option value="">{placesLoading ? 'Loading places…' : 'Choose a place'}</option>
        {places?.map((p) => (
          <option key={p.id} value={p.id}>
            {p.name}
          </option>
        ))}
      </SelectField>
      {places && places.length === 0 && (
        <ButtonLink variant="soft" to="/places" className="self-start">
          Go to Places
        </ButtonLink>
      )}

      <TextField
        type="date"
        label={isSeriesEdit ? 'First day of the series' : 'Date'}
        value={values.date}
        onChange={(e) => set('date', e.target.value)}
        error={errors.date}
        hint={isSeriesEdit ? 'Changing this moves the whole series.' : undefined}
      />
      <div className="grid grid-cols-2 gap-3">
        <TextField type="time" label="Starts" value={values.start} onChange={(e) => set('start', e.target.value)} error={errors.start} />
        <TextField type="time" label="Ends" value={values.end} onChange={(e) => set('end', e.target.value)} error={errors.end} />
      </div>

      {canRepeat && (
        <fieldset className="flex flex-col gap-2">
          <legend className="mb-1.5 text-sm font-extrabold">Repeat</legend>
          <div className="flex flex-wrap gap-2">
            {repeatChoices.map((choice) => (
              <Chip key={choice} selected={values.repeat === choice} onClick={() => set('repeat', choice)}>
                {chipLabel(choice, values.date)}
              </Chip>
            ))}
          </div>
        </fieldset>
      )}

      <fieldset className="flex flex-col gap-2">
        <legend className="mb-1.5 text-sm font-extrabold">Arrive early</legend>
        <div className="flex flex-wrap gap-2">
          {arriveChoices.map((minutes) => (
            <Chip key={minutes} selected={values.arriveEarly === minutes} onClick={() => set('arriveEarly', minutes)}>
              {minutes === 0 ? 'On time' : `${minutes} min`}
            </Chip>
          ))}
        </div>
      </fieldset>

      <TextAreaField label="Notes" value={values.notes} onChange={(e) => set('notes', e.target.value)} error={errors.notes} />

      {serverError && (
        <p role="alert" className="rounded-2xl bg-brick-soft p-3 font-bold text-brick">
          {serverError}
        </p>
      )}

      <Button type="submit" disabled={saving}>
        {saving ? 'Saving…' : 'Save'}
      </Button>
    </form>
  )
}
