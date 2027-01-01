import { useEffect, useState } from 'react'
import { Moon, Sun } from 'lucide-react'

export function Theme() {
  const [dark, setDark] = useState(false)
  const [busy, setBusy] = useState(true)
  const [error, setError] = useState('')

  function apply(value: boolean) {
    document.documentElement.dataset.theme = value ? 'dark' : 'light'
    setDark(value)
  }

  useEffect(() => {
    fetch('/api/theme', { signal: AbortSignal.timeout(5000), redirect: 'error' })
      .then(async response => {
        if (!response.ok) throw new Error()
        apply((await response.json()).theme === 'Dark')
      })
      .catch(() => setError('Não foi possível carregar o tema salvo.'))
      .finally(() => setBusy(false))
  }, [])

  async function toggle() {
    setBusy(true)
    setError('')
    apply(!dark)
    try {
      const response = await fetch('/api/theme', {
        method: 'PUT', headers: { 'Content-Type': 'application/json' },
        signal: AbortSignal.timeout(5000), redirect: 'error',
        body: JSON.stringify({ theme: dark ? 'Light' : 'Dark' }),
      })
      if (!response.ok) throw new Error()
    } catch {
      setError('Tema aplicado apenas nesta sessão.')
    } finally {
      setBusy(false)
    }
  }

  return <>
    <button className="theme" disabled={busy} onClick={toggle}>
      {dark ? <Sun size={18} /> : <Moon size={18} />} Tema {dark ? 'claro' : 'escuro'}
    </button>
    {error && <p className="notice" role="alert">{error}</p>}
  </>
}
