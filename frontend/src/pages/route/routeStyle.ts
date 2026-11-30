import { BUSINESS_TIME_ZONE } from '../../localDate'
import type { OrderRoute, RouteDay, RouteStop } from '../../types'

/** 渐变色：第 1 天蓝色，经过青、绿、黄、橙、玫红，到最后一天紫色。 */
const RAMP = ['#2f54eb', '#08979c', '#389e0d', '#ad8b00', '#d46b08', '#c41d7f', '#722ed1']

function hexToRgb(hex: string) {
  const value = Number.parseInt(hex.slice(1), 16)
  return [(value >> 16) & 255, (value >> 8) & 255, value & 255]
}

/** 渐变上 t（0–1）处的颜色。 */
export function rampColor(t: number) {
  const clamped = Math.min(1, Math.max(0, t))
  const position = clamped * (RAMP.length - 1)
  const index = Math.min(RAMP.length - 2, Math.floor(position))
  const local = position - index
  const from = hexToRgb(RAMP[index])
  const to = hexToRgb(RAMP[index + 1])
  const mixed = from.map((channel, i) => Math.round(channel + (to[i] - channel) * local))
  return `rgb(${mixed.join(',')})`
}

export const RAMP_CSS = `linear-gradient(90deg, ${RAMP.join(', ')})`

/** 第 index 天（从 0 起）在渐变上的颜色：取这一天的中点。 */
export function dayColor(index: number, count: number) {
  return rampColor(count <= 1 ? 0 : (index + 0.5) / count)
}

/** 一段线：从 a 到 b，颜色从 t0 渐变到 t1。 */
export interface RouteSegment {
  dayIndex: number
  from: RouteStop
  to: RouteStop
  t0: number
  t1: number
}

/** 每天的点按顺序两两连线；一天的时间段在整趟渐变上平均分给这天的几段线。 */
export function routeSegments(route: OrderRoute): RouteSegment[] {
  const count = route.days.length
  return route.days.flatMap((day, dayIndex) => {
    const pairs = day.stops.slice(1).map((to, i) => ({ from: day.stops[i], to }))
    return pairs.map((pair, k) => ({
      dayIndex,
      ...pair,
      t0: (dayIndex + k / pairs.length) / count,
      t1: (dayIndex + (k + 1) / pairs.length) / count,
    }))
  })
}

/**
 * 线断开的地方，各打一个红 ✕：接不上前一天时，前一天最后一个点和这天第一个点；
 * 列出的最后一天住宿接不上时（后面没有下一天），这天最后一个点。
 */
export function breakPoints(route: OrderRoute): RouteStop[] {
  const last = route.days.at(-1)
  const gaps = route.days.flatMap((day, index) => {
    if (index === 0 || day.connectedFromPrevious) {
      return []
    }
    return [route.days[index - 1].stops.at(-1), day.stops[0]]
  })
  return [...gaps, last?.stayBroken ? last.stops.at(-1) : undefined].filter((stop): stop is RouteStop => Boolean(stop))
}

export function weatherIcon(text: string) {
  if (text.startsWith('雷雨')) return '⛈️'
  if (text.startsWith('降雪')) return '🌨️'
  if (text.startsWith('降雨')) return '🌧️'
  if (text.startsWith('雾')) return '🌫️'
  if (text.startsWith('阴')) return '☁️'
  if (text.startsWith('多云')) return '⛅'
  if (text.startsWith('少云')) return '🌤️'
  if (text.startsWith('晴')) return '☀️'
  return '🌡️'
}

/** 当天线路的文字：「特卡波 → 库克山 → 皇后镇」；只有一个点是「皇后镇（当地）」。 */
export function dayPathText(day: RouteDay) {
  if (day.stops.length === 0) {
    return '地图上没有可画的地点'
  }
  if (day.stops.length === 1) {
    return `${day.stops[0].name}（当地）`
  }
  return day.stops.map((stop) => stop.name).join(' → ')
}

export function routeSummary(route: OrderRoute) {
  return [
    `${route.days.length} 天`,
    route.breakCount > 0 ? `${route.breakCount} 处断开` : '全程接得上',
    route.confirmCount > 0 ? `${route.confirmCount} 处要确认` : null,
  ]
    .filter(Boolean)
    .join(' · ')
}

type RouteVersionDay = {
  serviceDate: string
  endLocation?: string | null
  description?: string | null
  activities?: { id?: string; content?: string; bookingTime?: string | null; checkinTime?: string | null }[]
}

/** 订单里影响路线的内容：日期、住宿、行程、活动（活动按预订时间，没有就按值机时间排先后）。用作 RouteEntry 的 version。 */
export function routeVersion(days: RouteVersionDay[]) {
  return JSON.stringify(
    days.map((day) => [
      day.serviceDate,
      day.endLocation,
      day.description,
      day.activities?.map((item) => [item.id, item.content, item.bookingTime, item.checkinTime]),
    ]),
  )
}

/** 海的底色、鱼鳞纹线条颜色、陆地颜色。纹样要淡，路线才看得清。 */
export const SEA_COLOR = '#dcebf4'
export const LAND_COLOR = '#f7f3e8'
export const COAST_COLOR = '#b9ad92'

/**
 * 海洋底纹：仿 unaunahi（鱼鳞纹）的简单几何图案，层叠的半圆鳞片，每片里一道小弧，寓意海洋的丰饶。
 * 自己画的几何图案，不是照搬某块雕刻或 kōwhaiwhai 原作。一格 24×24，两排鳞片错开半格。
 * patternTransform 用来在缩略图里放大。
 */
export function seaPatternSvg(id: string, patternTransform = '') {
  const scale = (cx: number, cy: number) =>
    `<path d="M${cx - 12},${cy} A12,12 0 0 1 ${cx + 12},${cy}" stroke="#b3d1e4" stroke-width="1.3" fill="none"/>` +
    `<path d="M${cx - 6},${cy} A6,6 0 0 1 ${cx + 6},${cy}" stroke="#c4dcec" stroke-width="1" fill="none"/>`
  return (
    `<pattern id="${id}" width="24" height="24" patternUnits="userSpaceOnUse"${patternTransform ? ` patternTransform="${patternTransform}"` : ''}>` +
    `<rect width="24" height="24" fill="${SEA_COLOR}"/>` +
    scale(12, 12) +
    scale(0, 24) +
    scale(24, 24) +
    `</pattern>`
  )
}

const recognizedFormat = new Intl.DateTimeFormat('zh-CN', {
  timeZone: BUSINESS_TIME_ZONE,
  month: 'numeric',
  day: 'numeric',
  hour: '2-digit',
  minute: '2-digit',
  hour12: false,
})

/** 路线是哪个版本：「AI 识别于 11/26 09:50」；订单改过时说明是上次的。时间按新西兰。 */
export function recognitionText(route: OrderRoute) {
  const at = route.recognizedAt ? recognizedFormat.format(new Date(route.recognizedAt)) : ''
  if (route.status === 'stale') {
    return `订单改过，这是 ${at} 识别的路线${route.canRecognize ? '，点「更新地图」重新识别' : '，等调度员或派到的司导更新'}`
  }
  return `AI 识别于 ${at}`
}
