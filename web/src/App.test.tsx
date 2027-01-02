import { renderToStaticMarkup } from 'react-dom/server'
import { MemoryRouter } from 'react-router'
import { expect, test } from 'vitest'
import { App } from './App'

function render(path: string) {
  return renderToStaticMarkup(<MemoryRouter initialEntries={[path]}><App /></MemoryRouter>)
}

test('dashboard distinguishes unavailable metrics from zero', () => {
  const html = render('/')
  expect(html).toContain('<h1>Painel</h1>')
  expect(html.match(/aria-label="Indisponível"/g)).toHaveLength(7)
  expect(html).toContain('Consulte as oportunidades na seção Vagas')
})

test.each([
  ['/vagas', 'Vagas'], ['/preparacao', 'Preparação'], ['/candidaturas', 'Candidaturas'],
  ['/perfil', 'Perfil e modelos'], ['/configuracoes', 'Configurações'], ['/atalhos', 'Atalhos'],
])('highlights only the current page on %s', (path, label) => {
  const html = render(path)
  expect(html).toContain('<h1>' + label + '</h1>')
  expect(html.match(/aria-current="page"/g)).toHaveLength(1)
})
