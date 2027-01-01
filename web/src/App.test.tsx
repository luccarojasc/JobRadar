import { renderToStaticMarkup } from 'react-dom/server'
import { expect, test } from 'vitest'
import { App } from './App'

test('identifies the app and explains why no jobs are available', () => {
  const html = renderToStaticMarkup(<App />)
  expect(html).toContain('<h1>JobRadar</h1>')
  expect(html).toContain('A coleta de vagas ainda está indisponível')
})
