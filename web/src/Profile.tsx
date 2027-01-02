import { Answers } from './Answers'
import { ResumeBases } from './ResumeBases'
import { Outlook } from './Outlook'
import { useEffect, useState } from 'react'

const lists = {
  experience: 'Experiência', projects: 'Projetos', education: 'Formação',
  certifications: 'Certificações', languages: 'Idiomas',
}
const levels = ['Sem contato', 'Teórico básico', 'Prática básica ou acadêmica',
  'Autonomia em tarefas comuns', 'Avançado', 'Aprofundado']
type Group = 'contact' | 'availability' | 'locations' | 'salary'
type Rating = { name: string, category: string, level: number }
type Area = { name: string, weight: number }
type Data = Record<Group, Record<string, string | number | boolean | null>> &
  Record<keyof typeof lists, string[]> & { skills: Rating[], weights: Record<string, number> }

export function weightsFor(areas: Area[]) {
  const weights = Object.fromEntries(areas.map(a => [a.name.trim(), a.weight]))
  if (areas.length && (Object.keys(weights).length !== areas.length ||
    areas.some(a => !a.name.trim()) || areas.reduce((n, a) => n + a.weight, 0) !== 100)) return null
  return weights
}

export function Profile() {
  const [data, setData] = useState<Data>()
  const [areas, setAreas] = useState<Area[]>([])
  const [message, setMessage] = useState('Carregando perfil…')
  const [busy, setBusy] = useState(false)
  useEffect(() => {
    const controller = new AbortController()
    async function load() {
      try {
        const response = await fetch('/api/profile', { signal: controller.signal })
        if (!response.ok) throw Error()
        const profile: Data = await response.json()
        setAreas(Object.entries(profile.weights).map(([name, weight]) => ({ name, weight })))
        setData(profile)
        setMessage('')
      } catch {
        if (!controller.signal.aborted) setMessage('Não foi possível abrir o perfil. Recarregue a página.')
      }
    }
    void load()
    return () => controller.abort()
  }, [])

  if (!data) return <><h1>Perfil e modelos</h1><p role="status">{message}</p></>
  const draft = data
  function edit(changes: Partial<Data>) {
    setData({ ...draft, ...changes })
    setMessage('Alterações pendentes')
  }
  function updateAreas(next: Area[]) {
    setAreas(next)
    edit({})
  }
  function field(group: Group, key: string, label: string, type = 'text') {
    const value = draft[group][key]
    const change = (v: string | number | boolean | null) => edit({ [group]: { ...draft[group], [key]: v } })
    if (type === 'checkbox') return <label><input type="checkbox" checked={!!value}
      onChange={e => change(e.target.checked)} /> {label}</label>
    if (type === 'mode') return <label>{label}<select value={String(value)} onChange={e => change(e.target.value)}>
      <option value="">Sem preferência</option>
      {['Híbrido', 'Remoto', 'Presencial'].map(x => <option key={x}>{x}</option>)}
    </select></label>
    return <label>{label}<input type={type} value={String(value ?? '')} maxLength={500}
      min={type === 'number' ? 0 : undefined} onChange={e => change(type === 'number'
        ? e.target.value === '' ? null : Number(e.target.value) : e.target.value)} /></label>
  }
  async function save() {
    const weights = weightsFor(areas)
    if (!weights) return setMessage('Informe áreas distintas com total de 100%.')
    setBusy(true)
    try {
      const response = await fetch('/api/profile', {
        method: 'PUT', headers: { 'Content-Type': 'application/json' },
        body: JSON.stringify({ ...draft, weights }),
      })
      if (response.ok) { setData({ ...draft, weights }); setMessage('Perfil salvo neste dispositivo.') }
      else {
        const error = await response.json().catch(() => null)
        setMessage(typeof error === 'string' ? error : 'Confira os campos e tente novamente.')
      }
    } catch { setMessage('Falha ao salvar. Tente novamente.') }
    finally { setBusy(false) }
  }
  return <>
    <h1>Perfil e modelos</h1>
    <p>Dados locais. Salve as alterações antes de sair desta página.</p>
    <form className="profile" autoComplete="off" onSubmit={e => { e.preventDefault(); void save() }}>
      <div className="savebar">
        <span role="status">{message}</span>
        <button className="primary" disabled={busy}>{busy ? 'Salvando…' : 'Salvar perfil'}</button>
      </div>
      <fieldset disabled={busy} className="grid gap-5 lg:grid-cols-2 items-start">
        <section className="card">
          <h2>Perfil profissional</h2>
          <details open><summary>Dados pessoais e disponibilidade</summary>
            <div className="fields">
              {field('contact', 'name', 'Nome')}
              {field('contact', 'email', 'E-mail', 'email')}
              {field('contact', 'phone', 'Telefone', 'tel')}
              {field('contact', 'city', 'Cidade')}
              {field('contact', 'links', 'Links profissionais')}
              {field('availability', 'schedule', 'Turnos e fusos')}
              {field('availability', 'contracts', 'Regimes de contratação')}
              {field('availability', 'workLanguages', 'Idiomas de trabalho')}
            </div>
          </details>
          {(Object.keys(lists) as (keyof typeof lists)[]).map(key => {
            const items = data[key]
            return <details key={key}><summary>{lists[key]} ({items.length})</summary>
              {items.map((item, i) => <div key={i} className="entry">
                <textarea aria-label={lists[key] + ' ' + (i + 1)} maxLength={4000} value={item}
                  onChange={e => edit({ [key]: items.map((v, j) => i === j ? e.target.value : v) })} />
                <button type="button" onClick={() => edit({ [key]: items.filter((_, j) => i !== j) })}>Remover</button>
              </div>)}
              <button type="button" onClick={() => edit({ [key]: [...items, ''] })}>Adicionar</button>
            </details>
          })}
          <details><summary>Competências ({data.skills.length})</summary>
            {data.skills.map((skill, i) => {
              const change = (patch: Partial<Rating>) => edit({ skills: data.skills.map((v, j) =>
                i === j ? { ...v, ...patch } : v) })
              return <div key={i} className="fields entry">
                <label>Competência<input value={skill.name} maxLength={100} onChange={e => change({ name: e.target.value })} /></label>
                <label>Grupo<input value={skill.category} maxLength={100} onChange={e => change({ category: e.target.value })} /></label>
                <label>Nível<select value={skill.level} onChange={e => change({ level: Number(e.target.value) })}>
                  {levels.map((v, j) => <option key={j} value={j}>{j} · {v}</option>)}
                </select></label>
                <button type="button" onClick={() => edit({ skills: data.skills.filter((_, j) => j !== i) })}>Remover</button>
              </div>
            })}
            <button type="button" onClick={() => edit({ skills: [...data.skills, { name: '', category: '', level: 0 }] })}>Adicionar competência</button>
          </details>
        </section>
        <section className="card">
          <h2>Preferências de busca</h2>
          <details open><summary>Áreas de interesse · {areas.reduce((n, a) => n + a.weight, 0)}%</summary>
            <p>Distribua 100% entre as áreas. Os pesos orientam a busca sem limitar vagas.</p>
            {areas.map((area, i) => <div key={i} className="fields entry">
              <label>Área<input maxLength={100} value={area.name}
                onChange={e => updateAreas(areas.map((v, j) => i === j ? { ...v, name: e.target.value } : v))} /></label>
              <label>Peso (%)<input type="number" min="0" max="100" value={area.weight}
                onChange={e => updateAreas(areas.map((v, j) => i === j ? { ...v, weight: Number(e.target.value) } : v))} /></label>
              <button type="button" onClick={() => updateAreas(areas.filter((_, j) => i !== j))}>Remover</button>
            </div>)}
            <button type="button" onClick={() => updateAreas([...areas, { name: '', weight: areas.length ? 0 : 100 }])}>Adicionar área</button>
          </details>
          <details><summary>Localização e modalidade</summary>
            <div className="fields">
              {field('locations', 'mode', 'Preferência', 'mode')}
              {field('locations', 'state', 'Estado para trabalho presencial ou híbrido')}
              {field('locations', 'priority', 'Localidade prioritária')}
              {field('locations', 'region', 'Região alternativa')}
              {field('locations', 'radius', 'Raio da região (km)', 'number')}
              {field('locations', 'remote', 'Remoto nacional', 'checkbox')}
              {field('locations', 'international', 'Remoto internacional', 'checkbox')}
            </div>
          </details>
          <details><summary>Remuneração mensal bruta (R$)</summary>
            <div className="fields">
              {field('salary', 'current', 'Atual (privado)', 'number')}
              {field('salary', 'floor', 'Piso absoluto', 'number')}
              {field('salary', 'minimum', 'Mínimo usual', 'number')}
              {field('salary', 'target', 'Desejado', 'number')}
              {field('salary', 'ideal', 'Ideal', 'number')}
              {field('salary', 'exceptionArea', 'Área com exceção ao mínimo')}
            </div>
          </details>
        </section>
      </fieldset>
    </form>
    <ResumeBases areas={Object.keys(data.weights)}/>
    <Answers manage/>
    <Outlook />
  </>
}
