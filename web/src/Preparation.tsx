import { Submission, type SubmissionInfo } from './Submission'
import { Answers } from './Answers'
import { useEffect, useState } from 'react'
import { Link } from 'react-router'
import { CoverLetter } from './CoverLetter'
import { ResumeReview } from './ResumeReview'
import { external } from './Feed'

type Job = SubmissionInfo & { title: string, company: string, area: string | null, description: string | null, applyUrl: string | null }

function ReviewJob({ id, finish, skip }: { id: number, finish: () => void, skip: () => void }) {
  const [job, setJob] = useState<Job>()
  const [status, setStatus] = useState('Carregando vaga…')
  const [attempt, retry] = useState(0)
  useEffect(() => {
    const controller = new AbortController()
    fetch('/api/jobs/' + id + '/open', { method: 'POST', signal: controller.signal })
      .then(async response => {
        if (controller.signal.aborted) return
        if (response.status === 404) {
          setStatus('Esta vaga não está mais disponível para preparação.')
          return
        }
        if (!response.ok) throw Error()
        const details: Job = await response.json()
        if (!controller.signal.aborted) { setJob(details); setStatus('') }
      }).catch(() => {
        if (!controller.signal.aborted) setStatus('Não foi possível carregar a vaga.')
      })
    return () => controller.abort()
  }, [id, attempt])

  const url = external(job?.applyUrl ?? null)
  return <section className="card mt-4">
    {status && <p role="status">{status}</p>}
    {job && <>
      <h2>{job.title}</h2>
      <p>{job.company}{job.area && ' · ' + job.area}</p>
      {url && <a href={url} target="_blank" rel="noopener noreferrer" className="underline">Abrir formulário original</a>}
      <Submission jobId={id} info={job}/>
      <details className="my-3"><summary>Descrição da vaga</summary>
        <p className="whitespace-pre-wrap wrap-anywhere">{job.description || 'Descrição indisponível.'}</p>
      </details>
      <ResumeReview jobId={id} area={job.area} description={job.description}/>
      <CoverLetter title={job.title} company={job.company} description={job.description}/>
      <Answers/>
    </>}
    <div className="flex flex-wrap gap-3 mt-4">
      {job && <button type="button" className="primary" onClick={finish}>Concluir revisão e avançar</button>}
      {status === 'Não foi possível carregar a vaga.' && <button type="button" onClick={() => {
        setStatus('Carregando vaga…')
        retry(attempt + 1)
      }}>Tentar novamente</button>}
      <button type="button" onClick={skip}>Retirar da seleção</button>
    </div>
  </section>
}

export function Preparation({ queue, remove }: { queue: number[], remove: (id: number) => void }) {
  const [reviewed, setReviewed] = useState(0)
  const id = queue[0]
  return <>
    <h1>Preparação</h1>
    <div className="flex flex-wrap items-center gap-3 mt-3">
      <Link className="primary" to="/vagas">Selecionar vagas</Link>
      <p role="status">{queue.length ? queue.length + (queue.length === 1 ? ' vaga pendente' : ' vagas pendentes') : 'Nenhuma vaga pendente.'}
        {reviewed > 0 && ' · Revisões concluídas nesta visita: ' + reviewed}</p>
    </div>
    {id !== undefined && <ReviewJob key={id} id={id} finish={() => {
      setReviewed(n => n + 1)
      remove(id)
    }} skip={() => remove(id)}/>}
  </>
}
