# QuickInsert

面向 **Windows 10 / Windows 11** 的绿色免安装单文件单键快速录入工具 —— **iOS 27 液态玻璃（Liquid Glass）视觉界面 + C# (.NET Framework 4.8) WebView2 原生桌面宿主**。

所有前端页面（`vite-plugin-singlefile`）与 WebView2 运行桥接组件（`Core` / `WinForms` / `x64 & x86 WebView2Loader.dll`）均内嵌打包于单一 `dist\QuickInsert.exe` 中，拷贝至任意目录双击即可独立运行，无需随身携带任何外置 `.dll`。

用户可自由为 `1–9`、`0` 与 `A–Z` 全部 **36 个按键** 配置常用文本（支持中文、多行换行、花样字体/特殊符号与 Emoji）。通过全局总开关一键启停**单键快录模式**，开启后在任意聊天窗口、文档、浏览器或客服系统中直接按对应单键，即可瞬间将预设文本录入到当前输入位置。

---

## 核心特性

### 1. iOS 27 液态玻璃界面与自适应高 DPI 排版
- **清透浅色 / 深邃暗夜双液态玻璃主题**：一键切换，Windows 原生标题栏（`DWMWA_USE_IMMERSIVE_DARK_MODE`）与桌面迷你液态浮标同步响应明暗主题，零割裂感。
- **现代 Flexbox / Grid 全弹性排版**：适配高分屏缩放与 `900×620` ~ `1600×1000+` 窗口尺寸，杜绝高 DPI 文字截断、按钮压扁与输入框重叠。
- **三区域浮岛架构**：顶部流光总开关与预设栏、中间 36 键分段搜索导航 + 大号立体玻璃键帽编辑区、底部紧凑设置 Dock。

### 2. 纯净单键快录模式 + 多重防误触保护
- **三处一键启停**：全局总开关热键（默认 `F8`，支持 `F6`–`F12`、`ScrollLock`、`Pause`）、界面顶部流光大开关、系统托盘右键菜单。
- **修饰键与注入保护**：按住 `Ctrl` / `Alt` / `Win` 时绝不拦截；自动忽略 `LLKHF_INJECTED` 注入按键；`KeyUp` 成对消费与长按 Repeat 防抖。
- **编辑态自动暂停**：当焦点位于 QuickInsert 主窗口（包括 WebView2 编辑框）内打字时，`WH_KEYBOARD_LL` 钩子自动暂停拦截，绝不吞掉编辑输入，桌面迷你浮标同步显示「快录暂停(编辑中)」。
- **双模式文本插入引擎**：
  - **剪贴板保护粘贴（默认推荐）**：独立 STA 线程执行，备份原剪贴板 → 写入目标文本 → `SendInput` 粘贴 → 延迟（可调 `30–2000ms`）自动恢复原剪贴板。
  - **Unicode 直接键入（备选）**：通过 `SendInput` + `KEYEVENTF_UNICODE` 逐字符键入，不触碰剪贴板。
  - **触发前点击鼠标聚焦（可选）**：触发前先在鼠标指针当前位置模拟左键点击，确保焦点落入目标输入框。

### 3. 绿色单文件与原生桌面协同
- **真正单一 `.exe`**：`dist\` 目录仅有 `QuickInsert.exe` 一个文件；首次启动自动按内容 SHA256 哈希解包原生 `WebView2Loader.dll` 与内嵌前端资源至 `%LOCALAPPDATA%\QuickInsert\`，并将 WebView2 缓存固定在 `%LOCALAPPDATA%\QuickInsert\WebView2Data`，绝不在 `.exe` 同目录生成 `QuickInsert.exe.WebView2` 垃圾文件夹（同目录仅保留 `quickinsert.config.json`）。
- **iOS 27 液态玻璃桌面迷你浮标**：`WS_EX_NOACTIVATE` + `TopMost` 置顶无焦点悬浮胶囊，跟随浅/暗玻璃主题，支持自由拖拽并记忆坐标。
- **系统托盘动态矢量图标 & 单实例防多开**：翠绿/灰蓝动态图标、托盘右键快速切预设、重复双击自动唤醒已有窗口。

---

## 运行要求

- **操作系统**：Windows 10 (1809+) 或 Windows 11
- **运行库**：
  - Windows 10/11 系统自带 **.NET Framework 4.8**
  - **Microsoft Edge WebView2 Runtime**（Windows 11 与新版 Windows 10 已预装；若老旧系统缺失，启动时会自动弹出中文引导并可一键打开官方下载页）

> 提示：若需在管理员权限运行的窗口（如管理员命令行、部分游戏/运维工具）中触发快录，请右键以管理员身份运行 `QuickInsert.exe`（受 Windows UIPI 权限隔离限制）。

---

## 目录结构

```text
QuickInsert/
├── QuickInsert.sln
├── build.ps1                                 # 一键编译前端单文件 + C# 宿主 -> dist/QuickInsert.exe
├── README.md
├── ui/                                       # iOS 27 液态玻璃前端（Vite 6 + Vue 3 + TypeScript）
│   ├── vite.config.ts                        # Dev HMR + Build vite-plugin-singlefile
│   └── src/
│       ├── types/quickInsert.ts              # 与 C# AppConfig / KeyCatalog 100% 对齐的类型与工具
│       ├── bridge/nativeBridge.ts            # WebView2 postMessage + 浏览器 Mock 双模式通信桥
│       ├── styles/liquidGlass.css            # 浅色/暗夜液态玻璃设计令牌与无障碍降级
│       └── components/                       # 顶栏、36 键导航、编辑浮岛、底部 Dock、浮标预览与弹窗
├── src/
│   └── QuickInsert/
│       ├── QuickInsert.csproj                # net48 WinExe（内嵌 WebView2 DLLs 与 ui/dist/index.html）
│       ├── Program.cs                        # 零提前 JIT 入口、单实例防多开、--dev-url、--smoke-test
│       ├── Models/                           # KeyCatalog.cs、AppConfig.cs
│       ├── Core/
│       │   ├── EmbeddedRuntimeLoader.cs      # 内嵌 WebView2 托管/原生组件与前端资源哈希解包加载器
│       │   ├── WebBridge.cs                  # 双向 JSON 协议路由器（零第三方依赖）
│       │   ├── HookDecisionEngine.cs         # 纯逻辑按键拦截决策引擎
│       │   ├── KeyboardHookManager.cs        # WH_KEYBOARD_LL 全局低级键盘钩子
│       │   ├── TextInserter.cs               # 异步 STA 文本插入引擎
│       │   ├── ConfigManager.cs              # UTF-8 原子读写与损坏自动备份
│       │   ├── StartupManager.cs             # HKCU 开机自启注册表管理
│       │   └── IconFactory.cs                # 动态矢量托盘图标生成
│       └── UI/
│           ├── MainForm.cs                   # WebView2 全屏桌面宿主、DWM 标题栏同步与托盘协调
│           └── FloatingStatusForm.cs         # iOS 27 液态玻璃无焦点置顶桌面浮标
└── tests/
    └── QuickInsert.Tests/                    # xUnit 单元测试（决策引擎、配置读写、WebBridge、资源加载）
```

---

## 开发、构建与测试

### 1. 一键构建绿色单文件

```powershell
powershell -ExecutionPolicy Bypass -File .\build.ps1
```

默认流程会先在 `ui/` 执行 `npm run build` 生成单文件 `ui\dist\index.html`，再通过 `dotnet build -c Release` 将其与 WebView2 组件全部内嵌打包输出至唯一的 `dist\QuickInsert.exe`（自动校验 `dist\` 下无任何多余 DLL）。

如果仅修改了 C# 代码且已有最新前端产物，可跳过前端重编：

```powershell
powershell -ExecutionPolicy Bypass -File .\build.ps1 -SkipUiBuild
```

### 2. Vite 热开发实时调试（浏览器 & 桌面宿主双支持）

在 `ui/` 启动 Vite 热开发服务器：

```powershell
cd ui
npm run dev -- --host 127.0.0.1 --port 5179 --strictPort
```

- **浏览器直连预览**：直接打开 `http://127.0.0.1:5179`，自动启用全功能本地 `localStorage` Mock 模式与页面内浮标预览；
- **桌面原生宿主热联调**：启动 `QuickInsert.exe` 并传入 `--dev-url`，即可在真实 Windows 桌面窗体 + 真实 `WH_KEYBOARD_LL` 钩子环境中享受秒级 HMR 与 DevTools：

```powershell
.\dist\QuickInsert.exe --dev-url http://127.0.0.1:5179
```

### 3. 自动化单元测试与真机冒烟自检

运行 xUnit 单元测试：

```powershell
dotnet test QuickInsert.sln
```

运行无副作用端到端真机冒烟自检（独立隔离临时目录与独立 Mutex，不干扰正在使用的正式实例）：

```powershell
.\dist\QuickInsert.exe --smoke-test
```

自检会真实验证：单文件零外置 DLL 加载 WebView2、加载内嵌前端并完成 `ready` 握手、`WH_KEYBOARD_LL` 钩子安装、液态玻璃浮标渲染与主题切换、总开关与配置落盘重载，并在退出前自动清理临时目录（退出码 `0` 表示全部通过）。
