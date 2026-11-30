import { useEffect, useRef } from 'react'
import L from 'leaflet'
import 'leaflet/dist/leaflet.css'
import type { OrderRoute, RouteStop } from '../../types'
import { NZ_LAND } from './nzLand'
import { COAST_COLOR, LAND_COLOR, breakPoints, dayColor, rampColor, routeSegments, seaPatternSvg, weatherIcon } from './routeStyle'

/** 每段线切成这么多小段分别上色，看起来就是渐变（Leaflet 的线本身不支持渐变）。 */
const GRADIENT_PIECES = 12
const FADED = 0.16
const SOUTH_ISLAND: L.LatLngBoundsExpression = [
  [-46.7, 166.4],
  [-40.4, 174.4],
]

const NZ_BOUNDS: L.LatLngBoundsExpression = [
  [-50, 160],
  [-32, 182],
]
const SEA_PATTERN_ID = 'route-sea-unaunahi'

/**
 * 底图：不用在线地图，自己画新西兰陆地轮廓，海面用鱼鳞纹填充。
 * 放在单独的图层里，压在路线下面；纹样定义插进这个图层自己的 SVG。
 */
function drawBase(map: L.Map) {
  const pane = map.createPane('route-base')
  pane.style.zIndex = '200'
  const renderer = L.svg({ pane: 'route-base', padding: 1 })
  L.rectangle(NZ_BOUNDS, { renderer, stroke: false, fillColor: `url(#${SEA_PATTERN_ID})`, fillOpacity: 1, interactive: false }).addTo(map)
  L.polygon(NZ_LAND, {
    renderer,
    color: COAST_COLOR,
    weight: 1.2,
    fillColor: LAND_COLOR,
    fillOpacity: 1,
    interactive: false,
  }).addTo(map)
  const svg = pane.querySelector('svg')
  if (!svg) {
    throw new Error('路线图底图没有建出来')
  }
  const defs = document.createElementNS('http://www.w3.org/2000/svg', 'defs')
  defs.innerHTML = seaPatternSvg(SEA_PATTERN_ID)
  svg.prepend(defs)
}

function escapeHtml(text: string) {
  return text.replace(/[&<>"']/g, (ch) => `&#${ch.charCodeAt(0)};`)
}

function latLng(stop: { latitude: number; longitude: number }): L.LatLngTuple {
  return [stop.latitude, stop.longitude]
}

function badge(html: string, className: string, size: [number, number]) {
  return L.divIcon({ html, className: `route-icon ${className}`, iconSize: size, iconAnchor: [size[0] / 2, size[1] / 2] })
}

interface PlaceMark {
  stop: RouteStop
  /** 在这里住的天（从 0 起的下标）；空表示只是途经。 */
  stays: number[]
  days: Set<number>
  weather: Map<number, string>
}

/** 同一个地点只画一个标记：住过就是住宿标记（写第几晚），否则是途经点。 */
function placeMarks(route: OrderRoute) {
  const marks = new Map<string, PlaceMark>()
  route.days.forEach((day, index) => {
    day.stops.forEach((stop, i) => {
      // 每天的第一个点是前一晚住的地方，天气、天数算前一天的。
      if (i === 0 && stop.kind === 'start' && day.connectedFromPrevious && index > 0) {
        return
      }
      const mark = marks.get(stop.name) ?? { stop, stays: [], days: new Set<number>(), weather: new Map<number, string>() }
      mark.days.add(index)
      if (stop.kind === 'stay') {
        mark.stays.push(index)
      }
      if (stop.weather) {
        mark.weather.set(index, stop.weather)
      }
      marks.set(stop.name, mark)
    })
  })
  return [...marks.values()]
}

function stayLabel(route: OrderRoute, stays: number[]) {
  const numbers = stays.map((index) => route.days[index].number)
  return numbers.length > 3 ? `${numbers[0]}–${numbers.at(-1)}` : numbers.join('·')
}

/**
 * 整页路线图：自己画的新西兰轮廓 + 鱼鳞纹海面做底图，渐变线 + 方向箭头，红 ✕ 断开，橙「!」要确认，地点旁边是天气。
 * selected 为某一天的下标时，只突出这一天、只显示这一天的天气，地图缩放到这一天。
 */
export function RouteMap({ route, selected }: { route: OrderRoute; selected: number | null }) {
  const host = useRef<HTMLDivElement>(null)
  const mapRef = useRef<L.Map | null>(null)
  const layerRef = useRef<L.LayerGroup | null>(null)

  useEffect(() => {
    if (!host.current) {
      return
    }
    const map = L.map(host.current, {
      zoomControl: true,
      attributionControl: true,
      minZoom: 5,
      maxZoom: 11,
      maxBounds: NZ_BOUNDS,
      maxBoundsViscosity: 0.8,
    })
    map.attributionControl.setPrefix(false)
    map.attributionControl.addAttribution('轮廓：Natural Earth')
    // 先定视野再画底图：地图有了视野，底图图层的 SVG 才会建出来，纹样才插得进去。
    map.fitBounds(SOUTH_ISLAND)
    drawBase(map)
    mapRef.current = map
    layerRef.current = L.layerGroup().addTo(map)
    // 容器在弹层动画后才有最终尺寸。
    const resize = new ResizeObserver(() => map.invalidateSize())
    resize.observe(host.current)
    return () => {
      resize.disconnect()
      map.remove()
      mapRef.current = null
      layerRef.current = null
    }
  }, [])

  useEffect(() => {
    const map = mapRef.current
    const layer = layerRef.current
    if (!map || !layer) {
      return
    }
    layer.clearLayers()
    const count = route.days.length
    const dim = (dayIndex: number) => (selected === null || selected === dayIndex ? 1 : FADED)

    for (const segment of routeSegments(route)) {
      const opacity = dim(segment.dayIndex)
      const [a, b] = [latLng(segment.from), latLng(segment.to)]
      for (let i = 0; i < GRADIENT_PIECES; i += 1) {
        const f0 = i / GRADIENT_PIECES
        const f1 = (i + 1) / GRADIENT_PIECES
        const t = segment.t0 + (segment.t1 - segment.t0) * ((f0 + f1) / 2)
        L.polyline(
          [
            [a[0] + (b[0] - a[0]) * f0, a[1] + (b[1] - a[1]) * f0],
            [a[0] + (b[0] - a[0]) * f1, a[1] + (b[1] - a[1]) * f1],
          ],
          { color: rampColor(t), weight: 5, opacity, lineCap: i === 0 || i === GRADIENT_PIECES - 1 ? 'round' : 'butt', interactive: false },
        ).addTo(layer)
      }
      // 中点的同色箭头，按屏幕上的方向旋转（墨卡托投影下角度不随缩放变化）。
      const pa = map.latLngToLayerPoint(a)
      const pb = map.latLngToLayerPoint(b)
      const angle = (Math.atan2(pb.y - pa.y, pb.x - pa.x) * 180) / Math.PI
      const color = rampColor((segment.t0 + segment.t1) / 2)
      L.marker([(a[0] + b[0]) / 2, (a[1] + b[1]) / 2], {
        interactive: false,
        opacity,
        icon: badge(
          `<svg viewBox="-8 -8 16 16" style="transform:rotate(${angle}deg)"><path d="M-5,-5 L6,0 L-5,5 Z" fill="${color}" stroke="#fff" stroke-width="1.5"/></svg>`,
          'route-arrow',
          [16, 16],
        ),
      }).addTo(layer)
    }

    for (const mark of placeMarks(route)) {
      const active = selected === null || mark.days.has(selected)
      const opacity = active ? 1 : FADED + 0.2
      const name = escapeHtml(mark.stop.name)
      const weather =
        selected === null
          ? [...mark.weather].map(([index, text]) => `<span title="${escapeHtml(text)}">${route.days[index].number}${weatherIcon(text)}</span>`).join('')
          : mark.weather.has(selected)
            ? `<span>${weatherIcon(mark.weather.get(selected)!)} ${escapeHtml(mark.weather.get(selected)!)}</span>`
            : ''
      const html =
        mark.stays.length > 0
          ? `<b class="route-stay" style="background:${dayColor(mark.stays[0], count)}">${stayLabel(route, mark.stays)}</b>`
          : `<b class="route-via" style="border-color:${dayColor([...mark.days][0], count)}"></b>`
      L.marker(latLng(mark.stop), {
        opacity,
        icon: L.divIcon({
          className: 'route-icon route-place',
          html: `${html}<span class="route-name">${name}${weather ? `<em class="route-weather">${weather}</em>` : ''}</span>`,
          iconSize: [0, 0],
        }),
        zIndexOffset: mark.stays.length > 0 ? 200 : 0,
      }).addTo(layer)
    }

    for (const stop of breakPoints(route)) {
      L.marker(latLng(stop), {
        icon: badge('<span>✕</span>', 'route-break', [20, 20]),
        zIndexOffset: 400,
        title: '线在这里断开',
      }).addTo(layer)
    }

    route.days.forEach((day, index) => {
      for (const issue of day.issues) {
        if (issue.level === 'confirm' && issue.latitude !== null && issue.longitude !== null) {
          L.marker([issue.latitude, issue.longitude], {
            opacity: dim(index),
            icon: badge('<span>!</span>', 'route-confirm', [20, 20]),
            zIndexOffset: 400,
            title: issue.text,
          }).addTo(layer)
        }
      }
    })

    // 接得上的一天，第一个点就是前一晚住的地方，这天的点已经包括起点。
    const focus = selected === null ? route.days.flatMap((day) => day.stops) : route.days[selected].stops
    if (focus.length > 0) {
      // 右边多留些地方给地名标签。
      map.fitBounds(L.latLngBounds(focus.map(latLng)), { paddingTopLeft: [48, 48], paddingBottomRight: [130, 48], maxZoom: 11 })
    }
  }, [route, selected])

  return <div ref={host} className="route-map" />
}
