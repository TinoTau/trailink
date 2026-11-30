import type { OrderRoute, RouteStop } from '../../types'
import { NZ_LAND_COARSE } from './nzLandCoarse'
import { COAST_COLOR, LAND_COLOR, breakPoints, dayColor, rampColor, routeSegments, seaPatternSvg } from './routeStyle'

/** 缩略图的画框：南岛范围（投影后的坐标）。 */
const COAST_BOX = { minX: 14, minY: 11, maxX: 348, maxY: 376 }
const SEA_ID = 'route-thumb-sea'

/** 简单等距投影，只用于缩略图。 */
function project(stop: Pick<RouteStop, 'latitude' | 'longitude'>) {
  return { x: (stop.longitude - 166.25) * 58 * 0.72 + 8, y: (-40.35 - stop.latitude) * 58 + 8 }
}

/** 新西兰陆地轮廓投影成 SVG path，只算一次。 */
const LAND_PATH = NZ_LAND_COARSE.map(
  (ring) =>
    'M' +
    ring
      .map(([latitude, longitude]) => {
        const p = project({ latitude, longitude })
        return `${p.x.toFixed(1)},${p.y.toFixed(1)}`
      })
      .join('L') +
    'Z',
).join('')

/**
 * 订单信息里的路线缩略图：画新西兰轮廓（鱼鳞纹海面）和渐变线，画框对准南岛。点开看整页地图。
 * 北岛的点超出轮廓时，画框跟着点放大。
 */
export function RouteThumbnail({ route }: { route: OrderRoute }) {
  const segments = routeSegments(route)
  const points = route.days.flatMap((day) => day.stops).map(project)
  const box = points.reduce(
    (acc, p) => ({
      minX: Math.min(acc.minX, p.x),
      minY: Math.min(acc.minY, p.y),
      maxX: Math.max(acc.maxX, p.x),
      maxY: Math.max(acc.maxY, p.y),
    }),
    COAST_BOX,
  )
  const pad = 10
  const viewBox = `${box.minX - pad} ${box.minY - pad} ${box.maxX - box.minX + pad * 2} ${box.maxY - box.minY + pad * 2}`
  const stays = route.days.flatMap((day, index) =>
    day.stops.filter((stop) => stop.kind === 'stay').map((stop) => ({ stop, index })),
  )

  return (
    <svg className="route-thumb" viewBox={viewBox} role="img" aria-label="路线缩略图">
      <defs dangerouslySetInnerHTML={{ __html: seaPatternSvg(SEA_ID, 'scale(2)') }} />
      <rect x={box.minX - pad} y={box.minY - pad} width={box.maxX - box.minX + pad * 2} height={box.maxY - box.minY + pad * 2} fill={`url(#${SEA_ID})`} />
      <path d={LAND_PATH} fill={LAND_COLOR} stroke={COAST_COLOR} strokeWidth={2} strokeLinejoin="round" />
      <defs>
        {segments.map((segment, i) => {
          const a = project(segment.from)
          const b = project(segment.to)
          return (
            <linearGradient key={i} id={`route-thumb-${route.orderId}-${i}`} gradientUnits="userSpaceOnUse" x1={a.x} y1={a.y} x2={b.x} y2={b.y}>
              <stop offset="0" stopColor={rampColor(segment.t0)} />
              <stop offset="1" stopColor={rampColor(segment.t1)} />
            </linearGradient>
          )
        })}
      </defs>
      {segments.map((segment, i) => {
        const a = project(segment.from)
        const b = project(segment.to)
        return (
          <line
            key={i}
            x1={a.x}
            y1={a.y}
            x2={b.x}
            y2={b.y}
            stroke={`url(#route-thumb-${route.orderId}-${i})`}
            strokeWidth={5}
            strokeLinecap="round"
          />
        )
      })}
      {stays.map(({ stop, index }) => {
        const p = project(stop)
        return <circle key={`${index}-${stop.name}`} cx={p.x} cy={p.y} r={6} fill={dayColor(index, route.days.length)} stroke="#fff" strokeWidth={2} />
      })}
      {breakPoints(route).map((stop, i) => {
        const p = project(stop)
        return (
          <g key={`b${i}`} transform={`translate(${p.x} ${p.y})`}>
            <circle r={9} fill="#ff4d4f" stroke="#fff" strokeWidth={2} />
            <path d="M-4,-4 L4,4 M4,-4 L-4,4" stroke="#fff" strokeWidth={2.4} strokeLinecap="round" />
          </g>
        )
      })}
    </svg>
  )
}
