import { LocalDownload } from './LocalDownload'
import { Notes } from './Notes'
import { Submission, type SubmissionInfo } from './Submission'
import { Link } from 'react-router'
import { CoverLetter } from './CoverLetter'
import { ResumeReview } from './ResumeReview'
import { ManualImport } from './ManualImport'
import { Actions, useJobActions, type Act } from './JobActions'
import { useEffect, useRef, useState, type KeyboardEvent as ReactKeyboardEvent } from 'react'
import { ChevronLeft, ChevronRight, ExternalLink, Search, X } from 'lucide-react'

const filters = { keyword: 'Palavra-chave', company: 'Empresa', area: 'Área', location: 'Localização', mode: 'Modalidade' }
const empty = { keyword: '', company: '', area: '', location: '', mode: '', unread: false }
const tracks = ['Principal', 'Pleno', 'Revisar', 'Salvas']
type Pay = {
  salaryMinMinor?: number | null, salaryMaxMinor?: number | null, currency?: string | null, payPeriod?: string | null,
  grossMonthlyBrlMinCents?: number | null, grossMonthlyBrlMaxCents?: number | null
}
type Job = Pay & {
  remotive?: { originalUrl: string, publishedAt: string, lastSeenAt: string } | null
  id: number, saved: boolean, adzuna?: string | null, title: string, company: string, area: string | null, mode: string | null,
  location: string | null, overallScore: number | null, technicalPercent: number | null, viewed: boolean,
  previous: { title: string, submittedAt: string, closedAt: string | null } | null
}
type Page = { items: Job[], page: number, size: number, total: number, counts: Record<string, number> }
type Points = number | null
type Details = SubmissionInfo & {
  description: string | null, applyUrl: string | null, contract: string | null, workLanguage: string | null,
  score: null | {
    overall: Points, technical: Points, band: string, area: number, experience: Points, pay: Points,
    location: Points, mode: Points, earned: number, available: number, reasons: string[],
    skills: { required: Points, preferred: Points, transferable: Points }
  }
}

export function salary(job: Pay) {
  const monthly = job.salaryMinMinor == null && job.salaryMaxMinor == null
  const low = monthly ? job.grossMonthlyBrlMinCents : job.salaryMinMinor
  const high = monthly ? job.grossMonthlyBrlMaxCents : job.salaryMaxMinor
  if (low == null && high == null) return 'Não informado'
  const currency = monthly ? 'BRL' : job.currency
  if (!currency || !/^[A-Z]{3}$/.test(currency)) return 'Moeda desconhecida'
  const format = new Intl.NumberFormat('pt-BR', { style: 'currency', currency })
  const scale = 10 ** (format.resolvedOptions().maximumFractionDigits ?? 2)
  const amount = (n: number) => format.format(n / scale)
  const range = low == null ? 'Até ' + amount(high!) : high != null && low !== high
    ? amount(low) + ' a ' + amount(high) : amount(low)
  return range + (monthly ? ' / mês' : job.payPeriod ? ' / ' + job.payPeriod : '')
}

export function external(value: string | null) {
  if (!value) return
  try {
    const url = new URL(value)
    if (['https:', 'http:'].includes(url.protocol) && !url.username && !url.password &&
      !/^(localhost\.?$|127\.|0\.|\[::1\])/.test(url.hostname)) return url.href
  } catch { return }
}

export function RemotiveLink({ source, details }: { source: Job['remotive'], details?: boolean }) {
  if (!source) return null
  const href = external(source.originalUrl)
  if (!href || !href.startsWith('https://remotive.com/remote-jobs/')) return null
  return <div className="text-sm">
    <a href={href} target="_blank" rel="noopener noreferrer" className="underline"
      onClick={e => e.stopPropagation()}>Vaga via Remotive <ExternalLink className="inline" size={13}/></a>
    {details && <p>Publicação na Remotive em {new Date(source.publishedAt).toLocaleString('pt-BR')}.
      {' '}Última sincronização local em {new Date(source.lastSeenAt).toLocaleString('pt-BR')}.
      {' '}A API pública disponibiliza as vagas com 24 horas de atraso.</p>}
  </div>
}

function RemotiveImport({ refresh }: { refresh: () => void }) {
  const [running, setRunning] = useState(false)
  const [status, setStatus] = useState('')
  async function run() {
    setRunning(true)
    setStatus('Consultando a Remotive…')
    try {
      const response = await fetch('/api/remotive', { method: 'POST' })
      if (!response.ok) throw new Error()
      const { code } = await response.json()
      if (code === 'complete') {
        setStatus('Consulta concluída. Confira também a aba Revisar.')
        refresh()
      } else if (code === 'deferred') setStatus('Aguarde o intervalo de consulta ou o prazo indicado pela Remotive.')
      else setStatus('A Remotive não retornou uma lista válida. Tente mais tarde.')
    } catch { setStatus('Falha ao consultar a Remotive.') }
    finally { setRunning(false) }
  }
  return <details className="mt-3 text-sm">
    <summary className="cursor-pointer">Remotive · Importação manual</summary>
    <p>Até 100 vagas recentes por consulta, com atraso de 24 horas na origem. Intervalo mínimo de 6 horas.</p>
    <button disabled={running} onClick={run}>Importar da Remotive</button>
    <p role="status">{status}</p>
  </details>
}

export function Attribution({ link }: { link?: string | null }) {
  const href = external(link ?? null)
  if (!href) return null
  const url = new URL(href)
  if (url.protocol !== 'https:' || url.port ||
    url.pathname === "/" || Array.from(url.searchParams.keys()).some(key => /^(app_id|app_key)$/i.test(key)) ||
    !['adzuna.com.br', 'www.adzuna.com.br', 'adzuna.com', 'www.adzuna.com'].includes(url.hostname)) return null
  return <a href={href} target="_blank" rel="noopener noreferrer" className="underline text-sm"
    onClick={e => e.stopPropagation()}>Vaga via Adzuna <ExternalLink className="inline" size={13}/></a>
}

const number = (n: Points, suffix = '') => n == null ? '—' : n.toLocaleString('pt-BR', { maximumFractionDigits: 1 }) + suffix

function Vacancy({ job, close, act }: { job: Job, close: () => void, act: Act }) {
  const dialog = useRef<HTMLDialogElement>(null)
  const [info, setInfo] = useState<Details>()
  const [failed, setFailed] = useState(false)
  useEffect(() => {
    const controller = new AbortController()
    const element = dialog.current!
    element.showModal()
    fetch('/api/jobs/' + job.id + '/open', { method: 'POST', signal: controller.signal })
      .then(r => r.ok ? r.json() : Promise.reject()).then(setInfo)
      .catch(() => { if (!controller.signal.aborted) setFailed(true) })
    return () => { controller.abort(); element.close() }
  }, [job.id])
  const score = info?.score
  const url = external(info?.applyUrl ?? null)
  return <dialog ref={dialog} aria-labelledby="job-title" onCancel={close} className="vacancy card">
    <div className="flex justify-between items-start gap-4">
      <h2 id="job-title">{job.title}</h2>
      <button onClick={close}><X size={16}/>Fechar</button>
    </div>
    <p>{[job.company, job.location, job.mode, salary(job), info?.contract, info?.workLanguage].filter(Boolean).join(' · ')}</p>
    <RemotiveLink source={job.remotive} details/>
    <Attribution link={job.adzuna}/>
    {info && <Actions job={job} act={act}/>}
    {info && <ResumeReview key={job.id} jobId={job.id} area={job.area} description={info.description}/>}
    {info && <Notes key={'notes-' + job.id} jobId={job.id}/>}
    {info && <CoverLetter key={'letter-' + job.id} title={job.title} company={job.company} description={info.description}/>}
    {failed ? <p role="alert">Não foi possível abrir esta vaga. Atualize a lista.</p> : !info ? <p>Carregando…</p> :
      <div className="grid md:grid-cols-2 gap-6 mt-5">
        <div><h3>Descrição e requisitos</h3>
          <p className="whitespace-pre-wrap mt-3">{info.description || 'Descrição indisponível.'}</p>
          {url && <a className="primary mt-4 w-fit" href={url} target="_blank" rel="noopener noreferrer">Abrir formulário original <ExternalLink size={16}/></a>}
          <Submission jobId={job.id} info={info}/>
        </div>
        {score ? <div>
          <h3>Geral {number(score.overall, '/100')} · Técnica {number(score.technical, '%')}</h3>
          <p>{score.band} · {number(score.earned)} de {score.available} pontos</p>
          <dl className="my-3">{Object.entries({
            'Área': number(score.area, ' / 25'), 'Obrigatórios': number(score.skills.required, ' / 20'),
            'Desejáveis': number(score.skills.preferred, ' / 5'), 'Transferíveis': number(score.skills.transferable, ' / 5'),
            'Experiência': number(score.experience, ' / 15'), 'Salário': number(score.pay, ' / 15'),
            'Localização': number(score.location, ' / 10'), 'Modalidade': number(score.mode, ' / 5'),
          }).map(([key, value]) => <div key={key}><dt>{key}</dt><dd>{value}</dd></div>)}</dl>
          <h3>Como a nota foi calculada</h3>
          <ul className="list-disc pl-5 mt-2">{score.reasons.map((reason, i) => <li key={i}>{reason}</li>)}</ul>
        </div> : <p>Nota indisponível. Salve seu perfil para calcular a compatibilidade.</p>}
      </div>}
  </dialog>
}

export function Feed({ queue, toggle }: { queue: number[], toggle: (id: number) => void }) {
  const [query, setQuery] = useState({ ...empty, track: 'Principal', page: 1 })
  const [page, setPage] = useState<Page>()
  const [selected, setSelected] = useState<Job>()
  const [busy, setBusy] = useState(true)
  const [error, setError] = useState('')
  const returnTo = useRef<number | null>(null)
  const search = useRef<HTMLInputElement>(null)
  const focusPageEdge = useRef<'first' | 'last' | null>(null)
  const table = useRef<HTMLTableElement>(null)
  const [revision, refresh] = useState(0)
  const [saving, setSaving] = useState(false)
  const { act, notices, confirming } = useJobActions(id => {
    returnTo.current = id
    setBusy(true)
    setSelected(undefined)
    refresh(n => n + 1)
  })

  useEffect(() => {
    function shortcut(event: KeyboardEvent) {
      if (!event.isComposing && (event.ctrlKey || event.metaKey) && !event.altKey && !event.shiftKey &&
          event.key.toLowerCase() === 'k' && !selected && !confirming) {
        event.preventDefault()
        search.current?.focus()
      }
    }
    document.addEventListener('keydown', shortcut)
    return () => document.removeEventListener('keydown', shortcut)
  }, [selected, confirming])

  useEffect(() => {
    const controller = new AbortController()
    setBusy(true)
    setError('')
    const timer = setTimeout(async () => {
      try {
        const response = await fetch('/api/feed', {
          method: 'POST', headers: { 'Content-Type': 'application/json' },
          body: JSON.stringify(query), signal: controller.signal,
        })
        if (!response.ok) throw Error()
        const result = await response.json()
        if (!controller.signal.aborted) setPage(result)
      } catch {
        if (!controller.signal.aborted) { setPage(undefined); setError('Falha ao carregar as vagas.') }
      } finally { if (!controller.signal.aborted) setBusy(false) }
    }, 200)
    return () => { clearTimeout(timer); controller.abort() }
  }, [query, revision])

  useEffect(() => {
    if (busy) return
    if (focusPageEdge.current) {
      const buttons = table.current?.querySelectorAll<HTMLButtonElement>('.job-title')
      const target = focusPageEdge.current === 'first' ? buttons?.[0] : buttons?.[buttons.length - 1]
      const focus = target ?? search.current
      focus?.focus()
      focusPageEdge.current = null
    }
    if (returnTo.current == null) return
    const button = document.getElementById('job-' + returnTo.current)
    const fallback = document.querySelector<HTMLButtonElement>('.job-title')
    const target = button ?? fallback ?? search.current
    target?.focus()
    returnTo.current = null
  }, [busy, page])

  function navigateRow(event: ReactKeyboardEvent<HTMLButtonElement>, job: Job) {
    if (busy || selected || confirming || event.nativeEvent.isComposing || event.ctrlKey || event.altKey ||
        event.metaKey || event.shiftKey) return
    const key = event.key.toLowerCase()
    if (key === 's' || key === 'd') {
      event.preventDefault()
      if (!event.repeat) act(job, key === 's' ? 'save' : 'discard')
      return
    }
    if (!['arrowdown', 'arrowup', 'home', 'end'].includes(key)) return
    event.preventDefault()
    const buttons = Array.from(table.current?.querySelectorAll<HTMLButtonElement>('.job-title') ?? [])
    if (key === 'home' || key === 'end') {
      buttons[key === 'home' ? 0 : buttons.length - 1]?.focus()
      return
    }
    const step = key === 'arrowdown' ? 1 : -1
    const next = buttons[buttons.indexOf(event.currentTarget) + step]
    if (next) { next.focus(); return }
    if (!page) return
    const target = page.page + step
    if (target < 1 || (target - 1) * page.size >= page.total || event.repeat) return
    focusPageEdge.current = step > 0 ? 'first' : 'last'
    setBusy(true)
    setQuery(current => ({ ...current, page: target }))
  }

  async function resize(pageSize: number) {
    setSaving(true)
    try {
      const response = await fetch('/api/feed/size', {
        method: 'PUT', headers: { 'Content-Type': 'application/json' }, body: JSON.stringify({ pageSize }),
      })
      if (!response.ok) throw Error()
      setQuery(q => ({ ...q, page: 1 }))
    } catch { setError('Falha ao salvar o tamanho da página.') }
    finally { setSaving(false) }
  }

  return <div className="feed">
    <div className="flex flex-wrap justify-between items-center gap-3">
      <div><h1>Vagas</h1><p>Abra uma vaga para consultar os requisitos e a composição da nota.</p></div>
      <LocalDownload endpoint="/api/feed/csv" filename="vagas.csv" body={query} disabled={busy}/>
      <button onClick={() => refresh(n => n + 1)} disabled={busy}>Atualizar lista</button>
    </div>
    {queue.length > 0 && <Link className="primary mt-3 w-fit" to="/preparacao">Revisar seleção ({queue.length})</Link>}
    <details className="mt-3 text-sm">
      <summary className="cursor-pointer">Adzuna · Desativada</summary>
      <p>A coleta aguarda confirmação da cota gratuita, dos campos permitidos e das regras de atribuição.</p>
    </details>
    <ManualImport refresh={() => refresh(n => n + 1)}/>
    <RemotiveImport refresh={() => refresh(n => n + 1)}/>
    {notices}
    <div className="tracks">
      {tracks.map(track => <button key={track} aria-pressed={query.track === track}
        onClick={() => setQuery({ ...query, track, page: 1 })}>{track} {page && (page.counts[track] ?? 0)}</button>)}
      <button disabled title="Reservada para o piloto">Desenvolvimento</button>
      <label><input type="checkbox" checked={query.unread}
        onChange={e => setQuery({ ...query, unread: e.target.checked, page: 1 })}/> Ainda não visualizadas</label>
    </div>
    <div className="card results">
      <div className="filters">
        {(Object.keys(filters) as (keyof typeof filters)[]).map(key => <label key={key}>{filters[key]}
          <input ref={key === 'keyword' ? search : undefined} type="search" maxLength={160} value={query[key]}
            placeholder={key === 'keyword' ? 'Título ou descrição' : undefined}
            onChange={e => setQuery({ ...query, [key]: e.target.value, page: 1 })}/>
        </label>)}
        <button onClick={() => setQuery({ ...empty, page: 1, track: query.track })}>Limpar</button>
      </div>
      {error && <p role="alert" className="p-4">{error}</p>}
      {busy && <p role="status" className="px-4">Buscando vagas…</p>}
      {page && <div aria-busy={busy}>
        {page.items.length === 0 ? <div className="empty"><Search size={28}/>
          <h3>Nenhuma vaga nesta lista</h3>
          <p>Confira os filtros e as outras abas. Consulte Revisar para vagas sem classificação ou de entrada sem área reconhecida.</p>
        </div> :
          <table ref={table} aria-label="Vagas abertas">
            <thead><tr>{['Vaga', 'Empresa', 'Área', 'Salário', 'Modalidade', 'Localização', 'Geral', 'Técnica']
              .map(name => <th key={name}>{name}</th>)}</tr></thead>
            <tbody>{page.items.map(job => <tr key={job.id} onClick={() => { if (!busy) setSelected(job) }}>
              <td><button id={'job-' + job.id} disabled={busy} className="job-title"
                aria-keyshortcuts="S D ArrowUp ArrowDown Home End"
                onKeyDown={event => navigateRow(event, job)}>
                {!job.viewed && <span aria-label="Não visualizada" role="img" className="unread"/>}{job.title}
              </button><RemotiveLink source={job.remotive}/><Attribution link={job.adzuna}/>{job.previous && <small>Há outro envio à empresa</small>}<Actions job={job} act={act}/>
                <label className="flex items-center gap-2 mt-2" onClick={event => event.stopPropagation()}>
                  <input type="checkbox" checked={queue.includes(job.id)} aria-label={'Preparar ' + job.title}
                    onChange={() => toggle(job.id)}/> Preparar
                </label></td>
              <td data-label="Empresa">{job.company}</td><td data-label="Área">{job.area || '—'}</td>
              <td data-label="Salário">{salary(job)}</td><td data-label="Modalidade">{job.mode || '—'}</td>
              <td data-label="Localização">{job.location || '—'}</td>
              <td data-label="Geral"><strong>{number(job.overallScore)}</strong></td>
              <td data-label="Técnica">{number(job.technicalPercent, '%')}</td>
            </tr>)}</tbody>
          </table>}
        <div className="paging">
          <label>Por página <select value={page.size} disabled={saving || busy} onChange={e => void resize(Number(e.target.value))}>
            {[10, 20, 25, 50].map(n => <option key={n}>{n}</option>)}
          </select></label>
          <span aria-live="polite">{page.total ? (page.page - 1) * page.size + 1 : 0} a {Math.min(page.page * page.size, page.total)} de {page.total} vagas</span>
          <button aria-label="Página anterior" disabled={busy || page.page <= 1}
            onClick={() => setQuery({ ...query, page: page.page - 1 })}><ChevronLeft size={16}/></button>
          <span>{page.page} / {Math.max(1, Math.ceil(page.total / page.size))}</span>
          <button aria-label="Próxima página" disabled={busy || page.page * page.size >= page.total}
            onClick={() => setQuery({ ...query, page: page.page + 1 })}><ChevronRight size={16}/></button>
        </div>
      </div>}
    </div>
    {selected && <Vacancy job={selected} act={(job, action) => {
      setSelected(undefined)
      refresh(n => n + 1)
      act(job, action)
    }} close={() => {
      returnTo.current = selected.id
      setBusy(true)
      setSelected(undefined)
      refresh(n => n + 1)
    }}/>}
  </div>
}
