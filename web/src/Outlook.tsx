import { useEffect, useState } from 'react'

type Status = { supported: boolean, configured: boolean, linked: boolean, automatic?: boolean, reports?: boolean, importantAlerts?: boolean }
type Action = 'recruitment' | 'alerts' | 'connect' | 'disconnect' | 'check'

export function explanation(status: Status) {
  if (!status.supported) return 'O login do Outlook requer Windows para proteger a sessão local.'
  if (!status.configured) return 'Registro Microsoft pendente. Configure Outlook__ClientId e reinicie o aplicativo.'
  return status.linked ? 'Sessão salva neste dispositivo.' : 'Use a conta pessoal Microsoft dedicada às vagas.'
}

export function importSummary(added: number, more: boolean) {
  return 'Novas vagas nesta página: ' + added + '. ' +
    (more ? 'Importe novamente para ler a próxima página.' : 'Consulta concluída.')
}

export function Outlook() {
  const [status, setStatus] = useState<Status>()
  const [address, setAddress] = useState('')
  const [busy, setBusy] = useState(false)
  const [message, setMessage] = useState('')
  useEffect(() => {
    const controller = new AbortController()
    fetch('/api/outlook', { signal: controller.signal })
      .then(r => r.ok ? r.json() : Promise.reject()).then(setStatus)
      .catch(() => { if (!controller.signal.aborted) setMessage('Não foi possível verificar a sessão local.') })
    return () => controller.abort()
  }, [])

  async function run(action: Action) {
    if (!status || busy) return
    setBusy(true)
    setMessage(action === 'connect' ? 'Conclua o login no navegador do sistema.' : 'Aguarde…')
    try {
      const response = await fetch('/api/outlook/' + action, {
        method: 'POST', headers: { 'Content-Type': 'application/json' },
        body: JSON.stringify(action === 'connect' ? { address: address.trim() } : {}),
      })
      if (!response.ok) {
        const messages: Record<number, string> = {
          400: 'Confirme se o endereço corresponde à conta selecionada.',
          401: 'A sessão expirou. Desconecte e entre novamente.',
          409: 'Sessão alterada ou ocupada. Reabra o perfil e confira a conta.',
          429: 'Limite da Microsoft atingido. Tente mais tarde.',
        }
        setMessage(messages[response.status] ?? 'Operação não concluída. Confira a conexão e o registro Microsoft.')
      } else if (action === 'alerts') {
        const page = await response.json()
        setMessage(importSummary(page.added, page.more))
      } else if (action === 'recruitment') {
        const page = await response.json()
        setMessage('Candidaturas atualizadas nesta página: ' + page.changed + '. ' +
          (page.more ? 'Verifique novamente para continuar.' : 'Consulta concluída.'))
      } else if (action === 'check') {
        const page = await response.json()
        setMessage('Nesta página, ' + page.accepted + ' mensagens candidatas e ' + page.ignored +
          ' ignoradas. ' + (page.more ? 'Verifique novamente para consultar a próxima página.' : 'Consulta concluída.'))
      } else {
        setAddress('')
        setStatus({ ...status, linked: action === 'connect' })
        setMessage(action === 'connect' ? 'Conta vinculada.' : 'Sessão removida deste dispositivo.')
      }
    } catch { setMessage('Falha de conexão com a API local.') }
    finally { setBusy(false) }
  }

  return <details className="card mt-5 outlook">
    <summary className="cursor-pointer font-semibold">Outlook · {status?.linked ? 'Sessão local' : 'Conta dedicada'}</summary>
    {status && <p className="mt-3">{explanation(status)}</p>}
    {status?.supported && status.configured && <p className="my-3">
      A Microsoft solicita permissão para ler a caixa postal e enviar e-mails. O diagnóstico consulta apenas
      metadados da Caixa de Entrada e ignora relatórios do JobRadar. Nenhuma mensagem será enviada ou alterada.
    </p>}
    {status?.supported && status.configured && !status.linked &&
      <form autoComplete="off" className="flex flex-wrap items-end gap-3" onSubmit={e => { e.preventDefault(); void run('connect') }}>
        <label>Endereço da conta dedicada
          <input type="email" value={address} onChange={e => setAddress(e.target.value)} required
            className="block mt-1 p-2 rounded border w-full" disabled={busy}/>
        </label>
        <button className="primary" disabled={busy}>Conectar com a Microsoft</button>
      </form>}
    {status?.linked && <p>
      A importação lê o conteúdo de alertas reconhecidos do LinkedIn, Gupy, Indeed, Glassdoor, Vagas.com e Wellfound.
      Apenas os dados das vagas ficam no banco local. {status.automatic ? 'Intervalo automático definido em Configurações.' : 'Importação manual.'}
    </p>}
    {status?.linked && <p>Resumos por e-mail {status.reports ? 'ativados' : 'desativados'} ·
      Alertas importantes {status.importantAlerts ? 'ativados' : 'desativados'}.</p>}
    {status?.linked && <div className="flex flex-wrap gap-3 mt-3">
      <button disabled={busy || !status.configured} className="primary" onClick={() => run('check')}>Verificar Caixa de Entrada</button>
      <button disabled={busy || !status.configured} onClick={() => run('alerts')}>Importar alertas</button>
      <button disabled={busy || !status.configured} onClick={() => run('recruitment')}>Verificar respostas de recrutamento</button>
      <button disabled={busy} onClick={() => run('disconnect')}>Desconectar neste dispositivo</button>
    </div>}
    <p role="status" className="mt-2">{message}</p>
  </details>
}
