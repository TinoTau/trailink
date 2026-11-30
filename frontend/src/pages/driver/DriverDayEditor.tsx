import { useEffect, useState } from 'react'
import { createPortal } from 'react-dom'
import { message } from 'antd'
import { recognitionApi } from '../../api/recognition'
import { AiOrderCard } from '../dispatcher/AiOrderCard'
import { isStoredFile, itineraryDayWrite, ordersApi } from '../../api/orders'
import { useAuthenticatedAuth } from '../../auth/authState'
import { FileField } from '../FileField'
import { DeleteIcon } from '../icons'
import { OrderInfoEditor } from '../OrderInfoFields'
import { RouteEntry } from '../route/RouteEntry'
import { routeVersion } from '../route/routeStyle'
import { formatLocalTime } from '../../localDate'
import { libraryApi } from '../../api/library'
import { useHoldReorder } from '../../useHoldReorder'
import { ActivityPicker } from '../library/ActivityPicker'
import { ActivityReview } from '../library/ActivityReview'
import { orderDisplayLabel, splitOrderHint } from '../../orderFlags'
import { usePlaces } from '../../api/places'
import { placeMark, presetForLocation } from '../../placeMark'
import { contactLabel } from '../../text'
import type { DriverCalendarDay, ItineraryDay, Order, OrderActivity, OrderActivityWrite } from '../../types'

export function DriverDayEditor({
  day,
  onChanged,
  showOrderInfo = false,
  armedOrderId = null,
  onArmDayRelease,
}: {
  day: DriverCalendarDay
  onChanged: () => Promise<void>
  showOrderInfo?: boolean
  armedOrderId?: string | null
  onArmDayRelease?: (orderId: string) => void
}) {
  const { user } = useAuthenticatedAuth()
  const [trips, setTrips] = useState<ItineraryDay[]>([])
  const [orders, setOrders] = useState<Order[]>([])
  const [splitHint, setSplitHint] = useState<string | null>(null)
  const [error, setError] = useState<string | null>(null)
  /** 服务器配了 AI：自己能改日期的单（自己的「仅日期」单）上可以「填入行程明细」。 */
  const [fillEnabled, setFillEnabled] = useState(false)
  const [fillOrder, setFillOrder] = useState<Order | null>(null)

  useEffect(() => {
    if (!showOrderInfo) {
      return
    }
    let active = true
    recognitionApi.cachedStatus().then(
      (status) => active && setFillEnabled(status.fillEnabled),
      () => undefined,
    )
    return () => {
      active = false
    }
  }, [showOrderInfo])

  useEffect(() => {
    let active = true
    async function load() {
      try {
        const orderIds = [...new Set(day.items.map((trip) => trip.orderId))]
        const orders = await Promise.all(orderIds.map((orderId) => ordersApi.get(orderId)))
        if (!active) return
        const daysById = new Map(orders.flatMap((order) => order.days).map((item) => [item.id, item]))
        setOrders(orders)
        setTrips(day.items
          .map((trip) => daysById.get(trip.itineraryDayId))
          .filter((item): item is ItineraryDay => Boolean(item)))
        setSplitHint(splitOrderHint(orders))
        setError(null)
      } catch (item) {
        if (active) setError(item instanceof Error ? item.message : '加载当日行程失败')
      }
    }
    void load()
    return () => { active = false }
  }, [day])

  const visibleTrips = trips.filter((trip, index) => {
    if (trip.activities.length > 0) {
      return true
    }
    if (trips.some((item) => item.activities.length > 0)) {
      return false
    }
    return index === 0
  })

  const orderById = new Map(orders.map((item) => [item.id, item]))
  const groups: { orderId: string; trips: ItineraryDay[] }[] = []
  for (const trip of visibleTrips) {
    const last = groups.at(-1)
    if (last?.orderId === trip.orderId) {
      last.trips.push(trip)
    } else {
      groups.push({ orderId: trip.orderId, trips: [trip] })
    }
  }

  return (
    <div className="driver-detail-card">
      {error ? <p className="driver-edit-error">{error}</p> : null}
      {splitHint ? <p className="driver-add-hint">{splitHint}</p> : null}
      {groups.map((group) => {
        const order = orderById.get(group.orderId)
        return (
          <div key={group.orderId}>
            {showOrderInfo && order ? (
              <OrderInfoEditor
                order={order}
                meta={dispatcherContactLine(order, group.trips[0], user.id)}
                onSaved={onChanged}
                extraFields={
                  <>
                    {fillEnabled && order.canReschedule ? (
                      <div className="reschedule-entry">
                        <span>行程明细</span>
                        <button type="button" className="dispatcher-chip" onClick={() => setFillOrder(order)}>
                          填入行程明细
                        </button>
                      </div>
                    ) : null}
                    <RouteEntry orderId={order.id} version={routeVersion(order.days)} title={orderDisplayLabel(order)} />
                  </>
                }
                extraActions={
                  <button
                    type="button"
                    className={`dispatcher-icon-btn danger${armedOrderId === group.orderId ? ' release' : ''}`}
                    aria-label="解除这一天"
                    data-release-day="true"
                    aria-pressed={armedOrderId === group.orderId}
                    onPointerDown={(event) => event.stopPropagation()}
                    onClick={() => onArmDayRelease?.(group.orderId)}
                  >
                    <DeleteIcon />
                  </button>
                }
              />
            ) : null}
            {group.trips.map((trip) => (
              <TripEditor
                key={trip.id}
                date={day.date}
                trip={trip}
                onChanged={onChanged}
              />
            ))}
          </div>
        )
      })}
      {fillOrder
        ? createPortal(
            <div className="dispatcher-overlay ai-overlay ai-fill-page">
              <AiOrderCard
                key={fillOrder.id}
                fill={{
                  order: fillOrder,
                  // 司导没有调度备注。
                  notes: false,
                  onFilled: (result) => {
                    setFillOrder(null)
                    if (result.warnings.length > 0) {
                      message.warning({ content: `已填入行程明细。${result.warnings.join('；')}`, duration: 8 })
                    } else {
                      message.success('已填入行程明细')
                    }
                    void onChanged()
                  },
                }}
                onClose={() => setFillOrder(null)}
              />
            </div>,
            document.body,
          )
        : null}
    </div>
  )
}

interface TripEditorProps {
  date: string
  trip: ItineraryDay
  onChanged: () => Promise<void>
}

function TripEditor(props: TripEditorProps) {
  const version = `${props.trip.id}:${props.trip.activities.map((activity) => `${activity.id}:${activity.sortOrder}`).join(',')}`
  return <TripEditorState key={version} {...props} />
}

function TripEditorState({ date, trip, onChanged }: TripEditorProps) {
  const [activities, setActivities] = useState(trip.activities)
  const [adding, setAdding] = useState<'pick' | 'manual' | null>(null)
  const [editingId, setEditingId] = useState<string | null>(null)
  const [reviewId, setReviewId] = useState<string | null>(null)
  const [savingPlace, setSavingPlace] = useState(false)
  const [placeError, setPlaceError] = useState<string | null>(null)
  async function persistOrder(ids: string[]) {
    setActivities((current) => ids.map((id) => current.find((item) => item.id === id)!).filter(Boolean))
    try {
      await ordersApi.reorderActivities(trip.orderId, trip.id, ids)
      void onChanged()
    } catch {
      await onChanged()
    }
  }

  const reorder = useHoldReorder(
    activities.map((item) => item.id),
    (ids) => void persistOrder(ids),
  )
  const shownActivities = reorder.order
    .map((id) => activities.find((item) => item.id === id))
    .filter((item): item is OrderActivity => Boolean(item))

  async function addFromLibrary(picked: { id: string }[]) {
    try {
      const created = await libraryApi.addToDay(trip.orderId, trip.id, picked.map((item) => item.id))
      setActivities((current) => [...current, ...created])
      setAdding(null)
      void onChanged()
    } catch (item) {
      setPlaceError(item instanceof Error ? item.message : '添加活动失败')
      setAdding(null)
    }
  }

  async function savePlace(endLocation: string) {
    if ((trip.endLocation ?? '') === endLocation) {
      return
    }
    setSavingPlace(true)
    setPlaceError(null)
    try {
      await ordersApi.updateDay(trip.orderId, trip.id, itineraryDayWrite({
        serviceDate: trip.serviceDate,
        description: trip.description,
        endLocation,
      }, trip.driverId))
      await onChanged()
    } catch (item) {
      setPlaceError(item instanceof Error ? item.message : '无法保存住宿位置')
    } finally {
      setSavingPlace(false)
    }
  }

  return (
    <article className="driver-detail-trip">
      <PlaceMarkBar value={trip.endLocation} disabled={savingPlace} onSelect={savePlace} />
      <DriverVehicleBrief trip={trip} />
      {placeError ? <p className="driver-edit-error">{placeError}</p> : null}
      {shownActivities.length > 1 ? <p className="driver-activity-hint">按住 ⋮⋮ 拖动排序，或长按活动约半秒后拖动</p> : null}
      {shownActivities.map((activity) =>
        editingId === activity.id ? (
          <ActivityComposer
            key={activity.id}
            date={date}
            orderId={trip.orderId}
            dayId={trip.id}
            editing={activity}
            onCreated={(saved) => {
              setActivities((current) => current.map((item) => (item.id === saved.id ? saved : item)))
              setEditingId(null)
              void onChanged()
            }}
            onCancel={() => setEditingId(null)}
          />
        ) : (
          <SavedActivity
            key={activity.id}
            orderId={trip.orderId}
            dayId={trip.id}
            activity={activity}
            dragging={reorder.draggingId === activity.id}
            dragProps={reorder.itemProps(activity.id)}
            handleProps={reorder.handleProps(activity.id)}
            onEdit={() => setEditingId(activity.id)}
            onReview={activity.libraryActivityId ? () => setReviewId(activity.libraryActivityId!) : undefined}
            onUpdated={() => void onChanged()}
            onRemoved={() => {
              setActivities((current) => current.filter((item) => item.id !== activity.id))
              void onChanged()
            }}
          />
        ),
      )}
      {adding === 'manual' ? (
        <ActivityComposer
          date={date}
          orderId={trip.orderId}
          dayId={trip.id}
          onCreated={(created) => {
            setActivities((current) => [...current, created])
            setAdding(null)
            void onChanged()
          }}
          onCancel={() => setAdding(null)}
        />
      ) : (
        <div className="driver-activity-actions">
          <button type="button" onClick={() => setAdding('pick')}>
            添加活动
          </button>
        </div>
      )}
      {adding === 'pick' ? (
        <ActivityPicker
          place={trip.endLocation ?? null}
          onConfirm={addFromLibrary}
          onManual={() => setAdding('manual')}
          onClose={() => setAdding(null)}
        />
      ) : null}
      {reviewId ? <ActivityReview activityId={reviewId} onClose={() => setReviewId(null)} /> : null}
    </article>
  )
}

function DriverVehicleBrief({ trip }: { trip: ItineraryDay }) {
  if (!trip.vehicleId) {
    return null
  }
  const plate = trip.vehiclePlate?.trim()
  const model = trip.vehicleInfo?.trim()
  const notes = trip.vehicleSharedNotes?.trim()
  if (!plate && !model && !notes) {
    return null
  }
  return (
    <div className="driver-vehicle-brief">
      {plate || model ? (
        <p>
          {plate ? <span>{plate}</span> : null}
          {model ? <span>{model}</span> : null}
        </p>
      ) : null}
      {notes ? <p>{notes}</p> : null}
    </div>
  )
}

function PlaceMarkBar({
  value,
  disabled,
  onSelect,
}: {
  value?: string | null
  disabled?: boolean
  onSelect: (value: string) => Promise<void>
}) {
  const [customOpen, setCustomOpen] = useState(false)
  const [draft, setDraft] = useState('')
  const places = usePlaces()
  const preset = presetForLocation(places, value)
  const customMark = value && !preset ? placeMark(value) : undefined

  return (
    <div className="place-mark-bar" aria-label="住宿位置">
      {places.map((item) => (
        <button
          key={item.mark}
          type="button"
          aria-pressed={preset?.mark === item.mark}
          disabled={disabled}
          onClick={() => void onSelect(preset?.mark === item.mark ? '' : item.name)}
        >
          {item.mark}
        </button>
      ))}
      {customOpen ? (
        <form
          className="place-mark-custom"
          onSubmit={(event) => {
            event.preventDefault()
            const text = draft.trim()
            if (!text) {
              return
            }
            setCustomOpen(false)
            void onSelect(text)
          }}
        >
          <input
            aria-label="其他住宿位置"
            placeholder="住宿位置"
            maxLength={200}
            value={draft}
            autoFocus
            onChange={(event) => setDraft(event.target.value)}
          />
          <button type="submit" disabled={disabled || !draft.trim()}>
            确定
          </button>
        </form>
      ) : (
        <button
          type="button"
          aria-pressed={Boolean(customMark)}
          aria-label={customMark ? `住宿位置 ${value}` : '其他住宿位置'}
          disabled={disabled}
          onClick={() => {
            if (customMark) {
              void onSelect('')
              return
            }
            setDraft(preset ? '' : (value ?? ''))
            setCustomOpen(true)
          }}
        >
          {customMark ?? '...'}
        </button>
      )}
    </div>
  )
}

function SavedActivity({
  orderId,
  dayId,
  activity,
  dragging,
  dragProps,
  handleProps,
  onEdit,
  onReview,
  onUpdated,
  onRemoved,
}: {
  orderId: string
  dayId: string
  activity: OrderActivity
  dragging: boolean
  dragProps: ReturnType<ReturnType<typeof useHoldReorder>['itemProps']>
  handleProps: ReturnType<ReturnType<typeof useHoldReorder>['handleProps']>
  onEdit: () => void
  onReview?: () => void
  onUpdated: () => void
  onRemoved: () => void
}) {
  const details = [activity.provider, formatLocalTime(activity.bookingTime), formatLocalTime(activity.checkinTime)]
    .filter(Boolean)
    .join(' · ')

  async function uploadTicket(file: File) {
    await ordersApi.uploadTicket(orderId, dayId, activity.id, file)
    onUpdated()
  }

  return (
    <div className={`driver-saved-activity${dragging ? ' dragging' : ''}`} {...dragProps}>
      <span className="driver-drag-handle" aria-label="拖动排序" {...handleProps}>
        ⋮⋮
      </span>
      <div className="driver-activity-main">
        {activity.content}
        {details ? <span className="driver-activity-meta">{details}</span> : null}
      </div>
      <div className="driver-saved-activity-side">
        {isStoredFile(activity.ticketPath) ? (
          <a className="driver-ticket" href={ordersApi.ticketUrl(orderId, dayId, activity.id)} target="_blank" rel="noreferrer">
            电子票
          </a>
        ) : activity.ticketPath ? (
          <span className="driver-ticket">电子票</span>
        ) : null}
        {onReview ? (
          <button type="button" onClick={onReview}>
            评价
          </button>
        ) : null}
        <button type="button" onClick={onEdit}>
          编辑
        </button>
        <FileField
          label={activity.ticketPath ? '更换' : '上传电子票'}
          accept="image/jpeg,image/png,image/webp,application/pdf"
          className="driver-ticket-btn"
          onPick={(file) => void uploadTicket(file)}
        />
        <button
          type="button"
          className="danger"
          onClick={async () => {
            await ordersApi.removeActivity(orderId, dayId, activity.id)
            onRemoved()
          }}
        >
          删除
        </button>
      </div>
    </div>
  )
}

/** 手动填写一项活动；传入 editing 时改已有活动（活动库选来的也能补承办方、时间、电子票）。 */
function ActivityComposer({
  date,
  orderId,
  dayId,
  editing,
  onCreated,
  onCancel,
}: {
  date: string
  orderId: string
  dayId: string
  editing?: OrderActivity
  onCreated: (activity: OrderActivity) => void
  onCancel: () => void
}) {
  const [content, setContent] = useState(editing?.content ?? '')
  const [provider, setProvider] = useState(editing?.provider ?? '')
  const [bookingTime, setBookingTime] = useState(toTimeInput(editing?.bookingTime))
  const [checkinTime, setCheckinTime] = useState(toTimeInput(editing?.checkinTime))
  const [ticket, setTicket] = useState<File | null>(null)
  const [error, setError] = useState<string | null>(null)
  const [saving, setSaving] = useState(false)

  async function save() {
    const body: OrderActivityWrite = {
      content: content.trim(),
      provider: provider.trim() || undefined,
      bookingTime: fromTimeInput(date, bookingTime),
      checkinTime: fromTimeInput(date, checkinTime),
    }
    if (!body.content) {
      setError('请填写活动内容')
      return
    }

    setSaving(true)
    setError(null)
    try {
      const created = editing
        ? await ordersApi.updateActivity(orderId, dayId, editing.id, body)
        : await ordersApi.createActivity(orderId, dayId, body)
      const withTicket = ticket ? await ordersApi.uploadTicket(orderId, dayId, created.id, ticket) : created
      onCreated(withTicket)
    } catch (item) {
      setError(item instanceof Error ? item.message : editing ? '保存活动失败' : '添加活动失败')
    } finally {
      setSaving(false)
    }
  }

  return (
    <div className="driver-activity-form">
      <input placeholder="活动内容" value={content} onChange={(event) => setContent(event.target.value)} />
      <input placeholder="承办方" value={provider} onChange={(event) => setProvider(event.target.value)} />
      <div className="driver-time-row">
        <label>
          预订
          <input type="time" value={bookingTime} onChange={(event) => setBookingTime(event.target.value)} />
        </label>
        <label>
          签到
          <input type="time" value={checkinTime} onChange={(event) => setCheckinTime(event.target.value)} />
        </label>
      </div>
      {editing ? null : (
        <FileField
          label={ticket ? `已选 ${ticket.name}` : '上传电子票'}
          accept="image/jpeg,image/png,image/webp,application/pdf"
          className="driver-ticket-btn"
          onPick={setTicket}
        />
      )}
      {error ? <p className="driver-edit-error">{error}</p> : null}
      <div className="driver-activity-actions">
        <button type="button" disabled={saving} onClick={() => void save()}>
          {saving ? '保存中…' : editing ? '保存' : '添加活动'}
        </button>
        <button type="button" disabled={saving} onClick={onCancel}>
          取消
        </button>
      </div>
    </div>
  )
}

function fromTimeInput(date: string, time: string) {
  return time ? `${date}T${time}:00` : null
}

function toTimeInput(value?: string | null) {
  return value ? value.slice(11, 16) : ''
}

function dispatcherContactLine(order: Order, trip: ItineraryDay | undefined, viewerId?: string | null) {
  const dayName = trip?.assignedByName?.trim()
  if (trip?.assignedByUserId && dayName && trip.assignedByUserId !== viewerId) {
    return `调度员 ${dayName} ${contactLabel(trip.assignedByContact)}`
  }
  const orderName = order.assignedDispatcherName?.trim()
  if (order.assignedDispatcherUserId && orderName && order.assignedDispatcherUserId !== viewerId) {
    return `调度员 ${orderName} ${contactLabel(order.assignedDispatcherContact)}`
  }
  return null
}
