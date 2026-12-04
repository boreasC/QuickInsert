<script setup lang="ts">
import {
  INSERT_MODE_OPTIONS,
  MAX_RESTORE_DELAY_MS,
  MIN_RESTORE_DELAY_MS,
  TOGGLE_HOTKEY_OPTIONS,
  type InsertModeName,
  type ToggleHotkeyName,
} from '../types/quickInsert'
import Icon from './Icon.vue'

const props = defineProps<{
  toggleHotkey: ToggleHotkeyName
  insertMode: InsertModeName
  clipboardRestoreDelayMs: number
  mapNumPadDigits: boolean
  showFloatingIndicator: boolean
  minimizeToTrayOnClose: boolean
  launchAtStartup: boolean
}>()

const emit = defineEmits<{
  'update:toggleHotkey': [value: ToggleHotkeyName]
  'update:insertMode': [value: InsertModeName]
  'update:clipboardRestoreDelayMs': [value: number]
  'update:mapNumPadDigits': [value: boolean]
  'update:showFloatingIndicator': [value: boolean]
  'update:minimizeToTrayOnClose': [value: boolean]
  'update:launchAtStartup': [value: boolean]
  importConfig: []
  exportConfig: []
  openConfigFolder: []
}>()

function onHotkeyChange(e: Event) {
  emit('update:toggleHotkey', (e.target as HTMLSelectElement).value as ToggleHotkeyName)
}

function onInsertModeChange(e: Event) {
  emit('update:insertMode', (e.target as HTMLSelectElement).value as InsertModeName)
}

function onDelayInput(e: Event) {
  const raw = Number((e.target as HTMLInputElement).value)
  if (!Number.isFinite(raw)) return
  const clamped = Math.max(MIN_RESTORE_DELAY_MS, Math.min(MAX_RESTORE_DELAY_MS, Math.round(raw)))
  emit('update:clipboardRestoreDelayMs', clamped)
}

function stepDelay(delta: number) {
  const next = Math.max(
    MIN_RESTORE_DELAY_MS,
    Math.min(MAX_RESTORE_DELAY_MS, props.clipboardRestoreDelayMs + delta),
  )
  emit('update:clipboardRestoreDelayMs', next)
}
</script>

<template>
  <footer class="bottom-dock glass-island" aria-label="全局设置与配置工具">
    <!-- 第一行：热键、插入方式、恢复延迟 + 导入/导出/配置目录 -->
    <div class="dock-row dock-row--params">
      <div class="dock-controls">
        <label class="dock-field">
          <span class="dock-field__label">总开关热键</span>
          <span class="glass-select-wrap">
            <select
              class="glass-select dock-select-hotkey"
              :value="toggleHotkey"
              @change="onHotkeyChange"
            >
              <option v-for="opt in TOGGLE_HOTKEY_OPTIONS" :key="opt.name" :value="opt.name">
                {{ opt.displayText }}
              </option>
            </select>
            <span class="glass-select-chevron">
              <Icon name="chevron-down" :size="14" />
            </span>
          </span>
        </label>

        <label class="dock-field">
          <span class="dock-field__label">插入方式</span>
          <span class="glass-select-wrap">
            <select
              class="glass-select dock-select-mode"
              :value="insertMode"
              @change="onInsertModeChange"
            >
              <option v-for="opt in INSERT_MODE_OPTIONS" :key="opt.value" :value="opt.value">
                {{ opt.label }}
              </option>
            </select>
            <span class="glass-select-chevron">
              <Icon name="chevron-down" :size="14" />
            </span>
          </span>
        </label>

        <div
          class="dock-field"
          :class="{ 'dock-field--disabled': insertMode !== 'ClipboardPaste' }"
          :title="
            insertMode === 'ClipboardPaste'
              ? '粘贴后延迟恢复原剪贴板内容的时间（30–2000 ms）'
              : '仅在剪贴板保护粘贴模式下生效'
          "
        >
          <span class="dock-field__label">恢复延迟</span>
          <div class="delay-stepper">
            <button
              type="button"
              class="delay-stepper__btn"
              :disabled="
                insertMode !== 'ClipboardPaste' || clipboardRestoreDelayMs <= MIN_RESTORE_DELAY_MS
              "
              aria-label="减少 10 毫秒"
              @click="stepDelay(-10)"
            >
              −
            </button>
            <input
              type="number"
              class="delay-stepper__input tabular-nums"
              :value="clipboardRestoreDelayMs"
              :min="MIN_RESTORE_DELAY_MS"
              :max="MAX_RESTORE_DELAY_MS"
              :step="10"
              :disabled="insertMode !== 'ClipboardPaste'"
              aria-label="剪贴板恢复延迟毫秒"
              @change="onDelayInput"
            />
            <span class="delay-stepper__unit">ms</span>
            <button
              type="button"
              class="delay-stepper__btn"
              :disabled="
                insertMode !== 'ClipboardPaste' || clipboardRestoreDelayMs >= MAX_RESTORE_DELAY_MS
              "
              aria-label="增加 10 毫秒"
              @click="stepDelay(10)"
            >
              +
            </button>
          </div>
        </div>
      </div>

      <div class="dock-actions" role="group" aria-label="配置文件操作">
        <button type="button" class="glass-btn" @click="emit('importConfig')">
          <Icon name="import" :size="14" />
          <span>导入</span>
        </button>
        <button type="button" class="glass-btn" @click="emit('exportConfig')">
          <Icon name="export" :size="14" />
          <span>导出</span>
        </button>
        <button type="button" class="glass-btn" @click="emit('openConfigFolder')">
          <Icon name="folder" :size="14" />
          <span>配置目录</span>
        </button>
      </div>
    </div>

    <!-- 第二行：4 个精致药丸开关 -->
    <div class="dock-row dock-row--toggles">
      <button
        type="button"
        class="check-pill"
        :class="{ 'check-pill--checked': mapNumPadDigits }"
        :aria-pressed="mapNumPadDigits"
        @click="emit('update:mapNumPadDigits', !mapNumPadDigits)"
      >
        <span class="check-pill__box" aria-hidden="true">
          <Icon v-if="mapNumPadDigits" name="check" :size="12" />
        </span>
        <span>小键盘 0–9 同步映射</span>
      </button>

      <button
        type="button"
        class="check-pill"
        :class="{ 'check-pill--checked': showFloatingIndicator }"
        :aria-pressed="showFloatingIndicator"
        @click="emit('update:showFloatingIndicator', !showFloatingIndicator)"
      >
        <span class="check-pill__box" aria-hidden="true">
          <Icon v-if="showFloatingIndicator" name="check" :size="12" />
        </span>
        <span>显示右下角迷你浮标</span>
      </button>

      <button
        type="button"
        class="check-pill"
        :class="{ 'check-pill--checked': minimizeToTrayOnClose }"
        :aria-pressed="minimizeToTrayOnClose"
        @click="emit('update:minimizeToTrayOnClose', !minimizeToTrayOnClose)"
      >
        <span class="check-pill__box" aria-hidden="true">
          <Icon v-if="minimizeToTrayOnClose" name="check" :size="12" />
        </span>
        <span>关闭窗口最小化到托盘</span>
      </button>

      <button
        type="button"
        class="check-pill"
        :class="{ 'check-pill--checked': launchAtStartup }"
        :aria-pressed="launchAtStartup"
        @click="emit('update:launchAtStartup', !launchAtStartup)"
      >
        <span class="check-pill__box" aria-hidden="true">
          <Icon v-if="launchAtStartup" name="check" :size="12" />
        </span>
        <span>开机自动启动</span>
      </button>
    </div>
  </footer>
</template>

<style scoped>
.bottom-dock {
  display: flex;
  flex-direction: column;
  gap: 10px;
  padding: 11px 16px;
  flex-shrink: 0;
}

.dock-row {
  display: flex;
  align-items: center;
  justify-content: space-between;
  gap: 10px;
  flex-wrap: wrap;
}

.dock-controls {
  display: flex;
  align-items: center;
  gap: 14px;
  flex-wrap: wrap;
}

.dock-field {
  display: inline-flex;
  align-items: center;
  gap: 8px;
  white-space: nowrap;
  flex-shrink: 0;
}

.dock-field--disabled {
  opacity: 0.5;
}

.dock-field__label {
  font-size: 13px;
  font-weight: 600;
  color: var(--text-secondary);
}

.dock-select-hotkey {
  min-width: 118px;
}

.dock-select-mode {
  min-width: 196px;
}

/* 延迟微调器 */
.delay-stepper {
  display: inline-flex;
  align-items: center;
  height: 34px;
  padding: 2px;
  border-radius: var(--radius-control);
  background: var(--glass-control);
  border: 1px solid var(--glass-border-control);
  box-shadow: var(--glass-shadow-sm), var(--glass-highlight-top);
}

.delay-stepper__btn {
  width: 26px;
  height: 28px;
  border-radius: 9px;
  font-size: 15px;
  font-weight: 600;
  color: var(--text-secondary);
  display: inline-flex;
  align-items: center;
  justify-content: center;
  transition: background 140ms ease, color 140ms ease, transform 100ms ease-out;
}

.delay-stepper__btn:hover:not(:disabled) {
  background: var(--accent-soft);
  color: var(--accent);
}

.delay-stepper__btn:active:not(:disabled) {
  transform: scale(0.92);
}

.delay-stepper__btn:disabled {
  opacity: 0.4;
  cursor: not-allowed;
}

.delay-stepper__input {
  width: 50px;
  border: none;
  background: transparent;
  text-align: center;
  font-size: 13px;
  font-weight: 600;
  color: var(--text-primary);
  outline: none;
  appearance: textfield;
  -moz-appearance: textfield;
}

.delay-stepper__input::-webkit-inner-spin-button,
.delay-stepper__input::-webkit-outer-spin-button {
  -webkit-appearance: none;
  margin: 0;
}

.delay-stepper__unit {
  font-size: 12px;
  color: var(--text-tertiary);
  padding-right: 5px;
}

.dock-actions {
  display: flex;
  align-items: center;
  gap: 8px;
  flex-shrink: 0;
}

/* 第二行开关复选药丸 */
.dock-row--toggles {
  justify-content: flex-start;
  gap: 8px;
  padding-top: 9px;
  border-top: 1px solid var(--glass-border-subtle);
}

.check-pill {
  display: inline-flex;
  align-items: center;
  gap: 8px;
  height: 32px;
  padding: 0 12px 0 9px;
  border-radius: var(--radius-pill);
  background: var(--glass-subtle);
  border: 1px solid var(--glass-border-subtle);
  color: var(--text-secondary);
  font-size: 12.5px;
  font-weight: 550;
  white-space: nowrap;
  flex-shrink: 0;
  transition:
    transform 100ms ease-out,
    background 160ms ease,
    border-color 160ms ease,
    color 160ms ease;
}

.check-pill:hover {
  background: var(--glass-control-hover);
  border-color: var(--glass-border-control);
  color: var(--text-primary);
}

.check-pill:active {
  transform: scale(0.97);
}

.check-pill--checked {
  background: var(--glass-control);
  border-color: var(--accent-ring);
  color: var(--text-primary);
  box-shadow: var(--glass-shadow-sm);
}

.check-pill__box {
  width: 17px;
  height: 17px;
  border-radius: 6px;
  border: 1.5px solid var(--glass-border-control);
  background: var(--glass-well);
  display: inline-flex;
  align-items: center;
  justify-content: center;
  color: #ffffff;
  transition: background 180ms var(--ease-fluid), border-color 180ms var(--ease-fluid);
}

.check-pill--checked .check-pill__box {
  background: var(--accent);
  border-color: var(--accent);
}
</style>
