import { useState, type FormEvent } from 'react'

export function ManualImport({ refresh }: { refresh: () => void }) {
  const [busy, setBusy] = useState(false)
  const [message, setMessage] = useState('')
  async function submit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    const form = event.currentTarget
    const data = Object.fromEntries(new FormData(form))
    if (!String(data.url).trim() && !String(data.description).trim()) {
      setMessage('Informe o link ou cole a descrição da vaga.')
      return
    }
    setBusy(true)
    setMessage('Importando vaga…')
    try {
      const response = await fetch('/api/manual', {
        method: 'POST', headers: { 'Content-Type': 'application/json' }, body: JSON.stringify(data)
      })
      if (response.status === 409) setMessage('Esta vaga já está registrada. Nenhuma cópia foi criada.')
      else if (response.status === 400) setMessage('Link não suportado. Apague o link e cole a descrição da vaga.')
      else if (response.status === 422) setMessage('Não foi possível consultar o anúncio. Cole a descrição para importar localmente.')
      else if (!response.ok) throw new Error()
      else {
        const { title } = await response.json()
        setMessage('Vaga importada — ' + title + '. Confira também a aba Revisar.')
        form.reset()
        refresh()
      }
    } catch { setMessage('Falha na importação. Tente novamente.') }
    finally { setBusy(false) }
  }
  return <details className="mt-3 text-sm">
    <summary className="cursor-pointer">Importar uma vaga</summary>
    <form className="profile" onSubmit={submit}>
      <p>Use um link direto do Greenhouse, Lever ou Ashby. Para outras fontes, cole apenas a descrição.</p>
      <fieldset disabled={busy}>
        <label>Link da vaga<input type="url" name="url" maxLength={2048} placeholder="https://…"/></label>
        <div className="fields my-3">
          <label>Cargo (opcional)<input name="title" maxLength={200}/></label>
          <label>Empresa (opcional)<input name="company" maxLength={200}/></label>
        </div>
        <label>Descrição da vaga<textarea name="description" maxLength={50000}
          placeholder="A primeira linha será usada como cargo se o campo estiver vazio."/></label>
        <p>Com a descrição preenchida, o link fica como referência. A importação não registra candidatura.</p>
        <button type="submit">Importar para análise</button>
      </fieldset>
      <p role="status">{message}</p>
    </form>
  </details>
}
