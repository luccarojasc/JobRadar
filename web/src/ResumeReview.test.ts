import { expect, test } from 'vitest'
import { suggestedLanguage } from './ResumeReview'

test('suggests the posting language only with consistent evidence', () => {
  expect(suggestedLanguage('Você tem experiência com SQL?')).toBe('pt')
  expect(suggestedLanguage('Join our team if you have experience.')).toBe('en')
  expect(suggestedLanguage('Você tem experiência com SQL? Join our team.')).toBe('')
  expect(suggestedLanguage('SQL CSS HTML')).toBe('')
  expect(suggestedLanguage(null)).toBe('')
})
