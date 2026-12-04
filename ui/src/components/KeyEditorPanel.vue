<script setup lang="ts">
import { computed } from 'vue'
import type { KeyDefinition } from '../types/quickInsert'
import Icon from './Icon.vue'

const props = defineProps<{
  keyDef: KeyDefinition
  label: string
  content: string
  enabled: boolean
}>()

const emit = defineEmits<{
  'update:label': [value: string]
  'update:content': [value: string]
  'update:enabled': [value: boolean]
  clearCurrent: []
  editorFocusChange: [focused: boolean]
}>()

const charCount = computed(() => Array.from(props.content).length)

const lineCount = computed(() => {
  if (!props.content) return 0
  return props.content.split(/\r\n|\r|\n/).length
})

const hasAnything = computed(() => props.label.length > 0 || props.content.length > 0)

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
  <section class="editor-panel glass-island" aria-label="按键编辑">
    <!-- 头部：大号键帽 + 按键名 + 极简启用开关 -->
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
        <h1 class="editor-title">按键 {{ keyDef.displayName }}</h1>
      </div>

      <button
        type="button"
        class="enable-toggle"
        :aria-pressed="enabled"
        @click="onToggleEnabled"
      >
        <span class="enable-toggle__text">启用</span>
        <span class="ios-switch" :class="{ 'ios-switch--on': enabled }" aria-hidden="true">
          <span class="ios-switch__thumb" />
        </span>
      </button>
    </div>

    <!-- 表单主体 -->
    <div class="editor-form">
      <div class="field-group">
        <label class="field-label" for="qi-key-label-input">备注</label>
        <input
          id="qi-key-label-input"
          type="text"
          class="glass-input"
          :value="label"
          maxlength="80"
          placeholder="备注名称（选填）"
          @input="onLabelInput"
          @focus="emit('editorFocusChange', true)"
          @blur="emit('editorFocusChange', false)"
        />
      </div>

      <div class="field-group field-group--grow">
        <label class="field-label" for="qi-key-content-textarea">映射内容</label>
        <textarea
          id="qi-key-content-textarea"
          class="glass-textarea"
          :value="content"
          spellcheck="false"
          placeholder="输入映射文本..."
          @input="onContentInput"
          @focus="emit('editorFocusChange', true)"
          @blur="emit('editorFocusChange', false)"
        />
      </div>
    </div>

    <!-- 底部紧凑统计 + 清空 -->
    <footer class="editor-footer">
      <div class="editor-stats tabular-nums">
        <span class="stat-chip">{{ charCount }} 字</span>
        <span class="stat-chip">{{ lineCount }} 行</span>
      </div>

      <button
        type="button"
        class="glass-btn glass-btn--danger"
        :disabled="!hasAnything"
        @click="emit('clearCurrent')"
      >
        <Icon name="eraser" :size="14" />
        <span>清空</span>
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
}

.editor-header__identity {
  display: flex;
  align-items: center;
  gap: 14px;
  min-width: 0;
}

.keycap-hero {
  position: relative;
  width: 50px;
  height: 50px;
  border-radius: 15px;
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
  font-size: 22px;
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

.editor-title {
  margin: 0;
  font-size: 20px;
  font-weight: 700;
  line-height: 1.2;
  letter-spacing: -0.02em;
  color: var(--text-primary);
}

.enable-toggle {
  display: inline-flex;
  align-items: center;
  gap: 9px;
  height: 38px;
  padding: 0 7px 0 13px;
  border-radius: var(--radius-pill);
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
  font-size: 13px;
  font-weight: 600;
  color: var(--text-secondary);
}

.glass-input {
  width: 100%;
  height: 40px;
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
  min-height: 140px;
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

.editor-footer {
  display: flex;
  align-items: center;
  justify-content: space-between;
  gap: 12px;
  padding-top: 10px;
  border-top: 1px solid var(--glass-border-subtle);
  flex-shrink: 0;
}

.editor-stats {
  display: flex;
  align-items: center;
  gap: 6px;
}

.stat-chip {
  display: inline-flex;
  align-items: center;
  height: 25px;
  padding: 0 9px;
  border-radius: var(--radius-pill);
  background: var(--glass-subtle);
  border: 1px solid var(--glass-border-subtle);
  font-size: 12px;
  font-weight: 550;
  color: var(--text-secondary);
}
</style>
