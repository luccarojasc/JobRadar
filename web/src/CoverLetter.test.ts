import { expect, test } from 'vitest'
import { draftLetter } from './CoverLetter'

test('requires confirmation, a supported language and supplied facts', () => {
  expect(draftLetter(false, 'pt', 'Analista', 'Exemplo', 'Uso SQL.')).toBe('')
  expect(draftLetter(true, 'es', 'Analista', 'Exemplo', 'Uso SQL.')).toBe('')
  expect(draftLetter(true, 'en', 'Analyst', 'Example', ' ')).toBe('')
})

test('uses the selected language and keeps the supplied paragraph intact', () => {
  expect(draftLetter(true, 'pt', 'Analista', 'Exemplo', 'Uso SQL.')).toContain('vaga de Analista na empresa Exemplo.\n\nUso SQL.')
  expect(draftLetter(true, 'en', 'Analyst', 'Example', 'I use SQL.')).toContain('Analyst position at Example.\n\nI use SQL.')
})
