<script setup lang="ts">
import type { GlassThemeMode, PresetGroup, ToggleHotkeyName } from '../types/quickInsert'
import Icon from './Icon.vue'

defineProps<{
  fastInsertEnabled: boolean
  toggleHotkey: ToggleHotkeyName
  presets: PresetGroup[]
  activePresetId: string
  clickBeforeInsert: boolean
  theme: GlassThemeMode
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
    <!-- 主控行：极简总开关胶囊 + 快捷开关 -->
    <div class="top-bar__primary">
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
        <span class="master-pill__title">
          {{ fastInsertEnabled ? '快录已开启' : '快录已关闭' }}
        </span>
        <span class="master-pill__hotkey tabular-nums">{{ toggleHotkey }}</span>
      </button>

      <div class="top-bar__quick-actions">
        <button
          type="button"
          class="click-toggle-pill"
          :class="{ 'click-toggle-pill--on': clickBeforeInsert }"
          :aria-pressed="clickBeforeInsert"
          title="触发前在鼠标位置点击聚焦"
          @click="emit('toggleClickBeforeInsert')"
        >
          <Icon name="mouse" :size="15" />
          <span>鼠标聚焦</span>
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
          @click="emit('loadDemo')"
        >
          <Icon name="sparkle" :size="15" />
          <span>演示预设</span>
        </button>

        <button
          type="button"
          class="glass-btn glass-btn--icon"
          :title="theme === 'light' ? '深色模式' : '浅色模式'"
          :aria-label="theme === 'light' ? '切换深色模式' : '切换浅色模式'"
          @click="emit('toggleTheme')"
        >
          <Icon :name="theme === 'light' ? 'moon' : 'sun'" :size="16" />
        </button>
      </div>
    </div>

    <!-- 预设管理行：直接展示预设名 + 极简操作 -->
    <div class="top-bar__presets">
      <div class="glass-select-wrap preset-select-wrap">
        <select
          class="glass-select preset-select"
          :value="activePresetId"
          aria-label="预设"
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

      <div class="preset-actions" role="group" aria-label="预设操作">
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
          @click="emit('deletePreset')"
        >
          <Icon name="trash" :size="14" />
          <span>删除</span>
        </button>
      </div>
    </div>
  </header>
</template>

<style scoped>
.top-bar {
  display: flex;
  flex-direction: column;
  gap: 10px;
  padding: 11px 15px;
  flex-shrink: 0;
}

.top-bar__primary {
  display: flex;
  align-items: center;
  justify-content: space-between;
  gap: 12px;
  flex-wrap: wrap;
}

/* 极简液态玻璃总开关胶囊 */
.master-pill {
  display: inline-flex;
  align-items: center;
  gap: 10px;
  height: 42px;
  padding: 0 12px 0 10px;
  border-radius: var(--radius-pill);
  background: var(--glass-control);
  border: 1px solid var(--glass-border-control);
  box-shadow: var(--glass-shadow-sm), var(--glass-highlight-top);
  color: var(--text-primary);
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
  width: 22px;
  height: 22px;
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
  width: 9px;
  height: 9px;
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
    box-shadow: 0 0 0 6px rgba(255, 255, 255, 0.08);
  }
}

.master-pill__title {
  font-size: 14.5px;
  font-weight: 650;
  letter-spacing: -0.015em;
}

.master-pill__hotkey {
  display: inline-flex;
  align-items: center;
  justify-content: center;
  height: 22px;
  padding: 0 8px;
  border-radius: var(--radius-pill);
  background: rgba(15, 35, 68, 0.08);
  border: 1px solid rgba(15, 35, 68, 0.09);
  font-family: var(--font-mono);
  font-size: 11.5px;
  font-weight: 600;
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
  gap: 8px;
  padding-top: 9px;
  border-top: 1px solid var(--glass-border-subtle);
  flex-wrap: wrap;
}

.preset-select-wrap {
  min-width: 180px;
  max-width: 260px;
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
</style>
