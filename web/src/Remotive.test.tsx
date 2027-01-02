import { renderToStaticMarkup } from 'react-dom/server'
import { expect, test } from 'vitest'
import { RemotiveLink } from './Feed'

test('credits Remotive and separates local sync from publication', () => {
  const source = { originalUrl: 'https://remotive.com/remote-jobs/data/analyst-42',
    publishedAt: '2025-02-12T12:00:00Z', lastSeenAt: '2025-02-14T12:00:00Z' }
  const markup = renderToStaticMarkup(<RemotiveLink source={source} details/>)
  for (const text of ['Vaga via Remotive', source.originalUrl, '12/02/2025', '14/02/2025', '24 horas'])
    expect(markup).toContain(text)
  source.originalUrl = 'https://remotive.com.example.org/remote-jobs/a'
  expect(renderToStaticMarkup(<RemotiveLink source={source}/>)).toBe('')
})
