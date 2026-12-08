import { X } from 'lucide-react'
import { useEffect, useId, useRef, type ReactNode } from 'react'
import { IconButton } from './ui/IconButton'

type Props = { open: boolean; onClose: () => void; title: string; children: ReactNode }

/**
 * A panel that slides up from the bottom. It is the browser's own modal dialog, so the keyboard stays inside it, Escape closes it,
 * and everything behind it is inert, without any code of ours. The content is only built while it is open, so a form starts fresh each time.
 */
export function Sheet({ open, onClose, title, children }: Props) {
  const ref = useRef<HTMLDialogElement>(null)
  const titleId = useId()
  // Closing the dialog from code makes the browser report a close event as well; that one is ours, not the user's.
  const closedByUs = useRef(false)

  useEffect(() => {
    const dialog = ref.current
    if (!dialog) return
    if (open && !dialog.open) dialog.showModal()
    if (!open && dialog.open) {
      closedByUs.current = true
      dialog.close()
    }
  }, [open])

  return (
    <dialog
      ref={ref}
      aria-labelledby={titleId}
      onClose={() => {
        if (closedByUs.current) closedByUs.current = false
        else onClose() // the user closed it (the Escape key): tell the parent
      }}
      // A tap on the dimmed area outside the panel lands on the dialog element itself.
      onClick={(e) => {
        if (e.target === ref.current) onClose()
      }}
      className="fixed inset-x-0 top-auto bottom-0 m-0 mx-auto w-full max-w-md rounded-t-[28px] bg-cream p-0 text-ink shadow-float backdrop:bg-ink/40"
    >
      {open && (
        <div className="flex max-h-[92dvh] flex-col">
          <div className="flex items-center justify-between gap-3 px-5 pt-5 pb-3">
            <h2 id={titleId} className="text-2xl leading-tight font-extrabold">
              {title}
            </h2>
            <IconButton label="Close" onClick={onClose}>
              <X aria-hidden className="size-5" />
            </IconButton>
          </div>
          <div className="overflow-y-auto px-5 pb-[max(1.5rem,env(safe-area-inset-bottom))]">{children}</div>
        </div>
      )}
    </dialog>
  )
}
