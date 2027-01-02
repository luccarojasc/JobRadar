import { useEffect, useState } from 'react'

const languages = { pt: 'Português', en: 'Inglês' }
type Language = keyof typeof languages
type Base = { area: string, language: Language, revision?: string }
type Draft = Base & { latex: string }
const key = (area: string) => area.trim().normalize().toUpperCase()
const headers = { 'Content-Type': 'application/json' }
const endpoint = '/api/resumes'

export function resumeAreas(areas: string[], bases: Base[]) {
  const names = new Map(areas.map(area => [key(area), area.trim()]))
  for (const base of bases) if (!names.has(key(base.area))) names.set(key(base.area), base.area)
  return Array.from(names.values(), area => ({
    area, versions: (Object.keys(languages) as Language[]).map(language =>
      bases.find(b => key(b.area) === key(area) && b.language === language) ?? { area, language } as Base)
  }))
}

export function ResumeBases({ areas }: { areas: string[] }) {
  const [bases, setBases] = useState<Base[]>()
  const [draft, setDraft] = useState<Draft>()
  const [busy, setBusy] = useState(false)
  const [remove, setRemove] = useState(false)
  const [message, setMessage] = useState('')
  useEffect(() => {
    const controller = new AbortController()
    fetch(endpoint, { signal: controller.signal })
      .then(r => r.ok ? r.json() : Promise.reject()).then(setBases)
      .catch(() => { if (!controller.signal.aborted) setMessage('Não foi possível carregar os modelos. Reabra o perfil.') })
    return () => controller.abort()
  }, [])

  async function open(base: Base) {
    setMessage('')
    setRemove(false)
    if (!base.revision) { setDraft({ ...base, latex: '' }); return }
    setBusy(true)
    try {
      const response = await fetch(endpoint + '/select', { method: 'POST', headers, body: JSON.stringify(base) })
      if (!response.ok) throw Error()
      setDraft(await response.json())
    } catch { setMessage('Não foi possível abrir a versão. Reabra o perfil.') }
    finally { setBusy(false) }
  }

  async function loadFile(file: File) {
    if (!draft) return
    setBusy(true)
    try {
      if (!/\.tex$/i.test(file.name) || file.size > 1000000) throw Error()
      const latex = new TextDecoder('utf-8', { fatal: true }).decode(await file.arrayBuffer())
      if (!latex.trim() || latex.includes('\0') || latex.length > 250000) throw Error()
      setDraft({ ...draft, latex })
      setMessage('Arquivo carregado. Confira o conteúdo antes de salvar.')
    } catch { setMessage('Escolha um arquivo .tex em UTF-8 com até 250.000 caracteres.') }
    finally { setBusy(false) }
  }

  async function commit(deleting: boolean) {
    if (!draft || !bases) return
    setBusy(true)
    try {
      const response = deleting
        ? await fetch(endpoint + '/' + draft.revision, { method: 'DELETE' })
        : await fetch(endpoint, { method: 'PUT', headers, body: JSON.stringify(draft) })
      if (response.status === 409) {
        setMessage('Esta versão mudou. Copie seus ajustes e reabra o perfil antes de continuar.')
        return
      }
      if (!response.ok) throw Error()
      const remaining = bases.filter(b => b.revision !== draft.revision)
      setBases(deleting ? remaining : [...remaining, await response.json()])
      setDraft(undefined)
      setRemove(false)
      setMessage(draft.area + ' · ' + languages[draft.language] + (deleting ? ' — modelo removido.' : ' — modelo salvo.'))
    } catch { setMessage('Não foi possível concluir. O texto continua disponível para revisão.') }
    finally { setBusy(false) }
  }

  const rows = resumeAreas(areas, bases ?? [])
  return <section className="card mt-5 profile">
    <h2>Currículos por área</h2>
    <p className="mt-3">O idioma do anúncio define a versão. Os modelos ficam neste dispositivo e são salvos separadamente do perfil.</p>
    {!draft && bases && !rows.length && <p>Adicione uma área de interesse e salve o perfil para começar.</p>}
    {!draft && bases && rows.map(({ area, versions }) => <div className="source-row" key={area}>
      <h3 className="grow wrap-anywhere">{area}</h3>
      {versions.map(base => <button type="button" key={base.language} disabled={busy}
        aria-label={area + ' · ' + languages[base.language] + (base.revision ? ' · Editar' : ' · Criar')}
        onClick={() => open(base)}>{languages[base.language]} · {base.revision ? 'Editar' : 'Criar'}</button>)}
    </div>)}
    {draft && <fieldset disabled={busy} className="min-w-0">
      <h3 className="mb-3 wrap-anywhere">{draft.area} · {languages[draft.language]}</h3>
      <label>Carregar arquivo .tex em UTF-8<input type="file" accept=".tex" onChange={e => {
        const file = e.target.files?.[0]
        e.target.value = ''
        if (file) void loadFile(file)
      }}/></label>
      <details><summary>Como marcar trechos para personalização</summary>
        <p>Use uma linha com % JR:summary (resumo), % JR:skills (competências), % JR:experience (experiências) ou % JR:keywords (palavras-chave). Separe itens completos com % JR:next e encerre com % JR:end, sempre em linhas próprias.</p>
        <p>Mantenha cada cargo com suas datas e descrição. Deixe títulos, projetos, TCC e certificações fora dos blocos.</p>
      </details>
      <label>Fonte LaTeX<textarea className="font-mono" rows={12} spellCheck={false} autoComplete="off"
        maxLength={250000} placeholder="Cole o código do seu currículo-base aqui."
        value={draft.latex} onChange={e => { setDraft({ ...draft, latex: e.target.value }); setMessage('') }}/></label>
      <p>O arquivo original permanece intacto. O código não é executado nesta etapa.</p>
      {remove ? <><p>Excluir a versão em {languages[draft.language]} desta área?</p>
        <div className="flex flex-wrap gap-3"><button onClick={() => commit(true)}>Confirmar exclusão</button>
          <button onClick={() => setRemove(false)}>Manter modelo</button></div></> :
        <div className="flex flex-wrap gap-3">
          <button className="primary" disabled={!draft.latex.trim()} onClick={() => commit(false)}>Salvar modelo</button>
          <button onClick={() => { setDraft(undefined); setMessage('') }}>Cancelar</button>
          {draft.revision && <button onClick={() => setRemove(true)}>Excluir modelo</button>}
        </div>}
    </fieldset>}
    <p role="status" className="mt-3">{message}</p>
  </section>
}
