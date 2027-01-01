import { expect, test } from 'vitest'
import { external, salary } from './Feed'

test('distinguishes missing amounts from zero and preserves original ranges', () => {
  expect(salary({})).toBe('Não informado')
  expect(salary({ grossMonthlyBrlMinCents: 0 })).toContain('0,00 / mês')
  expect(salary({ currency: 'USD', salaryMinMinor: 1234, salaryMaxMinor: 5678, payPeriod: 'hour' }))
    .toMatch(/12,34 a .*56,78 \/ hour/)
  expect(salary({ currency: 'JPY', salaryMaxMinor: 123 })).toMatch(/^Até .*123$/)
})

test('accepts only external web links without embedded credentials', () => {
  expect(external('https://example.org/job')).toBe('https://example.org/job')
  for (const url of ['javascript:void(0)', 'file:///x', 'http://127.0.0.1/', 'https://user@example.org/', null])
    expect(external(url)).toBeUndefined()
})
