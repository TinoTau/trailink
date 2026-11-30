import { useState } from 'react'
import { createPortal } from 'react-dom'
import { formatMonthDay } from '../../localDate'
import { useLockPageScroll } from '../../useLockPageScroll'
import type { OrderRoute } from '../../types'
import { RouteMap } from './RouteMap'
import { RAMP_CSS, dayColor, dayPathText, recognitionText, routeSummary, weatherIcon } from './routeStyle'
import './route.css'

function timeText(value: string | null) {
  return value ? value.slice(11, 16) : null
}

/**
 * 整页路线图：上面是图例和天数按钮，下面（电脑上右边）按天列出路线、断开 / 要确认的原因和活动。
 * 点天数按钮或某一天，地图只突出这一天。地图照 AI 对订单详情的识别结果画，标题下写识别时间；订单改过写明是上次的。
 * 标题栏「更新地图」：调度员和派到的司导点了叫 AI 按订单现在的内容重新识别（每点一次识别一次）；其他人点了只重新读。
 * 默认导出给 React.lazy 用，地图组件只在打开时加载。
 */
export default function RouteSheet({
  route,
  title,
  refreshing,
  refreshError,
  onRefresh,
  onClose,
}: {
  route: OrderRoute
  title: string
  refreshing: boolean
  /** 上一次「更新地图」失败的原因；这时地图还是上次的。 */
  refreshError: string | null
  onRefresh: () => void
  onClose: () => void
}) {
  const [picked, setPicked] = useState<number | null>(null)
  useLockPageScroll(true)
  const count = route.days.length
  // 更新后天数可能变少，选中的那天没了就回到「全部」。
  const selected = picked !== null && picked < count ? picked : null
  const setSelected = setPicked

  return createPortal(
    <div className="route-overlay" role="dialog" aria-label="路线图">
      <div className="route-sheet">
        <header className="route-head">
          <div>
            <h2>路线图{title ? ` · ${title}` : ''}</h2>
            <p className={route.breakCount > 0 ? 'route-head-bad' : undefined}>{routeSummary(route)}</p>
            <p className={route.status === 'stale' ? 'route-stale' : 'route-head-note'}>{recognitionText(route)}</p>
            {refreshError ? <p className="route-head-bad">更新失败：{refreshError}。下面还是上次的地图。</p> : null}
          </div>
          <span className="route-head-actions">
            <button type="button" className="dispatcher-chip" disabled={refreshing} onClick={onRefresh}>
              {refreshing ? '正在更新…' : '更新地图'}
            </button>
            <button type="button" className="dispatcher-chip" onClick={onClose}>
              关闭
            </button>
          </span>
        </header>
        <div className="route-legend" aria-label="图例">
          <span className="route-legend-ramp">
            第 {route.days[0]?.number ?? 1} 天<i style={{ background: RAMP_CSS }} />第 {route.days.at(-1)?.number ?? 1} 天
          </span>
          <span>
            <b className="route-legend-break">✕</b>断开
          </span>
          <span>
            <b className="route-legend-confirm">!</b>要确认
          </span>
          <span className="route-legend-note">直线连接，不代表实际道路</span>
        </div>
        <div className="route-chips" role="radiogroup" aria-label="按天查看">
          <button type="button" role="radio" aria-checked={selected === null} className={selected === null ? 'selected' : undefined} onClick={() => setSelected(null)}>
            全部
          </button>
          {route.days.map((day, index) => (
            <button
              key={day.number}
              type="button"
              role="radio"
              aria-checked={selected === index}
              className={selected === index ? 'selected' : undefined}
              style={{ ['--day' as string]: dayColor(index, count) }}
              onClick={() => setSelected(selected === index ? null : index)}
            >
              D{day.number}
              {day.issues.some((issue) => issue.level === 'break') || (index > 0 && !day.connectedFromPrevious) ? <i className="route-chip-break">✕</i> : null}
              {day.issues.some((issue) => issue.level === 'confirm') ? <i className="route-chip-confirm">!</i> : null}
            </button>
          ))}
        </div>
        <div className="route-body">
          <RouteMap route={route} selected={selected} />
          <ol className="route-days">
            {route.days.map((day, index) => {
              const stay = day.stops.at(-1)
              return (
                <li
                  key={day.number}
                  className={selected === index ? 'selected' : selected !== null ? 'faded' : undefined}
                  onClick={() => setSelected(selected === index ? null : index)}
                >
                  <div className="route-day-head">
                    <b className="route-day-dot" style={{ background: dayColor(index, count) }}>
                      {day.number}
                    </b>
                    <span className="route-day-date">{formatMonthDay(day.serviceDate)}</span>
                    {stay?.kind === 'stay' && stay.weather ? (
                      <span className="route-day-weather">
                        {weatherIcon(stay.weather)} {stay.weather}
                      </span>
                    ) : null}
                  </div>
                  <p className="route-day-path">{dayPathText(day)}</p>
                  {index > 0 && !day.connectedFromPrevious && !day.issues.some((issue) => issue.level === 'break') ? (
                    <p className="route-issue break">✕ 和前一天接不上</p>
                  ) : null}
                  {day.issues.map((issue) => (
                    <p key={issue.text} className={`route-issue ${issue.level}`}>
                      {issue.level === 'break' ? '✕' : '!'} {issue.text}
                    </p>
                  ))}
                  {day.unlocated.length > 0 ? <p className="route-unlocated">没有定位，地图上没画：{day.unlocated.join('、')}</p> : null}
                  {day.activities.length > 0 ? (
                    <ul className="route-activities">
                      {day.activities.map((activity, i) => (
                        <li key={i}>
                          {timeText(activity.time) ? <time>{timeText(activity.time)}</time> : null}
                          <span>{activity.content}</span>
                        </li>
                      ))}
                    </ul>
                  ) : null}
                </li>
              )
            })}
          </ol>
        </div>
      </div>
    </div>,
    document.body,
  )
}
