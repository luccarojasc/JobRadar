import { renderToStaticMarkup } from 'react-dom/server'
import { expect, test } from 'vitest'
import { Attribution, Feed } from './Feed'

test('shows disabled status and credits only a safe provider link', () => {
  expect(renderToStaticMarkup(<Feed queue={[]} toggle={() => {}}/>)).toContain('Adzuna · Desativada')
  const link = 'https://www.adzuna.com.br/details/123'
  const markup = renderToStaticMarkup(<Attribution link={link}/>)
  expect(markup).toContain(link)
  expect(markup).toContain('Vaga via Adzuna')
  for (const value of [null, link + '?APP_KEY=test', 'https://adzuna.com.example.org/a', 'http://adzuna.com/a']) {
    expect(renderToStaticMarkup(<Attribution link={value}/>)).toBe('')
  }
})
