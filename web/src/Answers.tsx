import { useEffect, useState } from 'react'
import { Link } from 'react-router'

type Answer = { id: number, prompt: string, language: string, text: string }
const blank: Answer = { id: 0, prompt: '', language: 'pt', text: '' }

async function readAnswers(signal?: AbortSignal): Promise<Answer[]> {
  const response = await fetch('/api/answers', { signal })
  if (!response.ok) throw new Error()
  return response.json()
}

export function Answers({ manage = false }: { manage?: boolean }) {
  const [open, setOpen] = useState(false)
  const [answers, setAnswers] = useState<Answer[]>([])
  const [draft, setDraft] = useState<Answer>()
  const [adaptation, setAdaptation] = useState<{ id: number, text: string }>()
  const [confirm, setConfirm] = useState(false)
  const [status, setStatus] = useState('')
  const [busy, setBusy] = useState(false)

  useEffect(() => {
    if (!open) return
    const controller = new AbortController()
    setBusy(true)
    setStatus('')
    readAnswers(controller.signal).then(items => {
      if (!controller.signal.aborted) setAnswers(items)
    }).catch(() => {
      if (!controller.signal.aborted) setStatus('Falha ao carregar. Feche e reabra esta seção para tentar novamente.')
    }).finally(() => { if (!controller.signal.aborted) setBusy(false) })
    return () => controller.abort()
  }, [open])

  async function save(remove = false) {
    if (!draft) return
    setBusy(true)
    setStatus('')
    try {
      const response = await fetch('/api/answers' + (draft.id ? '/' + draft.id : ''), {
        method: remove ? 'DELETE' : draft.id ? 'PUT' : 'POST',
        headers: { 'Content-Type': 'application/json' },
        body: remove ? undefined : JSON.stringify(draft),
      })
      if (!response.ok) throw new Error()
      setDraft(undefined)
      setConfirm(false)
      setAnswers(await readAnswers())
      setStatus(remove ? 'Modelo excluído.' : 'Modelo salvo.')
    } catch { setStatus('Não foi possível atualizar o banco de respostas.') }
    finally { setBusy(false) }
  }

  async function copy(text: string) {
    try {
      await navigator.clipboard.writeText(text)
      setStatus('Resposta copiada.')
    } catch { setStatus('Selecione o texto da resposta para copiar manualmente.') }
  }

  return <details className="profile mt-4" onToggle={event => setOpen(event.currentTarget.open)}>
    <summary>{manage ? 'Banco de respostas' : 'Respostas para copiar'}</summary>
    {manage && !draft && <button type="button" disabled={busy} onClick={() => {
      setDraft(blank)
      setConfirm(false)
      setStatus('')
    }}>Adicionar resposta</button>}
    {!manage && <Link className="underline" to="/perfil">Gerenciar modelos no perfil</Link>}
    {!answers.length && !busy && !draft && <p>Nenhum modelo de resposta cadastrado.</p>}
    {draft && <form className="mt-3" onSubmit={event => { event.preventDefault(); void save() }}>
      <fieldset disabled={busy}>
        <label>Pergunta<input required maxLength={250} value={draft.prompt}
          onChange={e => setDraft({ ...draft, prompt: e.target.value })}/></label>
        <label>Idioma da resposta<select value={draft.language}
          onChange={e => setDraft({ ...draft, language: e.target.value })}>
          <option value="pt">Português</option><option value="en">Inglês</option>
        </select></label>
        <label>Texto da resposta<textarea aria-label="Texto da resposta" required maxLength={8000} value={draft.text}
          onChange={e => setDraft({ ...draft, text: e.target.value })}/></label>
        <div className="flex flex-wrap gap-2">
          <button type="submit" disabled={!draft.prompt.trim() || !draft.text.trim() || confirm}>Salvar resposta</button>
          <button type="button" onClick={() => { setDraft(undefined); setConfirm(false) }}>Cancelar</button>
          {draft.id > 0 && <button type="button" onClick={() => confirm ? void save(true) : setConfirm(true)}>
            {confirm ? 'Confirmar exclusão da resposta' : 'Excluir resposta'}
          </button>}
        </div>
      </fieldset>
    </form>}
    {!draft && answers.map(answer => {
      const adapted = adaptation?.id === answer.id
      const text = adapted ? adaptation.text : answer.text
      return <div className="source-row" key={answer.id}>
        <div className="w-full">
          <h3 className="wrap-anywhere">{answer.prompt}</h3>
          <p>{answer.language === 'pt' ? 'Português' : 'Inglês'}</p>
          {adapted ? <label>Resposta para esta vaga<textarea aria-label="Resposta para esta vaga" maxLength={8000} value={text}
            onChange={e => setAdaptation({ id: answer.id, text: e.target.value })}/></label>
            : <p className="whitespace-pre-wrap wrap-anywhere">{text}</p>}
        </div>
        <button type="button" disabled={busy || !text.trim()} onClick={() => copy(text)}
          aria-label={'Copiar resposta: ' + answer.prompt}>Copiar resposta</button>
        {manage ? <button type="button" disabled={busy} onClick={() => {
          setDraft(answer)
          setConfirm(false)
          setStatus('')
        }}>Editar resposta</button> : <button type="button" disabled={busy} onClick={() =>
          setAdaptation(adapted ? undefined : { id: answer.id, text: answer.text })}>
          {adapted ? 'Voltar ao modelo' : 'Adaptar para esta vaga'}
        </button>}
      </div>
    })}
    <p role="status">{status}</p>
  </details>
}
