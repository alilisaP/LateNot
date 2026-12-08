import { repeatLabel, repeatOf, ruleFor } from './repeat'

describe('ruleFor', () => {
  it.each([
    ['none', null],
    ['daily', 'FREQ=DAILY'],
    ['weekdays', 'FREQ=WEEKLY;BYDAY=MO,TU,WE,TH,FR'],
    ['monthly', 'FREQ=MONTHLY'],
  ] as const)('%s is %s', (repeat, rule) => {
    expect(ruleFor(repeat, '2026-12-08')).toBe(rule)
  })

  it('repeats weekly on the weekday of the first date', () => {
    expect(ruleFor('weekly', '2026-12-07')).toBe('FREQ=WEEKLY;BYDAY=MO')
    expect(ruleFor('weekly', '2026-12-08')).toBe('FREQ=WEEKLY;BYDAY=TU')
    expect(ruleFor('weekly', '2026-12-13')).toBe('FREQ=WEEKLY;BYDAY=SU')
  })

  it('keeps an existing rule it does not understand', () => {
    expect(ruleFor('custom', '2026-12-08', 'FREQ=WEEKLY;INTERVAL=2')).toBe('FREQ=WEEKLY;INTERVAL=2')
  })
})

describe('repeatOf', () => {
  it.each([
    [null, 'none'],
    ['', 'none'],
    ['FREQ=DAILY', 'daily'],
    ['RRULE:FREQ=DAILY', 'daily'],
    ['freq=daily', 'daily'],
    ['FREQ=WEEKLY', 'weekly'],
    ['FREQ=WEEKLY;BYDAY=TU', 'weekly'],
    ['FREQ=WEEKLY;BYDAY=MO,TU,WE,TH,FR', 'weekdays'],
    ['FREQ=WEEKLY;BYDAY=FR,TH,WE,TU,MO', 'weekdays'],
    ['FREQ=MONTHLY', 'monthly'],
  ])('%s is %s', (rule, repeat) => {
    expect(repeatOf(rule)).toBe(repeat)
  })

  it.each([
    'FREQ=WEEKLY;BYDAY=MO,WE',
    'FREQ=WEEKLY;INTERVAL=2',
    'FREQ=DAILY;COUNT=5',
    'FREQ=DAILY;UNTIL=20261231T000000Z',
    'FREQ=MONTHLY;BYDAY=1MO',
    'FREQ=YEARLY',
  ])('%s is custom, so it is kept and not rewritten', (rule) => {
    expect(repeatOf(rule)).toBe('custom')
  })

  it('round-trips every choice it can build', () => {
    for (const repeat of ['none', 'daily', 'weekdays', 'weekly', 'monthly'] as const)
      expect(repeatOf(ruleFor(repeat, '2026-12-08'))).toBe(repeat)
  })
})

describe('repeatLabel', () => {
  it('says it in words', () => {
    expect(repeatLabel(null)).toBe("Doesn't repeat")
    expect(repeatLabel('FREQ=DAILY')).toBe('Every day')
    expect(repeatLabel('FREQ=WEEKLY;BYDAY=MO,TU,WE,TH,FR')).toBe('Every weekday')
    expect(repeatLabel('FREQ=WEEKLY;BYDAY=TU')).toBe('Every week on Tuesdays')
    expect(repeatLabel('FREQ=WEEKLY')).toBe('Every week')
    expect(repeatLabel('FREQ=MONTHLY')).toBe('Every month')
    expect(repeatLabel('FREQ=WEEKLY;INTERVAL=2')).toBe('Custom repeat')
  })
})
