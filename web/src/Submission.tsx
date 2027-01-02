import { useState } from 'react'

export type SubmissionInfo = {
  submittedAt?: string | null
  previous?: { title: string, submittedAt: string, closedAt: string | null } | null
}

const date = (value: string) => new Date(value).toLocaleDateString('pt-BR')

export function Submission({ jobId, info }: { jobId: number, info: SubmissionInfo }) {
  const [recorded, setRecorded] = useState(info.submittedAt)
  const [confirming, setConfirming] = useState(false)
  const [busy, setBusy] = useState(false)
  const [error, setError] = useState('')

  async function register() {
    setBusy(true)
    setError('')
    try {
      const response = await fetch('/api/jobs/' + jobId + '/submission', { method: 'PUT' })
      if (response.status === 404) {
        setError('Esta vaga está indisponível para registrar um novo envio.')
        setConfirming(false)
        return
      }
      if (!response.ok) throw Error()
      const result = await response.json()
      setRecorded(result.submittedAt)
      setConfirming(false)
    } catch {
      setError('Não foi possível registrar o envio. Tente novamente.')
    } finally { setBusy(false) }
  }

  return <section className="my-4">
    {info.previous && <p className="history">Envio anterior à empresa em {date(info.previous.submittedAt)} para {info.previous.title}.
      {info.previous.closedAt && ' A vaga anterior foi encerrada.'}</p>}
    {recorded ? <p role="status">Envio registrado em {date(recorded)}.</p> : confirming ? <>
      <p>Confirme somente se você já enviou a candidatura no site da empresa.</p>
      <div className="flex flex-wrap gap-2 mt-2">
        <button type="button" disabled={busy} onClick={register}>Confirmar envio realizado</button>
        <button type="button" disabled={busy} onClick={() => { setConfirming(false); setError('') }}>Cancelar registro</button>
      </div>
    </> : <button type="button" onClick={() => setConfirming(true)}>Já enviei a candidatura</button>}
    {error && <p role="alert">{error}</p>}
  </section>
}
