<script setup lang="ts">
import type { GlassThemeMode, PresetGroup, ToggleHotkeyName } from '../types/quickInsert'
import Icon from './Icon.vue'

defineProps<{
  fastInsertEnabled: boolean
  toggleHotkey: ToggleHotkeyName
  activeCount: number
  configuredCount: number
  presets: PresetGroup[]
  activePresetId: string
  clickBeforeInsert: boolean
  theme: GlassThemeMode
  runtimeLabel: string
  saveStatusText: string
}>()

const emit = defineEmits<{
  toggleFastInsert: []
  selectPreset: [presetId: string]
  createPreset: []
  renamePreset: []
  duplicatePreset: []
  deletePreset: []
  toggleClickBeforeInsert: []
  loadDemo: []
  toggleTheme: []
}>()

function onPresetChange(e: Event) {
  const target = e.target as HTMLSelectElement
  emit('selectPreset', target.value)
}
</script>

<template>
  <header class="top-bar glass-island">
    <!-- 第一排：单键快录总开关（Hero 视觉焦点）+ 快捷控制 -->
    <div class="top-bar__primary">
      <div class="top-bar__hero-group">
        <button
          type="button"
          class="master-pill"
          :class="{ 'master-pill--active': fastInsertEnabled }"
          :aria-pressed="fastInsertEnabled"
          @click="emit('toggleFastInsert')"
        >
          <span class="master-pill__indicator" aria-hidden="true">
            <span class="master-pill__dot" />
          </span>
          <span class="master-pill__copy">
            <span class="master-pill__title">
              {{ fastInsertEnabled ? '单键快录已开启' : '单键快录已关闭' }}
            </span>
            <span class="master-pill__desc tabular-nums">
              {{
                fastInsertEnabled
                  ? `实时拦截已就绪 · 已激活 ${activeCount} / 36 键`
                  : `点击开启或按 ${toggleHotkey} 随时切换`
              }}
            </span>
          </span>
          <span class="master-pill__hotkey tabular-nums">{{ toggleHotkey }}</span>
        </button>

        <div class="brand-chip" title="QuickInsert 单键快录">
          <span class="brand-chip__name">QuickInsert</span>
          <span class="brand-chip__meta tabular-nums">{{ configuredCount }} 键已配</span>
        </div>
      </div>

      <div class="top-bar__quick-actions">
        <button
          type="button"
          class="click-toggle-pill"
          :class="{ 'click-toggle-pill--on': clickBeforeInsert }"
          :aria-pressed="clickBeforeInsert"
          title="触发快录前自动在鼠标当前位置单击左键，确保焦点落入目标输入框"
          @click="emit('toggleClickBeforeInsert')"
        >
          <Icon name="mouse" :size="15" />
          <span>触发前先点鼠标</span>
          <span
            class="ios-switch ios-switch--sm ios-switch--accent"
            :class="{ 'ios-switch--on': clickBeforeInsert }"
            aria-hidden="true"
          >
            <span class="ios-switch__thumb" />
          </span>
        </button>

        <button
          type="button"
          class="glass-btn glass-btn--accent"
          title="新建一份包含中文多行、花样符号与 Emoji 的演示预设，不影响已有预设"
          @click="emit('loadDemo')"
        >
          <Icon name="sparkle" :size="15" />
          <span>载入演示</span>
        </button>

        <button
          type="button"
          class="glass-btn glass-btn--icon"
          :title="theme === 'light' ? '切换深邃暗夜液态玻璃' : '切换清透浅色液态玻璃'"
          :aria-label="theme === 'light' ? '切换暗夜模式' : '切换浅色模式'"
          @click="emit('toggleTheme')"
        >
          <Icon :name="theme === 'light' ? 'moon' : 'sun'" :size="16" />
        </button>
      </div>
    </div>

    <!-- 第二排：预设分组管理条（清晰独立，彻底告别压扁切字） -->
    <div class="top-bar__presets">
      <div class="preset-selector-group">
        <span class="preset-label">
          <Icon name="layers" :size="15" />
          <span>预设分组</span>
        </span>

        <div class="glass-select-wrap preset-select-wrap">
          <select
            class="glass-select preset-select"
            :value="activePresetId"
            aria-label="当前预设分组"
            @change="onPresetChange"
          >
            <option v-for="preset in presets" :key="preset.id" :value="preset.id">
              {{ preset.name }}
            </option>
          </select>
          <span class="glass-select-chevron">
            <Icon name="chevron-down" :size="14" />
          </span>
        </div>

        <div class="preset-actions" role="group" aria-label="预设管理操作">
          <button type="button" class="glass-btn" @click="emit('createPreset')">
            <Icon name="plus" :size="14" />
            <span>新建</span>
          </button>
          <button type="button" class="glass-btn" @click="emit('renamePreset')">
            <Icon name="edit" :size="14" />
            <span>重命名</span>
          </button>
          <button type="button" class="glass-btn" @click="emit('duplicatePreset')">
            <Icon name="copy" :size="14" />
            <span>复制</span>
          </button>
          <button
            type="button"
            class="glass-btn glass-btn--danger"
            :disabled="presets.length <= 1"
            :title="presets.length <= 1 ? '至少保留一个预设分组' : '删除当前预设分组'"
            @click="emit('deletePreset')"
          >
            <Icon name="trash" :size="14" />
            <span>删除</span>
          </button>
        </div>
      </div>

      <div class="top-bar__status">
        <span class="status-pill">
          <span class="status-pill__dot" />
          <span>{{ saveStatusText }}</span>
        </span>
        <span class="runtime-tag">{{ runtimeLabel }}</span>
      </div>
    </div>
  </header>
</template>

<style scoped>
.top-bar {
  display: flex;
  flex-direction: column;
  gap: 10px;
  padding: 12px 16px;
  flex-shrink: 0;
}

.top-bar__primary {
  display: flex;
  align-items: center;
  justify-content: space-between;
  gap: 12px;
  flex-wrap: wrap;
}

.top-bar__hero-group {
  display: flex;
  align-items: center;
  gap: 12px;
  min-width: 0;
  flex-wrap: wrap;
}

/* 核心液态玻璃总开关大胶囊 */
.master-pill {
  display: inline-flex;
  align-items: center;
  gap: 12px;
  min-height: 48px;
  padding: 6px 14px 6px 12px;
  border-radius: 16px;
  background: var(--glass-control);
  border: 1px solid var(--glass-border-control);
  box-shadow: var(--glass-shadow-sm), var(--glass-highlight-top);
  color: var(--text-primary);
  text-align: left;
  white-space: nowrap;
  flex-shrink: 0;
  transition:
    transform 110ms ease-out,
    background 220ms var(--ease-fluid),
    border-color 220ms var(--ease-fluid),
    box-shadow 220ms var(--ease-fluid);
}

.master-pill:hover {
  background: var(--glass-control-hover);
  border-color: var(--accent-ring);
}

.master-pill:active {
  transform: scale(0.975);
}

.master-pill--active {
  background: var(--emerald-bg);
  border-color: rgba(255, 255, 255, 0.34);
  box-shadow: var(--emerald-shadow);
  color: #ffffff;
}

.master-pill--active:hover {
  background: var(--emerald-bg-hover);
  border-color: rgba(255, 255, 255, 0.48);
}

.master-pill__indicator {
  position: relative;
  width: 26px;
  height: 26px;
  border-radius: 50%;
  background: rgba(120, 140, 170, 0.16);
  display: inline-flex;
  align-items: center;
  justify-content: center;
  flex-shrink: 0;
}

.master-pill--active .master-pill__indicator {
  background: rgba(255, 255, 255, 0.24);
}

.master-pill__dot {
  width: 10px;
  height: 10px;
  border-radius: 50%;
  background: var(--text-tertiary);
  transition: background 200ms ease, box-shadow 200ms ease;
}

.master-pill--active .master-pill__dot {
  background: #ffffff;
  box-shadow: 0 0 0 4px rgba(255, 255, 255, 0.26);
  animation: pulse-ring 2.4s ease-in-out infinite;
}

@keyframes pulse-ring {
  0%,
  100% {
    box-shadow: 0 0 0 3px rgba(255, 255, 255, 0.26);
  }
  50% {
    box-shadow: 0 0 0 7px rgba(255, 255, 255, 0.08);
  }
}

.master-pill__copy {
  display: flex;
  flex-direction: column;
  gap: 1px;
  line-height: 1.25;
}

.master-pill__title {
  font-size: 14.5px;
  font-weight: 650;
  letter-spacing: -0.015em;
}

.master-pill__desc {
  font-size: 11.5px;
  color: var(--text-secondary);
}

.master-pill--active .master-pill__desc {
  color: rgba(255, 255, 255, 0.88);
}

.master-pill__hotkey {
  display: inline-flex;
  align-items: center;
  justify-content: center;
  height: 24px;
  padding: 0 8px;
  border-radius: 8px;
  background: rgba(15, 35, 68, 0.08);
  border: 1px solid rgba(15, 35, 68, 0.09);
  font-family: var(--font-mono);
  font-size: 11.5px;
  font-weight: 600;
  letter-spacing: 0.02em;
  color: var(--text-secondary);
}

[data-theme='dark'] .master-pill__hotkey {
  background: rgba(255, 255, 255, 0.1);
  border-color: rgba(255, 255, 255, 0.12);
  color: var(--text-primary);
}

.master-pill--active .master-pill__hotkey {
  background: rgba(255, 255, 255, 0.22);
  border-color: rgba(255, 255, 255, 0.34);
  color: #ffffff;
}

.brand-chip {
  display: inline-flex;
  flex-direction: column;
  gap: 1px;
  padding-left: 2px;
}

.brand-chip__name {
  font-size: 14px;
  font-weight: 650;
  letter-spacing: -0.02em;
  color: var(--text-primary);
}

.brand-chip__meta {
  font-size: 11.5px;
  color: var(--text-tertiary);
}

.top-bar__quick-actions {
  display: flex;
  align-items: center;
  gap: 8px;
  flex-wrap: wrap;
}

.click-toggle-pill {
  display: inline-flex;
  align-items: center;
  gap: 8px;
  height: 34px;
  padding: 0 8px 0 11px;
  border-radius: var(--radius-control);
  background: var(--glass-control);
  border: 1px solid var(--glass-border-control);
  box-shadow: var(--glass-shadow-sm), var(--glass-highlight-top);
  font-size: 13px;
  font-weight: 500;
  color: var(--text-primary);
  white-space: nowrap;
  flex-shrink: 0;
  transition: transform 100ms ease-out, border-color 160ms ease, background 160ms ease;
}

.click-toggle-pill:hover {
  background: var(--glass-control-hover);
  border-color: var(--accent-ring);
}

.click-toggle-pill:active {
  transform: scale(0.975);
}

.click-toggle-pill--on {
  border-color: var(--accent-ring);
}

/* 第二排预设栏 */
.top-bar__presets {
  display: flex;
  align-items: center;
  justify-content: space-between;
  gap: 12px;
  padding-top: 10px;
  border-top: 1px solid var(--glass-border-subtle);
  flex-wrap: wrap;
}

.preset-selector-group {
  display: flex;
  align-items: center;
  gap: 8px;
  flex-wrap: wrap;
  min-width: 0;
}

.preset-label {
  display: inline-flex;
  align-items: center;
  gap: 5px;
  font-size: 13px;
  font-weight: 600;
  color: var(--text-secondary);
  white-space: nowrap;
  flex-shrink: 0;
}

.preset-select-wrap {
  min-width: 168px;
  max-width: 240px;
}

.preset-select {
  width: 100%;
}

.preset-actions {
  display: flex;
  align-items: center;
  gap: 6px;
  flex-wrap: wrap;
}

.top-bar__status {
  display: flex;
  align-items: center;
  gap: 8px;
  flex-shrink: 0;
}

.status-pill {
  display: inline-flex;
  align-items: center;
  gap: 6px;
  height: 26px;
  padding: 0 10px;
  border-radius: var(--radius-pill);
  background: var(--glass-subtle);
  border: 1px solid var(--glass-border-subtle);
  font-size: 12px;
  color: var(--text-secondary);
  white-space: nowrap;
}

.status-pill__dot {
  width: 6px;
  height: 6px;
  border-radius: 50%;
  background: var(--emerald-dot);
}

.runtime-tag {
  display: inline-flex;
  align-items: center;
  height: 26px;
  padding: 0 9px;
  border-radius: var(--radius-pill);
  background: var(--accent-soft);
  color: var(--accent);
  font-size: 11.5px;
  font-weight: 600;
  white-space: nowrap;
}

@media (max-width: 1040px) {
  .brand-chip {
    display: none;
  }
}
</style>
