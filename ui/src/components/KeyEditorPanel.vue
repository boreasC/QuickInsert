<script setup lang="ts">
import { computed } from 'vue'
import { type KeyDefinition, getKeySubtitle } from '../types/quickInsert'
import Icon from './Icon.vue'

const props = defineProps<{
  keyDef: KeyDefinition
  label: string
  content: string
  enabled: boolean
  mapNumPadDigits: boolean
  lastSavedAt: string
}>()

const emit = defineEmits<{
  'update:label': [value: string]
  'update:content': [value: string]
  'update:enabled': [value: boolean]
  clearCurrent: []
  editorFocusChange: [focused: boolean]
}>()

const subtitle = computed(() => getKeySubtitle(props.keyDef, props.mapNumPadDigits))

const charCount = computed(() => Array.from(props.content).length)

const lineCount = computed(() => {
  if (!props.content) return 0
  return props.content.split(/\r\n|\r|\n/).length
})

const hasAnything = computed(() => props.label.length > 0 || props.content.length > 0)

const stateBadgeText = computed(() => {
  if (!props.content) return '未配置内容'
  return props.enabled ? '触发已启用' : '此键已暂停'
})

const stateBadgeKind = computed<'active' | 'paused' | 'empty'>(() => {
  if (!props.content) return 'empty'
  return props.enabled ? 'active' : 'paused'
})

function onLabelInput(e: Event) {
  emit('update:label', (e.target as HTMLInputElement).value)
}

function onContentInput(e: Event) {
  emit('update:content', (e.target as HTMLTextAreaElement).value)
}

function onToggleEnabled() {
  emit('update:enabled', !props.enabled)
}
</script>

<template>
  <section class="editor-panel glass-island" aria-label="按键映射编辑区">
    <!-- 头部：大号光学立体玻璃键帽 + 完整标题副标题 + iOS 弹性开关 -->
    <div class="editor-header">
      <div class="editor-header__identity">
        <div
          class="keycap-hero"
          :class="{ 'keycap-hero--active': enabled && content.length > 0 }"
          aria-hidden="true"
        >
          <span class="keycap-hero__glyph">{{ keyDef.displayName }}</span>
          <span class="keycap-hero__shine" />
        </div>

        <div class="editor-header__titles">
          <div class="editor-header__title-row">
            <h1 class="editor-title">按键 {{ keyDef.displayName }}</h1>
            <span class="editor-badge" :class="`editor-badge--${stateBadgeKind}`">
              <span class="editor-badge__dot" />
              <span>{{ stateBadgeText }}</span>
            </span>
          </div>
          <p class="editor-subtitle">{{ subtitle }}</p>
        </div>
      </div>

      <button
        type="button"
        class="enable-toggle"
        :aria-pressed="enabled"
        @click="onToggleEnabled"
      >
        <span class="enable-toggle__text">启用此键位映射</span>
        <span class="ios-switch" :class="{ 'ios-switch--on': enabled }" aria-hidden="true">
          <span class="ios-switch__thumb" />
        </span>
      </button>
    </div>

    <!-- 表单主体：标签与输入框垂直充裕排布，彻底消除重叠压扁 -->
    <div class="editor-form">
      <div class="field-group">
        <label class="field-label" for="qi-key-label-input">
          <span class="field-label__title">备注名称</span>
          <span class="field-label__hint">选填，便于在左侧列表中快速识别</span>
        </label>
        <input
          id="qi-key-label-input"
          type="text"
          class="glass-input"
          :value="label"
          maxlength="80"
          placeholder="例如：客服问候、会议纪要模板、常用邮箱签名…"
          @input="onLabelInput"
          @focus="emit('editorFocusChange', true)"
          @blur="emit('editorFocusChange', false)"
        />
      </div>

      <div class="field-group field-group--grow">
        <label class="field-label" for="qi-key-content-textarea">
          <span class="field-label__title">映射文本内容</span>
          <span class="field-label__hint">支持中文、多行换行、花样符号与 Emoji，输入即自动保存</span>
        </label>
        <textarea
          id="qi-key-content-textarea"
          class="glass-textarea"
          :value="content"
          spellcheck="false"
          placeholder="在此输入按下该单键时要快速插入的文本内容…&#10;支持多行文本、特殊符号（✦★）与 Emoji（✅🚀）"
          @input="onContentInput"
          @focus="emit('editorFocusChange', true)"
          @blur="emit('editorFocusChange', false)"
        />
      </div>
    </div>

    <!-- 底部状态统计与清空操作 -->
    <footer class="editor-footer">
      <div class="editor-stats tabular-nums">
        <span class="stat-chip">{{ charCount }} 字符</span>
        <span class="stat-chip">{{ lineCount }} 行</span>
        <span v-if="lastSavedAt" class="stat-saved">自动保存于 {{ lastSavedAt }}</span>
      </div>

      <button
        type="button"
        class="glass-btn glass-btn--danger"
        :disabled="!hasAnything"
        @click="emit('clearCurrent')"
      >
        <Icon name="eraser" :size="14" />
        <span>清空当前键位</span>
      </button>
    </footer>
  </section>
</template>

<style scoped>
.editor-panel {
  display: flex;
  flex-direction: column;
  min-height: 0;
  min-width: 0;
  padding: 18px 20px 14px;
  gap: 16px;
  overflow: hidden;
}

.editor-header {
  display: flex;
  align-items: center;
  justify-content: space-between;
  gap: 14px;
  padding-bottom: 14px;
  border-bottom: 1px solid var(--glass-border-subtle);
  flex-shrink: 0;
  flex-wrap: wrap;
}

.editor-header__identity {
  display: flex;
  align-items: center;
  gap: 14px;
  min-width: 0;
  flex: 1;
}

/* 大号光学玻璃键帽 */
.keycap-hero {
  position: relative;
  width: 56px;
  height: 56px;
  border-radius: 16px;
  display: inline-flex;
  align-items: center;
  justify-content: center;
  flex-shrink: 0;
  background: var(--keycap-bg);
  border: 1px solid var(--keycap-border);
  box-shadow: var(--keycap-shadow);
  overflow: hidden;
  transition:
    background 220ms var(--ease-fluid),
    box-shadow 220ms var(--ease-fluid),
    transform 120ms ease-out;
}

.keycap-hero--active {
  background: var(--keycap-active-bg);
  border-color: rgba(255, 255, 255, 0.36);
  box-shadow: var(--keycap-active-shadow);
}

.keycap-hero__glyph {
  position: relative;
  z-index: 1;
  font-size: 24px;
  font-weight: 700;
  letter-spacing: -0.02em;
  color: var(--text-primary);
}

.keycap-hero--active .keycap-hero__glyph {
  color: #ffffff;
}

.keycap-hero__shine {
  position: absolute;
  inset: 0 0 46% 0;
  background: linear-gradient(180deg, rgba(255, 255, 255, 0.38) 0%, rgba(255, 255, 255, 0) 100%);
  pointer-events: none;
}

.editor-header__titles {
  display: flex;
  flex-direction: column;
  gap: 4px;
  min-width: 0;
}

.editor-header__title-row {
  display: flex;
  align-items: center;
  gap: 10px;
  flex-wrap: wrap;
}

.editor-title {
  margin: 0;
  font-size: 20px;
  font-weight: 700;
  line-height: 1.2;
  letter-spacing: -0.02em;
  color: var(--text-primary);
}

.editor-badge {
  display: inline-flex;
  align-items: center;
  gap: 5px;
  height: 24px;
  padding: 0 9px;
  border-radius: var(--radius-pill);
  font-size: 12px;
  font-weight: 600;
  white-space: nowrap;
}

.editor-badge__dot {
  width: 6px;
  height: 6px;
  border-radius: 50%;
}

.editor-badge--active {
  background: var(--emerald-soft);
  color: var(--emerald-text);
}

.editor-badge--active .editor-badge__dot {
  background: var(--emerald-dot);
}

.editor-badge--paused {
  background: var(--amber-soft);
  color: var(--amber-text);
}

.editor-badge--paused .editor-badge__dot {
  background: var(--amber-dot);
}

.editor-badge--empty {
  background: var(--glass-subtle);
  border: 1px solid var(--glass-border-subtle);
  color: var(--text-tertiary);
}

.editor-badge--empty .editor-badge__dot {
  background: var(--text-tertiary);
  opacity: 0.5;
}

.editor-subtitle {
  margin: 0;
  font-size: 13px;
  color: var(--text-secondary);
  line-height: 1.4;
}

/* 启用开关胶囊 */
.enable-toggle {
  display: inline-flex;
  align-items: center;
  gap: 10px;
  height: 40px;
  padding: 0 8px 0 13px;
  border-radius: 14px;
  background: var(--glass-control);
  border: 1px solid var(--glass-border-control);
  box-shadow: var(--glass-shadow-sm), var(--glass-highlight-top);
  white-space: nowrap;
  flex-shrink: 0;
  transition: border-color 160ms ease, background 160ms ease;
}

.enable-toggle:hover {
  background: var(--glass-control-hover);
  border-color: var(--accent-ring);
}

.enable-toggle__text {
  font-size: 13px;
  font-weight: 600;
  color: var(--text-primary);
}

/* 表单区 */
.editor-form {
  flex: 1;
  min-height: 0;
  display: flex;
  flex-direction: column;
  gap: 14px;
}

.field-group {
  display: flex;
  flex-direction: column;
  gap: 7px;
  flex-shrink: 0;
}

.field-group--grow {
  flex: 1;
  min-height: 0;
  flex-shrink: 1;
}

.field-label {
  display: flex;
  align-items: baseline;
  justify-content: space-between;
  gap: 10px;
  flex-wrap: wrap;
}

.field-label__title {
  font-size: 13.5px;
  font-weight: 650;
  color: var(--text-primary);
}

.field-label__hint {
  font-size: 12px;
  color: var(--text-tertiary);
}

.glass-input {
  width: 100%;
  height: 42px;
  padding: 0 14px;
  border-radius: 13px;
  background: var(--glass-well);
  border: 1px solid var(--glass-border-control);
  color: var(--text-primary);
  font-size: 14px;
  transition: background 160ms ease, border-color 160ms ease, box-shadow 160ms ease;
}

.glass-input::placeholder,
.glass-textarea::placeholder {
  color: var(--text-tertiary);
}

.glass-input:focus,
.glass-textarea:focus {
  background: var(--glass-well-focus);
  border-color: var(--accent);
  box-shadow: 0 0 0 3.5px var(--accent-soft);
  outline: none;
}

.glass-textarea {
  flex: 1;
  min-height: 130px;
  width: 100%;
  padding: 13px 15px;
  border-radius: 15px;
  background: var(--glass-well);
  border: 1px solid var(--glass-border-control);
  color: var(--text-primary);
  font-size: 14.5px;
  line-height: 1.65;
  resize: none;
  overflow-y: auto;
  transition: background 160ms ease, border-color 160ms ease, box-shadow 160ms ease;
}

/* 底栏 */
.editor-footer {
  display: flex;
  align-items: center;
  justify-content: space-between;
  gap: 12px;
  padding-top: 10px;
  border-top: 1px solid var(--glass-border-subtle);
  flex-shrink: 0;
  flex-wrap: wrap;
}

.editor-stats {
  display: flex;
  align-items: center;
  gap: 8px;
  flex-wrap: wrap;
}

.stat-chip {
  display: inline-flex;
  align-items: center;
  height: 26px;
  padding: 0 10px;
  border-radius: var(--radius-pill);
  background: var(--glass-subtle);
  border: 1px solid var(--glass-border-subtle);
  font-size: 12px;
  font-weight: 550;
  color: var(--text-secondary);
}

.stat-saved {
  font-size: 12px;
  color: var(--text-tertiary);
}
</style>
