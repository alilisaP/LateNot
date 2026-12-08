import { useId, type InputHTMLAttributes, type ReactNode, type SelectHTMLAttributes, type TextareaHTMLAttributes } from 'react'
import { cx } from '../../lib/cx'

const control =
  'min-h-12 w-full rounded-2xl border bg-surface px-4 text-base font-bold text-ink placeholder:font-normal placeholder:text-muted disabled:opacity-60'

type Common = { label: string; error?: string; hint?: string }

function Wrapper({ id, label, error, hint, children }: Common & { id: string; children: ReactNode }) {
  return (
    <div className="flex flex-col gap-1.5">
      <label htmlFor={id} className="text-sm font-extrabold">
        {label}
      </label>
      {children}
      {hint && !error && <p id={`${id}-note`} className="text-sm text-muted">{hint}</p>}
      {error && (
        <p id={`${id}-note`} role="alert" className="text-sm font-bold text-brick">
          {error}
        </p>
      )}
    </div>
  )
}

const describedBy = (id: string, c: Common) => (c.error || c.hint ? `${id}-note` : undefined)

export function TextField({ label, error, hint, className, ...rest }: Common & InputHTMLAttributes<HTMLInputElement>) {
  const id = useId()
  return (
    <Wrapper id={id} label={label} error={error} hint={hint}>
      <input
        id={id}
        aria-invalid={error ? true : undefined}
        aria-describedby={describedBy(id, { label, error, hint })}
        className={cx(control, error ? 'border-brick' : 'border-line', className)}
        {...rest}
      />
    </Wrapper>
  )
}

export function SelectField({ label, error, hint, className, children, ...rest }: Common & SelectHTMLAttributes<HTMLSelectElement>) {
  const id = useId()
  return (
    <Wrapper id={id} label={label} error={error} hint={hint}>
      <select
        id={id}
        aria-invalid={error ? true : undefined}
        aria-describedby={describedBy(id, { label, error, hint })}
        className={cx(control, error ? 'border-brick' : 'border-line', className)}
        {...rest}
      >
        {children}
      </select>
    </Wrapper>
  )
}

export function TextAreaField({ label, error, hint, className, ...rest }: Common & TextareaHTMLAttributes<HTMLTextAreaElement>) {
  const id = useId()
  return (
    <Wrapper id={id} label={label} error={error} hint={hint}>
      <textarea
        id={id}
        rows={3}
        aria-invalid={error ? true : undefined}
        aria-describedby={describedBy(id, { label, error, hint })}
        className={cx(control, 'py-3', error ? 'border-brick' : 'border-line', className)}
        {...rest}
      />
    </Wrapper>
  )
}
