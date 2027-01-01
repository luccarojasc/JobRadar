import { afterEach, expect, test, vi } from 'vitest'
import { checkHealth } from './health'

afterEach(() => { vi.unstubAllGlobals() })

test('requests health from the same origin only', async () => {
  const request = vi.fn().mockResolvedValue(Response.json({ status: 'ok' }))
  vi.stubGlobal('fetch', request)
  const signal = new AbortController().signal
  expect(await checkHealth(signal)).toBe(true)
  expect(request).toHaveBeenCalledWith('/health', {
    signal, mode: 'same-origin', redirect: 'error', cache: 'no-store',
  })
})

test.each([
  Response.json({ status: 'ok' }, { status: 503 }),
  Response.json({ status: 'offline' }),
  new Response('<html>'),
])('rejects an unhealthy or invalid response %#', async response => {
  vi.stubGlobal('fetch', vi.fn().mockResolvedValue(response))
  expect(await checkHealth(new AbortController().signal)).toBe(false)
})

test('handles an unavailable host', async () => {
  vi.stubGlobal('fetch', vi.fn().mockRejectedValue(new TypeError()))
  expect(await checkHealth(new AbortController().signal)).toBe(false)
})
