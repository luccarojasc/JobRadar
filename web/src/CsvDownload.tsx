import { useState } from 'react'

export function CsvDownload({ endpoint, filename, body, disabled = false }: {
  endpoint: string, filename: string, body?: object, disabled?: boolean
}) {
  const [busy, setBusy] = useState(false)
  const [message, setMessage] = useState('')
  async function download() {
    setBusy(true)
    setMessage('')
    try {
      const response = await fetch(endpoint, body === undefined ? undefined : {
        method: 'POST', headers: { 'Content-Type': 'application/json' }, body: JSON.stringify(body),
      })
      if (!response.ok) throw Error()
      const blob = await response.blob()
      if (!blob.type.startsWith('text/csv')) throw Error()
      const url = URL.createObjectURL(blob)
      const link = document.createElement('a')
      link.href = url
      link.download = filename
      link.click()
      window.setTimeout(() => URL.revokeObjectURL(url), 30000)
    } catch { setMessage('Não foi possível exportar o CSV. Tente novamente.') }
    finally { setBusy(false) }
  }
  return <div>
    <button type="button" disabled={disabled || busy} onClick={download}>{busy ? 'Preparando CSV…' : 'Exportar CSV'}</button>
    {message && <p role="alert">{message}</p>}
  </div>
}
