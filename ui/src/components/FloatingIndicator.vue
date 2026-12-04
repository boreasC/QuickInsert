<script setup lang="ts">
import { computed, onBeforeUnmount, onMounted, ref } from 'vue'
import type { ToggleHotkeyName } from '../types/quickInsert'
import Icon from './Icon.vue'

const props = defineProps<{
  visible: boolean
  presetName: string
  toggleHotkey: ToggleHotkeyName
  isEditingPaused: boolean
  savedX: number | null
  savedY: number | null
}>()

const emit = defineEmits<{
  positionCommitted: [x: number, y: number]
  requestTurnOff: []
}>()

const pillRef = ref<HTMLDivElement | null>(null)
const isDragging = ref(false)
const pos = ref<{ x: number; y: number } | null>(null)

let dragPointerId = -1
let grabOffsetX = 0
let grabOffsetY = 0
let movedDistance = 0
let startClientX = 0
let startClientY = 0

const MARGIN = 18

const displayPreset = computed(() => {
  const safe = props.presetName.trim() || '默认预设'
  return safe.length > 14 ? `${safe.slice(0, 14)}…` : safe
})

const pillStyle = computed(() => {
  if (!pos.value) {
    return {
      right: `${MARGIN}px`,
      bottom: `${MARGIN}px`,
    }
  }
  return {
    left: `${pos.value.x}px`,
    top: `${pos.value.y}px`,
  }
})

function clampPosition(x: number, y: number): { x: number; y: number } {
  const el = pillRef.value
  const w = el?.offsetWidth ?? 280
  const h = el?.offsetHeight ?? 44
  const maxX = Math.max(MARGIN, window.innerWidth - w - MARGIN)
  const maxY = Math.max(MARGIN, window.innerHeight - h - MARGIN)
  return {
    x: Math.min(maxX, Math.max(MARGIN, Math.round(x))),
    y: Math.min(maxY, Math.max(MARGIN, Math.round(y))),
  }
}

function syncFromSaved() {
  if (props.savedX !== null && props.savedY !== null) {
    pos.value = clampPosition(props.savedX, props.savedY)
  } else {
    pos.value = null
  }
}

function handleResize() {
  if (pos.value) {
    pos.value = clampPosition(pos.value.x, pos.value.y)
  }
}

function onPointerDown(e: PointerEvent) {
  if ((e.target as HTMLElement)?.closest('[data-no-drag="true"]')) {
    return
  }
  const el = pillRef.value
  if (!el) return

  const rect = el.getBoundingClientRect()
  grabOffsetX = e.clientX - rect.left
  grabOffsetY = e.clientY - rect.top
  startClientX = e.clientX
  startClientY = e.clientY
  movedDistance = 0
  dragPointerId = e.pointerId
  isDragging.value = true

  pos.value = { x: Math.round(rect.left), y: Math.round(rect.top) }
  el.setPointerCapture(e.pointerId)
}

function onPointerMove(e: PointerEvent) {
  if (!isDragging.value || e.pointerId !== dragPointerId) return
  movedDistance = Math.hypot(e.clientX - startClientX, e.clientY - startClientY)
  const nextX = e.clientX - grabOffsetX
  const nextY = e.clientY - grabOffsetY
  pos.value = clampPosition(nextX, nextY)
}

function finishDrag(e: PointerEvent) {
  if (!isDragging.value || e.pointerId !== dragPointerId) return
  isDragging.value = false
  dragPointerId = -1
  const el = pillRef.value
  if (el?.hasPointerCapture(e.pointerId)) {
    el.releasePointerCapture(e.pointerId)
  }
  if (pos.value && movedDistance > 3) {
    emit('positionCommitted', pos.value.x, pos.value.y)
  }
}

function resetCorner() {
  pos.value = null
}

onMounted(() => {
  syncFromSaved()
  window.addEventListener('resize', handleResize)
})

onBeforeUnmount(() => {
  window.removeEventListener('resize', handleResize)
})
</script>

<template>
  <Transition name="float-materialize">
    <div
      v-if="visible"
      ref="pillRef"
      class="floating-capsule"
      :class="{
        'floating-capsule--dragging': isDragging,
        'floating-capsule--paused': isEditingPaused,
      }"
      :style="pillStyle"
      role="status"
      aria-live="polite"
      title="按住拖动迷你浮标位置，双击还原右下角"
      @pointerdown="onPointerDown"
      @pointermove="onPointerMove"
      @pointerup="finishDrag"
      @pointercancel="finishDrag"
      @dblclick="resetCorner"
    >
      <span class="floating-capsule__grip" aria-hidden="true">
        <Icon name="grip" :size="14" />
      </span>

      <span class="floating-capsule__dot" aria-hidden="true" />

      <span class="floating-capsule__text">
        <strong class="floating-capsule__state">
          {{ isEditingPaused ? '快录暂停(编辑中)' : '快录已开启' }}
        </strong>
        <span class="floating-capsule__sep" aria-hidden="true">·</span>
        <span class="floating-capsule__preset">{{ displayPreset }}</span>
        <span class="floating-capsule__sep" aria-hidden="true">·</span>
        <span class="floating-capsule__hotkey tabular-nums">{{ toggleHotkey }} 关闭</span>
      </span>

      <button
        type="button"
        data-no-drag="true"
        class="floating-capsule__close"
        :title="`关闭单键快录（或按 ${toggleHotkey}）`"
        aria-label="关闭单键快录"
        @click="emit('requestTurnOff')"
      >
        <Icon name="power" :size="13" />
      </button>
    </div>
  </Transition>
</template>

<style scoped>
.floating-capsule {
  position: fixed;
  z-index: 40;
  display: inline-flex;
  align-items: center;
  gap: 8px;
  height: 42px;
  padding: 0 10px 0 10px;
  border-radius: var(--radius-pill);
  background: var(--float-bg);
  backdrop-filter: blur(26px) saturate(195%);
  -webkit-backdrop-filter: blur(26px) saturate(195%);
  border: 1px solid var(--float-border);
  box-shadow: var(--float-shadow);
  color: var(--text-primary);
  cursor: grab;
  touch-action: none;
  white-space: nowrap;
  transition: box-shadow 180ms ease, transform 140ms var(--ease-fluid);
}

.floating-capsule--dragging {
  cursor: grabbing;
  transform: scale(1.025);
}

.floating-capsule__grip {
  display: inline-flex;
  align-items: center;
  color: var(--text-tertiary);
  opacity: 0.7;
}

.floating-capsule__dot {
  width: 9px;
  height: 9px;
  border-radius: 50%;
  background: var(--emerald-dot);
  box-shadow: 0 0 0 4px var(--emerald-soft);
  flex-shrink: 0;
}

.floating-capsule--paused .floating-capsule__dot {
  background: var(--amber-dot);
  box-shadow: 0 0 0 4px var(--amber-soft);
}

.floating-capsule__text {
  display: inline-flex;
  align-items: center;
  gap: 6px;
  font-size: 12.5px;
}

.floating-capsule__state {
  font-weight: 650;
  color: var(--emerald-text);
}

.floating-capsule--paused .floating-capsule__state {
  color: var(--amber-text);
}

.floating-capsule__preset {
  font-weight: 600;
  color: var(--text-primary);
}

.floating-capsule__sep {
  color: var(--text-tertiary);
}

.floating-capsule__hotkey {
  font-family: var(--font-mono);
  font-size: 11.5px;
  font-weight: 600;
  color: var(--text-secondary);
}

.floating-capsule__close {
  display: inline-flex;
  align-items: center;
  justify-content: center;
  width: 26px;
  height: 26px;
  border-radius: 50%;
  background: var(--glass-subtle);
  border: 1px solid var(--glass-border-subtle);
  color: var(--text-secondary);
  cursor: pointer;
  transition: background 150ms ease, color 150ms ease, transform 100ms ease-out;
}

.floating-capsule__close:hover {
  background: var(--danger-soft);
  border-color: var(--danger-border);
  color: var(--danger);
}

.floating-capsule__close:active {
  transform: scale(0.92);
}

/* 材质显现动效：模糊与缩放同步 */
.float-materialize-enter-active,
.float-materialize-leave-active {
  transition:
    opacity 220ms var(--ease-fluid),
    transform 260ms var(--ease-fluid),
    filter 220ms var(--ease-fluid);
}

.float-materialize-enter-from,
.float-materialize-leave-to {
  opacity: 0;
  transform: translateY(10px) scale(0.94);
  filter: blur(6px);
}
</style>
