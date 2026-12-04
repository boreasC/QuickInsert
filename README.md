# QuickInsert

面向 **Windows 10 / Windows 11** 的绿色免安装单文件单键快速录入工具（C# / .NET Framework 4.8，零第三方运行时依赖，单文件约 `83 KB`）。

用户可自由为 `1–9`、`0` 与 `A–Z` 全部 **36 个按键** 配置常用文本（支持中文、多行换行、花样字体/特殊符号与 Emoji）。通过全局总开关一键启停**单键快录模式**，开启后在任意聊天窗口、文档、浏览器或客服系统中直接按对应单键，即可瞬间将预设文本录入到当前输入位置。

---

## 核心特性

### 1. 纯净单键快录模式 + 全局总开关
- **三处一键启停**：全局总开关热键（默认 `F8`，可切换为 `F6`–`F12`、`ScrollLock`、`Pause`）、主界面大号总开关按钮、系统托盘右键菜单。
- **按需精准拦截**：开启快录模式时仅拦截**当前激活预设中已配置且已启用**的键位，其余按键完全原样放行。
- **小键盘同步映射**：支持勾选「小键盘 0–9 同步映射」（默认开启），主键盘与小键盘数字键共享同一套配置。

### 2. 多重防误触与系统级安全机制
- **修饰键保护**：按住 `Ctrl`、`Alt` 或 `Win` 任一修饰键时**绝不拦截**，确保 `Ctrl+C / V / A / Z`、`Alt+Tab`、`Win+D` 等快捷键始终正常。
- **注入事件隔离**：自动忽略 `LLKHF_INJECTED` 注入按键事件，彻底杜绝自身模拟粘贴/键入引发死循环。
- **编辑态自动暂停**：当 QuickInsert 主窗口处于前台焦点时，自动暂停单键拦截并在状态栏与浮标上明确提示，确保编辑映射文本时绝不误触。
- **KeyUp 成对消费与 Repeat 防抖**：已拦截按键的 `WM_KEYUP` 成对吞掉，按住按键不放产生的键盘自动连发自动屏蔽，绝不误发多次内容。
- **毫秒级低级钩子回调**：`WH_KEYBOARD_LL` 回调内不做剪贴板读写与阻塞等待，全部异步派发到独立 STA 线程执行，避免被 Windows 自动卸载钩子。

### 3. 双模式文本插入引擎 + 可选点击聚焦
- **剪贴板保护粘贴（默认推荐）**：独立 STA 线程执行，先备份当前剪贴板内容（含重试防占用）→ 写入目标映射文本（规范化 `\r\n`）→ `SendInput` 发送 `Ctrl+V` → 延迟（可配置，默认 `150ms`）仅在剪贴板仍是本次写入文本时自动恢复原剪贴板内容。
- **Unicode 直接键入（备选）**：使用 `SendInput` + `KEYEVENTF_UNICODE` 逐字符键入（支持 Emoji 代理对与换行转 `Enter`），可在不触碰剪贴板的场景切换使用。
- **触发前点击鼠标位置聚焦（可选，默认关闭）**：开启后，按下映射键时会先在当前鼠标指针位置模拟一次左键点击并短暂等待约 `50ms` 获取焦点，再插入文本。

### 4. 状态可视化与绿色便携体验
- **无焦点置顶迷你浮标**：开启快录时在屏幕右下角任务栏上方展示无焦点置顶胶囊浮标（`WS_EX_NOACTIVATE` + `TopMost`），显示状态、预设名与关闭热键，支持自由拖拽并记忆坐标（设置中可隐藏）。
- **系统托盘动态矢量图标**：无需外置 `.ico` 文件，开启呈翠绿色、关闭呈灰蓝色；右键菜单支持一键启停、快速切换预设、打开主界面与退出。
- **单实例防多开**：重复双击 `QuickInsert.exe` 自动唤醒已有窗口。
- **多预设分组 & 绿色便携**：支持新建、重命名、复制、删除预设分组，提供「载入演示预设」一键体验；首次运行默认预设保持空白干净；配置以 UTF-8 原子写入保存在程序同目录 `quickinsert.config.json`，支持 JSON 导入/导出、损坏自动备份兜底与一键开启/关闭开机自启（`HKCU\...\Run`）。

---

## 快速上手

1. 直接运行编译后的单文件 `dist\QuickInsert.exe`（无需安装任何额外运行库，Windows 10 自带 .NET Framework 4.8）。
2. 在左侧选择要配置的按键（例如 `1`、`2` 或 `A`），在右侧填写备注与映射文本，修改会自动实时保存并立即生效；也可点击顶部 **「载入演示预设」** 快速体验中文多行、花样符号与 Emoji 映射。
3. 点击顶部 **「单键快录」总开关** 或按默认热键 **`F8`** 开启快录模式（托盘图标变为翠绿色，右下角出现迷你浮标）。
4. 切换到任意目标输入框（如记事本、微信、浏览器），直接按已配置的单键即可瞬间录入；使用完毕后再次按 **`F8`** 即可关闭恢复正常打字。

> 提示：若需要在管理员权限运行的窗口（如管理员命令行、部分游戏/运维工具）中触发快录，请右键以管理员身份运行 `QuickInsert.exe`（受 Windows UIPI 权限隔离限制）。

---

## 目录结构

```text
QuickInsert/
├── QuickInsert.sln
├── build.ps1                                 # 一键构建绿色单文件 dist/QuickInsert.exe（支持 csc.exe 离线回退）
├── README.md
├── src/
│   └── QuickInsert/
│       ├── QuickInsert.csproj                # SDK-style net48 WinExe（零第三方运行时依赖）
│       ├── app.manifest                      # 高 DPI 感知 (PerMonitorV2) 配置
│       ├── Program.cs                        # 入口、单实例防多开、--smoke-test 冒烟自检
│       ├── Models/
│       │   ├── KeyCatalog.cs                 # 36 个标准键位、小键盘映射与热键目录
│       │   └── AppConfig.cs                  # 配置模型、多预设结构与规范化校验
│       ├── Core/
│       │   ├── NativeMethods.cs              # Win32 P/Invoke 声明
│       │   ├── HookDecisionEngine.cs         # 纯逻辑按键拦截决策引擎（可独立单元测试）
│       │   ├── KeyboardHookManager.cs        # WH_KEYBOARD_LL 全局低级键盘钩子封装
│       │   ├── TextInserter.cs               # 异步 STA 插入引擎（剪贴板保护粘贴 / Unicode 键入 / 点击聚焦）
│       │   ├── ConfigManager.cs              # 零依赖 JSON 序列化、UTF-8 原子写、损坏备份兜底
│       │   ├── StartupManager.cs             # HKCU 开机自启注册表管理
│       │   └── IconFactory.cs                # GDI+ 运行时动态矢量图标生成
│       └── UI/
│           ├── UiTheme.cs                    # 现代清爽视觉主题与双缓冲控件
│           ├── FloatingStatusForm.cs         # 无焦点置顶迷你浮标
│           ├── PresetNameDialog.cs           # 预设命名弹窗
│           └── MainForm.cs                   # 主配置窗体与系统托盘控制
└── tests/
    └── QuickInsert.Tests/
        ├── QuickInsert.Tests.csproj          # xUnit 自动化单元测试项目
        ├── KeyCatalogTests.cs
        ├── HookDecisionEngineTests.cs
        └── ConfigManagerTests.cs
```

---

## 构建与测试

### 1. 一键构建绿色单文件

在仓库根目录执行：

```powershell
powershell -ExecutionPolicy Bypass -File .\build.ps1
```

构建脚本会优先通过 `dotnet build -c Release`（自动使用 `Microsoft.NETFramework.ReferenceAssemblies` 编译 `net48`），并将最终单文件输出至：

```text
dist\QuickInsert.exe
```

若本机处于离线无 NuGet 缓存环境，或希望直接使用 Windows 10 自带的 `.NET Framework` 原生编译器构建，可自动或手动指定回退模式：

```powershell
powershell -ExecutionPolicy Bypass -File .\build.ps1 -UseCscFallback
```

脚本内置构建后核查，确保 `dist\` 目录下仅包含单个 `QuickInsert.exe`，无任何第三方 `.dll` 依赖。

### 2. 运行自动化单元测试

```powershell
dotnet test tests\QuickInsert.Tests\QuickInsert.Tests.csproj
```

覆盖范围：
- 核心触发决策引擎（总开关启停、Ctrl/Alt/Win 修饰键保护、注入事件放行、自身前台暂停、未配置/禁用键放行、KeyUp 成对消费、Repeat 防抖、小键盘同步开关、自定义总开关热键）；
- 配置与 JSON 序列化（中文、多行、花样字体与 Emoji 无损往返、多预设管理、原子写无残留、损坏 JSON 自动备份兜底、导入导出与演示预设）。

### 3. 启动冒烟自检（无副作用）

```powershell
.\dist\QuickInsert.exe --smoke-test
```

在独立临时目录中启动窗体、托盘与动态图标初始化、真实安装与卸载 `WH_KEYBOARD_LL` 全局钩子、切换总开关与浮标状态、保存并重载配置，完成后自动清理临时目录并干净退出（退出码 `0` 表示全部通过）。
