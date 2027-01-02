import { useEffect, useState } from 'react'
import { Link } from 'react-router'

type Source = {
  key: string, enabled: boolean, locked: boolean, ready: boolean, minutes: number,
  last: string | null, failures: number, pending: number
}
type Snapshot = { high: boolean, rows: Source[], remotive: string | null }
const names: Record<string, string> = { Careers: 'Páginas de carreira', Alerts: 'Alertas do Outlook', Recruitment: 'Respostas de recrutamento' }
function last(value: string | null) {
  return value ? new Date(value).toLocaleString('pt-BR') : 'Sem coleta registrada'
}
export function state(row: Source) {
  if (row.locked) return 'Bloqueada pelo ambiente'
  if (!row.enabled) return 'Pausada'
  if (!row.ready) return ['Alerts', 'Recruitment'].includes(row.key) ? 'Conecte o Outlook no perfil' : 'Salve as áreas do perfil'
  if (row.failures) return 'Com falha ou em espera'
  return row.pending ? 'Coleta pendente' : 'Ativa'
}
async function read(): Promise<Snapshot> {
  const response = await fetch('/api/collection')
  if (!response.ok) throw new Error()
  return response.json()
}
export function Collection({ settings = false }: { settings?: boolean }) {
  const [data, setData] = useState<Snapshot>()
  const [message, setMessage] = useState('')
  const [busy, setBusy] = useState(false)
  useEffect(() => {
    let mounted = true
    const update = () => read().then(value => {
      if (mounted) { setData(value); setMessage('') }
    }).catch(() => { if (mounted) setMessage('Falha ao consultar as fontes.') })
    void update()
    const timer = settings ? undefined : window.setInterval(update, 60000)
    return () => { mounted = false; window.clearInterval(timer) }
  }, [settings])

  async function send(key: string, rule?: { enabled: boolean, minutes: number }) {
    setBusy(true)
    setMessage(rule ? 'Salvando…' : 'Verificando fontes…')
    try {
      const response = await fetch('/api/collection/' + key, rule ? {
        method: 'PUT', headers: { 'Content-Type': 'application/json' }, body: JSON.stringify(rule)
      } : { method: 'POST' })
      if (response.status === 409) { setMessage('Já há uma coleta em andamento.'); return }
      if (!response.ok) throw new Error()
      const result = rule ? null : await response.json()
      setData(await read())
      setMessage(rule ? 'Preferências salvas.' : result.code === 'load' ? 'Coleta adiada por carga alta.'
        : result.code === 'waiting' ? 'Nenhuma fonte disponível agora. Confira os intervalos e as configurações.'
        : 'Consultas iniciadas nesta rodada: ' + result.attempts + '. Confira o estado das fontes.')
    } catch { setMessage('Operação não concluída. Confira a conexão e tente novamente.') }
    finally { setBusy(false) }
  }
  const latest = [data?.remotive, ...(data?.rows.map(row => row.last) ?? [])]
    .filter((value): value is string => !!value).sort().at(-1)
  return <>
    {settings && <><h1>Configurações</h1>
      <p>Ative as fontes desejadas e salve cada linha. Os intervalos são em minutos, até 10.080 (7 dias).</p>
      <p>Atualizar antecipa uma consulta por provedor após 15 minutos. Pausas do serviço têm prioridade.
        As páginas de carreira compartilham o limite do Greenhouse.</p></>}
    <section className="card my-5 collection">
      <div className="flex flex-wrap items-center justify-between gap-3">
        <h2>{settings ? 'Frequência de coleta' : 'Última coleta das fontes'}</h2>
        {settings ? <button disabled={busy || !data} onClick={() => send('all')}>Atualizar fontes ativas</button>
          : <Link to="/configuracoes" className="underline">Configurar fontes</Link>}
      </div>
      {!settings && data && <p className="mt-2">{last(latest ?? null)}</p>}
      {data?.high && <p>Carga alta. A coleta será retomada automaticamente.</p>}
      <p role="status" className="my-2">{message}</p>
      {data?.rows.map(row => {
        const name = names[row.key] ?? row.key
        const min = row.key === 'Recruitment' ? 10 : row.key === 'Alerts' ? 30 : 60
        return <form className="source-row" key={row.key + row.minutes + row.enabled}
          onSubmit={e => {
            e.preventDefault()
            const fields = new FormData(e.currentTarget)
            void send(row.key, { enabled: fields.has('enabled'), minutes: Number(fields.get('minutes')) })
          }}>
          <div className="grow"><h3>{name}</h3><p>{state(row)} · {last(row.last)}</p></div>
          {settings && <fieldset className="flex flex-wrap items-center gap-3" disabled={busy || row.locked}>
            <label><input type="checkbox" name="enabled" aria-label={'Ativar ' + name} defaultChecked={row.enabled}/> Ativar</label>
            <label>Intervalo <input type="number" name="minutes" required min={min} max={10080}
              aria-label={'Intervalo de ' + name} defaultValue={row.minutes}/> min</label>
            <button aria-label={'Salvar ' + name}>Salvar</button>
            <button type="button" aria-label={'Atualizar ' + name} disabled={!row.enabled || !row.ready}
              onClick={() => send(row.key)}>Atualizar</button>
          </fieldset>}
        </form>
      })}
      {data && <p className="mt-3">Remotive · Manual em Vagas · {last(data.remotive)}<br/>Adzuna · Desativada</p>}
    </section>
  </>
}
