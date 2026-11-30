import { useEffect, useRef, useState } from 'react'
import { createPortal } from 'react-dom'
import L from 'leaflet'
import 'leaflet/dist/leaflet.css'
import { message } from 'antd'
import { libraryApi } from '../../api/library'
import type { Destination } from '../../types'
import './route.css'

const NZ_CENTER: L.LatLngTuple = [-44.0, 170.3]

/**
 * 给目的地定位（公司账户）：在地图上点一下放标记，再点「保存」。只认到城镇或景点，不用很精确。
 * 默认导出给 React.lazy 用。
 */
export default function DestinationLocator({
  destination,
  onSaved,
  onClose,
}: {
  destination: Destination
  onSaved: (next: Destination) => void
  onClose: () => void
}) {
  const host = useRef<HTMLDivElement>(null)
  const [point, setPoint] = useState<L.LatLngTuple | null>(
    destination.latitude !== null && destination.longitude !== null ? [destination.latitude, destination.longitude] : null,
  )
  const [busy, setBusy] = useState(false)
  const markerRef = useRef<L.CircleMarker | null>(null)
  const mapRef = useRef<L.Map | null>(null)

  useEffect(() => {
    if (!host.current) {
      return
    }
    const map = L.map(host.current).setView(point ?? NZ_CENTER, point ? 11 : 6)
    L.tileLayer('https://tile.openstreetmap.org/{z}/{x}/{y}.png', {
      maxZoom: 18,
      attribution: '© <a href="https://www.openstreetmap.org/copyright" target="_blank" rel="noreferrer">OpenStreetMap</a>',
    }).addTo(map)
    map.attributionControl.setPrefix(false)
    map.on('click', (event: L.LeafletMouseEvent) => setPoint([event.latlng.lat, event.latlng.lng]))
    mapRef.current = map
    const resize = new ResizeObserver(() => map.invalidateSize())
    resize.observe(host.current)
    return () => {
      resize.disconnect()
      map.remove()
      mapRef.current = null
      markerRef.current = null
    }
    // 只在打开时建一次地图；之后的点由下面的 effect 画。
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [])

  useEffect(() => {
    const map = mapRef.current
    if (!map) {
      return
    }
    markerRef.current?.remove()
    markerRef.current = point
      ? L.circleMarker(point, { radius: 9, color: '#fff', weight: 3, fillColor: '#2f54eb', fillOpacity: 1 }).addTo(map)
      : null
  }, [point])

  async function save(next: L.LatLngTuple | null) {
    setBusy(true)
    try {
      const saved = await libraryApi.locateDestination(destination.id, next?.[0] ?? null, next?.[1] ?? null)
      message.success(next ? '已定位' : '已清除定位')
      onSaved(saved)
    } catch (error) {
      message.error(error instanceof Error ? error.message : '保存失败')
    } finally {
      setBusy(false)
    }
  }

  return createPortal(
    <div className="route-overlay locator" role="dialog" aria-label={`给${destination.name}定位`}>
      <div className="route-sheet locator">
        <header className="route-head">
          <div>
            <h2>给「{destination.name}」定位</h2>
            <p>在地图上点一下这个地方的位置，路线图会画到这里。</p>
          </div>
          <span className="route-head-actions">
            {destination.latitude !== null ? (
              <button type="button" className="library-chip" disabled={busy} onClick={() => void save(null)}>
                清除定位
              </button>
            ) : null}
            <button type="button" className="library-chip primary" disabled={busy || !point} onClick={() => void save(point)}>
              保存
            </button>
            <button type="button" className="library-chip" onClick={onClose}>
              关闭
            </button>
          </span>
        </header>
        <div ref={host} className="route-map locator" />
      </div>
    </div>,
    document.body,
  )
}
