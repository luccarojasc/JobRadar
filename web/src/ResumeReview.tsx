import { useState } from 'react'

type Version = { area: string, language: 'pt' | 'en' }
type Change = { section: string, order: number[], omitted: number[], keywords: string[] }
type Preview = { revision: string, previewHash: string, original: string, latex: string, changes: Change[] }

const labels: Record<string, string> = {
  summary: 'Resumo', experience: 'Experiências', skills: 'Competências', keywords: 'Palavras-chave'
}

export function suggestedLanguage(description: string | null) {
  const words = new Set(description?.toLowerCase().match(/[\p{L}]+/gu))
  const count = (terms: string[]) => terms.filter(t => words.has(t)).length
  const pt = count(['para', 'você', 'que', 'com', 'uma', 'experiência', 'requisitos', 'equipe', 'das', 'nosso'])
  const en = count(['the', 'you', 'with', 'and', 'our', 'experience', 'requirements', 'team', 'your', 'will'])
  if (pt >= 3 && en === 0) return 'pt'
  if (en >= 3 && pt === 0) return 'en'
  return ''
}

export function ResumeReview({ jobId, area, description }: {
  jobId: number, area: string | null, description: string | null
}) {
  const [versions, setVersions] = useState<Version[]>()
  const [selected, setSelected] = useState('')
  const [language, setLanguage] = useState(() => suggestedLanguage(description))
  const [focus, setFocus] = useState(false)
  const [preview, setPreview] = useState<Preview>()
  const [message, setMessage] = useState('')
  const [busy, setBusy] = useState(false)
  const areas = Array.from(new Set(versions?.map(v => v.area)))
  const available = versions?.some(v => v.area === selected && v.language === language)
  function reset() {
    setMessage('')
    setPreview(undefined)
  }
  async function load() {
    setBusy(true)
    reset()
    try {
      const response = await fetch('/api/resumes')
      if (!response.ok) throw Error()
      const rows: Version[] = await response.json()
      setVersions(rows)
      setSelected(rows.find(r => r.area.trim().toUpperCase() === area?.trim().toUpperCase())?.area ?? '')
    } catch { setMessage('Falha ao carregar modelos. Tente novamente.') }
    finally { setBusy(false) }
  }
  async function review() {
    setBusy(true)
    reset()
    try {
      const response = await fetch('/api/resumes/review', {
        method: 'POST', headers: { 'Content-Type': 'application/json' },
        body: JSON.stringify({ jobId, area: selected, language, focusSkills: focus })
      })
      if (response.status === 422) setMessage('Confira os marcadores JR do modelo. Há um bloco inválido.')
      else if (response.status === 409) setMessage('Modelo indisponível. Reabra a vaga para atualizar a lista.')
      else if (response.status === 404) setMessage('Esta vaga não está mais disponível.')
      else if (response.ok) setPreview(await response.json())
      else throw Error()
    } catch { setMessage('Falha ao preparar a prévia. Tente novamente.') }
    finally { setBusy(false) }
  }
  async function exportPdf() {
    if (!preview) return
    setBusy(true)
    setMessage('Gerando PDF…')
    try {
      const response = await fetch('/api/resumes/pdf', {
        method: 'POST', headers: { 'Content-Type': 'application/json' },
        body: JSON.stringify({ review: { jobId, area: selected, language, focusSkills: focus },
          revision: preview.revision, previewHash: preview.previewHash })
      })
      if (response.status === 409) { setMessage('A base ou a vaga mudou. Gere uma nova prévia.'); return }
      if (!response.ok) {
        const { code, pages } = await response.json()
        setMessage(code === 'pages' ? 'O PDF tem ' + pages + ' páginas. Ajuste apenas os trechos editáveis e gere outra prévia.'
          : code === 'tools' ? 'Instale pdflatex e pdfinfo e confirme que estão no PATH.'
          : code === 'busy' ? 'Já há um PDF sendo gerado.'
          : 'Não foi possível gerar e validar o PDF. Confira o modelo e as dependências LaTeX.')
        return
      }
      const url = URL.createObjectURL(await response.blob())
      const link = document.createElement('a')
      link.href = url
      link.download = 'curriculo.pdf'
      link.click()
      window.setTimeout(() => URL.revokeObjectURL(url), 30000)
      setMessage('PDF de uma página gerado.')
    } catch { setMessage('Falha ao gerar o PDF.') }
    finally { setBusy(false) }
  }
  return <section className="profile mt-4">
    {!versions ? <button disabled={busy} onClick={load}>Personalizar currículo</button> :
      <fieldset disabled={busy} className="min-w-0">
        <h3>Revisar currículo</h3>
        {!areas.length ? <p>Cadastre um currículo em Perfil e modelos.</p> : <>
          <p>Confirme a área e o idioma do anúncio. A sugestão de idioma usa palavras da descrição.</p>
          <div className="fields">
            <label>Área do currículo<select value={selected} onChange={e => { reset(); setSelected(e.target.value) }}>
              <option value="">Escolha a área</option>
              {areas.map(a => <option key={a}>{a}</option>)}
            </select></label>
            <label>Idioma do anúncio<select value={language} onChange={e => { reset(); setLanguage(e.target.value) }}>
              <option value="">Escolha o idioma</option>
              <option value="pt">Português</option><option value="en">Inglês</option>
            </select></label>
          </div>
          {selected && language && !available && <p>Cadastre esta versão em Perfil e modelos.</p>}
          <label className="block my-3"><input type="checkbox" checked={focus}
            onChange={e => { reset(); setFocus(e.target.checked) }}/> Ocultar competências simples sem correspondência</label>
          <button disabled={!available} onClick={review}>Gerar prévia</button>
        </>}
      </fieldset>}
    <p role="status">{message}</p>
    {preview && <div className="mt-3">
      {!preview.changes.length ? <p>Modelo sem marcadores JR. O conteúdo foi preservado. Veja as instruções em Perfil e modelos.</p>
        : <><h3>{preview.original === preview.latex ? 'Ordem original mantida' : 'Alterações propostas'}</h3>
          <p>Os números indicam a posição de cada item no modelo original.</p>
          {preview.changes.map((c, i) => <p key={i}><strong>{labels[c.section]}</strong> · {c.order.join(' → ')}
            {!!c.omitted.length && ' · Itens ocultos ' + c.omitted.join(', ')}
            {!!c.keywords.length && ' · Termos em comum ' + c.keywords.join(', ')}</p>)}</>}
      <div className="fields">
        <label>Modelo original<textarea readOnly rows={9} value={preview.original}/></label>
        <label>Prévia LaTeX<textarea readOnly rows={9} value={preview.latex}/></label>
      </div>
      <button disabled={busy} onClick={exportPdf}>Baixar PDF de uma página</button>
      <p>Prévia temporária. O modelo salvo permanece intacto.</p>
    </div>}
  </section>
}
