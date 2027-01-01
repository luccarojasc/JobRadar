import { Feed } from './Feed'
import { Profile } from './Profile'
import { useState } from 'react'
import { Link, NavLink, Navigate, Route, Routes } from 'react-router'
import { BriefcaseBusiness, ChevronRight, ClipboardList, FileText, Keyboard, Menu, Radar, UserRound, X } from 'lucide-react'
import { Connection } from './Connection'
import { Theme } from './Theme'

const sections = [
  ['vagas', 'Vagas', BriefcaseBusiness, 'A coleta de vagas ainda está indisponível.'],
  ['preparacao', 'Preparação', FileText, 'Aqui você poderá revisar os materiais das vagas selecionadas.'],
  ['candidaturas', 'Candidaturas', ClipboardList, 'Aqui você poderá acompanhar as etapas de cada candidatura.'],
  ['perfil', 'Perfil e modelos', UserRound, 'Aqui você poderá editar competências, currículos e respostas.'],
  ['atalhos', 'Atalhos', Keyboard, 'Em Vagas, Ctrl + K foca a busca. Use as setas para percorrer a lista, Enter para abrir os detalhes, S para salvar, D para descartar e Esc para fechar.'],
] as const

const metrics = [
  ['Novas vagas hoje', 'Desde 0h'], ['Vagas prioritárias', 'Com nota geral a partir de 85'],
  ['Ainda não visualizadas', 'Em todas as listas de vagas'], ['Aguardando envio', 'Materiais já revisados'],
  ['Enviadas na semana', 'De segunda-feira a hoje'], ['Processos ativos', 'Do envio até a decisão'],
  ['Taxa de retorno', 'Últimos 30 dias'], ['Última coleta das fontes', 'Sem coleta registrada'],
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
    <section className="card">
      <h2>Prioridades de hoje</h2>
      <div className="empty">
        <Radar size={42} strokeWidth={1.5} />
        <h3>A coleta de vagas ainda está indisponível.</h3>
        <p>Quando houver dados, as vagas prioritárias aparecerão aqui.</p>
      </div>
    </section>
  </>
}

export function App() {
  const [open, setOpen] = useState(false)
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
          path === "vagas" ? <Feed /> : path === "perfil" ? <Profile /> : <><h1>{label}</h1><section className="card empty mt-6"><Icon size={40} />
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
