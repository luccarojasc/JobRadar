import { useState } from 'react'
import { LocalDownload } from './LocalDownload'

export function LocalData() {
  const [file, setFile] = useState<File>()
  const [confirmed, setConfirmed] = useState(false)
  const [busy, setBusy] = useState(false)
  const [message, setMessage] = useState('')
  const [revision, setRevision] = useState(0)

  async function restore() {
    if (!file || !confirmed) return
    setBusy(true)
    setMessage('')
    try {
      const response = await fetch('/api/local-data/import', {
        method: 'POST', headers: { 'Content-Type': 'application/json' }, body: file,
      })
      if (response.status === 409) {
        setMessage('Este banco já contém dados. Use uma instalação vazia para restaurar a cópia.')
        return
      }
      if (response.status === 400 || response.status === 415) {
        setMessage('O arquivo não é uma cópia compatível do JobRadar.')
        return
      }
      if (response.status === 413) { setMessage('A cópia excede o limite de 25 MiB.'); return }
      if (!response.ok) throw Error()
      const { jobs, applications } = await response.json()
      setMessage('Dados importados. Vagas: ' + jobs + ' · Candidaturas: ' + applications + '.')
      setFile(undefined)
      setConfirmed(false)
      setRevision(n => n + 1)
    } catch { setMessage('Não foi possível importar a cópia. Tente novamente.') }
    finally { setBusy(false) }
  }

  return <section className="card mt-5">
    <h2>Dados locais</h2>
    <p className="my-3">Exporte uma cópia JSON de perfil, preferências, vagas, candidaturas, notas e modelos.
      O arquivo contém dados pessoais em texto legível. Guarde-o em um local privado.</p>
    <LocalDownload endpoint="/api/local-data/export" filename="jobradar-dados.json"
      label="Exportar dados locais" mime="application/json" disabled={busy}/>
    <div className="mt-4 space-y-3">
      <label className="block">Arquivo JSON para importar
        <input key={revision} className="block mt-2 max-w-full" type="file" accept=".json,application/json" disabled={busy}
          onChange={event => {
            const selected = event.target.files?.[0]
            setConfirmed(false)
            if (selected && selected.size > 25 * 1024 * 1024) {
              setFile(undefined)
              setMessage('A cópia excede o limite de 25 MiB.')
              return
            }
            setFile(selected)
            setMessage('')
          }}/>
      </label>
      {file && <label className="block"><input type="checkbox" checked={confirmed} disabled={busy}
        onChange={event => setConfirmed(event.target.checked)}/> Confirmo a restauração neste banco vazio, incluindo as preferências da cópia.</label>}
      <button type="button" disabled={!file || !confirmed || busy} onClick={restore}>
        {busy ? 'Importando…' : 'Importar dados locais'}
      </button>
      <p role="status">{message}</p>
    </div>
  </section>
}
