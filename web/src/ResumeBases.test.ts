import { expect, test } from 'vitest'
import { resumeAreas } from './ResumeBases'

test('keeps both language slots separate and retains bases after a profile area is removed', () => {
  const rows = resumeAreas(['ÁREA', 'Outra'], [
    { area: 'a\u0301rea', language: 'en', revision: 'a' },
    { area: 'Anterior', language: 'pt', revision: 'b' },
  ])
  expect(rows.map(r => r.area)).toEqual(['ÁREA', 'Outra', 'Anterior'])
  expect(rows.map(r => r.versions.map(v => v.revision))).toEqual([[undefined, 'a'], [undefined, undefined], ['b', undefined]])
})
