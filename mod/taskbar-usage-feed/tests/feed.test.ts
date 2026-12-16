import { expect, test } from 'claude-code/testing'

const limits = [
  { kind: 'five_hour', percentUsed: 23.5, resetsAt: '2026-12-16T10:30:00.000Z' },
  { kind: 'seven_day', percentUsed: 7, resetsAt: '2026-12-23T00:00:00.000Z' },
]

test('a measurement with limits is saved', async ($, on) => {
  const writes: { path: string; text: string }[] = []
  on('env.get', () => ({ value: 'C:/Users/someone' }))
  on('clock.now', () => ({ value: 1000 }))
  on('fs.write', (_, e: any) => {
    writes.push({ path: e.path, text: e.text })
    return { value: undefined } as any
  })
  on('session.measure', (_, e) => ({ changed: e.changed }))

  await $.session.measure({ context: {} as any, rateLimits: limits, changed: ['rateLimits'] })

  expect(writes.length).toBe(1)
  expect(writes[0]!.path.replaceAll('\\', '/')).toBe('C:/Users/someone/.claude/usage-widget/usage.json')
  expect(JSON.parse(writes[0]!.text)).toEqual({ updatedAt: 1000, limits })
})

test('a measurement without limits keeps the last reading', async ($, on) => {
  let count = 0
  on('fs.write', () => { count++; return { value: undefined } as any })
  on('session.measure', (_, e) => ({ changed: e.changed }))
  await $.session.measure({ context: {} as any, rateLimits: [], changed: ['context'] })
  expect(count).toBe(0)
})
