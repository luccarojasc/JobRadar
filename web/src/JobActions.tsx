import { useEffect, useRef, useState } from 'react'
import { Bookmark, Trash2, Undo2 } from 'lucide-react'

type Job = { id: number, title: string, saved: boolean }
type Receipt = { id: number, title: string, discardedAt: string, expiresAt: string }
type Action = 'save' | 'discard'
export type Act = (job: Job, action: Action) => void

export function Actions({ job, act }: { job: Job, act: Act }) {
  return <div className="job-actions" onClick={event => event.stopPropagation()}>
    <button disabled={job.saved} onClick={() => act(job, 'save')}><Bookmark size={15}/>{job.saved ? 'Salva' : 'Salvar'}</button>
    <button onClick={() => act(job, 'discard')}><Trash2 size={15}/>Descartar</button>
  </div>
}

export function secondsLeft(expiresAt: string, now: number) {
  return Math.max(0, Math.ceil((Date.parse(expiresAt) - now) / 1000))
}

function ConfirmDiscard({ job, cancel, confirm, busy, error }: {
  job: Job, cancel: () => void, confirm: (reason: string) => void, busy: boolean, error: string
}) {
  const dialog = useRef<HTMLDialogElement>(null)
  const [reason, setReason] = useState('')
  useEffect(() => {
    const element = dialog.current!
    element.showModal()
    return () => element.close()
  }, [])
  return <dialog className="card vacancy discard" ref={dialog} aria-labelledby="discard-title"
    onCancel={e => { e.preventDefault(); if (!busy) cancel() }}>
    <h2 id="discard-title">Descartar vaga?</h2>
    <p>{job.title}</p>
    <fieldset disabled={busy}>
      <legend>Motivo opcional</legend>
      {['Salário baixo', 'Localização', 'Requisitos técnicos', 'Pouco interesse', 'Outro', ''].map(option =>
        <label key={option}><input type="radio" name="reason" checked={reason === option}
          onChange={() => setReason(option)}/> {option || 'Sem informar motivo'}</label>)}
    </fieldset>
    <p>Você terá 10 segundos para desfazer. Depois, a descrição, os requisitos e as notas de compatibilidade serão removidos.</p>
    {error && <p role="alert">{error}</p>}
    <div className="flex gap-3 justify-end mt-4">
      <button disabled={busy} onClick={cancel}>Cancelar</button>
      <button disabled={busy} className="primary" onClick={() => confirm(reason)}>Confirmar descarte</button>
    </div>
  </dialog>
}

export function useJobActions(reload: (id: number) => void) {
  const [target, setTarget] = useState<Job>()
  const [receipts, setReceipts] = useState<Receipt[]>([])
  const [now, setNow] = useState(Date.now)
  const [busy, setBusy] = useState(false)
  const [error, setError] = useState('')
  useEffect(() => {
    const controller = new AbortController()
    fetch('/api/discards/pending', { signal: controller.signal })
      .then(r => r.ok ? r.json() : Promise.reject())
      .then((rows: Receipt[]) => setReceipts(old => old.length ? old : rows))
      .catch(() => { if (!controller.signal.aborted) setError('Falha ao verificar descartes recentes.') })
    return () => controller.abort()
  }, [])
  const pending = receipts.length > 0
  useEffect(() => {
    if (!pending) return
    const timer = setInterval(() => {
      const time = Date.now()
      setNow(time)
      setReceipts(list => list.filter(r => secondsLeft(r.expiresAt, time) > 0))
    }, 200)
    return () => clearInterval(timer)
  }, [pending])

  async function run(id: number, action: Action | 'undo', data?: object) {
    if (busy) return
    setBusy(true)
    setError('')
    try {
      const response = await fetch('/api/jobs/' + id + '/' + action, {
        method: action === 'save' ? 'PUT' : 'POST', headers: { 'Content-Type': 'application/json' },
        body: JSON.stringify(data),
      })
      if (!response.ok) {
        setError(action === 'undo' && response.status === 409 ? 'O prazo para desfazer terminou.' :
          'Não foi possível concluir a ação. Atualize a lista.')
        return
      }
      if (action === 'discard') {
        const receipt: Receipt = await response.json()
        setNow(Date.now())
        setReceipts(list => [...list, receipt])
        setTarget(undefined)
      }
      if (action === 'undo') setReceipts(list => list.filter(r => r.id !== id))
      reload(id)
    } catch { setError('Falha de conexão. Atualize a lista.') }
    finally { setBusy(false) }
  }
  const act: Act = (job, action) => {
    if (busy) return
    setError('')
    if (action === 'discard') setTarget(job)
    else if (!job.saved) void run(job.id, 'save')
  }
  const notices = <>
    {target && <ConfirmDiscard job={target} cancel={() => { setTarget(undefined); setError('') }}
      confirm={reason => void run(target.id, 'discard', { reason })} busy={busy} error={error}/>}
    {!target && error && <p role="alert">{error}</p>}
    {pending && <aside className="undo" aria-label="Descartes recentes">
      {receipts.map(r => <div key={r.id}>
        <span role="status">Vaga descartada · {r.title}</span>
        <button disabled={busy} onClick={() => void run(r.id, 'undo', { discardedAt: r.discardedAt })}>
          <Undo2 size={16}/>Desfazer ({secondsLeft(r.expiresAt, now)}s)
        </button>
      </div>)}
    </aside>}
  </>
  return { act, notices, confirming: !!target }
}
