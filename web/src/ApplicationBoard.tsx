import { LocalDownload } from './LocalDownload'
import { Notes } from './Notes'
import { useEffect, useRef, useState } from 'react'
import {
  closestCenter, pointerWithin, DndContext, DragOverlay, KeyboardSensor, PointerSensor, useDraggable,
  useDroppable, useSensor, useSensors, type DragEndEvent, type KeyboardCoordinateGetter
} from '@dnd-kit/core'

const columns = [
  { title: 'Preparação', stages: [['Saved', 'Salva'], ['Preparing', 'Em preparação'], ['Ready', 'Pronta']] },
  { title: 'Aguardando retorno', stages: [['Submitted', 'Enviada'], ['UnderReview', 'Em análise']] },
  { title: 'Entrevistas e testes', stages: [['InitialContact', 'Contato inicial'], ['HrInterview', 'Entrevista com RH'],
    ['TechnicalTest', 'Teste técnico'], ['TechnicalInterview', 'Entrevista técnica'], ['FinalInterview', 'Entrevista final']] },
  { title: 'Decisão', stages: [['OfferReceived', 'Proposta recebida']] },
  { title: 'Encerradas', stages: [['Hired', 'Contratada'], ['Rejected', 'Rejeitada'], ['Withdrawn', 'Desistência'],
    ['NoReply', 'Sem retorno'], ['VacancyClosed', 'Vaga encerrada']] },
]
const labels = Object.fromEntries(columns.flatMap(column => column.stages))

type Card = { id: number, title: string, company: string, stage: string, eventId: number | null, closedAt: string | null }
type Move = { card: Card, stage: string }


function Tile({ card }: { card: Card }) {
  return <><strong className="block wrap-anywhere">{card.title}</strong>
    <span className="block wrap-anywhere">{card.company}</span>
    <small>{labels[card.stage]}{card.closedAt && card.stage !== 'VacancyClosed' ? ' · Anúncio encerrado' : ''}</small></>
}

function DraggableCard({ card, disabled }: { card: Card, disabled: boolean }) {
  const { attributes, listeners, setNodeRef, isDragging } = useDraggable({
    id: card.id, data: { stage: card.stage }, disabled,
  })
  return <button className={'board-tile' + (isDragging ? ' opacity-40' : '')} type="button"
    ref={setNodeRef} {...attributes} {...listeners}><Tile card={card}/></button>
}

function CardDetails({ card, onClose }: { card: Card, onClose: () => void }) {
  const dialog = useRef<HTMLDialogElement>(null)
  useEffect(() => { dialog.current?.showModal() }, [])
  return <dialog ref={dialog} className="vacancy card" aria-labelledby="application-detail-title" onClose={onClose}>
    <h2 id="application-detail-title">{card.title}</h2>
    <p>{card.company}</p>
    <Notes jobId={card.id} stages={labels}/>
    <form method="dialog" className="mt-4"><button>Fechar detalhes</button></form>
  </dialog>
}

function Destination({ stage, label }: { stage: string, label: string }) {
  const { setNodeRef, isOver } = useDroppable({ id: stage })
  return <div ref={setNodeRef} className={'board-target' + (isOver ? ' board-target-active' : '')}
    data-stage={stage}>{label}</div>
}

async function getCards(signal?: AbortSignal): Promise<Card[]> {
  const response = await fetch('/api/applications', { signal })
  if (!response.ok) throw Error()
  return response.json()
}

export function ApplicationBoard() {
  const [details, setDetails] = useState<Card>()
  const [cards, setCards] = useState<Card[]>([])
  const [active, setActive] = useState<Card>()
  const [pending, setPending] = useState<Move>()
  const [busy, setBusy] = useState(false)
  const [message, setMessage] = useState('Carregando candidaturas…')
  const keyboardTarget = useRef<string | undefined>(undefined)
  const keyboardCoordinates: KeyboardCoordinateGetter = (event, { context, currentCoordinates }) => {
    const directions: Record<string, number> = { ArrowLeft: -1, ArrowUp: -1, ArrowRight: 1, ArrowDown: 1 }
    const direction = directions[event.code]
    const collision = context.collisionRect
    if (!direction || !collision) return
    const targets = columns.flatMap(column => column.stages.map(([stage]) => stage))
    const from = targets.indexOf(keyboardTarget.current ?? String(context.active?.data.current?.stage))
    const target = targets[(from + direction + targets.length) % targets.length]
    const rect = context.droppableRects.get(target)
    if (!rect) return
    keyboardTarget.current = target
    return {
      x: currentCoordinates.x + rect.left + rect.width / 2 - collision.left - collision.width / 2,
      y: currentCoordinates.y + rect.top + rect.height / 2 - collision.top - collision.height / 2,
    }
  }
  const sensors = useSensors(useSensor(PointerSensor, { activationConstraint: { distance: 5 } }),
    useSensor(KeyboardSensor, { coordinateGetter: keyboardCoordinates }))

  useEffect(() => {
    const controller = new AbortController()
    getCards(controller.signal).then(rows => {
      if (!controller.signal.aborted) { setCards(rows); setMessage('') }
    }).catch(() => {
      if (!controller.signal.aborted) setMessage('Não foi possível carregar as candidaturas.')
    })
    return () => controller.abort()
  }, [])

  async function move({ card, stage }: Move, confirmSubmission = false) {
    setBusy(true)
    setPending(undefined)
    setMessage('')
    try {
      const response = await fetch('/api/applications/' + card.id + '/stage', {
        method: 'PUT', headers: { 'Content-Type': 'application/json' },
        body: JSON.stringify({ stage, expectedEvent: card.eventId, confirmSubmission }),
      })
      if (response.status === 422) { setPending({ card, stage }); return }
      if (!response.ok && response.status !== 409 && response.status !== 404) throw Error()
      setCards(await getCards())
      setMessage(response.ok ? 'Movida para ' + labels[stage] + '.' : 'O cartão mudou. Confira a etapa atual no quadro.')
    } catch { setMessage('Não foi possível atualizar o quadro. Recarregue a página para conferir a etapa.') }
    finally { setBusy(false) }
  }

  function end({ active: drag, over }: DragEndEvent) {
    const card = cards.find(item => item.id === drag.id)
    setActive(undefined)
    const stage = keyboardTarget.current ?? over?.id
    keyboardTarget.current = undefined
    if (card && stage && stage !== card.stage) void move({ card, stage: String(stage) })
  }

  return <>
    <h1>Candidaturas</h1>
    <LocalDownload endpoint="/api/applications/csv" filename="candidaturas.csv" disabled={busy || !!active || !!pending}/>
    <p className="my-3">Arraste o cartão até a etapa desejada. Pelo teclado, use Espaço para pegar, as setas para escolher e Espaço para soltar.</p>
    <p role="status">{message}</p>
    {pending && <section className="card my-3" aria-label="Confirmar envio">
      <p>Você já enviou a candidatura para <strong>{pending.card.title}</strong>? Confirme para registrar o envio e mover para {labels[pending.stage]}.</p>
      <div className="flex flex-wrap gap-2 mt-3">
        <button type="button" onClick={() => move(pending, true)}>Confirmar envio e mover</button>
        <button type="button" onClick={() => setPending(undefined)}>Cancelar movimento</button>
      </div>
    </section>}
    <DndContext sensors={sensors} collisionDetection={args => args.pointerCoordinates ? pointerWithin(args) : keyboardTarget.current ? [{ id: keyboardTarget.current }] : closestCenter(args)} onDragEnd={end}
      onDragStart={event => {
        if (event.activatorEvent instanceof KeyboardEvent) keyboardTarget.current = String(event.active.data.current?.stage)
        setActive(cards.find(card => card.id === event.active.id))
      }}
      onDragCancel={() => { keyboardTarget.current = undefined; setActive(undefined) }}
      accessibility={{
        screenReaderInstructions: { draggable: 'Pressione Espaço para pegar. Use as setas para escolher a etapa, Espaço para soltar e Escape para cancelar.' },
        announcements: {
          onDragStart: () => 'Cartão selecionado.',
          onDragOver: ({ over }) => over ? labels[String(over.id)] : undefined,
          onDragEnd: () => 'Cartão solto.',
          onDragCancel: () => 'Movimento cancelado.',
        },
      }}>
      <div className="application-board mt-4" aria-label="Quadro de candidaturas">
        {columns.map(column => {
          const items = cards.filter(card => column.stages.some(([stage]) => stage === card.stage))
          return <section className="board-column" key={column.title} aria-label={column.title}>
            <h2>{column.title} <small>{items.length}</small></h2>
            {active && <div className="board-destinations">{column.stages.map(([stage, label]) =>
              <Destination key={stage} stage={stage} label={label}/>)}</div>}
            {items.map(card => <div key={card.id} className="mb-3">
              <DraggableCard card={card} disabled={busy || !!pending}/>
              <button type="button" disabled={!!active || busy || !!pending}
                aria-label={'Notas e histórico de ' + card.title} onClick={() => setDetails(card)}>Notas e histórico</button>
            </div>)}
            {!items.length && !active && <p>Nenhuma candidatura</p>}
          </section>
        })}
      </div>
      <DragOverlay dropAnimation={null}>{active && <div className="board-tile"><Tile card={active}/></div>}</DragOverlay>
    </DndContext>
    {details && <CardDetails card={details} onClose={() => setDetails(undefined)}/>}
  </>
}
