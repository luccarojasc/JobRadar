import { useEffect, useState } from 'react'

type Data = {
  newToday: number, priority: number, unread: number, ready: number, submittedThisWeek: number, active: number,
  response: { start: string, end: string, submitted: number, replied: number, percent: number | null }
}

const metrics = [
  ['newToday', 'Novas vagas hoje', 'Desde 0h'],
  ['priority', 'Vagas prioritárias', 'Com nota geral a partir de 85'],
  ['unread', 'Ainda não visualizadas', 'Em todas as listas de vagas'],
  ['ready', 'Aguardando envio', 'Vagas abertas na etapa Pronta'],
  ['submittedThisWeek', 'Enviadas na semana', 'De segunda-feira a hoje'],
  ['active', 'Processos ativos', 'Do envio até a decisão'],
] as const
const count = new Intl.NumberFormat('pt-BR')
const formatDate = (value: string) => value.split('-').reverse().join('/')

export function DashboardMetrics() {
  const [days, setDays] = useState(30)
  const [data, setData] = useState<Data>()
  const [failed, setFailed] = useState(false)
  const [attempt, setAttempt] = useState(0)
  useEffect(() => {
    const controller = new AbortController()
    fetch('/api/dashboard?days=' + days, { signal: controller.signal }).then(async response => {
      if (!response.ok) throw Error()
      const body: Data = await response.json()
      if (!controller.signal.aborted) setData(body)
    }).catch(() => { if (!controller.signal.aborted) setFailed(true) })
    return () => controller.abort()
  }, [days, attempt])
  const response = data?.response
  const unavailable = data ? undefined : 'Indisponível'
  return <>
    {failed && <div className="flex gap-3 items-center mt-3"><p role="alert">Não foi possível atualizar os indicadores.</p>
      <button type="button" onClick={() => { setFailed(false); setAttempt(n => n + 1) }}>Tentar novamente</button></div>}
    <dl className="grid grid-cols-2 lg:grid-cols-4 gap-3 md:gap-4 my-6">
      {metrics.map(([key, label, caption]) => <div className="card" key={key}>
        <dt>{label}</dt><dd aria-label={unavailable}>{data ? count.format(data[key]) : '—'}</dd><dd>{caption}</dd>
      </div>)}
      <div className="card">
        <dt>Taxa de retorno</dt><dd aria-label={unavailable ?? (response?.percent === null ? 'Sem envios no período' : undefined)}>
          {response?.percent == null ? '—' : count.format(response.percent) + '%'}
        </dd>
        <dd>
          <label>Período <select aria-label="Período da taxa de retorno" value={days} onChange={event => {
            setData(undefined)
            setFailed(false)
            setDays(Number(event.target.value))
          }}>
            {[7, 30, 90].map(value => <option key={value} value={value}>Últimos {value} dias</option>)}
          </select></label>
          {response && <p className="mt-2">{response.replied} de {response.submitted} envios com resposta efetiva<br/>
            {formatDate(response.start)} a {formatDate(response.end)}</p>}
        </dd>
      </div>
    </dl>
  </>
}
