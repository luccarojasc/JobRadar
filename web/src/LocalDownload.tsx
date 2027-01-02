import { useState } from 'react'

export function LocalDownload({ endpoint, filename, body, disabled = false, label = 'Exportar CSV', mime = 'text/csv' }: {
  endpoint: string, filename: string, body?: object, disabled?: boolean, label?: string, mime?: string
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
      if (blob.type.split(';', 1)[0] !== mime) throw Error()
      const url = URL.createObjectURL(blob)
      const link = document.createElement('a')
      link.href = url
      link.download = filename
      link.click()
      window.setTimeout(() => URL.revokeObjectURL(url), 30000)
    } catch { setMessage('Não foi possível exportar o arquivo. Tente novamente.') }
    finally { setBusy(false) }
  }
  return <div>
    <button type="button" disabled={disabled || busy} onClick={download}>{busy ? 'Preparando arquivo…' : label}</button>
    {message && <p role="alert">{message}</p>}
  </div>
}
