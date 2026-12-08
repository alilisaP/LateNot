import { render, screen } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { vi } from 'vitest'
import { Button } from './Button'
import { Card } from './Card'
import { Chip } from './Chip'
import { IconButton } from './IconButton'
import { StatusPill } from './StatusPill'

describe('Button', () => {
  it('is a real button that does not submit forms by accident', () => {
    render(<Button>Save</Button>)
    expect(screen.getByRole('button', { name: 'Save' })).toHaveAttribute('type', 'button')
  })

  it('calls its handler, and not when disabled', async () => {
    const onClick = vi.fn()
    const { rerender } = render(<Button onClick={onClick}>Go</Button>)
    await userEvent.click(screen.getByRole('button', { name: 'Go' }))
    expect(onClick).toHaveBeenCalledTimes(1)

    rerender(<Button disabled onClick={onClick}>Go</Button>)
    await userEvent.click(screen.getByRole('button', { name: 'Go' }))
    expect(onClick).toHaveBeenCalledTimes(1)
  })

  it('is at least 48 px tall for a thumb', () => {
    render(<Button>Go</Button>)
    expect(screen.getByRole('button')).toHaveClass('min-h-12')
  })
})

describe('IconButton', () => {
  it('is named by its label, since it has no text', () => {
    render(<IconButton label="Search"><svg /></IconButton>)
    expect(screen.getByRole('button', { name: 'Search' })).toBeInTheDocument()
  })
})

describe('Chip', () => {
  it('reports whether it is selected to assistive technology', () => {
    const { rerender } = render(<Chip>daily</Chip>)
    expect(screen.getByRole('button', { name: 'daily' })).toHaveAttribute('aria-pressed', 'false')

    rerender(<Chip selected>daily</Chip>)
    expect(screen.getByRole('button', { name: 'daily' })).toHaveAttribute('aria-pressed', 'true')
  })
})

describe('StatusPill', () => {
  it('always carries its meaning in words, with the dot hidden from screen readers', () => {
    render(<StatusPill tone="late">+6 min</StatusPill>)

    const pill = screen.getByText('+6 min')
    expect(pill).toBeInTheDocument()
    expect(pill.querySelector('[aria-hidden="true"]')).not.toBeNull()
  })
})

describe('Card', () => {
  it('has padding unless it is flush', () => {
    const { rerender } = render(<Card data-testid="c">x</Card>)
    expect(screen.getByTestId('c')).toHaveClass('p-5')

    rerender(<Card flush data-testid="c">x</Card>)
    expect(screen.getByTestId('c')).not.toHaveClass('p-5')
  })
})
