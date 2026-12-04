<script setup lang="ts">
import { computed } from 'vue'
import {
  ALL_KEYS,
  type KeyDefinition,
  type KeyFilterMode,
  type KeyMapping,
  type PresetGroup,
} from '../types/quickInsert'
import Icon from './Icon.vue'

const props = defineProps<{
  preset: PresetGroup
  selectedKeyId: string
  filterMode: KeyFilterMode
  searchQuery: string
}>()

const emit = defineEmits<{
  'update:selectedKeyId': [keyId: string]
  'update:filterMode': [mode: KeyFilterMode]
  'update:searchQuery': [query: string]
}>()

interface KeyRowItem {
  def: KeyDefinition
  mapping?: KeyMapping
  hasContent: boolean
  isActive: boolean
  previewText: string
}

const mappingByKey = computed(() => {
  const map = new Map<string, KeyMapping>()
  for (const item of props.preset.mappings) {
    map.set(item.key.toUpperCase(), item)
  }
  return map
})

const configuredCount = computed(
  () => props.preset.mappings.filter((item) => item.content.length > 0).length,
)

const segments = computed<Array<{ id: KeyFilterMode; label: string }>>(() => [
  { id: 'all', label: `全部 36` },
  { id: 'configured', label: `已配 ${configuredCount.value}` },
  { id: 'digits', label: '数字' },
  { id: 'letters', label: '字母' },
])

const activeSegmentIndex = computed(() => {
  const idx = segments.value.findIndex((s) => s.id === props.filterMode)
  return idx >= 0 ? idx : 0
})

const filteredRows = computed<KeyRowItem[]>(() => {
  const keyword = props.searchQuery.trim().toLowerCase()
  const rows: KeyRowItem[] = []

  for (const def of ALL_KEYS) {
    const mapping = mappingByKey.value.get(def.keyId)
    const hasContent = Boolean(mapping && mapping.content.length > 0)
    const isActive = Boolean(mapping && mapping.enabled && mapping.content.length > 0)

    if (props.filterMode === 'configured' && !hasContent) continue
    if (props.filterMode === 'digits' && !def.isDigit) continue
    if (props.filterMode === 'letters' && def.isDigit) continue

    if (keyword) {
      const keyHit = def.keyId.toLowerCase().includes(keyword)
      const labelHit = (mapping?.label ?? '').toLowerCase().includes(keyword)
      const contentHit = (mapping?.content ?? '').toLowerCase().includes(keyword)
      if (!keyHit && !labelHit && !contentHit) continue
    }

    const previewText = hasContent
      ? mapping!.content.replace(/\r\n|\r|\n/g, ' ↵ ')
      : '尚未配置映射文本'

    rows.push({
      def,
      mapping,
      hasContent,
      isActive,
      previewText,
    })
  }

  return rows
})

function onSearchInput(e: Event) {
  emit('update:searchQuery', (e.target as HTMLInputElement).value)
}

function clearSearch() {
  emit('update:searchQuery', '')
}
</script>

<template>
  <aside class="key-panel glass-island" aria-label="按键映射列表">
    <!-- 顶部 Apple 风格液态分段筛选器 -->
    <div class="key-panel__header">
      <div class="segmented" role="tablist" aria-label="按键类型筛选">
        <span
          class="segmented__thumb"
          aria-hidden="true"
          :style="{
            width: `calc((100% - 6px) / ${segments.length})`,
            transform: `translateX(${activeSegmentIndex * 100}%)`,
          }"
        />
        <button
          v-for="seg in segments"
          :key="seg.id"
          type="button"
          role="tab"
          :aria-selected="filterMode === seg.id"
          class="segmented__btn tabular-nums"
          :class="{ 'segmented__btn--active': filterMode === seg.id }"
          @click="emit('update:filterMode', seg.id)"
        >
          {{ seg.label }}
        </button>
      </div>

      <!-- 玻璃搜索框（带一键清空图标，永不切字） -->
      <div class="search-box">
        <span class="search-box__icon" aria-hidden="true">
          <Icon name="search" :size="15" />
        </span>
        <input
          type="text"
          class="search-box__input"
          :value="searchQuery"
          placeholder="搜索键位、备注或映射内容…"
          aria-label="搜索键位、备注或映射内容"
          @input="onSearchInput"
        />
        <button
          v-if="searchQuery"
          type="button"
          class="search-box__clear"
          title="清空搜索"
          aria-label="清空搜索"
          @click="clearSearch"
        >
          <Icon name="x" :size="13" />
        </button>
      </div>
    </div>

    <!-- 36 键独立滚动区 -->
    <div class="key-panel__list" role="listbox" aria-label="可映射按键">
      <button
        v-for="row in filteredRows"
        :key="row.def.keyId"
        type="button"
        role="option"
        :aria-selected="selectedKeyId === row.def.keyId"
        class="key-row"
        :class="{
          'key-row--selected': selectedKeyId === row.def.keyId,
          'key-row--configured': row.hasContent,
        }"
        @click="emit('update:selectedKeyId', row.def.keyId)"
      >
        <span
          class="keycap-mini"
          :class="{
            'keycap-mini--selected': selectedKeyId === row.def.keyId,
            'keycap-mini--active': row.isActive && selectedKeyId !== row.def.keyId,
          }"
        >
          {{ row.def.displayName }}
        </span>

        <span class="key-row__body">
          <span class="key-row__top">
            <span class="key-row__label">
              {{ row.mapping?.label || `按键 ${row.def.displayName}` }}
            </span>
            <span v-if="row.def.isDigit" class="key-row__kind">数字</span>
          </span>
          <span class="key-row__preview" :class="{ 'key-row__preview--empty': !row.hasContent }">
            {{ row.previewText }}
          </span>
        </span>

        <span class="key-row__state" :title="row.isActive ? '已启用' : row.hasContent ? '已暂停' : '未配置'">
          <span
            class="state-dot"
            :class="{
              'state-dot--on': row.isActive,
              'state-dot--paused': row.hasContent && !row.isActive,
            }"
          />
        </span>
      </button>

      <div v-if="filteredRows.length === 0" class="key-panel__empty">
        <p class="key-panel__empty-title">未找到匹配的按键</p>
        <p class="key-panel__empty-desc">试试切换上方的筛选分类，或清空搜索关键词。</p>
        <button
          v-if="searchQuery || filterMode !== 'all'"
          type="button"
          class="glass-btn"
          @click="
            emit('update:searchQuery', '');
            emit('update:filterMode', 'all')
          "
        >
          显示全部 36 键
        </button>
      </div>
    </div>
  </aside>
</template>

<style scoped>
.key-panel {
  display: flex;
  flex-direction: column;
  min-height: 0;
  min-width: 0;
  overflow: hidden;
}

.key-panel__header {
  display: flex;
  flex-direction: column;
  gap: 10px;
  padding: 14px 14px 12px;
  border-bottom: 1px solid var(--glass-border-subtle);
  flex-shrink: 0;
}

/* Apple 液态分段控件 */
.segmented {
  position: relative;
  display: grid;
  grid-template-columns: repeat(4, minmax(0, 1fr));
  padding: 3px;
  border-radius: 12px;
  background: var(--segment-track);
  box-shadow: inset 0 1px 2px rgba(0, 0, 0, 0.08);
}

.segmented__thumb {
  position: absolute;
  top: 3px;
  left: 3px;
  bottom: 3px;
  border-radius: 9.5px;
  background: var(--segment-thumb);
  box-shadow: var(--segment-thumb-shadow);
  transition: transform 260ms var(--ease-fluid);
  pointer-events: none;
}

.segmented__btn {
  position: relative;
  z-index: 1;
  height: 30px;
  padding: 0 4px;
  font-size: 12.5px;
  font-weight: 550;
  color: var(--text-secondary);
  white-space: nowrap;
  border-radius: 9.5px;
  transition: color 180ms ease;
}

.segmented__btn--active {
  color: var(--text-primary);
  font-weight: 650;
}

/* 玻璃搜索框 */
.search-box {
  position: relative;
  display: flex;
  align-items: center;
  height: 36px;
  border-radius: 12px;
  background: var(--glass-well);
  border: 1px solid var(--glass-border-subtle);
  transition: background 160ms ease, border-color 160ms ease, box-shadow 160ms ease;
}

.search-box:focus-within {
  background: var(--glass-well-focus);
  border-color: var(--accent);
  box-shadow: 0 0 0 3px var(--accent-soft);
}

.search-box__icon {
  display: inline-flex;
  align-items: center;
  justify-content: center;
  width: 34px;
  color: var(--text-tertiary);
  flex-shrink: 0;
}

.search-box__input {
  flex: 1;
  min-width: 0;
  height: 100%;
  border: none;
  background: transparent;
  padding: 0 8px 0 0;
  font-size: 13px;
  color: var(--text-primary);
  outline: none;
}

.search-box__input::placeholder {
  color: var(--text-tertiary);
}

.search-box__clear {
  display: inline-flex;
  align-items: center;
  justify-content: center;
  width: 22px;
  height: 22px;
  margin-right: 7px;
  border-radius: 50%;
  background: rgba(120, 138, 168, 0.22);
  color: var(--text-primary);
  flex-shrink: 0;
  transition: background 140ms ease, transform 100ms ease-out;
}

.search-box__clear:hover {
  background: rgba(120, 138, 168, 0.34);
}

.search-box__clear:active {
  transform: scale(0.92);
}

/* 键位列表区 */
.key-panel__list {
  flex: 1;
  min-height: 0;
  overflow-y: auto;
  padding: 8px 10px 12px;
  display: flex;
  flex-direction: column;
  gap: 5px;
}

.key-row {
  position: relative;
  display: flex;
  align-items: center;
  gap: 11px;
  width: 100%;
  padding: 8px 10px;
  border-radius: 14px;
  border: 1px solid transparent;
  text-align: left;
  transition:
    transform 100ms ease-out,
    background 160ms ease,
    border-color 160ms ease,
    box-shadow 160ms ease;
}

.key-row:hover {
  background: var(--list-hover);
}

.key-row:active {
  transform: scale(0.988);
}

.key-row--selected {
  background: var(--list-selected);
  border-color: var(--list-selected-border);
  box-shadow: var(--glass-shadow-sm), var(--glass-highlight-top);
}

/* 立体迷你玻璃键帽 */
.keycap-mini {
  width: 34px;
  height: 34px;
  border-radius: 10px;
  display: inline-flex;
  align-items: center;
  justify-content: center;
  flex-shrink: 0;
  font-size: 14px;
  font-weight: 700;
  letter-spacing: -0.01em;
  color: var(--text-primary);
  background: var(--keycap-bg);
  border: 1px solid var(--keycap-border);
  box-shadow: var(--keycap-shadow);
  transition: background 180ms ease, color 180ms ease, box-shadow 180ms ease;
}

.keycap-mini--active {
  border-color: rgba(16, 185, 129, 0.38);
}

.keycap-mini--selected {
  background: var(--keycap-active-bg);
  border-color: rgba(255, 255, 255, 0.34);
  box-shadow: var(--keycap-active-shadow);
  color: #ffffff;
}

.key-row__body {
  flex: 1;
  min-width: 0;
  display: flex;
  flex-direction: column;
  gap: 2px;
}

.key-row__top {
  display: flex;
  align-items: center;
  gap: 6px;
  min-width: 0;
}

.key-row__label {
  font-size: 13.5px;
  font-weight: 600;
  color: var(--text-primary);
  overflow: hidden;
  text-overflow: ellipsis;
  white-space: nowrap;
}

.key-row__kind {
  font-size: 10.5px;
  font-weight: 600;
  padding: 1px 6px;
  border-radius: 6px;
  background: var(--glass-subtle);
  border: 1px solid var(--glass-border-subtle);
  color: var(--text-tertiary);
  flex-shrink: 0;
}

.key-row__preview {
  font-size: 12px;
  color: var(--text-secondary);
  overflow: hidden;
  text-overflow: ellipsis;
  white-space: nowrap;
}

.key-row__preview--empty {
  color: var(--text-tertiary);
  opacity: 0.8;
}

.key-row__state {
  display: inline-flex;
  align-items: center;
  justify-content: center;
  width: 16px;
  flex-shrink: 0;
}

.state-dot {
  width: 8px;
  height: 8px;
  border-radius: 50%;
  background: transparent;
  transition: background 180ms ease, box-shadow 180ms ease;
}

.state-dot--on {
  background: var(--emerald-dot);
  box-shadow: 0 0 0 3px var(--emerald-soft);
}

.state-dot--paused {
  background: var(--amber-dot);
  box-shadow: 0 0 0 3px var(--amber-soft);
}

.key-panel__empty {
  padding: 36px 16px;
  text-align: center;
  display: flex;
  flex-direction: column;
  align-items: center;
  gap: 8px;
}

.key-panel__empty-title {
  margin: 0;
  font-size: 14px;
  font-weight: 600;
  color: var(--text-primary);
}

.key-panel__empty-desc {
  margin: 0 0 6px;
  font-size: 12.5px;
  color: var(--text-tertiary);
}
</style>
