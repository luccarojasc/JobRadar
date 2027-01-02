import { useState } from 'react'
import { suggestedLanguage } from './ResumeReview'

export function draftLetter(required: boolean, language: string, title: string, company: string, contribution: string) {
  if (!required || !contribution.trim()) return ''
  if (language === 'pt') return [
    'Olá, equipe de recrutamento,',
    'Tenho interesse na vaga de ' + title + ' na empresa ' + company + '.',
    contribution.trim(),
    'Agradeço pela consideração e fico à disposição para conversar.',
    'Atenciosamente,'
  ].join('\n\n')
  if (language === 'en') return [
    'Dear hiring team,',
    'I am writing to express my interest in the ' + title + ' position at ' + company + '.',
    contribution.trim(),
    'Thank you for considering my application. I would welcome the opportunity to speak with you.',
    'Best regards,'
  ].join('\n\n')
  return ''
}

export function CoverLetter({ title, company, description }: { title: string, company: string, description: string | null }) {
  const [required, setRequired] = useState(false)
  const [language, setLanguage] = useState(() => suggestedLanguage(description))
  const [contribution, setContribution] = useState('')
  const [draft, setDraft] = useState<string | null>(null)
  const [status, setStatus] = useState('')

  function clearDraft() {
    setDraft(null)
    setStatus('')
  }

  async function copy() {
    try {
      await navigator.clipboard.writeText(draft ?? '')
      setStatus('Carta copiada.')
    } catch {
      setStatus('Selecione e copie o texto da carta.')
    }
  }

  return <details className="profile mt-4">
    <summary>Carta de apresentação</summary>
    <label><input type="checkbox" checked={required} onChange={e => {
      setRequired(e.target.checked)
      clearDraft()
    }}/> O anúncio ou formulário exige uma carta</label>
    {required && <div className="mt-3">
      <label>Idioma da carta<select value={language} onChange={e => {
        setLanguage(e.target.value)
        clearDraft()
      }}>
        <option value="">Escolha o idioma</option>
        <option value="pt">Português</option>
        <option value="en">Inglês</option>
      </select></label>
      <label>Experiência ou motivação relevante<textarea value={contribution} maxLength={4000}
        onChange={e => { setContribution(e.target.value); clearDraft() }}/></label>
      <button type="button" disabled={!language || !contribution.trim()}
        onClick={() => { setDraft(draftLetter(required, language, title, company, contribution)); setStatus('') }}>
        Gerar rascunho da carta
      </button>
      {draft !== null && <div className="mt-3">
        <label>Rascunho da carta<textarea rows={10} value={draft} maxLength={8000}
          onChange={e => { setDraft(e.target.value); setStatus('') }}/></label>
        <p>Revise o texto e acrescente sua assinatura antes de usar.</p>
        <button type="button" disabled={!draft.trim()} onClick={copy}>Copiar carta</button>
      </div>}
      <p role="status">{status}</p>
    </div>}
  </details>
}
