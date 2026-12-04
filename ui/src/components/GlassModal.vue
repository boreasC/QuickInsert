<script setup lang="ts">
import { nextTick, ref, watch } from 'vue'
import Icon from './Icon.vue'

export interface ModalConfig {
  mode: 'input' | 'confirm'
  title: string
  description: string
  confirmLabel: string
  danger?: boolean
  initialValue?: string
  placeholder?: string
}

const props = defineProps<{
  open: boolean
  modal: ModalConfig | null
}>()

const emit = defineEmits<{
  close: []
  confirm: [value: string]
}>()

const inputValue = ref('')
const errorMessage = ref('')
const inputRef = ref<HTMLInputElement | null>(null)

watch(
  () => [props.open, props.modal] as const,
  async ([isOpen, config]) => {
    if (isOpen && config) {
      inputValue.value = config.initialValue ?? ''
      errorMessage.value = ''
      if (config.mode === 'input') {
        await nextTick()
        inputRef.value?.focus()
        inputRef.value?.select()
      }
    }
  },
)

function submit() {
  if (!props.modal) return
  if (props.modal.mode === 'input') {
    const trimmed = inputValue.value.trim()
    if (!trimmed) {
      errorMessage.value = '名称不能为空'
      inputRef.value?.focus()
      return
    }
    emit('confirm', trimmed)
    return
  }
  emit('confirm', '')
}

function onKeydown(e: KeyboardEvent) {
  if (e.key === 'Escape') {
    e.preventDefault()
    emit('close')
  }
}
</script>

<template>
  <Transition name="modal-fade">
    <div
      v-if="open && modal"
      class="modal-scrim"
      role="dialog"
      aria-modal="true"
      :aria-label="modal.title"
      @click.self="emit('close')"
      @keydown="onKeydown"
    >
      <div class="modal-card glass-island">
        <div class="modal-card__head">
          <h2 class="modal-card__title">{{ modal.title }}</h2>
          <button
            type="button"
            class="modal-card__close"
            aria-label="关闭弹窗"
            @click="emit('close')"
          >
            <Icon name="x" :size="15" />
          </button>
        </div>

        <p class="modal-card__desc">{{ modal.description }}</p>

        <form class="modal-card__form" @submit.prevent="submit">
          <div v-if="modal.mode === 'input'" class="modal-input-wrap">
            <input
              ref="inputRef"
              v-model="inputValue"
              type="text"
              class="modal-input"
              maxlength="40"
              :placeholder="modal.placeholder || '请输入名称…'"
              @input="errorMessage = ''"
            />
            <p v-if="errorMessage" class="modal-error">{{ errorMessage }}</p>
          </div>

          <div class="modal-card__actions">
            <button type="button" class="glass-btn" @click="emit('close')">取消</button>
            <button
              type="submit"
              class="glass-btn"
              :class="modal.danger ? 'glass-btn--danger' : 'glass-btn--primary'"
            >
              {{ modal.confirmLabel }}
            </button>
          </div>
        </form>
      </div>
    </div>
  </Transition>
</template>

<style scoped>
.modal-scrim {
  position: fixed;
  inset: 0;
  z-index: 60;
  background: var(--scrim);
  backdrop-filter: blur(8px);
  -webkit-backdrop-filter: blur(8px);
  display: flex;
  align-items: center;
  justify-content: center;
  padding: 20px;
}

.modal-card {
  width: min(420px, 100%);
  padding: 20px 22px;
  display: flex;
  flex-direction: column;
  gap: 12px;
  background: var(--glass-surface-strong);
}

.modal-card__head {
  display: flex;
  align-items: center;
  justify-content: space-between;
  gap: 10px;
}

.modal-card__title {
  margin: 0;
  font-size: 17px;
  font-weight: 700;
  letter-spacing: -0.015em;
  color: var(--text-primary);
}

.modal-card__close {
  width: 28px;
  height: 28px;
  border-radius: 50%;
  display: inline-flex;
  align-items: center;
  justify-content: center;
  color: var(--text-secondary);
  background: var(--glass-subtle);
  transition: background 140ms ease, color 140ms ease;
}

.modal-card__close:hover {
  background: var(--glass-control-hover);
  color: var(--text-primary);
}

.modal-card__desc {
  margin: 0;
  font-size: 13.5px;
  color: var(--text-secondary);
  line-height: 1.5;
}

.modal-card__form {
  display: flex;
  flex-direction: column;
  gap: 16px;
}

.modal-input-wrap {
  display: flex;
  flex-direction: column;
  gap: 6px;
}

.modal-input {
  width: 100%;
  height: 40px;
  padding: 0 13px;
  border-radius: 12px;
  background: var(--glass-well-focus);
  border: 1px solid var(--glass-border-control);
  color: var(--text-primary);
  font-size: 14px;
}

.modal-input:focus {
  border-color: var(--accent);
  box-shadow: 0 0 0 3px var(--accent-soft);
  outline: none;
}

.modal-error {
  margin: 0;
  font-size: 12.5px;
  color: var(--danger);
}

.modal-card__actions {
  display: flex;
  align-items: center;
  justify-content: flex-end;
  gap: 8px;
}

.modal-fade-enter-active,
.modal-fade-leave-active {
  transition: opacity 180ms var(--ease-fluid);
}

.modal-fade-enter-active .modal-card,
.modal-fade-leave-active .modal-card {
  transition: transform 220ms var(--ease-fluid), opacity 180ms var(--ease-fluid);
}

.modal-fade-enter-from,
.modal-fade-leave-to {
  opacity: 0;
}

.modal-fade-enter-from .modal-card,
.modal-fade-leave-to .modal-card {
  opacity: 0;
  transform: scale(0.95) translateY(6px);
}
</style>
