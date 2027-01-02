import { ApplicationBoard } from './ApplicationBoard'
import { Preparation } from './Preparation'
import { Collection } from './Collection'
import { Feed } from './Feed'
import { Profile } from './Profile'
import { useState } from 'react'
import { Link, NavLink, Navigate, Route, Routes } from 'react-router'
import { BriefcaseBusiness, ChevronRight, ClipboardList, FileText, Keyboard, Settings, Menu, Radar, UserRound, X } from 'lucide-react'
import { Connection } from './Connection'
import { Theme } from './Theme'

const sections = [
  ['vagas', 'Vagas', BriefcaseBusiness, 'Consulte as vagas importadas.'],
  ['preparacao', 'Preparação', FileText, 'Aqui você poderá revisar os materiais das vagas selecionadas.'],
  ['candidaturas', 'Candidaturas', ClipboardList, 'Aqui você poderá acompanhar as etapas de cada candidatura.'],
  ['perfil', 'Perfil e modelos', UserRound, 'Aqui você poderá editar competências, currículos e respostas.'],
  ['configuracoes', 'Configurações', Settings, 'Gerencie as fontes.'],
  ['atalhos', 'Atalhos', Keyboard, 'Em Vagas, Ctrl + K foca a busca. Use as setas para percorrer a lista, Enter para abrir os detalhes, S para salvar, D para descartar e Esc para fechar.'],
] as const

const metrics = [
  ['Novas vagas hoje', 'Desde 0h'], ['Vagas prioritárias', 'Com nota geral a partir de 85'],
  ['Ainda não visualizadas', 'Em todas as listas de vagas'], ['Aguardando envio', 'Materiais já revisados'],
  ['Enviadas na semana', 'De segunda-feira a hoje'], ['Processos ativos', 'Do envio até a decisão'],
  ['Taxa de retorno', 'Últimos 30 dias'],
]

function Dashboard() {
  const date = new Intl.DateTimeFormat('pt-BR', { day: 'numeric', month: 'long', timeZone: 'America/Sao_Paulo' })
  return <>
    <div className="flex flex-wrap items-center justify-between gap-4">
      <div><h1>Painel</h1><p>Hoje, {date.format(new Date())}</p></div>
      <Link className="primary" to="/vagas">Explorar vagas <ChevronRight size={17} /></Link>
    </div>
    <dl className="grid grid-cols-2 lg:grid-cols-4 gap-3 md:gap-4 my-6">
      {metrics.map(([label, caption]) => <div className="card" key={label}>
        <dt>{label}</dt><dd aria-label="Indisponível">—</dd><dd>{caption}</dd>
      </div>)}
    </dl>
    <Collection />
    <section className="card">
      <h2>Prioridades de hoje</h2>
      <div className="empty">
        <Radar size={42} strokeWidth={1.5} />
        <h3>Consulte as oportunidades na seção Vagas.</h3>
        <p>O painel de prioridades ainda está em desenvolvimento.</p>
      </div>
    </section>
  </>
}

export function App() {
  const [open, setOpen] = useState(false)
  const [queue, setQueue] = useState<number[]>([])
  function toggle(id: number) {
    setQueue(current => current.includes(id) ? current.filter(item => item !== id) : [...current, id])
  }
  return <>
    <header onKeyDown={e => { if (e.key === 'Escape') setOpen(false) }}>
      <div className="bar">
        <Link className="brand" to="/" onClick={() => setOpen(false)}><Radar size={36} /> JobRadar</Link>
        <button className="menu" aria-expanded={open} aria-controls="sections" onClick={() => setOpen(!open)}>
          {open ? <X /> : <Menu />} Menu
        </button>
        <nav id="sections" aria-label="Principal" className={open ? 'open' : ''} onClick={() => setOpen(false)}>
          <NavLink to="/">Painel</NavLink>
          {sections.map(([path, label]) => <NavLink key={path} to={'/' + path}>{label}</NavLink>)}
        </nav>
        <Theme />
      </div>
    </header>
    <main>
      <Routes>
        <Route path="/" element={<Dashboard />} />
        {sections.map(([path, label, Icon, text]) => <Route key={path} path={path} element={
          path === "configuracoes" ? <Collection settings /> : path === "vagas" ? <Feed queue={queue} toggle={toggle} /> : path === "preparacao" ? <Preparation queue={queue} remove={id => setQueue(current => current.filter(item => item !== id))} /> : path === "candidaturas" ? <ApplicationBoard /> : path === "perfil" ? <Profile /> : <><h1>{label}</h1><section className="card empty mt-6"><Icon size={40} />
            <h2>{path === 'atalhos' ? 'Navegação pelo teclado' : 'Em desenvolvimento'}</h2>
            <p>{text}</p><Link to="/">Voltar ao painel</Link>
          </section></>
        } />)}
        <Route path="*" element={<Navigate to="/" replace />} />
      </Routes>
    </main>
    <Connection />
  </>
}
