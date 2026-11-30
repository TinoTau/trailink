import { Suspense, lazy, useCallback, useEffect, useRef, useState } from 'react'
import { ordersApi } from '../../api/orders'
import type { OrderRoute } from '../../types'
import { RouteThumbnail } from './RouteThumbnail'
import { routeSummary } from './routeStyle'
import './route.css'

const RouteSheet = lazy(() => import('./RouteSheet'))

interface RouteState {
  orderId: string
  route: OrderRoute | null
  error: string | null
}

function errorText(reason: unknown) {
  return reason instanceof Error ? reason.message : '读取路线失败'
}

/**
 * 读一张单的路线。路线图照存下的 AI 识别结果画（AI 建单时顺便识别的，或点「更新地图」时识别的）：
 * - load：读存下的结果（订单改过会标 stale），不调 AI；
 * - update（「更新地图」）：能识别的人叫 AI 按订单现在的内容重新识别并重画；不能识别的人只重新读。
 * 失败时 error 有值，route 还是上一次的，界面要明说「还是上次的地图」。
 * 换了一张单不用上一张的结果；旧请求晚回来也不会盖掉新的。
 */
function useOrderRoute(orderId: string) {
  const [state, setState] = useState<RouteState | null>(null)
  const [busy, setBusy] = useState<'load' | 'recognize' | null>(null)
  const latest = useRef(0)
  // 正在识别的单；识别期间要求的重新读，等识别完再读（不然读的结果盖掉识别结果，用户以为没识别、再花一次钱）。
  const recognizing = useRef<string | null>(null)
  const loadAfterRecognize = useRef(false)

  const run = useCallback(
    async (kind: 'load' | 'recognize'): Promise<OrderRoute | null> => {
      if (kind === 'load' && recognizing.current === orderId) {
        loadAfterRecognize.current = true
        return null
      }

      /** 发一次请求，结果只在它还是最新一次时写进来。 */
      async function fetchInto(request: () => Promise<OrderRoute>) {
        const ticket = ++latest.current
        try {
          const route = await request()
          if (ticket === latest.current) setState({ orderId, route, error: null })
          return { route, latest: ticket === latest.current }
        } catch (reason) {
          if (ticket === latest.current) setState((current) => ({ orderId, route: current?.orderId === orderId ? current.route : null, error: errorText(reason) }))
          return { route: null, latest: ticket === latest.current }
        }
      }

      setBusy(kind)
      if (kind === 'load') {
        const result = await fetchInto(() => ordersApi.route(orderId))
        if (result.latest) setBusy(null)
        return result.route
      }

      recognizing.current = orderId
      loadAfterRecognize.current = false
      const recognized = await fetchInto(() => ordersApi.recognizeRoute(orderId))
      recognizing.current = null
      if (loadAfterRecognize.current) {
        // 识别期间订单又改过：识别完再读一次，好标出「订单改过」。
        loadAfterRecognize.current = false
        const reloaded = await fetchInto(() => ordersApi.route(orderId))
        if (reloaded.latest) setBusy(null)
      } else if (recognized.latest) {
        setBusy(null)
      }
      return recognized.route
    },
    [orderId],
  )

  const mine = state?.orderId === orderId ? state : null
  const route = mine?.route ?? null
  const update = useCallback(() => run(route?.canRecognize ? 'recognize' : 'load'), [route, run])
  return { route, error: mine?.error ?? null, busy, load: () => run('load'), update }
}

type RouteLoader = ReturnType<typeof useOrderRoute>

/** 还没识别过、这个人又不能识别时的说明。 */
const WAIT_FOR_RECOGNITION = '还没识别路线，要调度员或派到的司导点「识别路线」'

/** 整页地图：带「更新地图」，更新失败、订单改过都在标题下写明。 */
function Sheet({ title, loader, onClose }: { title: string; loader: RouteLoader; onClose: () => void }) {
  if (!loader.route || loader.route.status === 'missing') {
    return null
  }
  return (
    <Suspense fallback={null}>
      <RouteSheet
        route={loader.route}
        title={title}
        refreshing={loader.busy !== null}
        refreshError={loader.error}
        onRefresh={() => void loader.update()}
        onClose={onClose}
      />
    </Suspense>
  )
}

/**
 * 订单详情里的「路线图」一行：缩略图 + 一句概况，点开整页地图；右边「更新」（还没识别过时是「识别路线」）。
 * 打开时只读存下的结果，不自动调 AI；订单改过只标出来，有人点了才重新识别。
 * version 变了（订单的日期、住宿、行程、活动改过）就重新读一次，好标出「订单改过」。
 * 抢单页一次列出很多张单，用 {@link RouteButton}：点了才读。
 */
export function RouteEntry({ orderId, version, title }: { orderId: string; version: string; title: string }) {
  const loader = useOrderRoute(orderId)
  const { load } = loader
  const [open, setOpen] = useState(false)

  useEffect(() => {
    void load()
    // load 随 orderId 变；version 变了也要重新读。
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [orderId, version])

  const { route, error, busy } = loader
  const drawn = route && route.status !== 'missing' ? route : null
  const canUpdate = Boolean(route && (route.canRecognize || route.status !== 'missing'))
  return (
    <div className="route-entry">
      <span>路线图</span>
      {busy === 'recognize' && !drawn ? <small>正在用 AI 识别路线…</small> : null}
      {!busy && !route && !error ? <small>正在读取路线…</small> : null}
      {error ? <small className="route-entry-error">{drawn ? `更新失败：${error}` : error}</small> : null}
      {route?.status === 'missing' && !busy && !error ? <small>{route.canRecognize ? '还没识别路线' : WAIT_FOR_RECOGNITION}</small> : null}
      {drawn ? (
        <button type="button" className="route-entry-card" onClick={() => setOpen(true)} aria-label="打开路线图">
          <RouteThumbnail route={drawn} />
          <span>
            <strong className={drawn.breakCount > 0 ? 'route-head-bad' : undefined}>{routeSummary(drawn)}</strong>
            <small className={drawn.status === 'stale' ? 'route-stale' : undefined}>
              {error ? '这是上次的路线，点开看地图' : drawn.status === 'stale' ? '订单改过，这是上次识别的路线' : '点开看地图和每天的路线'}
            </small>
          </span>
        </button>
      ) : null}
      {canUpdate || (error && !route) ? (
        <button type="button" className="dispatcher-chip route-refresh" disabled={busy !== null} onClick={() => void loader.update()}>
          {busy === 'recognize' ? '正在识别…' : busy ? '正在更新…' : route?.status === 'missing' ? '识别路线' : '更新'}
        </button>
      ) : null}
      {open ? <Sheet title={title} loader={loader} onClose={() => setOpen(false)} /> : null}
    </div>
  )
}

/** 抢单卡片上的「路线图」按钮：点了才读，读到识别结果就打开整页地图（里面同样有「更新地图」）。 */
export function RouteButton({ orderId, title }: { orderId: string; title: string }) {
  const loader = useOrderRoute(orderId)
  const [open, setOpen] = useState(false)

  async function show() {
    const route = await loader.load()
    if (route && route.status !== 'missing') {
      setOpen(true)
    }
  }

  const reading = loader.busy !== null && !open
  return (
    <>
      <button type="button" className="dispatcher-chip" disabled={reading} onClick={() => void show()}>
        {reading ? '正在读取…' : '路线图'}
      </button>
      {loader.error && !open ? <small className="route-entry-error">{loader.error}</small> : null}
      {loader.route?.status === 'missing' && !open ? <small className="route-entry-note">{WAIT_FOR_RECOGNITION}</small> : null}
      {open ? <Sheet title={title} loader={loader} onClose={() => setOpen(false)} /> : null}
    </>
  )
}
