import { useEffect, useState } from 'react'
import { checkHealth } from './health'

export function Connection() {
  const [status, setStatus] = useState<'checking' | 'ready' | 'failed'>('checking')

  useEffect(() => {
    if (status !== 'checking') return
    const controller = new AbortController()
    const timeout = window.setTimeout(() => controller.abort(), 5000)
    let active = true
    checkHealth(controller.signal).then(ok => {
      if (active) setStatus(ok ? 'ready' : 'failed')
    })
    return () => {
      active = false
      window.clearTimeout(timeout)
      controller.abort()
    }
  }, [status])

  return (
    <footer>
      <p role="status">
        {status === 'checking' && 'Verificando a conexão local…'}
        {status === 'ready' && 'Conectado à API local.'}
        {status === 'failed' && 'Não foi possível conectar à API local.'}
      </p>
      {status === 'failed' && (
        <button onClick={() => setStatus('checking')}>Tentar novamente</button>
      )}
    </footer>
  )
}
