using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;
using QuickInsert.Core;
using QuickInsert.Models;

namespace QuickInsert.UI
{
    /// <summary>
    /// QuickInsert 主桌面宿主窗体：承载全屏 iOS 27 液态玻璃 WebView2 界面，
    /// 并统一协调全局低级键盘钩子、异步文本插入引擎、液态玻璃桌面迷你浮标与系统托盘。
    /// </summary>
    public sealed class MainForm : Form, IWebBridgeHost
    {
        private const string VirtualHostName = "quickinsert.local";
        private const string WebView2DownloadUrl = "https://developer.microsoft.com/microsoft-edge/webview2/";

        private readonly ConfigManager _configManager;
        private readonly uint _showInstanceMessage;
        private readonly bool _smokeTestMode;
        private readonly string _devUrl;
        private readonly string _userDataFolderOverride;

        private AppConfig _config;
        private HookDecisionEngine _decisionEngine;
        private KeyboardHookManager _hookManager;
        private TextInserter _textInserter;
        private FloatingStatusForm _floatingForm;
        private WebBridge _webBridge;

        private WebView2 _webView;
        private Label _loadingLabel;
        private bool _webViewReady;
        private bool _frontendHandshakeReceived;
        private TaskCompletionSource<bool> _frontendReadyTcs;
        private string _currentTheme = "light";

        private Icon _activeAppIcon;
        private Icon _inactiveAppIcon;
        private Icon _activeTrayIcon;
        private Icon _inactiveTrayIcon;
        private NotifyIcon _trayIcon;
        private ContextMenuStrip _trayMenu;
        private ToolStripMenuItem _trayToggleItem;
        private ToolStripMenuItem _trayPresetMenuItem;

        private Timer _focusPollTimer;

        private bool _isQuickInsertEnabled;
        private bool _isSelfForeground;
        private bool _allowRealExit;
        private bool _trayHintShown;
        private string _pendingNotice;

        public bool IsHookInstalled
        {
            get { return _hookManager != null && _hookManager.IsInstalled; }
        }

        public bool IsQuickInsertEnabled
        {
            get { return _isQuickInsertEnabled; }
        }

        public bool IsFrontendHandshakeReceived
        {
            get { return _frontendHandshakeReceived; }
        }

        public MainForm(
            ConfigManager configManager,
            uint showInstanceMessage,
            bool smokeTestMode,
            string devUrl,
            string userDataFolderOverride)
        {
            _configManager = configManager;
            _showInstanceMessage = showInstanceMessage;
            _smokeTestMode = smokeTestMode;
            _devUrl = string.IsNullOrWhiteSpace(devUrl) ? null : devUrl.Trim();
            _userDataFolderOverride = string.IsNullOrWhiteSpace(userDataFolderOverride) ? null : userDataFolderOverride;
            _frontendReadyTcs = new TaskCompletionSource<bool>();

            InitializeIcons();
            InitializeFormChrome();
            InitializeWebViewHost();
            InitializeTrayIcon();
            InitializeRuntimeServices();
            LoadInitialConfig();
        }

        private void InitializeIcons()
        {
            _activeAppIcon = IconFactory.CreateStatusIcon(true, 32);
            _inactiveAppIcon = IconFactory.CreateStatusIcon(false, 32);
            _activeTrayIcon = IconFactory.CreateStatusIcon(true, 16);
            _inactiveTrayIcon = IconFactory.CreateStatusIcon(false, 16);
        }

        private void InitializeFormChrome()
        {
            Text = "QuickInsert · 单键快录";
            Icon = _inactiveAppIcon;
            StartPosition = FormStartPosition.CenterScreen;
            AutoScaleMode = AutoScaleMode.Dpi;
            Size = new Size(1120, 740);
            MinimumSize = new Size(900, 620);
            BackColor = Color.FromArgb(238, 243, 250);
            DoubleBuffered = true;
        }

        private void InitializeWebViewHost()
        {
            _loadingLabel = new Label();
            _loadingLabel.Dock = DockStyle.Fill;
            _loadingLabel.TextAlign = ContentAlignment.MiddleCenter;
            _loadingLabel.Font = new Font("Microsoft YaHei UI", 11f, FontStyle.Regular);
            _loadingLabel.ForeColor = Color.FromArgb(67, 81, 106);
            _loadingLabel.BackColor = BackColor;
            _loadingLabel.Text = "正在加载 QuickInsert 液态玻璃界面…";

            _webView = new WebView2();
            _webView.Dock = DockStyle.Fill;
            _webView.DefaultBackgroundColor = BackColor;
            _webView.Visible = false;

            Controls.Add(_webView);
            Controls.Add(_loadingLabel);
        }

        private void InitializeTrayIcon()
        {
            _trayMenu = new ContextMenuStrip();

            _trayToggleItem = new ToolStripMenuItem();
            _trayToggleItem.Font = new Font("Microsoft YaHei UI", 9f, FontStyle.Bold);
            _trayToggleItem.Click += delegate { ToggleQuickInsertMode(); };

            _trayPresetMenuItem = new ToolStripMenuItem("切换预设");

            ToolStripMenuItem openWindowItem = new ToolStripMenuItem("打开配置窗口");
            openWindowItem.Click += delegate { RestoreAndActivateWindow(); };

            ToolStripMenuItem exitItem = new ToolStripMenuItem("退出 QuickInsert");
            exitItem.Click += delegate
            {
                _allowRealExit = true;
                Close();
            };

            _trayMenu.Items.Add(_trayToggleItem);
            _trayMenu.Items.Add(_trayPresetMenuItem);
            _trayMenu.Items.Add(new ToolStripSeparator());
            _trayMenu.Items.Add(openWindowItem);
            _trayMenu.Items.Add(exitItem);

            _trayIcon = new NotifyIcon();
            _trayIcon.Icon = _inactiveTrayIcon;
            _trayIcon.ContextMenuStrip = _trayMenu;
            _trayIcon.Text = "QuickInsert - 单键快录已关闭";
            _trayIcon.Visible = !_smokeTestMode;
            _trayIcon.DoubleClick += delegate { RestoreAndActivateWindow(); };
        }

        private void InitializeRuntimeServices()
        {
            _webBridge = new WebBridge(this);
            _decisionEngine = new HookDecisionEngine(null);

            _textInserter = new TextInserter();
            _textInserter.ErrorOccurred += OnTextInserterError;

            _hookManager = new KeyboardHookManager(_decisionEngine);
            _hookManager.SetProgramInjectingProbe(() => _textInserter != null && _textInserter.IsInjectingInput);
            _hookManager.ToggleRequested += OnHookToggleRequested;
            _hookManager.InsertRequested += OnHookInsertRequested;

            _floatingForm = new FloatingStatusForm();
            _floatingForm.PositionCommitted += OnFloatingPositionCommitted;

            _focusPollTimer = new Timer();
            _focusPollTimer.Interval = 220;
            _focusPollTimer.Tick += OnFocusPollTick;
        }

        private void LoadInitialConfig()
        {
            ConfigLoadResult loadResult = _configManager.Load();
            _config = loadResult.Config;

            if (!_smokeTestMode)
            {
                _config.LaunchAtStartup = StartupManager.IsEnabled();
            }

            if (loadResult.RecoveredFromCorruption && !string.IsNullOrEmpty(loadResult.WarningMessage))
            {
                _pendingNotice = loadResult.WarningMessage;
            }

            _floatingForm.ApplySavedPosition(_config.FloatX, _config.FloatY);
            SyncDecisionSnapshot();
            RefreshNativeChromeState();
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            NativeMethods.ApplyWindowTitleBarTheme(Handle, string.Equals(_currentTheme, "dark", StringComparison.OrdinalIgnoreCase));
        }

        protected override async void OnLoad(EventArgs e)
        {
            base.OnLoad(e);

            try
            {
                _hookManager.Install();
            }
            catch (Exception ex)
            {
                _pendingNotice = "全局键盘钩子安装失败：" + ex.Message;
                if (!_smokeTestMode)
                {
                    MessageBox.Show(
                        this,
                        "安装全局键盘钩子失败，单键快录功能将无法拦截按键。\r\n原因：" + ex.Message,
                        "QuickInsert 初始化告警",
                        MessageBoxButtons.OK,
                        MessageBoxIcon.Warning);
                }
            }

            _focusPollTimer.Start();
            await InitializeWebView2Async();
        }

        private async Task InitializeWebView2Async()
        {
            try
            {
                string userDataDir = _userDataFolderOverride ?? EmbeddedRuntimeLoader.GetDefaultWebView2UserDataFolder();
                if (!Directory.Exists(userDataDir))
                {
                    Directory.CreateDirectory(userDataDir);
                }

                CoreWebView2Environment env = await CoreWebView2Environment.CreateAsync(null, userDataDir);
                await _webView.EnsureCoreWebView2Async(env);

                CoreWebView2 core = _webView.CoreWebView2;
                ConfigureWebViewSettings(core);

                core.WebMessageReceived += OnWebMessageReceived;
                core.NavigationCompleted += OnWebNavigationCompleted;
                core.NewWindowRequested += delegate (object sender, CoreWebView2NewWindowRequestedEventArgs args)
                {
                    args.Handled = true;
                };

                if (!string.IsNullOrEmpty(_devUrl))
                {
                    Text = "QuickInsert · 单键快录 [Dev HMR]";
                    core.Navigate(_devUrl);
                }
                else
                {
                    string baseDataDir = _smokeTestMode
                        ? Path.GetDirectoryName(_userDataFolderOverride ?? Path.GetTempPath())
                        : EmbeddedRuntimeLoader.GetAppLocalDataRoot();
                    string wwwDir = EmbeddedRuntimeLoader.ExtractEmbeddedWebApp(typeof(MainForm).Assembly, baseDataDir);
                    core.SetVirtualHostNameToFolderMapping(
                        VirtualHostName,
                        wwwDir,
                        CoreWebView2HostResourceAccessKind.Allow);
                    core.Navigate("https://" + VirtualHostName + "/index.html");
                }

                _webViewReady = true;
            }
            catch (WebView2RuntimeNotFoundException ex)
            {
                _frontendReadyTcs.TrySetException(ex);
                ShowMissingWebView2RuntimeDialog();
            }
            catch (Exception ex)
            {
                _frontendReadyTcs.TrySetException(ex);
                if (!_smokeTestMode)
                {
                    MessageBox.Show(
                        this,
                        "初始化 WebView2 界面引擎失败：\r\n" + ex.Message,
                        "QuickInsert 启动失败",
                        MessageBoxButtons.OK,
                        MessageBoxIcon.Error);
                }
            }
        }

        private void ConfigureWebViewSettings(CoreWebView2 core)
        {
            bool isDev = !string.IsNullOrEmpty(_devUrl);
            CoreWebView2Settings settings = core.Settings;
            settings.IsScriptEnabled = true;
            settings.IsWebMessageEnabled = true;
            settings.AreDefaultScriptDialogsEnabled = isDev;
            settings.AreDefaultContextMenusEnabled = isDev;
            settings.AreDevToolsEnabled = isDev;
            settings.IsZoomControlEnabled = false;
            settings.IsStatusBarEnabled = false;
            settings.AreBrowserAcceleratorKeysEnabled = isDev;
        }

        private void ShowMissingWebView2RuntimeDialog()
        {
            if (_smokeTestMode)
            {
                return;
            }

            DialogResult result = MessageBox.Show(
                this,
                "当前系统未检测到 Microsoft Edge WebView2 运行时，QuickInsert 液态玻璃界面需要该运行库才能显示。\r\n\r\n" +
                "点击「是」将立即打开微软官方 WebView2 下载页面，安装完成后重新打开 QuickInsert 即可。",
                "缺少 Edge WebView2 运行时",
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Information);

            if (result == DialogResult.Yes)
            {
                try
                {
                    Process.Start(new ProcessStartInfo(WebView2DownloadUrl) { UseShellExecute = true });
                }
                catch
                {
                }
            }

            _allowRealExit = true;
            Close();
        }

        private void OnWebNavigationCompleted(object sender, CoreWebView2NavigationCompletedEventArgs e)
        {
            if (!e.IsSuccess)
            {
                if (_loadingLabel != null)
                {
                    _loadingLabel.Text = "界面加载失败（错误代码：" + e.WebErrorStatus + "）";
                }
                return;
            }

            if (_webView != null && !_webView.Visible)
            {
                _webView.Visible = true;
            }
            if (_loadingLabel != null)
            {
                _loadingLabel.Visible = false;
            }
        }

        private void OnWebMessageReceived(object sender, CoreWebView2WebMessageReceivedEventArgs e)
        {
            string requestJson = e.WebMessageAsJson;
            if (string.IsNullOrWhiteSpace(requestJson))
            {
                return;
            }

            string responseJson = _webBridge.HandleRequestJson(requestJson);
            PostJsonToWebView(responseJson);
        }

        private void PostJsonToWebView(string json)
        {
            if (!_webViewReady || _webView == null || _webView.IsDisposed || _webView.CoreWebView2 == null)
            {
                return;
            }

            if (InvokeRequired)
            {
                BeginInvoke((Action)(() => PostJsonToWebView(json)));
                return;
            }

            try
            {
                _webView.CoreWebView2.PostWebMessageAsJson(json);
            }
            catch
            {
            }
        }

        private void PushStateChangedToFrontend(string notice = null, bool includeConfig = false)
        {
            string eventJson = WebBridge.SerializeStateChangedEvent(
                _isQuickInsertEnabled,
                _isSelfForeground,
                includeConfig ? _config : null,
                notice,
                _currentTheme);
            PostJsonToWebView(eventJson);
        }

        protected override void OnActivated(EventArgs e)
        {
            base.OnActivated(e);
            UpdateSelfForegroundState(true);
        }

        protected override void OnDeactivate(EventArgs e)
        {
            base.OnDeactivate(e);
            UpdateSelfForegroundState(_hookManager != null && _hookManager.IsSelfWindowForeground());
        }

        private void OnFocusPollTick(object sender, EventArgs e)
        {
            if (_hookManager == null)
            {
                return;
            }
            UpdateSelfForegroundState(_hookManager.IsSelfWindowForeground());
        }

        private void UpdateSelfForegroundState(bool nowSelfForeground)
        {
            if (nowSelfForeground == _isSelfForeground)
            {
                return;
            }
            _isSelfForeground = nowSelfForeground;
            UpdateFloatingIndicator();
            PushStateChangedToFrontend();
        }

        protected override void WndProc(ref Message m)
        {
            if (_showInstanceMessage != 0 && (uint)m.Msg == _showInstanceMessage)
            {
                RestoreAndActivateWindow();
                return;
            }
            base.WndProc(ref m);
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (!_smokeTestMode &&
                !_allowRealExit &&
                e.CloseReason == CloseReason.UserClosing &&
                _config != null &&
                _config.MinimizeToTrayOnClose)
            {
                e.Cancel = true;
                Hide();
                UpdateSelfForegroundState(false);
                if (!_trayHintShown && _trayIcon != null && _trayIcon.Visible)
                {
                    _trayHintShown = true;
                    _trayIcon.ShowBalloonTip(
                        2200,
                        "QuickInsert 已最小化到托盘",
                        string.Format("程序仍在后台运行，可按 {0} 随时启停单键快录，双击托盘图标可重新打开设置。",
                            KeyCatalog.GetToggleHotkeyShortLabel(_config.ToggleHotkey)),
                        ToolTipIcon.Info);
                }
                return;
            }

            CleanupRuntimeResources();
            base.OnFormClosing(e);
        }

        private void RestoreAndActivateWindow()
        {
            if (!Visible)
            {
                Show();
            }
            if (WindowState == FormWindowState.Minimized)
            {
                WindowState = FormWindowState.Normal;
            }
            Activate();
            BringToFront();
        }

        private void OnHookToggleRequested(object sender, EventArgs e)
        {
            if (IsDisposed)
            {
                return;
            }
            try
            {
                BeginInvoke((Action)ToggleQuickInsertMode);
            }
            catch
            {
            }
        }

        private void OnHookInsertRequested(string keyId, string textToInsert)
        {
            if (_textInserter == null || _config == null || string.IsNullOrEmpty(textToInsert))
            {
                return;
            }

            InsertJob job = new InsertJob
            {
                Text = textToInsert,
                Mode = _config.GetInsertMode(),
                ClipboardRestoreDelayMs = _config.ClipboardRestoreDelayMs,
                ClickBeforeInsert = _config.ClickBeforeInsert,
                ClickFocusDelayMs = _config.ClickFocusDelayMs
            };
            _textInserter.Enqueue(job);
        }

        private void OnTextInserterError(string message)
        {
            if (IsDisposed || string.IsNullOrWhiteSpace(message))
            {
                return;
            }
            try
            {
                BeginInvoke((Action)(() => PushStateChangedToFrontend("插入提示：" + message, false)));
            }
            catch
            {
            }
        }

        private void OnFloatingPositionCommitted(Point location)
        {
            if (_config == null)
            {
                return;
            }
            _config.FloatX = location.X;
            _config.FloatY = location.Y;
            try
            {
                _configManager.Save(_config);
            }
            catch
            {
            }
        }

        private void ToggleQuickInsertMode()
        {
            SetQuickInsertEnabledInternal(!_isQuickInsertEnabled, true);
        }

        private bool SetQuickInsertEnabledInternal(bool enabled, bool notifyFrontend)
        {
            _isQuickInsertEnabled = enabled;
            SyncDecisionSnapshot();
            RefreshNativeChromeState();
            if (notifyFrontend)
            {
                PushStateChangedToFrontend();
            }
            return _isQuickInsertEnabled;
        }

        private void SyncDecisionSnapshot()
        {
            if (_decisionEngine == null || _config == null)
            {
                return;
            }

            _decisionEngine.UpdateSnapshot(TriggerSnapshot.FromConfig(_config, _isQuickInsertEnabled));
        }

        private void RefreshNativeChromeState()
        {
            Icon = _isQuickInsertEnabled ? _activeAppIcon : _inactiveAppIcon;

            if (_trayIcon != null)
            {
                _trayIcon.Icon = _isQuickInsertEnabled ? _activeTrayIcon : _inactiveTrayIcon;
                string presetName = _config != null && _config.GetActivePreset() != null
                    ? _config.GetActivePreset().Name
                    : "默认预设";
                string hotkey = _config != null
                    ? KeyCatalog.GetToggleHotkeyShortLabel(_config.ToggleHotkey)
                    : KeyCatalog.DefaultToggleHotkey;

                string tip = _isQuickInsertEnabled
                    ? string.Format("QuickInsert - 快录开启 ({0} · {1})", presetName, hotkey)
                    : string.Format("QuickInsert - 快录已关闭 ({0})", hotkey);
                _trayIcon.Text = tip.Length > 63 ? tip.Substring(0, 63) : tip;
            }

            if (_trayToggleItem != null)
            {
                string hotkey = _config != null
                    ? KeyCatalog.GetToggleHotkeyShortLabel(_config.ToggleHotkey)
                    : KeyCatalog.DefaultToggleHotkey;
                _trayToggleItem.Text = _isQuickInsertEnabled
                    ? string.Format("关闭单键快录 ({0})", hotkey)
                    : string.Format("开启单键快录 ({0})", hotkey);
            }

            RebuildTrayPresetMenu();
            UpdateFloatingIndicator();
        }

        private void RebuildTrayPresetMenu()
        {
            if (_trayPresetMenuItem == null || _config == null)
            {
                return;
            }

            _trayPresetMenuItem.DropDownItems.Clear();
            PresetGroup active = _config.GetActivePreset();

            for (int i = 0; i < _config.Presets.Count; i++)
            {
                PresetGroup group = _config.Presets[i];
                string presetId = group.Id;
                ToolStripMenuItem item = new ToolStripMenuItem(group.Name);
                item.Checked = active != null && string.Equals(group.Id, active.Id, StringComparison.OrdinalIgnoreCase);
                item.Click += delegate
                {
                    if (_config != null && !string.Equals(_config.ActivePresetId, presetId, StringComparison.OrdinalIgnoreCase))
                    {
                        _config.ActivePresetId = presetId;
                        _configManager.Save(_config);
                        SyncDecisionSnapshot();
                        RefreshNativeChromeState();
                        PushStateChangedToFrontend("已通过托盘切换至「" + group.Name + "」", true);
                    }
                };
                _trayPresetMenuItem.DropDownItems.Add(item);
            }
        }

        private void UpdateFloatingIndicator()
        {
            if (_floatingForm == null || _floatingForm.IsDisposed || _config == null)
            {
                return;
            }

            bool shouldShow = _isQuickInsertEnabled && _config.ShowFloatingIndicator && !_smokeTestMode;
            PresetGroup active = _config.GetActivePreset();
            string presetName = active != null ? active.Name : "默认预设";
            string hotkey = KeyCatalog.GetToggleHotkeyShortLabel(_config.ToggleHotkey);

            _floatingForm.SetTheme(string.Equals(_currentTheme, "dark", StringComparison.OrdinalIgnoreCase));
            _floatingForm.UpdateStatus(presetName, hotkey, _isSelfForeground);

            if (shouldShow)
            {
                _floatingForm.ShowNoActivate();
            }
            else
            {
                _floatingForm.HideSafely();
            }
        }

        private void ApplyThemeInternal(string theme)
        {
            _currentTheme = WebBridge.NormalizeTheme(theme);
            bool isDark = string.Equals(_currentTheme, "dark", StringComparison.OrdinalIgnoreCase);

            Color hostBg = isDark ? Color.FromArgb(9, 16, 30) : Color.FromArgb(238, 243, 250);
            BackColor = hostBg;
            if (_webView != null && !_webView.IsDisposed)
            {
                _webView.DefaultBackgroundColor = hostBg;
            }
            if (_loadingLabel != null && !_loadingLabel.IsDisposed)
            {
                _loadingLabel.BackColor = hostBg;
                _loadingLabel.ForeColor = isDark ? Color.FromArgb(180, 194, 220) : Color.FromArgb(67, 81, 106);
            }

            if (IsHandleCreated)
            {
                NativeMethods.ApplyWindowTitleBarTheme(Handle, isDark);
            }

            if (_floatingForm != null && !_floatingForm.IsDisposed)
            {
                _floatingForm.SetTheme(isDark);
            }
        }

        // ==================== IWebBridgeHost 实现 ====================

        BridgeInitState IWebBridgeHost.GetInitialState()
        {
            return new BridgeInitState
            {
                Config = _config,
                FastInsertEnabled = _isQuickInsertEnabled,
                IsEditingPaused = _isSelfForeground,
                ConfigFilePath = _configManager.ConfigFilePath,
                Theme = _currentTheme
            };
        }

        void IWebBridgeHost.OnFrontendReady(string theme)
        {
            ApplyThemeInternal(theme);
            _frontendHandshakeReceived = true;
            _frontendReadyTcs.TrySetResult(true);

            if (!string.IsNullOrEmpty(_pendingNotice))
            {
                string notice = _pendingNotice;
                _pendingNotice = null;
                PushStateChangedToFrontend(notice, false);
            }
        }

        bool IWebBridgeHost.SetFastInsertEnabled(bool enabled)
        {
            return SetQuickInsertEnabledInternal(enabled, false);
        }

        bool IWebBridgeHost.ToggleFastInsert()
        {
            return SetQuickInsertEnabledInternal(!_isQuickInsertEnabled, false);
        }

        AppConfig IWebBridgeHost.SaveConfig(AppConfig incoming)
        {
            incoming.Normalize();

            // 若开机自启状态发生变化，同步写入系统注册表
            if (!_smokeTestMode && _config != null && incoming.LaunchAtStartup != _config.LaunchAtStartup)
            {
                StartupManager.SetEnabled(incoming.LaunchAtStartup);
            }

            _config = incoming;
            _configManager.Save(_config);
            SyncDecisionSnapshot();
            RefreshNativeChromeState();
            return _config;
        }

        string IWebBridgeHost.SetTheme(string theme)
        {
            ApplyThemeInternal(theme);
            return _currentTheme;
        }

        AppConfig IWebBridgeHost.SetLaunchAtStartup(bool enabled)
        {
            if (!_smokeTestMode)
            {
                StartupManager.SetEnabled(enabled);
            }
            _config.LaunchAtStartup = enabled;
            _configManager.Save(_config);
            return _config;
        }

        BridgeDemoResult IWebBridgeHost.LoadDemoPreset()
        {
            PresetGroup demo = ConfigManager.CreateDemoPreset(_config.Presets);
            _config.Presets.Add(demo);
            _config.ActivePresetId = demo.Id;
            _configManager.Save(_config);
            SyncDecisionSnapshot();
            RefreshNativeChromeState();
            return new BridgeDemoResult
            {
                Config = _config,
                DemoPreset = demo
            };
        }

        BridgeImportResult IWebBridgeHost.ImportConfig()
        {
            using (OpenFileDialog dlg = new OpenFileDialog())
            {
                dlg.Title = "导入 QuickInsert 配置文件";
                dlg.Filter = "JSON 配置文件 (*.json)|*.json|所有文件 (*.*)|*.*";
                dlg.CheckFileExists = true;
                if (dlg.ShowDialog(this) != DialogResult.OK)
                {
                    return new BridgeImportResult { Cancelled = true };
                }

                AppConfig imported = _configManager.ImportFromFile(dlg.FileName);
                // 保留当前本机开机自启状态，避免导入他人配置误改注册表
                imported.LaunchAtStartup = _config != null ? _config.LaunchAtStartup : false;
                _config = imported;
                _configManager.Save(_config);
                _floatingForm.ApplySavedPosition(_config.FloatX, _config.FloatY);
                SyncDecisionSnapshot();
                RefreshNativeChromeState();

                return new BridgeImportResult
                {
                    Cancelled = false,
                    Config = _config
                };
            }
        }

        BridgeExportResult IWebBridgeHost.ExportConfig(AppConfig configToExport)
        {
            AppConfig target = configToExport ?? _config;
            using (SaveFileDialog dlg = new SaveFileDialog())
            {
                dlg.Title = "导出 QuickInsert 配置文件";
                dlg.Filter = "JSON 配置文件 (*.json)|*.json|所有文件 (*.*)|*.*";
                dlg.FileName = ConfigManager.DefaultConfigFileName;
                if (dlg.ShowDialog(this) != DialogResult.OK)
                {
                    return new BridgeExportResult { Cancelled = true };
                }

                _configManager.ExportToFile(target, dlg.FileName);
                string fileName = Path.GetFileName(dlg.FileName);
                return new BridgeExportResult
                {
                    Cancelled = false,
                    FileName = fileName,
                    Message = "已导出配置文件 " + fileName
                };
            }
        }

        string IWebBridgeHost.OpenConfigFolder()
        {
            string path = _configManager.ConfigFilePath;
            if (!File.Exists(path))
            {
                _configManager.Save(_config);
            }

            Process.Start(new ProcessStartInfo("explorer.exe", "/select,\"" + path + "\"")
            {
                UseShellExecute = true
            });
            return "已在资源管理器中定位配置文件";
        }

        void IWebBridgeHost.SaveFloatPosition(int x, int y)
        {
            _config.FloatX = x;
            _config.FloatY = y;
            _configManager.Save(_config);
            _floatingForm.ApplySavedPosition(x, y);
        }

        // ==================== 冒烟自检 (--smoke-test) ====================

        /// <summary>
        /// 供 --smoke-test 模式执行的真机端到端自检：
        /// 验证内嵌 WebView2 零外置 DLL 加载、前端 ready 握手、全局钩子、液态浮标、主题联动与配置落盘。
        /// </summary>
        public async Task RunSmokeSelfCheckAsync()
        {
            Task completed = await Task.WhenAny(_frontendReadyTcs.Task, Task.Delay(15000));
            if (completed != _frontendReadyTcs.Task)
            {
                throw new TimeoutException("等待 WebView2 加载内嵌前端并收到 ready 握手超时（15s）。");
            }
            await _frontendReadyTcs.Task;

            if (!_frontendHandshakeReceived)
            {
                throw new InvalidOperationException("未收到前端 ready 握手信号。");
            }
            if (!IsHookInstalled)
            {
                throw new InvalidOperationException("全局键盘钩子 WH_KEYBOARD_LL 未能成功安装。");
            }
            if (_activeTrayIcon == null || _inactiveTrayIcon == null || _trayIcon == null || _trayMenu == null)
            {
                throw new InvalidOperationException("系统托盘与动态矢量图标初始化不完整。");
            }

            // 验证液态玻璃桌面浮标在浅色/暗夜主题下句柄创建与排版正常
            _floatingForm.SetTheme(false);
            _floatingForm.UpdateStatus("默认预设", "F8", false);
            _floatingForm.CreateControl();
            _floatingForm.SetTheme(true);
            _floatingForm.UpdateStatus("演示预设", "F8", true);

            // 验证总开关开启与关闭及向前端推送事件
            SetQuickInsertEnabledInternal(true, true);
            if (!_isQuickInsertEnabled)
            {
                throw new InvalidOperationException("无法开启单键快录模式。");
            }
            SetQuickInsertEnabledInternal(false, true);
            if (_isQuickInsertEnabled)
            {
                throw new InvalidOperationException("无法关闭单键快录模式。");
            }

            // 验证演示预设创建、落盘与重新加载
            PresetGroup demo = ConfigManager.CreateDemoPreset(_config.Presets);
            _config.Presets.Add(demo);
            _config.ActivePresetId = demo.Id;
            _configManager.Save(_config);

            ConfigLoadResult reloaded = _configManager.Load();
            if (reloaded.Config == null || reloaded.Config.Presets.Count < 2)
            {
                throw new InvalidOperationException("配置保存后重新加载校验失败。");
            }

            // 校验 .exe 同目录未生成 QuickInsert.exe.WebView2 垃圾文件夹
            string dirtyWebViewDir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "QuickInsert.exe.WebView2");
            if (Directory.Exists(dirtyWebViewDir))
            {
                throw new InvalidOperationException("检测到非法目录：" + dirtyWebViewDir);
            }
        }

        private void CleanupRuntimeResources()
        {
            if (_focusPollTimer != null)
            {
                _focusPollTimer.Stop();
                _focusPollTimer.Dispose();
                _focusPollTimer = null;
            }

            if (_hookManager != null)
            {
                _hookManager.Dispose();
                _hookManager = null;
            }

            if (_textInserter != null)
            {
                _textInserter.Dispose();
                _textInserter = null;
            }

            if (_floatingForm != null)
            {
                _floatingForm.HideSafely();
                _floatingForm.Dispose();
                _floatingForm = null;
            }

            if (_trayIcon != null)
            {
                _trayIcon.Visible = false;
                _trayIcon.Dispose();
                _trayIcon = null;
            }

            if (_trayMenu != null)
            {
                _trayMenu.Dispose();
                _trayMenu = null;
            }

            if (_webView != null)
            {
                _webView.Dispose();
                _webView = null;
            }

            if (_activeAppIcon != null) { _activeAppIcon.Dispose(); _activeAppIcon = null; }
            if (_inactiveAppIcon != null) { _inactiveAppIcon.Dispose(); _inactiveAppIcon = null; }
            if (_activeTrayIcon != null) { _activeTrayIcon.Dispose(); _activeTrayIcon = null; }
            if (_inactiveTrayIcon != null) { _inactiveTrayIcon.Dispose(); _inactiveTrayIcon = null; }
        }
    }
}
