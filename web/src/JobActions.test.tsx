import { renderToStaticMarkup } from 'react-dom/server'
import { expect, test } from 'vitest'
import { Actions, secondsLeft } from './JobActions'

test('uses the original deadline after a reload and stops at zero', () => {
  const deadline = '2025-01-01T00:00:10Z'
  const end = Date.parse(deadline)
  expect(secondsLeft(deadline, end - 10000)).toBe(10)
  expect(secondsLeft(deadline, end - 1)).toBe(1)
  expect(secondsLeft(deadline, end)).toBe(0)
  expect(secondsLeft(deadline, end + 1000)).toBe(0)
})

test('saved jobs retain discard but disable repeat saves', () => {
  const html = renderToStaticMarkup(<Actions job={{ id: 1, title: 'Example', saved: true }} act={() => {}}/>)
  expect(html.match(/disabled/g)).toHaveLength(1)
  expect(html).toContain('Salva')
  expect(html).toContain('Descartar')
})
