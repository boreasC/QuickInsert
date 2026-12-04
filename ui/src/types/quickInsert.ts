/**
 * 与 C# 后端 QuickInsert.Models.AppConfig / KeyCatalog 100% 字段对齐的前端模型定义
 */

export type InsertModeName = 'ClipboardPaste' | 'UnicodeTyping'

export type ToggleHotkeyName =
  | 'F6'
  | 'F7'
  | 'F8'
  | 'F9'
  | 'F10'
  | 'F11'
  | 'F12'
  | 'ScrollLock'
  | 'Pause'

export interface KeyDefinition {
  keyId: string
  displayName: string
  primaryVkCode: number
  numPadVkCode: number
  isDigit: boolean
  sortOrder: number
}

export interface ToggleHotkeyOption {
  name: ToggleHotkeyName
  displayText: string
  vkCode: number
}

export interface KeyMapping {
  key: string
  label: string
  content: string
  enabled: boolean
}

export interface PresetGroup {
  id: string
  name: string
  mappings: KeyMapping[]
}

export interface AppConfig {
  version: number
  toggleHotkey: ToggleHotkeyName
  insertMode: InsertModeName
  clipboardRestoreDelayMs: number
  clickBeforeInsert: boolean
  clickFocusDelayMs: number
  mapNumPadDigits: boolean
  showFloatingIndicator: boolean
  minimizeToTrayOnClose: boolean
  launchAtStartup: boolean
  floatX: number | null
  floatY: number | null
  activePresetId: string
  presets: PresetGroup[]
}

export type KeyFilterMode = 'all' | 'configured' | 'digits' | 'letters'
export type GlassThemeMode = 'light' | 'dark'

export const CURRENT_SCHEMA_VERSION = 1
export const DEFAULT_TOGGLE_HOTKEY: ToggleHotkeyName = 'F8'
export const DEFAULT_CLIPBOARD_RESTORE_DELAY_MS = 150
export const DEFAULT_CLICK_FOCUS_DELAY_MS = 50
export const MIN_RESTORE_DELAY_MS = 30
export const MAX_RESTORE_DELAY_MS = 2000

export const INSERT_MODE_OPTIONS: ReadonlyArray<{
  value: InsertModeName
  label: string
  hint: string
}> = [
  {
    value: 'ClipboardPaste',
    label: '剪贴板保护粘贴（推荐）',
    hint: '备份原剪贴板 → 写入文本 → Ctrl+V → 延迟自动恢复，兼容性最佳',
  },
  {
    value: 'UnicodeTyping',
    label: 'Unicode 直接键入',
    hint: '通过 SendInput 直接输入字符，不触碰系统剪贴板',
  },
]

export const TOGGLE_HOTKEY_OPTIONS: ReadonlyArray<ToggleHotkeyOption> = [
  { name: 'F6', displayText: 'F6', vkCode: 0x75 },
  { name: 'F7', displayText: 'F7', vkCode: 0x76 },
  { name: 'F8', displayText: 'F8（默认）', vkCode: 0x77 },
  { name: 'F9', displayText: 'F9', vkCode: 0x78 },
  { name: 'F10', displayText: 'F10', vkCode: 0x79 },
  { name: 'F11', displayText: 'F11', vkCode: 0x7a },
  { name: 'F12', displayText: 'F12', vkCode: 0x7b },
  { name: 'ScrollLock', displayText: 'ScrollLock', vkCode: 0x91 },
  { name: 'Pause', displayText: 'Pause', vkCode: 0x13 },
]

function buildKeyCatalog(): KeyDefinition[] {
  const list: KeyDefinition[] = []
  let order = 0

  for (let d = 1; d <= 9; d++) {
    const id = String(d)
    list.push({
      keyId: id,
      displayName: id,
      primaryVkCode: 0x30 + d,
      numPadVkCode: 0x60 + d,
      isDigit: true,
      sortOrder: order++,
    })
  }

  list.push({
    keyId: '0',
    displayName: '0',
    primaryVkCode: 0x30,
    numPadVkCode: 0x60,
    isDigit: true,
    sortOrder: order++,
  })

  for (let code = 65; code <= 90; code++) {
    const id = String.fromCharCode(code)
    list.push({
      keyId: id,
      displayName: id,
      primaryVkCode: code,
      numPadVkCode: 0,
      isDigit: false,
      sortOrder: order++,
    })
  }

  return list
}

export const ALL_KEYS: ReadonlyArray<KeyDefinition> = buildKeyCatalog()

const KEY_BY_ID = new Map<string, KeyDefinition>(
  ALL_KEYS.map((item) => [item.keyId.toUpperCase(), item]),
)

const HOTKEY_SET = new Set<string>(TOGGLE_HOTKEY_OPTIONS.map((item) => item.name.toUpperCase()))
const HOTKEY_CANONICAL = new Map<string, ToggleHotkeyName>(
  TOGGLE_HOTKEY_OPTIONS.map((item) => [item.name.toUpperCase(), item.name]),
)

export function generateId(): string {
  if (typeof crypto !== 'undefined' && typeof crypto.randomUUID === 'function') {
    return crypto.randomUUID().replace(/-/g, '')
  }
  return `${Date.now().toString(16)}${Math.random().toString(16).slice(2, 14)}`
}

export function normalizeKeyId(keyId: string | null | undefined): string | null {
  if (!keyId) return null
  const def = KEY_BY_ID.get(keyId.trim().toUpperCase())
  return def ? def.keyId : null
}

export function getKeyDefinition(keyId: string | null | undefined): KeyDefinition | null {
  if (!keyId) return null
  return KEY_BY_ID.get(keyId.trim().toUpperCase()) ?? null
}

export function normalizeToggleHotkeyName(hotkey: string | null | undefined): ToggleHotkeyName {
  if (hotkey) {
    const upper = hotkey.trim().toUpperCase()
    if (HOTKEY_SET.has(upper)) {
      return HOTKEY_CANONICAL.get(upper) ?? DEFAULT_TOGGLE_HOTKEY
    }
  }
  return DEFAULT_TOGGLE_HOTKEY
}

export function normalizeInsertMode(mode: string | null | undefined): InsertModeName {
  if (mode && mode.trim().toLowerCase() === 'unicodetyping') {
    return 'UnicodeTyping'
  }
  return 'ClipboardPaste'
}

export function sortMappings(mappings: KeyMapping[]): KeyMapping[] {
  return [...mappings].sort((a, b) => {
    const oa = getKeyDefinition(a.key)?.sortOrder ?? Number.MAX_SAFE_INTEGER
    const ob = getKeyDefinition(b.key)?.sortOrder ?? Number.MAX_SAFE_INTEGER
    return oa - ob
  })
}

export function normalizePreset(raw: Partial<PresetGroup> | null | undefined): PresetGroup {
  const id = typeof raw?.id === 'string' && raw.id.trim() ? raw.id.trim() : generateId()
  const name = typeof raw?.name === 'string' && raw.name.trim() ? raw.name.trim() : '未命名预设'
  const seen = new Set<string>()
  const clean: KeyMapping[] = []

  if (Array.isArray(raw?.mappings)) {
    for (const item of raw.mappings) {
      if (!item || typeof item !== 'object') continue
      const normalizedKey = normalizeKeyId(item.key)
      if (!normalizedKey || seen.has(normalizedKey)) continue
      const label = typeof item.label === 'string' ? item.label : ''
      const content = typeof item.content === 'string' ? item.content : ''
      if (!label && !content) continue
      seen.add(normalizedKey)
      clean.push({
        key: normalizedKey,
        label,
        content,
        enabled: typeof item.enabled === 'boolean' ? item.enabled : true,
      })
    }
  }

  return {
    id,
    name,
    mappings: sortMappings(clean),
  }
}

export function createDefaultConfig(): AppConfig {
  const defaultPreset: PresetGroup = {
    id: 'default',
    name: '默认预设',
    mappings: [],
  }
  return {
    version: CURRENT_SCHEMA_VERSION,
    toggleHotkey: DEFAULT_TOGGLE_HOTKEY,
    insertMode: 'ClipboardPaste',
    clipboardRestoreDelayMs: DEFAULT_CLIPBOARD_RESTORE_DELAY_MS,
    clickBeforeInsert: false,
    clickFocusDelayMs: DEFAULT_CLICK_FOCUS_DELAY_MS,
    mapNumPadDigits: true,
    showFloatingIndicator: true,
    minimizeToTrayOnClose: true,
    launchAtStartup: false,
    floatX: null,
    floatY: null,
    activePresetId: defaultPreset.id,
    presets: [defaultPreset],
  }
}

export function normalizeAppConfig(raw: Partial<AppConfig> | null | undefined): AppConfig {
  const base = createDefaultConfig()
  if (!raw || typeof raw !== 'object') {
    return base
  }

  const version = typeof raw.version === 'number' && raw.version > 0 ? raw.version : CURRENT_SCHEMA_VERSION
  const toggleHotkey = normalizeToggleHotkeyName(raw.toggleHotkey)
  const insertMode = normalizeInsertMode(raw.insertMode)

  const restoreDelay =
    typeof raw.clipboardRestoreDelayMs === 'number' &&
    raw.clipboardRestoreDelayMs >= 30 &&
    raw.clipboardRestoreDelayMs <= 3000
      ? Math.round(raw.clipboardRestoreDelayMs)
      : DEFAULT_CLIPBOARD_RESTORE_DELAY_MS

  const clickFocusDelay =
    typeof raw.clickFocusDelayMs === 'number' &&
    raw.clickFocusDelayMs >= 10 &&
    raw.clickFocusDelayMs <= 1000
      ? Math.round(raw.clickFocusDelayMs)
      : DEFAULT_CLICK_FOCUS_DELAY_MS

  const seenIds = new Set<string>()
  const validPresets: PresetGroup[] = []

  if (Array.isArray(raw.presets)) {
    for (const p of raw.presets) {
      if (!p || typeof p !== 'object') continue
      const normalized = normalizePreset(p)
      if (seenIds.has(normalized.id.toLowerCase())) {
        normalized.id = generateId()
      }
      seenIds.add(normalized.id.toLowerCase())
      validPresets.push(normalized)
    }
  }

  if (validPresets.length === 0) {
    validPresets.push({
      id: 'default',
      name: '默认预设',
      mappings: [],
    })
  }

  let activePresetId = validPresets[0].id
  if (typeof raw.activePresetId === 'string') {
    const found = validPresets.find(
      (item) => item.id.toLowerCase() === raw.activePresetId?.toLowerCase(),
    )
    if (found) {
      activePresetId = found.id
    }
  }

  return {
    version,
    toggleHotkey,
    insertMode,
    clipboardRestoreDelayMs: restoreDelay,
    clickBeforeInsert: typeof raw.clickBeforeInsert === 'boolean' ? raw.clickBeforeInsert : false,
    clickFocusDelayMs: clickFocusDelay,
    mapNumPadDigits: typeof raw.mapNumPadDigits === 'boolean' ? raw.mapNumPadDigits : true,
    showFloatingIndicator:
      typeof raw.showFloatingIndicator === 'boolean' ? raw.showFloatingIndicator : true,
    minimizeToTrayOnClose:
      typeof raw.minimizeToTrayOnClose === 'boolean' ? raw.minimizeToTrayOnClose : true,
    launchAtStartup: typeof raw.launchAtStartup === 'boolean' ? raw.launchAtStartup : false,
    floatX: typeof raw.floatX === 'number' && Number.isFinite(raw.floatX) ? Math.round(raw.floatX) : null,
    floatY: typeof raw.floatY === 'number' && Number.isFinite(raw.floatY) ? Math.round(raw.floatY) : null,
    activePresetId,
    presets: validPresets,
  }
}

export function createDemoPreset(existingPresets: ReadonlyArray<PresetGroup>): PresetGroup {
  const usedNames = new Set(
    existingPresets.map((p) => p.name.trim().toLowerCase()).filter(Boolean),
  )

  const baseName = '演示预设'
  let finalName = baseName
  let suffix = 2
  while (usedNames.has(finalName.toLowerCase())) {
    finalName = `${baseName} (${suffix})`
    suffix++
  }

  return normalizePreset({
    id: generateId(),
    name: finalName,
    mappings: [
      {
        key: '1',
        label: '客服问候（多行中文）',
        content:
          '您好！感谢您的咨询，请问有什么可以帮到您？\n这边已收到您的消息，正在为您优先核实处理。',
        enabled: true,
      },
      {
        key: '2',
        label: '收到确认（带 Emoji）',
        content: '收到啦 ✅ 马上为您安排处理，请稍候片刻 🚀',
        enabled: true,
      },
      {
        key: '3',
        label: '花样分割签名',
        content:
          '✦━━━━━━━━━━━━━━✦\n  ★ 𝑄𝑢𝑖𝑐𝑘𝐼𝑛𝑠𝑒𝑟𝑡 · 效率快录 ★\n✦━━━━━━━━━━━━━━✦',
        enabled: true,
      },
      {
        key: '4',
        label: '会议纪要模板',
        content: '【会议同步】\n1. 当前进展：\n2. 风险与阻塞：\n3. 下一步计划：',
        enabled: true,
      },
      {
        key: 'A',
        label: '感谢结束语',
        content: '非常感谢您的耐心等待与支持，祝您生活愉快！🌟',
        enabled: true,
      },
      {
        key: 'Q',
        label: '稍后回复提示',
        content: '不好意思，目前正在处理紧急事项，预计 10 分钟后第一时间回复您 🙏',
        enabled: true,
      },
    ],
  })
}

export function createBrowserPreviewSeedConfig(): AppConfig {
  const base = createDefaultConfig()
  base.presets = [
    normalizePreset({
      id: 'default',
      name: '默认预设',
      mappings: [
        {
          key: '1',
          label: '客服问候（多行中文）',
          content:
            '您好！感谢您的咨询，请问有什么可以帮到您？\n这边已收到您的消息，正在为您优先核实处理。',
          enabled: true,
        },
        {
          key: '2',
          label: '收到确认（带 Emoji）',
          content: '收到啦 ✅ 马上为您安排处理，请稍候片刻 🚀',
          enabled: true,
        },
        {
          key: '3',
          label: '花样分割签名',
          content:
            '✦━━━━━━━━━━━━━━✦\n  ★ 𝑄𝑢𝑖𝑐𝑘𝐼𝑛𝑠𝑒𝑟𝑡 · 效率快录 ★\n✦━━━━━━━━━━━━━━✦',
          enabled: true,
        },
        {
          key: 'A',
          label: '感谢结束语',
          content: '非常感谢您的耐心等待与支持，祝您生活愉快！🌟',
          enabled: true,
        },
        {
          key: 'Q',
          label: '稍后回复（暂停演示）',
          content: '不好意思，目前正在会议中，稍后第一时间回复您 🙏',
          enabled: false,
        },
      ],
    }),
    normalizePreset({
      id: 'work-notes',
      name: '会议与办公',
      mappings: [
        {
          key: '1',
          label: '会议纪要模板',
          content: '【会议同步】\n1. 当前进展：\n2. 风险与阻塞：\n3. 下一步计划：',
          enabled: true,
        },
        {
          key: '2',
          label: '日报摘要',
          content: '【今日进展】\n- 已完成：\n- 进行中：\n- 明日计划：',
          enabled: true,
        },
      ],
    }),
  ]
  base.activePresetId = 'default'
  return base
}

export function findMapping(preset: PresetGroup, keyId: string): KeyMapping | undefined {
  const normalized = normalizeKeyId(keyId)
  if (!normalized) return undefined
  return preset.mappings.find((m) => m.key.toUpperCase() === normalized)
}

export function countConfigured(preset: PresetGroup): number {
  return preset.mappings.filter((m) => m.content.length > 0).length
}

export function countActive(preset: PresetGroup): number {
  return preset.mappings.filter((m) => m.enabled && m.content.length > 0).length
}

export function getKeySubtitle(def: KeyDefinition, mapNumPadDigits: boolean): string {
  if (def.isDigit) {
    return mapNumPadDigits
      ? `主键盘数字 ${def.keyId} · 已同步小键盘 NumPad ${def.keyId}`
      : `仅主键盘数字 ${def.keyId}（未开启小键盘同步）`
  }
  return `主键盘字母 ${def.keyId}（不区分大小写，无修饰键单按触发）`
}
