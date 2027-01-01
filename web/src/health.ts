export async function checkHealth(signal: AbortSignal): Promise<boolean> {
  try {
    const response = await fetch('/health', {
      signal, mode: 'same-origin', redirect: 'error', cache: 'no-store',
    })
    if (!response.ok) return false
    const body: unknown = await response.json()
    return typeof body === 'object' && body !== null && 'status' in body && body.status === 'ok'
  } catch {
    return false
  }
}
