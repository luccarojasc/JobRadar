import { expect, test } from 'vitest'
import { explanation, importSummary } from './Outlook'

test('distinguishes unsupported platform, registration and local cache from a live mailbox check', () => {
  expect(explanation({ supported: false, configured: true, linked: false })).toContain('Windows')
  expect(explanation({ supported: true, configured: false, linked: false })).toContain('Outlook__ClientId')
  expect(explanation({ supported: true, configured: true, linked: false })).toContain('dedicada')
  expect(explanation({ supported: true, configured: true, linked: true })).toContain('Sessão salva')
})

test('explains when another alert page is available', () => {
  expect(importSummary(2, true)).toContain('próxima página')
  expect(importSummary(0, false)).toContain('Consulta concluída')
})
