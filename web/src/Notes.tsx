import { useEffect, useState } from 'react'

type Data = {
  jobNote: string
  applicationNote: string | null
  stage: string | null
  history: { id: number, stage: string, atUtc: string }[]
}

function NoteEditor({ jobId, kind, initial }: { jobId: number, kind: 'job' | 'application', initial: string }) {
  const [saved, setSaved] = useState(initial)
  const [text, setText] = useState(initial)
  const [busy, setBusy] = useState(false)
  const [status, setStatus] = useState('')
  const label = kind === 'job' ? 'Nota da vaga' : 'Nota da candidatura'

  async function save() {
    setBusy(true)
    setStatus('')
    try {
      const response = await fetch('/api/jobs/' + jobId + '/notes/' + kind, {
        method: 'PUT', headers: { 'Content-Type': 'application/json' },
        body: JSON.stringify({ text, expectedText: saved }),
      })
      if (response.status === 409) {
        setStatus('A nota mudou em outra janela. Copie seu texto antes de reabrir os detalhes.')
        return
      }
      if (!response.ok) throw Error()
      const result = await response.json()
      setSaved(result.text)
      setText(result.text)
      setStatus('Nota salva.')
    } catch { setStatus('Não foi possível salvar a nota. Tente novamente.') }
    finally { setBusy(false) }
  }

  return <div className="profile my-3">
    <label>{label}<textarea aria-label={label} rows={4} maxLength={8000} disabled={busy}
      value={text} onChange={e => { setText(e.target.value); setStatus('') }}/></label>
    <button type="button" disabled={busy || text === saved} onClick={save}>Salvar {label.toLowerCase()}</button>
    <p role="status">{status}</p>
  </div>
}

export function Notes({ jobId, stages }: { jobId: number, stages?: Record<string, string> }) {
  const [data, setData] = useState<Data>()
  const [attempt, setAttempt] = useState(0)
  const [failed, setFailed] = useState(false)
  useEffect(() => {
    const controller = new AbortController()
    fetch('/api/jobs/' + jobId + '/notes', { signal: controller.signal }).then(async response => {
      if (!response.ok) throw Error()
      const result: Data = await response.json()
      if (!controller.signal.aborted) setData(result)
    }).catch(() => { if (!controller.signal.aborted) setFailed(true) })
    return () => controller.abort()
  }, [jobId, attempt])

  if (failed) return <p role="alert">Não foi possível carregar as notas. <button type="button" onClick={() => {
    setFailed(false)
    setAttempt(n => n + 1)
  }}>Tentar novamente</button></p>
  if (!data) return <p role="status">Carregando notas…</p>

  return <>
    <NoteEditor jobId={jobId} kind="job" initial={data.jobNote}/>
    {stages && data.applicationNote !== null && <NoteEditor jobId={jobId} kind="application" initial={data.applicationNote}/>}
    {stages && <>
      {data.stage && <p>Etapa atual <strong>{stages[data.stage] ?? data.stage}</strong></p>}
      <h3 className="mt-4">Histórico de etapas</h3>
      {data.history.length ? <ol className="mt-2 space-y-2">
        {data.history.map(entry => <li key={entry.id}>
          <strong>{stages[entry.stage] ?? entry.stage}</strong> · <time dateTime={entry.atUtc}>
            {new Date(entry.atUtc).toLocaleString('pt-BR')}</time>
        </li>)}
      </ol> : <p>Nenhuma mudança registrada.</p>}
    </>}
  </>
}
