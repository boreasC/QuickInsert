<script setup lang="ts">
import { computed, onBeforeUnmount, onMounted, ref } from 'vue'
import { nativeBridge, type RuntimeEnvironment } from './bridge/nativeBridge'
import BottomDock from './components/BottomDock.vue'
import FloatingIndicator from './components/FloatingIndicator.vue'
import GlassModal, { type ModalConfig } from './components/GlassModal.vue'
import KeyEditorPanel from './components/KeyEditorPanel.vue'
import KeyListPanel from './components/KeyListPanel.vue'
import TopControlBar from './components/TopControlBar.vue'
import {
  ALL_KEYS,
  type AppConfig,
  type GlassThemeMode,
  type InsertModeName,
  type KeyFilterMode,
  type PresetGroup,
  type ToggleHotkeyName,
  countActive,
  countConfigured,
  createDefaultConfig,
  findMapping,
  generateId,
  getKeyDefinition,
  normalizeAppConfig,
  sortMappings,
} from './types/quickInsert'

const THEME_STORAGE_KEY = 'quickinsert.liquidglass.theme.v1'

const config = ref<AppConfig>(createDefaultConfig())
const fastInsertEnabled = ref(false)
const isEditingPaused = ref(false)
const runtime = ref<RuntimeEnvironment>(nativeBridge.runtime)
const selectedKeyId = ref<string>('1')
const filterMode = ref<KeyFilterMode>('all')
const searchQuery = ref('')
const theme = ref<GlassThemeMode>('light')
const lastSavedAt = ref('')
const saveStatusText = ref('已自动保存')

// 模态弹窗
const modalOpen = ref(false)
const modalConfig = ref<ModalConfig | null>(null)
let modalAction: ((value: string) => void) | null = null

// 轻提示 Toast
const toastText = ref('')
const toastTone = ref<'info' | 'success' | 'danger'>('info')
let toastTimer: number | null = null
let saveTimer: number | null = null
let unsubscribeBridge: (() => void) | null = null

const importFileInputRef = ref<HTMLInputElement | null>(null)

const activePreset = computed<PresetGroup>(() => {
  const found = config.value.presets.find((p) => p.id === config.value.activePresetId)
  return found ?? config.value.presets[0]
})

const selectedKeyDef = computed(() => getKeyDefinition(selectedKeyId.value) ?? ALL_KEYS[0])

const currentMapping = computed(() => findMapping(activePreset.value, selectedKeyDef.value.keyId))

const currentLabel = computed(() => currentMapping.value?.label ?? '')
const currentContent = computed(() => currentMapping.value?.content ?? '')
const currentEnabled = computed(() => currentMapping.value?.enabled ?? true)

const configuredCount = computed(() => countConfigured(activePreset.value))
const activeCount = computed(() => countActive(activePreset.value))

const runtimeLabel = computed(() =>
  runtime.value === 'webview2' ? '桌面原生引擎' : '热开发预览',
)

function formatClock(date: Date): string {
  const hh = String(date.getHours()).padStart(2, '0')
  const mm = String(date.getMinutes()).padStart(2, '0')
  const ss = String(date.getSeconds()).padStart(2, '0')
  return `${hh}:${mm}:${ss}`
}

function showToast(text: string, tone: 'info' | 'success' | 'danger' = 'info') {
  toastText.value = text
  toastTone.value = tone
  if (toastTimer !== null) {
    window.clearTimeout(toastTimer)
  }
  toastTimer = window.setTimeout(() => {
    toastText.value = ''
    toastTimer = null
  }, 2600)
}

function applyTheme(next: GlassThemeMode, syncToHost = true) {
  theme.value = next
  document.documentElement.setAttribute('data-theme', next)
  try {
    window.localStorage.setItem(THEME_STORAGE_KEY, next)
  } catch {
    // ignore
  }
  if (syncToHost) {
    void nativeBridge.setTheme(next).catch(() => {})
  }
}

function toggleTheme() {
  applyTheme(theme.value === 'light' ? 'dark' : 'light')
}

async function persistNow() {
  if (saveTimer !== null) {
    window.clearTimeout(saveTimer)
    saveTimer = null
  }
  try {
    await nativeBridge.saveConfig(config.value)
    lastSavedAt.value = formatClock(new Date())
    saveStatusText.value = '已自动保存'
  } catch (err) {
    saveStatusText.value = '保存失败'
    showToast(err instanceof Error ? err.message : '保存配置失败', 'danger')
  }
}

function scheduleSave(immediate = false) {
  saveStatusText.value = '保存中…'
  if (saveTimer !== null) {
    window.clearTimeout(saveTimer)
    saveTimer = null
  }
  if (immediate) {
    void persistNow()
    return
  }
  saveTimer = window.setTimeout(() => {
    void persistNow()
  }, 180)
}

function updateActivePreset(mutator: (preset: PresetGroup) => PresetGroup, immediate = false) {
  const currentId = activePreset.value.id
  const nextPresets = config.value.presets.map((p) => (p.id === currentId ? mutator(p) : p))
  config.value = {
    ...config.value,
    presets: nextPresets,
  }
  scheduleSave(immediate)
}

function upsertCurrentKeyMapping(
  patch: Partial<{ label: string; content: string; enabled: boolean }>,
  immediate = false,
) {
  const keyId = selectedKeyDef.value.keyId
  const nextLabel = patch.label !== undefined ? patch.label : currentLabel.value
  const nextContent = patch.content !== undefined ? patch.content : currentContent.value
  const nextEnabled = patch.enabled !== undefined ? patch.enabled : currentEnabled.value

  updateActivePreset((preset) => {
    const rest = preset.mappings.filter((m) => m.key.toUpperCase() !== keyId.toUpperCase())
    if (!nextLabel && !nextContent) {
      return { ...preset, mappings: sortMappings(rest) }
    }
    return {
      ...preset,
      mappings: sortMappings([
        ...rest,
        {
          key: keyId,
          label: nextLabel,
          content: nextContent,
          enabled: nextEnabled,
        },
      ]),
    }
  }, immediate)
}

function clearCurrentKey() {
  const keyId = selectedKeyDef.value.keyId
  updateActivePreset(
    (preset) => ({
      ...preset,
      mappings: preset.mappings.filter((m) => m.key.toUpperCase() !== keyId.toUpperCase()),
    }),
    true,
  )
  showToast(`已清空按键 ${keyId} 的映射内容`, 'info')
}

async function toggleFastInsert() {
  const next = !fastInsertEnabled.value
  try {
    const confirmed = await nativeBridge.setFastInsertEnabled(next)
    fastInsertEnabled.value = confirmed
    showToast(
      confirmed
        ? `单键快录已开启（按 ${config.value.toggleHotkey} 可随时关闭）`
        : '单键快录已关闭',
      confirmed ? 'success' : 'info',
    )
  } catch (err) {
    showToast(err instanceof Error ? err.message : '切换总开关失败', 'danger')
  }
}

function selectPreset(presetId: string) {
  if (presetId === config.value.activePresetId) return
  config.value = {
    ...config.value,
    activePresetId: presetId,
  }
  scheduleSave(true)
  const target = config.value.presets.find((p) => p.id === presetId)
  if (target) {
    showToast(`已切换至「${target.name}」`, 'info')
  }
}

function openModal(cfg: ModalConfig, onConfirm: (value: string) => void) {
  modalConfig.value = cfg
  modalAction = onConfirm
  modalOpen.value = true
}

function closeModal() {
  modalOpen.value = false
  modalAction = null
}

function handleModalConfirm(value: string) {
  const fn = modalAction
  closeModal()
  fn?.(value)
}

function handleCreatePreset() {
  openModal(
    {
      mode: 'input',
      title: '新建预设分组',
      description: '为不同工作场景（如客服回复、会议纪要、游戏指令）创建独立的一组 36 键映射。',
      confirmLabel: '创建预设',
      initialValue: `预设 ${config.value.presets.length + 1}`,
      placeholder: '输入预设分组名称…',
    },
    (name) => {
      const created: PresetGroup = {
        id: generateId(),
        name,
        mappings: [],
      }
      config.value = {
        ...config.value,
        presets: [...config.value.presets, created],
        activePresetId: created.id,
      }
      scheduleSave(true)
      showToast(`已创建预设「${created.name}」`, 'success')
    },
  )
}

function handleRenamePreset() {
  const target = activePreset.value
  openModal(
    {
      mode: 'input',
      title: '重命名预设分组',
      description: `修改「${target.name}」的显示名称，不会影响已配置的按键内容。`,
      confirmLabel: '保存名称',
      initialValue: target.name,
      placeholder: '输入新的预设名称…',
    },
    (name) => {
      updateActivePreset((preset) => ({ ...preset, name }), true)
      showToast(`已重命名为「${name}」`, 'success')
    },
  )
}

function handleDuplicatePreset() {
  const source = activePreset.value
  openModal(
    {
      mode: 'input',
      title: '复制当前预设',
      description: `将基于「${source.name}」的 ${source.mappings.length} 条按键映射创建一份独立副本。`,
      confirmLabel: '创建副本',
      initialValue: `${source.name} 副本`,
      placeholder: '输入副本名称…',
    },
    (name) => {
      const cloned: PresetGroup = {
        id: generateId(),
        name,
        mappings: source.mappings.map((m) => ({ ...m })),
      }
      config.value = {
        ...config.value,
        presets: [...config.value.presets, cloned],
        activePresetId: cloned.id,
      }
      scheduleSave(true)
      showToast(`已复制预设「${cloned.name}」`, 'success')
    },
  )
}

function handleDeletePreset() {
  if (config.value.presets.length <= 1) return
  const target = activePreset.value
  openModal(
    {
      mode: 'confirm',
      title: '删除预设分组',
      description: `确认永久删除预设「${target.name}」及其全部 ${countConfigured(target)} 个按键映射吗？此操作无法撤销。`,
      confirmLabel: '确认删除',
      danger: true,
    },
    () => {
      const remaining = config.value.presets.filter((p) => p.id !== target.id)
      config.value = {
        ...config.value,
        presets: remaining,
        activePresetId: remaining[0].id,
      }
      scheduleSave(true)
      showToast(`已删除预设「${target.name}」`, 'info')
    },
  )
}

async function handleLoadDemo() {
  try {
    const res = await nativeBridge.loadDemoPreset(config.value)
    config.value = res.config
    selectedKeyId.value = '1'
    lastSavedAt.value = formatClock(new Date())
    saveStatusText.value = '已自动保存'
    showToast(`已载入「${res.demoPreset.name}」（含 6 组多行中文与 Emoji 样例）`, 'success')
  } catch (err) {
    showToast(err instanceof Error ? err.message : '载入演示预设失败', 'danger')
  }
}

function updateConfigField<K extends keyof AppConfig>(key: K, value: AppConfig[K]) {
  config.value = {
    ...config.value,
    [key]: value,
  }
  scheduleSave(true)
}

async function handleLaunchAtStartupChange(enabled: boolean) {
  try {
    config.value = await nativeBridge.setLaunchAtStartup(enabled, config.value)
    lastSavedAt.value = formatClock(new Date())
    showToast(enabled ? '已开启开机自动启动' : '已关闭开机自动启动', 'info')
  } catch (err) {
    showToast(err instanceof Error ? err.message : '更新开机自启失败', 'danger')
  }
}

async function handleExportConfig() {
  try {
    const res = await nativeBridge.exportConfig(config.value)
    if (!res.cancelled) {
      showToast(res.message, 'success')
    }
  } catch (err) {
    showToast(err instanceof Error ? err.message : '导出配置失败', 'danger')
  }
}

async function handleImportConfig() {
  if (runtime.value === 'webview2') {
    try {
      const imported = await nativeBridge.importConfigFromHost()
      if (imported) {
        config.value = imported
        lastSavedAt.value = formatClock(new Date())
        showToast(`已导入配置（共 ${imported.presets.length} 个预设分组）`, 'success')
      }
    } catch (err) {
      showToast(err instanceof Error ? err.message : '导入配置失败', 'danger')
    }
    return
  }

  importFileInputRef.value?.click()
}

async function handleImportFileSelected(e: Event) {
  const input = e.target as HTMLInputElement
  const file = input.files?.[0]
  input.value = ''
  if (!file) return

  try {
    const text = await file.text()
    const imported = await nativeBridge.importConfigJsonText(text, config.value.launchAtStartup)
    config.value = imported
    lastSavedAt.value = formatClock(new Date())
    showToast(`已导入「${file.name}」（共 ${imported.presets.length} 个预设）`, 'success')
  } catch (err) {
    showToast(err instanceof Error ? err.message : '导入配置文件失败', 'danger')
  }
}

async function handleOpenConfigFolder() {
  try {
    const msg = await nativeBridge.openConfigFolder()
    showToast(msg, 'info')
  } catch (err) {
    showToast(err instanceof Error ? err.message : '打开配置目录失败', 'danger')
  }
}

function handleFloatPositionCommitted(x: number, y: number) {
  config.value = {
    ...config.value,
    floatX: x,
    floatY: y,
  }
  void nativeBridge.saveFloatPosition(x, y, config.value)
}

function handleGlobalKeydown(e: KeyboardEvent) {
  // 浏览器热开发预览模式下，按当前设定的总开关热键可直接体验一键启停
  if (runtime.value !== 'browser-mock' || modalOpen.value) return
  if (e.ctrlKey || e.altKey || e.metaKey || e.shiftKey) return

  const hotkey = config.value.toggleHotkey
  if (e.key.toLowerCase() === hotkey.toLowerCase()) {
    e.preventDefault()
    void toggleFastInsert()
  }
}

onMounted(async () => {
  try {
    const savedTheme = window.localStorage.getItem(THEME_STORAGE_KEY)
    if (savedTheme === 'dark' || savedTheme === 'light') {
      applyTheme(savedTheme, false)
    } else {
      applyTheme('light', false)
    }
  } catch {
    applyTheme('light', false)
  }

  try {
    const init = await nativeBridge.getInitialState()
    config.value = normalizeAppConfig(init.config)
    fastInsertEnabled.value = init.fastInsertEnabled
    isEditingPaused.value = init.isEditingPaused
    runtime.value = init.runtime
    lastSavedAt.value = formatClock(new Date())
    await nativeBridge.notifyReady(theme.value)
  } catch (err) {
    showToast(err instanceof Error ? err.message : '加载初始配置失败', 'danger')
  }

  unsubscribeBridge = nativeBridge.subscribe((evt) => {
    if (typeof evt.fastInsertEnabled === 'boolean') {
      fastInsertEnabled.value = evt.fastInsertEnabled
    }
    if (typeof evt.isEditingPaused === 'boolean') {
      isEditingPaused.value = evt.isEditingPaused
    }
    if (evt.config) {
      config.value = normalizeAppConfig(evt.config)
    }
    if (evt.notice) {
      showToast(evt.notice, 'info')
    }
  })

  window.addEventListener('keydown', handleGlobalKeydown)
})

onBeforeUnmount(() => {
  if (toastTimer !== null) window.clearTimeout(toastTimer)
  if (saveTimer !== null) window.clearTimeout(saveTimer)
  unsubscribeBridge?.()
  window.removeEventListener('keydown', handleGlobalKeydown)
})
</script>

<template>
  <div class="app-shell">
    <!-- 顶部液态玻璃主控与预设栏 -->
    <TopControlBar
      :fast-insert-enabled="fastInsertEnabled"
      :toggle-hotkey="config.toggleHotkey"
      :active-count="activeCount"
      :configured-count="configuredCount"
      :presets="config.presets"
      :active-preset-id="activePreset.id"
      :click-before-insert="config.clickBeforeInsert"
      :theme="theme"
      :runtime-label="runtimeLabel"
      :save-status-text="saveStatusText"
      @toggle-fast-insert="toggleFastInsert"
      @select-preset="selectPreset"
      @create-preset="handleCreatePreset"
      @rename-preset="handleRenamePreset"
      @duplicate-preset="handleDuplicatePreset"
      @delete-preset="handleDeletePreset"
      @toggle-click-before-insert="
        updateConfigField('clickBeforeInsert', !config.clickBeforeInsert)
      "
      @load-demo="handleLoadDemo"
      @toggle-theme="toggleTheme"
    />

    <!-- 中间双玻璃浮岛卡片（撑满可视区，内部独立优雅滚动） -->
    <main class="workspace-grid">
      <KeyListPanel
        :preset="activePreset"
        :selected-key-id="selectedKeyId"
        :filter-mode="filterMode"
        :search-query="searchQuery"
        @update:selected-key-id="selectedKeyId = $event"
        @update:filter-mode="filterMode = $event"
        @update:search-query="searchQuery = $event"
      />

      <KeyEditorPanel
        :key-def="selectedKeyDef"
        :label="currentLabel"
        :content="currentContent"
        :enabled="currentEnabled"
        :map-num-pad-digits="config.mapNumPadDigits"
        :last-saved-at="lastSavedAt"
        @update:label="upsertCurrentKeyMapping({ label: $event })"
        @update:content="upsertCurrentKeyMapping({ content: $event })"
        @update:enabled="upsertCurrentKeyMapping({ enabled: $event }, true)"
        @clear-current="clearCurrentKey"
        @editor-focus-change="isEditingPaused = $event"
      />
    </main>

    <!-- 底部紧凑液态玻璃设置 Dock -->
    <BottomDock
      :toggle-hotkey="config.toggleHotkey"
      :insert-mode="config.insertMode"
      :clipboard-restore-delay-ms="config.clipboardRestoreDelayMs"
      :map-num-pad-digits="config.mapNumPadDigits"
      :show-floating-indicator="config.showFloatingIndicator"
      :minimize-to-tray-on-close="config.minimizeToTrayOnClose"
      :launch-at-startup="config.launchAtStartup"
      @update:toggle-hotkey="updateConfigField('toggleHotkey', $event as ToggleHotkeyName)"
      @update:insert-mode="updateConfigField('insertMode', $event as InsertModeName)"
      @update:clipboard-restore-delay-ms="updateConfigField('clipboardRestoreDelayMs', $event)"
      @update:map-num-pad-digits="updateConfigField('mapNumPadDigits', $event)"
      @update:show-floating-indicator="updateConfigField('showFloatingIndicator', $event)"
      @update:minimize-to-tray-on-close="updateConfigField('minimizeToTrayOnClose', $event)"
      @update:launch-at-startup="handleLaunchAtStartupChange"
      @import-config="handleImportConfig"
      @export-config="handleExportConfig"
      @open-config-folder="handleOpenConfigFolder"
    />

    <!-- 右下角液态玻璃迷你浮标实时预览（WebView2 桌面宿主模式下由原生顶层浮标负责，避免双浮标重叠） -->
    <FloatingIndicator
      v-if="runtime !== 'webview2'"
      :visible="fastInsertEnabled && config.showFloatingIndicator"
      :preset-name="activePreset.name"
      :toggle-hotkey="config.toggleHotkey"
      :is-editing-paused="isEditingPaused"
      :saved-x="config.floatX"
      :saved-y="config.floatY"
      @position-committed="handleFloatPositionCommitted"
      @request-turn-off="toggleFastInsert"
    />

    <!-- 液态玻璃模态弹窗 -->
    <GlassModal
      :open="modalOpen"
      :modal="modalConfig"
      @close="closeModal"
      @confirm="handleModalConfirm"
    />

    <!-- 浏览器预览导入文件隐藏触发器 -->
    <input
      ref="importFileInputRef"
      type="file"
      accept=".json,application/json"
      class="sr-only-input"
      @change="handleImportFileSelected"
    />

    <!-- 顶部轻提示液态胶囊 -->
    <Transition name="toast-pop">
      <div
        v-if="toastText"
        class="glass-toast"
        :class="`glass-toast--${toastTone}`"
        role="status"
        aria-live="polite"
      >
        <span class="glass-toast__dot" />
        <span>{{ toastText }}</span>
      </div>
    </Transition>
  </div>
</template>

<style scoped>
.app-shell {
  width: 100%;
  height: 100%;
  padding: 14px 16px;
  display: grid;
  grid-template-rows: auto minmax(0, 1fr) auto;
  gap: 12px;
  max-width: 1600px;
  margin: 0 auto;
  overflow: hidden;
}

.workspace-grid {
  display: grid;
  grid-template-columns: minmax(300px, 36%) minmax(0, 1fr);
  gap: 12px;
  min-height: 0;
  overflow: hidden;
}

.sr-only-input {
  position: fixed;
  width: 1px;
  height: 1px;
  opacity: 0;
  pointer-events: none;
}

.glass-toast {
  position: fixed;
  top: 18px;
  left: 50%;
  transform: translateX(-50%);
  z-index: 80;
  display: inline-flex;
  align-items: center;
  gap: 8px;
  height: 38px;
  padding: 0 16px;
  border-radius: var(--radius-pill);
  background: var(--glass-surface-strong);
  backdrop-filter: blur(26px) saturate(190%);
  -webkit-backdrop-filter: blur(26px) saturate(190%);
  border: 1px solid var(--glass-border);
  box-shadow: var(--float-shadow);
  font-size: 13px;
  font-weight: 600;
  color: var(--text-primary);
  white-space: nowrap;
}

.glass-toast__dot {
  width: 7px;
  height: 7px;
  border-radius: 50%;
  background: var(--accent);
}

.glass-toast--success .glass-toast__dot {
  background: var(--emerald-dot);
}

.glass-toast--danger .glass-toast__dot {
  background: var(--danger);
}

.toast-pop-enter-active,
.toast-pop-leave-active {
  transition:
    opacity 180ms var(--ease-fluid),
    transform 220ms var(--ease-fluid);
}

.toast-pop-enter-from,
.toast-pop-leave-to {
  opacity: 0;
  transform: translate(-50%, -10px) scale(0.96);
}

@media (max-width: 900px) {
  .app-shell {
    padding: 10px 12px;
    gap: 10px;
  }

  .workspace-grid {
    grid-template-columns: minmax(250px, 38%) minmax(0, 1fr);
    gap: 10px;
  }
}
</style>
