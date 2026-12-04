import {
  type AppConfig,
  type GlassThemeMode,
  type PresetGroup,
  createBrowserPreviewSeedConfig,
  createDemoPreset,
  normalizeAppConfig,
} from '../types/quickInsert'

export type RuntimeEnvironment = 'webview2' | 'browser-mock'

export interface HostInitialState {
  config: AppConfig
  fastInsertEnabled: boolean
  isEditingPaused: boolean
  configFilePath: string
  runtime: RuntimeEnvironment
}

export interface HostStateEvent {
  fastInsertEnabled?: boolean
  isEditingPaused?: boolean
  config?: AppConfig
  notice?: string
}

interface WebView2Bridge {
  postMessage: (message: unknown) => void
  addEventListener: (type: 'message', listener: (event: MessageEvent) => void) => void
  removeEventListener: (type: 'message', listener: (event: MessageEvent) => void) => void
}

interface HostResponseMessage {
  id?: string
  ok?: boolean
  data?: unknown
  error?: string
  event?: string
  payload?: unknown
}

declare global {
  interface Window {
    chrome?: {
      webview?: WebView2Bridge
    }
  }
}

const STORAGE_CONFIG_KEY = 'quickinsert.liquidglass.config.v1'
const STORAGE_ENABLED_KEY = 'quickinsert.liquidglass.enabled.v1'
const MOCK_CONFIG_PATH = '%LocalAppData%\\QuickInsert\\quickinsert.config.json'

type StateListener = (evt: HostStateEvent) => void

class NativeBridge {
  private readonly webview: WebView2Bridge | null
  private readonly listeners = new Set<StateListener>()
  private readonly pending = new Map<
    string,
    {
      resolve: (value: unknown) => void
      reject: (reason: Error) => void
      timer: number
    }
  >()
  private reqSeq = 0

  constructor() {
    this.webview = typeof window !== 'undefined' ? window.chrome?.webview ?? null : null
    if (this.webview) {
      this.webview.addEventListener('message', this.handleWebViewMessage)
    }
  }

  public get runtime(): RuntimeEnvironment {
    return this.webview ? 'webview2' : 'browser-mock'
  }

  public subscribe(listener: StateListener): () => void {
    this.listeners.add(listener)
    return () => {
      this.listeners.delete(listener)
    }
  }

  private emit(evt: HostStateEvent): void {
    for (const fn of this.listeners) {
      fn(evt)
    }
  }

  private handleWebViewMessage = (event: MessageEvent): void => {
    const raw = event.data
    let msg: HostResponseMessage | null = null
    if (typeof raw === 'string') {
      try {
        msg = JSON.parse(raw) as HostResponseMessage
      } catch {
        return
      }
    } else if (raw && typeof raw === 'object') {
      msg = raw as HostResponseMessage
    }

    if (!msg) return

    if (msg.id && this.pending.has(msg.id)) {
      const entry = this.pending.get(msg.id)!
      this.pending.delete(msg.id)
      window.clearTimeout(entry.timer)
      if (msg.ok === false) {
        entry.reject(new Error(msg.error || '宿主操作失败'))
      } else {
        entry.resolve(msg.data)
      }
      return
    }

    if (msg.event === 'state:changed' && msg.payload && typeof msg.payload === 'object') {
      const payload = msg.payload as HostStateEvent
      this.emit({
        fastInsertEnabled: payload.fastInsertEnabled,
        isEditingPaused: payload.isEditingPaused,
        config: payload.config ? normalizeAppConfig(payload.config) : undefined,
        notice: payload.notice,
      })
    }
  }

  private invokeHost<T>(type: string, payload?: unknown): Promise<T> {
    if (!this.webview) {
      return Promise.reject(new Error('当前未运行在 WebView2 宿环境中'))
    }
    const id = `qi_${Date.now()}_${++this.reqSeq}`
    return new Promise<T>((resolve, reject) => {
      const timer = window.setTimeout(() => {
        if (this.pending.has(id)) {
          this.pending.delete(id)
          reject(new Error(`宿主请求超时 (${type})`))
        }
      }, 15000)

      this.pending.set(id, {
        resolve: resolve as (value: unknown) => void,
        reject,
        timer,
      })

      this.webview!.postMessage({ id, type, payload })
    })
  }

  private readMockConfig(): AppConfig {
    try {
      const raw = window.localStorage.getItem(STORAGE_CONFIG_KEY)
      if (raw) {
        const parsed = JSON.parse(raw) as Partial<AppConfig>
        return normalizeAppConfig(parsed)
      }
    } catch {
      // 忽略损坏缓存，回退种子配置
    }
    const seeded = createBrowserPreviewSeedConfig()
    this.writeMockConfig(seeded)
    return seeded
  }

  private writeMockConfig(config: AppConfig): AppConfig {
    const normalized = normalizeAppConfig(config)
    try {
      window.localStorage.setItem(STORAGE_CONFIG_KEY, JSON.stringify(normalized, null, 2))
    } catch {
      // 忽略隐私模式配额限制
    }
    return normalized
  }

  public async getInitialState(): Promise<HostInitialState> {
    if (this.webview) {
      const res = await this.invokeHost<Partial<HostInitialState>>('app:init')
      return {
        config: normalizeAppConfig(res.config),
        fastInsertEnabled: Boolean(res.fastInsertEnabled),
        isEditingPaused: Boolean(res.isEditingPaused),
        configFilePath: res.configFilePath || MOCK_CONFIG_PATH,
        runtime: 'webview2',
      }
    }

    const config = this.readMockConfig()
    const savedEnabled = window.localStorage.getItem(STORAGE_ENABLED_KEY)
    const fastInsertEnabled = savedEnabled === null ? true : savedEnabled === 'true'
    return {
      config,
      fastInsertEnabled,
      isEditingPaused: false,
      configFilePath: MOCK_CONFIG_PATH,
      runtime: 'browser-mock',
    }
  }

  public async notifyReady(theme: GlassThemeMode): Promise<void> {
    if (!this.webview) {
      return
    }
    await this.invokeHost('ready', { theme })
  }

  public async setTheme(theme: GlassThemeMode): Promise<void> {
    if (!this.webview) {
      return
    }
    await this.invokeHost('setTheme', { theme })
  }

  public async saveConfig(config: AppConfig): Promise<AppConfig> {
    const normalized = normalizeAppConfig(config)
    if (this.webview) {
      const res = await this.invokeHost<{ config?: AppConfig }>('config:save', {
        config: normalized,
      })
      return res?.config ? normalizeAppConfig(res.config) : normalized
    }
    return this.writeMockConfig(normalized)
  }

  public async setFastInsertEnabled(enabled: boolean): Promise<boolean> {
    if (this.webview) {
      const res = await this.invokeHost<{ fastInsertEnabled: boolean }>('hook:setEnabled', {
        enabled,
      })
      return Boolean(res?.fastInsertEnabled ?? enabled)
    }
    try {
      window.localStorage.setItem(STORAGE_ENABLED_KEY, String(enabled))
    } catch {
      // ignore
    }
    return enabled
  }

  public async loadDemoPreset(currentConfig: AppConfig): Promise<{
    config: AppConfig
    demoPreset: PresetGroup
  }> {
    if (this.webview) {
      const res = await this.invokeHost<{ config: AppConfig; demoPreset: PresetGroup }>(
        'config:loadDemo',
      )
      const normalized = normalizeAppConfig(res.config)
      const created =
        normalized.presets.find((p) => p.id === res.demoPreset?.id) ??
        normalized.presets[normalized.presets.length - 1]
      return { config: normalized, demoPreset: created }
    }

    const demoPreset = createDemoPreset(currentConfig.presets)
    const nextConfig = this.writeMockConfig({
      ...currentConfig,
      presets: [...currentConfig.presets, demoPreset],
      activePresetId: demoPreset.id,
    })
    return { config: nextConfig, demoPreset }
  }

  public async setLaunchAtStartup(enabled: boolean, currentConfig: AppConfig): Promise<AppConfig> {
    const nextConfig = normalizeAppConfig({ ...currentConfig, launchAtStartup: enabled })
    if (this.webview) {
      const res = await this.invokeHost<{ config?: AppConfig; launchAtStartup?: boolean }>(
        'startup:setEnabled',
        { enabled },
      )
      if (res?.config) {
        return normalizeAppConfig(res.config)
      }
      return normalizeAppConfig({
        ...nextConfig,
        launchAtStartup:
          typeof res?.launchAtStartup === 'boolean' ? res.launchAtStartup : enabled,
      })
    }
    return this.writeMockConfig(nextConfig)
  }

  public async saveFloatPosition(x: number, y: number, currentConfig: AppConfig): Promise<void> {
    const roundedX = Math.round(x)
    const roundedY = Math.round(y)
    if (this.webview) {
      await this.invokeHost('float:savePosition', { x: roundedX, y: roundedY })
      return
    }
    this.writeMockConfig({
      ...currentConfig,
      floatX: roundedX,
      floatY: roundedY,
    })
  }

  public async exportConfig(config: AppConfig): Promise<{ cancelled?: boolean; fileName: string; message: string }> {
    const normalized = normalizeAppConfig(config)
    if (this.webview) {
      const res = await this.invokeHost<{ cancelled?: boolean; fileName?: string; message?: string }>(
        'config:export',
        {
          config: normalized,
        },
      )
      return {
        cancelled: Boolean(res?.cancelled),
        fileName: res?.fileName || 'quickinsert.config.json',
        message: res?.message || '配置已成功导出',
      }
    }

    const json = JSON.stringify(normalized, null, 2)
    const blob = new Blob([json], { type: 'application/json;charset=utf-8' })
    const url = URL.createObjectURL(blob)
    const link = document.createElement('a')
    link.href = url
    link.download = 'quickinsert.config.json'
    document.body.appendChild(link)
    link.click()
    document.body.removeChild(link)
    window.setTimeout(() => URL.revokeObjectURL(url), 1000)

    return {
      fileName: 'quickinsert.config.json',
      message: '已导出配置文件 quickinsert.config.json',
    }
  }

  public async importConfigFromHost(): Promise<AppConfig | null> {
    if (!this.webview) {
      return null
    }
    const res = await this.invokeHost<{ cancelled?: boolean; config?: AppConfig }>('config:import')
    if (res?.cancelled || !res?.config) {
      return null
    }
    return normalizeAppConfig(res.config)
  }

  public async importConfigJsonText(
    jsonText: string,
    preserveLaunchAtStartup: boolean,
  ): Promise<AppConfig> {
    let parsed: unknown
    try {
      parsed = JSON.parse(jsonText)
    } catch {
      throw new Error('JSON 格式无效，请确认选择的是 QuickInsert 配置文件')
    }

    if (!parsed || typeof parsed !== 'object' || Array.isArray(parsed)) {
      throw new Error('配置文件结构无效')
    }

    const normalized = normalizeAppConfig(parsed as Partial<AppConfig>)
    // 与 C# MainForm 一致：保留当前本机开机自启状态，避免导入他人配置误改注册表
    normalized.launchAtStartup = preserveLaunchAtStartup
    return this.saveConfig(normalized)
  }

  public async openConfigFolder(): Promise<string> {
    if (this.webview) {
      const res = await this.invokeHost<{ message?: string }>('config:openFolder')
      return res?.message || '已在资源管理器中打开配置目录'
    }
    return `预览模式：配置持久化在浏览器 localStorage（桌面版路径：${MOCK_CONFIG_PATH}）`
  }
}

export const nativeBridge = new NativeBridge()
