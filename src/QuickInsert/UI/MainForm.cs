using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Windows.Forms;
using QuickInsert.Core;
using QuickInsert.Models;

namespace QuickInsert.UI
{
    internal enum KeyFilterMode
    {
        All = 0,
        Configured = 1,
        Digits = 2,
        Letters = 3
    }

    /// <summary>
    /// QuickInsert 主配置窗口，同时协调全局键盘钩子、文本插入引擎、迷你状态浮标与系统托盘。
    /// </summary>
    public sealed class MainForm : Form
    {
        private readonly ConfigManager _configManager;
        private readonly uint _showInstanceMessage;
        private readonly bool _smokeTestMode;

        private AppConfig _config;
        private HookDecisionEngine _decisionEngine;
        private KeyboardHookManager _hookManager;
        private TextInserter _textInserter;
        private FloatingStatusForm _floatingForm;

        private Icon _activeAppIcon;
        private Icon _inactiveAppIcon;
        private Icon _activeTrayIcon;
        private Icon _inactiveTrayIcon;
        private NotifyIcon _trayIcon;
        private ContextMenuStrip _trayMenu;
        private ToolStripMenuItem _trayToggleItem;
        private ToolStripMenuItem _trayPresetMenuItem;

        private Timer _saveDebounceTimer;
        private Timer _focusPollTimer;

        private bool _isQuickInsertEnabled;
        private bool _isSelfForeground;
        private bool _suppressUiEvents;
        private bool _allowRealExit;
        private bool _trayHintShown;
        private bool _dirtyConfig;

        private KeyFilterMode _currentFilter = KeyFilterMode.All;
        private string _selectedKeyId = "1";
        private string _lastStatusAlert;

        // 顶部状态区控件
        private Button _toggleMasterButton;
        private Label _hotkeyBadgeLabel;
        private CheckBox _clickBeforeInsertCheckBox;
        private ComboBox _presetComboBox;
        private Button _newPresetButton;
        private Button _renamePresetButton;
        private Button _clonePresetButton;
        private Button _deletePresetButton;
        private Button _loadDemoButton;

        // 左侧键位列表控件
        private SplitContainer _workspaceSplit;
        private Button _filterAllButton;
        private Button _filterConfiguredButton;
        private Button _filterDigitsButton;
        private Button _filterLettersButton;
        private TextBox _searchTextBox;
        private Button _clearSearchButton;
        private DoubleBufferedListView _keyListView;

        // 右侧编辑面板控件
        private Label _editorKeyBadge;
        private Label _editorKeyTitle;
        private Label _editorKeySubTitle;
        private CheckBox _editorEnabledCheckBox;
        private TextBox _editorLabelTextBox;
        private TextBox _editorContentTextBox;
        private Label _editorStatsLabel;
        private Label _editorSaveHintLabel;
        private Button _editorClearKeyButton;

        // 底部设置区控件
        private ComboBox _toggleHotkeyComboBox;
        private ComboBox _insertModeComboBox;
        private NumericUpDown _restoreDelayNumeric;
        private CheckBox _mapNumPadCheckBox;
        private CheckBox _showFloatCheckBox;
        private CheckBox _minimizeToTrayCheckBox;
        private CheckBox _launchAtStartupCheckBox;
        private Button _importConfigButton;
        private Button _exportConfigButton;
        private Button _openConfigDirButton;

        // 底部状态栏
        private Panel _statusBarPanel;
        private Label _statusBarLabel;
        private Label _versionLabel;

        private ToolTip _toolTip;

        public bool IsHookInstalled
        {
            get { return _hookManager != null && _hookManager.IsInstalled; }
        }

        public int KeyListItemCount
        {
            get { return _keyListView != null ? _keyListView.Items.Count : 0; }
        }

        public bool IsQuickInsertEnabled
        {
            get { return _isQuickInsertEnabled; }
        }

        public MainForm(ConfigManager configManager, uint showInstanceMessage, bool smokeTestMode)
        {
            _configManager = configManager;
            _showInstanceMessage = showInstanceMessage;
            _smokeTestMode = smokeTestMode;

            InitializeIcons();
            InitializeFormChrome();
            BuildLayout();
            InitializeTrayIcon();
            InitializeRuntimeServices();
            LoadConfigAndBindUi();
        }

        private void InitializeIcons()
        {
            _activeAppIcon = IconFactory.CreateStatusIcon(true, 64);
            _inactiveAppIcon = IconFactory.CreateStatusIcon(false, 64);
            _activeTrayIcon = IconFactory.CreateStatusIcon(true, 32);
            _inactiveTrayIcon = IconFactory.CreateStatusIcon(false, 32);
        }

        private void InitializeFormChrome()
        {
            Text = "QuickInsert — 单键快速录入工具";
            Icon = _inactiveAppIcon;
            StartPosition = FormStartPosition.CenterScreen;
            AutoScaleMode = AutoScaleMode.Dpi;
            BackColor = UiTheme.PageBack;
            ForeColor = UiTheme.TextPrimary;
            Font = UiTheme.CreateFont(9.5f, FontStyle.Regular);
            MinimumSize = new Size(940, 650);
            ClientSize = new Size(1060, 730);
            KeyPreview = true;

            _toolTip = new ToolTip();
            _toolTip.InitialDelay = 300;
            _toolTip.ReshowDelay = 120;
            _toolTip.AutoPopDelay = 7000;
        }

        private void BuildLayout()
        {
            TableLayoutPanel root = new TableLayoutPanel();
            root.Dock = DockStyle.Fill;
            root.ColumnCount = 1;
            root.RowCount = 4;
            root.Padding = new Padding(14, 12, 14, 10);
            root.BackColor = UiTheme.PageBack;
            root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
            root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
            root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            root.RowStyles.Add(new RowStyle(SizeType.AutoSize));

            Control headerCard = BuildHeaderCard();
            Control workspace = BuildWorkspaceSplit();
            Control settingsCard = BuildSettingsCard();
            Control statusBar = BuildStatusBar();

            root.Controls.Add(headerCard, 0, 0);
            root.Controls.Add(workspace, 0, 1);
            root.Controls.Add(settingsCard, 0, 2);
            root.Controls.Add(statusBar, 0, 3);

            Controls.Add(root);
        }

        private Control BuildHeaderCard()
        {
            CardPanel card = new CardPanel();
            card.Dock = DockStyle.Top;
            card.AutoSize = true;
            card.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            card.Margin = new Padding(0, 0, 0, 10);
            card.Padding = new Padding(14, 10, 14, 10);

            TableLayoutPanel grid = new TableLayoutPanel();
            grid.Dock = DockStyle.Fill;
            grid.AutoSize = true;
            grid.ColumnCount = 2;
            grid.RowCount = 2;
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            grid.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            grid.RowStyles.Add(new RowStyle(SizeType.AutoSize));

            // 第一行左侧：总开关大按钮 + 热键徽章
            FlowLayoutPanel topLeft = new FlowLayoutPanel();
            topLeft.AutoSize = true;
            topLeft.WrapContents = false;
            topLeft.FlowDirection = FlowDirection.LeftToRight;
            topLeft.Margin = new Padding(0, 0, 0, 8);

            _toggleMasterButton = new Button();
            _toggleMasterButton.Size = new Size(256, 38);
            _toggleMasterButton.Font = UiTheme.CreateFont(10.5f, FontStyle.Bold);
            _toggleMasterButton.FlatStyle = FlatStyle.Flat;
            _toggleMasterButton.FlatAppearance.BorderSize = 0;
            _toggleMasterButton.Cursor = Cursors.Hand;
            _toggleMasterButton.UseVisualStyleBackColor = false;
            _toggleMasterButton.Margin = new Padding(0, 0, 12, 0);
            _toggleMasterButton.Click += delegate { ToggleQuickInsertMode(); };

            _hotkeyBadgeLabel = new Label();
            _hotkeyBadgeLabel.AutoSize = true;
            _hotkeyBadgeLabel.Font = UiTheme.CreateFont(9f, FontStyle.Bold);
            _hotkeyBadgeLabel.ForeColor = UiTheme.TextSecondary;
            _hotkeyBadgeLabel.BackColor = UiTheme.PageBack;
            _hotkeyBadgeLabel.Padding = new Padding(10, 7, 10, 7);
            _hotkeyBadgeLabel.Margin = new Padding(0, 4, 0, 0);
            _hotkeyBadgeLabel.Text = "全局热键：F8";

            topLeft.Controls.Add(_toggleMasterButton);
            topLeft.Controls.Add(_hotkeyBadgeLabel);

            // 第一行右侧：鼠标点击聚焦快捷开关
            _clickBeforeInsertCheckBox = new CheckBox();
            _clickBeforeInsertCheckBox.AutoSize = true;
            _clickBeforeInsertCheckBox.Text = "触发前先在当前鼠标位置左键点击聚焦";
            _clickBeforeInsertCheckBox.Font = UiTheme.CreateFont(9.5f, FontStyle.Bold);
            _clickBeforeInsertCheckBox.ForeColor = UiTheme.TextPrimary;
            _clickBeforeInsertCheckBox.Anchor = AnchorStyles.Right;
            _clickBeforeInsertCheckBox.Margin = new Padding(12, 8, 0, 8);
            _clickBeforeInsertCheckBox.Cursor = Cursors.Hand;
            _clickBeforeInsertCheckBox.CheckedChanged += OnGeneralSettingChanged;
            _toolTip.SetToolTip(
                _clickBeforeInsertCheckBox,
                "默认关闭。开启后，按下已配置的快录键时会先在当前鼠标指针处左键点击一下获取输入焦点，再插入映射文本。");

            // 第二行左侧：预设管理栏
            FlowLayoutPanel presetRow = new FlowLayoutPanel();
            presetRow.AutoSize = true;
            presetRow.WrapContents = false;
            presetRow.FlowDirection = FlowDirection.LeftToRight;
            presetRow.Margin = new Padding(0);

            Label presetTitle = new Label();
            presetTitle.AutoSize = true;
            presetTitle.Text = "当前预设：";
            presetTitle.ForeColor = UiTheme.TextSecondary;
            presetTitle.Margin = new Padding(0, 6, 4, 0);

            _presetComboBox = new ComboBox();
            _presetComboBox.DropDownStyle = ComboBoxStyle.DropDownList;
            _presetComboBox.Width = 200;
            _presetComboBox.Margin = new Padding(0, 2, 8, 0);
            _presetComboBox.SelectedIndexChanged += OnPresetSelectionChanged;

            _newPresetButton = CreateCompactButton("新建", 58);
            _newPresetButton.Click += OnNewPresetClicked;

            _renamePresetButton = CreateCompactButton("重命名", 68);
            _renamePresetButton.Click += OnRenamePresetClicked;

            _clonePresetButton = CreateCompactButton("复制", 58);
            _clonePresetButton.Click += OnClonePresetClicked;

            _deletePresetButton = CreateCompactButton("删除", 58);
            _deletePresetButton.ForeColor = UiTheme.DangerText;
            _deletePresetButton.Click += OnDeletePresetClicked;

            presetRow.Controls.Add(presetTitle);
            presetRow.Controls.Add(_presetComboBox);
            presetRow.Controls.Add(_newPresetButton);
            presetRow.Controls.Add(_renamePresetButton);
            presetRow.Controls.Add(_clonePresetButton);
            presetRow.Controls.Add(_deletePresetButton);

            // 第二行右侧：载入演示预设按钮
            _loadDemoButton = CreateCompactButton("载入演示预设", 116);
            _loadDemoButton.Anchor = AnchorStyles.Right;
            _loadDemoButton.Margin = new Padding(12, 1, 0, 0);
            _loadDemoButton.ForeColor = UiTheme.AccentBlue;
            _loadDemoButton.Click += OnLoadDemoPresetClicked;
            _toolTip.SetToolTip(
                _loadDemoButton,
                "新增一组包含中文多行、花样符号与 Emoji 的演示预设，不会覆盖您当前的预设。");

            grid.Controls.Add(topLeft, 0, 0);
            grid.Controls.Add(_clickBeforeInsertCheckBox, 1, 0);
            grid.Controls.Add(presetRow, 0, 1);
            grid.Controls.Add(_loadDemoButton, 1, 1);

            card.Controls.Add(grid);
            return card;
        }

        private Control BuildWorkspaceSplit()
        {
            _workspaceSplit = new SplitContainer();
            _workspaceSplit.Dock = DockStyle.Fill;
            _workspaceSplit.Margin = new Padding(0, 0, 0, 10);
            _workspaceSplit.BackColor = UiTheme.PageBack;
            _workspaceSplit.SplitterWidth = 10;

            _workspaceSplit.Panel1.Controls.Add(BuildKeyListCard());
            _workspaceSplit.Panel2.Controls.Add(BuildKeyEditorCard());

            return _workspaceSplit;
        }

        private void ApplySafeWorkspaceSplitLayout()
        {
            if (_workspaceSplit == null || _workspaceSplit.IsDisposed)
            {
                return;
            }

            int width = _workspaceSplit.Width;
            if (width <= _workspaceSplit.SplitterWidth + 80)
            {
                return;
            }

            int safeMin = Math.Min(340, (width - _workspaceSplit.SplitterWidth) / 3);
            if (safeMin < 100)
            {
                safeMin = 100;
            }

            int desired = (int)(width * 0.46);
            int maxAllowed = width - _workspaceSplit.SplitterWidth - safeMin;
            if (desired < safeMin) desired = safeMin;
            if (desired > maxAllowed) desired = maxAllowed;

            _workspaceSplit.Panel1MinSize = safeMin;
            _workspaceSplit.Panel2MinSize = safeMin;
            if (desired >= safeMin && desired <= maxAllowed)
            {
                _workspaceSplit.SplitterDistance = desired;
            }
        }

        private Control BuildKeyListCard()
        {
            CardPanel card = new CardPanel();
            card.Dock = DockStyle.Fill;
            card.Padding = new Padding(12, 12, 12, 12);

            TableLayoutPanel layout = new TableLayoutPanel();
            layout.Dock = DockStyle.Fill;
            layout.ColumnCount = 1;
            layout.RowCount = 3;
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));

            // 筛选按钮行
            FlowLayoutPanel filterPanel = new FlowLayoutPanel();
            filterPanel.Dock = DockStyle.Fill;
            filterPanel.AutoSize = true;
            filterPanel.WrapContents = true;
            filterPanel.Margin = new Padding(0, 0, 0, 8);

            _filterAllButton = CreateFilterButton("全部 (36)", KeyFilterMode.All);
            _filterConfiguredButton = CreateFilterButton("已配置 (0)", KeyFilterMode.Configured);
            _filterDigitsButton = CreateFilterButton("数字 1-9,0", KeyFilterMode.Digits);
            _filterLettersButton = CreateFilterButton("字母 A-Z", KeyFilterMode.Letters);

            filterPanel.Controls.Add(_filterAllButton);
            filterPanel.Controls.Add(_filterConfiguredButton);
            filterPanel.Controls.Add(_filterDigitsButton);
            filterPanel.Controls.Add(_filterLettersButton);

            // 搜索栏
            TableLayoutPanel searchPanel = new TableLayoutPanel();
            searchPanel.Dock = DockStyle.Fill;
            searchPanel.AutoSize = true;
            searchPanel.ColumnCount = 3;
            searchPanel.RowCount = 1;
            searchPanel.Margin = new Padding(0, 0, 0, 8);
            searchPanel.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            searchPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
            searchPanel.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));

            Label searchLabel = new Label();
            searchLabel.AutoSize = true;
            searchLabel.Text = "筛选：";
            searchLabel.ForeColor = UiTheme.TextSecondary;
            searchLabel.Margin = new Padding(0, 5, 6, 0);

            _searchTextBox = new TextBox();
            _searchTextBox.Dock = DockStyle.Fill;
            _searchTextBox.Margin = new Padding(0, 1, 6, 0);
            _searchTextBox.TextChanged += delegate { RebuildKeyListView(); };
            _toolTip.SetToolTip(_searchTextBox, "按按键名、备注或映射内容关键字过滤");

            _clearSearchButton = CreateCompactButton("清除", 54);
            _clearSearchButton.Height = 25;
            _clearSearchButton.Margin = new Padding(0);
            _clearSearchButton.Click += delegate
            {
                _searchTextBox.Text = string.Empty;
                _searchTextBox.Focus();
            };

            searchPanel.Controls.Add(searchLabel, 0, 0);
            searchPanel.Controls.Add(_searchTextBox, 1, 0);
            searchPanel.Controls.Add(_clearSearchButton, 2, 0);

            // 键位列表
            _keyListView = new DoubleBufferedListView();
            _keyListView.Dock = DockStyle.Fill;
            _keyListView.View = View.Details;
            _keyListView.FullRowSelect = true;
            _keyListView.MultiSelect = false;
            _keyListView.HideSelection = false;
            _keyListView.OwnerDraw = true;
            _keyListView.BorderStyle = BorderStyle.FixedSingle;
            _keyListView.HeaderStyle = ColumnHeaderStyle.Nonclickable;
            _keyListView.BackColor = Color.White;

            // 使用空 SmallImageList 统一撑开每行高度，在高分屏下更美观舒展
            ImageList rowHeightSpacer = new ImageList();
            rowHeightSpacer.ImageSize = new Size(1, 34);
            _keyListView.SmallImageList = rowHeightSpacer;

            _keyListView.Columns.Add("按键", 60, HorizontalAlignment.Center);
            _keyListView.Columns.Add("备注", 104, HorizontalAlignment.Left);
            _keyListView.Columns.Add("映射内容预览", 200, HorizontalAlignment.Left);
            _keyListView.Columns.Add("状态", 66, HorizontalAlignment.Center);

            _keyListView.DrawColumnHeader += OnKeyListDrawColumnHeader;
            _keyListView.DrawItem += OnKeyListDrawItem;
            _keyListView.DrawSubItem += OnKeyListDrawSubItem;
            _keyListView.SelectedIndexChanged += OnKeyListSelectedIndexChanged;
            _keyListView.DoubleClick += OnKeyListDoubleClicked;
            _keyListView.Resize += delegate { AdjustKeyListColumns(); };

            layout.Controls.Add(filterPanel, 0, 0);
            layout.Controls.Add(searchPanel, 0, 1);
            layout.Controls.Add(_keyListView, 0, 2);

            card.Controls.Add(layout);
            return card;
        }

        private Control BuildKeyEditorCard()
        {
            CardPanel card = new CardPanel();
            card.Dock = DockStyle.Fill;
            card.Padding = new Padding(16, 14, 16, 14);

            TableLayoutPanel layout = new TableLayoutPanel();
            layout.Dock = DockStyle.Fill;
            layout.ColumnCount = 1;
            layout.RowCount = 6;
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));

            // 头部：按键徽章 + 标题 + 启用勾选
            TableLayoutPanel headerRow = new TableLayoutPanel();
            headerRow.Dock = DockStyle.Fill;
            headerRow.AutoSize = true;
            headerRow.ColumnCount = 3;
            headerRow.RowCount = 1;
            headerRow.Margin = new Padding(0, 0, 0, 12);
            headerRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            headerRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
            headerRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));

            _editorKeyBadge = new Label();
            _editorKeyBadge.Size = new Size(44, 44);
            _editorKeyBadge.TextAlign = ContentAlignment.MiddleCenter;
            _editorKeyBadge.Font = UiTheme.CreateFont(15f, FontStyle.Bold);
            _editorKeyBadge.BackColor = UiTheme.AccentBlue;
            _editorKeyBadge.ForeColor = Color.White;
            _editorKeyBadge.Margin = new Padding(0, 0, 12, 0);
            _editorKeyBadge.Text = "1";

            Panel titleBox = new Panel();
            titleBox.Dock = DockStyle.Fill;
            titleBox.Height = 44;

            _editorKeyTitle = new Label();
            _editorKeyTitle.AutoSize = true;
            _editorKeyTitle.Font = UiTheme.CreateFont(11.5f, FontStyle.Bold);
            _editorKeyTitle.ForeColor = UiTheme.TextPrimary;
            _editorKeyTitle.Location = new Point(0, 1);
            _editorKeyTitle.Text = "按键 1";

            _editorKeySubTitle = new Label();
            _editorKeySubTitle.AutoSize = true;
            _editorKeySubTitle.Font = UiTheme.CreateFont(8.5f, FontStyle.Regular);
            _editorKeySubTitle.ForeColor = UiTheme.TextSecondary;
            _editorKeySubTitle.Location = new Point(0, 24);
            _editorKeySubTitle.Text = "对应主键 1 与小键盘 1";

            titleBox.Controls.Add(_editorKeyTitle);
            titleBox.Controls.Add(_editorKeySubTitle);

            _editorEnabledCheckBox = new CheckBox();
            _editorEnabledCheckBox.AutoSize = true;
            _editorEnabledCheckBox.Text = "启用此键位映射";
            _editorEnabledCheckBox.Font = UiTheme.CreateFont(9.5f, FontStyle.Bold);
            _editorEnabledCheckBox.ForeColor = UiTheme.TextPrimary;
            _editorEnabledCheckBox.Anchor = AnchorStyles.Right;
            _editorEnabledCheckBox.Margin = new Padding(8, 12, 0, 0);
            _editorEnabledCheckBox.Cursor = Cursors.Hand;
            _editorEnabledCheckBox.CheckedChanged += OnEditorFieldChanged;

            headerRow.Controls.Add(_editorKeyBadge, 0, 0);
            headerRow.Controls.Add(titleBox, 1, 0);
            headerRow.Controls.Add(_editorEnabledCheckBox, 2, 0);

            // 备注标签
            Label labelCaption = new Label();
            labelCaption.AutoSize = true;
            labelCaption.Text = "备注名称（可选，方便快速识别）";
            labelCaption.ForeColor = UiTheme.TextSecondary;
            labelCaption.Margin = new Padding(0, 0, 0, 4);

            _editorLabelTextBox = new TextBox();
            _editorLabelTextBox.Dock = DockStyle.Fill;
            _editorLabelTextBox.MaxLength = 40;
            _editorLabelTextBox.Margin = new Padding(0, 0, 0, 12);
            _editorLabelTextBox.TextChanged += OnEditorFieldChanged;

            // 映射内容编辑区
            Label contentCaption = new Label();
            contentCaption.AutoSize = true;
            contentCaption.Text = "映射文本内容（支持中文、多行换行、花样字体/特殊符号与 Emoji，修改即时生效）";
            contentCaption.ForeColor = UiTheme.TextSecondary;
            contentCaption.Margin = new Padding(0, 0, 0, 4);

            _editorContentTextBox = new TextBox();
            _editorContentTextBox.Dock = DockStyle.Fill;
            _editorContentTextBox.Multiline = true;
            _editorContentTextBox.AcceptsReturn = true;
            _editorContentTextBox.AcceptsTab = true;
            _editorContentTextBox.WordWrap = true;
            _editorContentTextBox.ScrollBars = ScrollBars.Vertical;
            _editorContentTextBox.Font = UiTheme.CreateFont(10.5f, FontStyle.Regular);
            _editorContentTextBox.Margin = new Padding(0, 0, 0, 10);
            _editorContentTextBox.TextChanged += OnEditorContentChanged;
            _editorContentTextBox.KeyDown += OnEditorContentKeyDown;

            // 底部统计与按钮栏
            TableLayoutPanel footerRow = new TableLayoutPanel();
            footerRow.Dock = DockStyle.Fill;
            footerRow.AutoSize = true;
            footerRow.ColumnCount = 3;
            footerRow.RowCount = 1;
            footerRow.Margin = new Padding(0);
            footerRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            footerRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
            footerRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));

            _editorStatsLabel = new Label();
            _editorStatsLabel.AutoSize = true;
            _editorStatsLabel.ForeColor = UiTheme.TextSecondary;
            _editorStatsLabel.Margin = new Padding(0, 6, 12, 0);
            _editorStatsLabel.Text = "共 0 字符 · 0 行";

            _editorSaveHintLabel = new Label();
            _editorSaveHintLabel.AutoSize = true;
            _editorSaveHintLabel.ForeColor = UiTheme.AccentGreen;
            _editorSaveHintLabel.Margin = new Padding(0, 6, 8, 0);
            _editorSaveHintLabel.Text = "已自动保存";

            _editorClearKeyButton = CreateCompactButton("清空当前键位", 108);
            _editorClearKeyButton.ForeColor = UiTheme.DangerText;
            _editorClearKeyButton.Margin = new Padding(0);
            _editorClearKeyButton.Click += OnClearCurrentKeyClicked;

            footerRow.Controls.Add(_editorStatsLabel, 0, 0);
            footerRow.Controls.Add(_editorSaveHintLabel, 1, 0);
            footerRow.Controls.Add(_editorClearKeyButton, 2, 0);

            layout.Controls.Add(headerRow, 0, 0);
            layout.Controls.Add(labelCaption, 0, 1);
            layout.Controls.Add(_editorLabelTextBox, 0, 2);
            layout.Controls.Add(contentCaption, 0, 3);
            layout.Controls.Add(_editorContentTextBox, 0, 4);
            layout.Controls.Add(footerRow, 0, 5);

            card.Controls.Add(layout);
            return card;
        }

        private Control BuildSettingsCard()
        {
            CardPanel card = new CardPanel();
            card.Dock = DockStyle.Top;
            card.AutoSize = true;
            card.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            card.Margin = new Padding(0, 0, 0, 8);
            card.Padding = new Padding(14, 9, 14, 9);

            TableLayoutPanel rows = new TableLayoutPanel();
            rows.Dock = DockStyle.Fill;
            rows.AutoSize = true;
            rows.ColumnCount = 1;
            rows.RowCount = 2;
            rows.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
            rows.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            rows.RowStyles.Add(new RowStyle(SizeType.AutoSize));

            // 设置第 1 行：热键、插入模式、恢复延迟、导入导出
            FlowLayoutPanel row1 = new FlowLayoutPanel();
            row1.Dock = DockStyle.Fill;
            row1.AutoSize = true;
            row1.WrapContents = true;
            row1.Margin = new Padding(0, 0, 0, 6);

            Label hotkeyLabel = CreateSettingLabel("总开关热键：");
            _toggleHotkeyComboBox = new ComboBox();
            _toggleHotkeyComboBox.DropDownStyle = ComboBoxStyle.DropDownList;
            _toggleHotkeyComboBox.Width = 112;
            _toggleHotkeyComboBox.Margin = new Padding(0, 1, 14, 0);
            IList<ToggleHotkeyOption> hotkeyOptions = KeyCatalog.GetToggleHotkeys();
            for (int i = 0; i < hotkeyOptions.Count; i++)
            {
                _toggleHotkeyComboBox.Items.Add(hotkeyOptions[i]);
            }
            _toggleHotkeyComboBox.SelectedIndexChanged += OnGeneralSettingChanged;

            Label modeLabel = CreateSettingLabel("插入方式：");
            _insertModeComboBox = new ComboBox();
            _insertModeComboBox.DropDownStyle = ComboBoxStyle.DropDownList;
            _insertModeComboBox.Width = 178;
            _insertModeComboBox.Margin = new Padding(0, 1, 14, 0);
            _insertModeComboBox.Items.Add("剪贴板保护粘贴（推荐）");
            _insertModeComboBox.Items.Add("Unicode 直接键入");
            _insertModeComboBox.SelectedIndexChanged += OnGeneralSettingChanged;

            Label delayLabel = CreateSettingLabel("恢复延迟(ms)：");
            _restoreDelayNumeric = new NumericUpDown();
            _restoreDelayNumeric.Minimum = 30;
            _restoreDelayNumeric.Maximum = 2000;
            _restoreDelayNumeric.Increment = 10;
            _restoreDelayNumeric.Width = 68;
            _restoreDelayNumeric.Margin = new Padding(0, 1, 16, 0);
            _restoreDelayNumeric.ValueChanged += OnGeneralSettingChanged;
            _toolTip.SetToolTip(
                _restoreDelayNumeric,
                "剪贴板保护粘贴发送 Ctrl+V 后等待多久恢复原剪贴板内容（默认 150ms）。");

            _importConfigButton = CreateCompactButton("导入 JSON", 84);
            _importConfigButton.Click += OnImportConfigClicked;

            _exportConfigButton = CreateCompactButton("导出 JSON", 84);
            _exportConfigButton.Click += OnExportConfigClicked;

            _openConfigDirButton = CreateCompactButton("打开配置目录", 104);
            _openConfigDirButton.Click += OnOpenConfigDirectoryClicked;

            row1.Controls.Add(hotkeyLabel);
            row1.Controls.Add(_toggleHotkeyComboBox);
            row1.Controls.Add(modeLabel);
            row1.Controls.Add(_insertModeComboBox);
            row1.Controls.Add(delayLabel);
            row1.Controls.Add(_restoreDelayNumeric);
            row1.Controls.Add(_importConfigButton);
            row1.Controls.Add(_exportConfigButton);
            row1.Controls.Add(_openConfigDirButton);

            // 设置第 2 行：4 个常用开关
            FlowLayoutPanel row2 = new FlowLayoutPanel();
            row2.Dock = DockStyle.Fill;
            row2.AutoSize = true;
            row2.WrapContents = true;
            row2.Margin = new Padding(0);

            _mapNumPadCheckBox = CreateSettingCheckBox("小键盘 0–9 同步映射");
            _showFloatCheckBox = CreateSettingCheckBox("开启时显示右下角迷你浮标");
            _minimizeToTrayCheckBox = CreateSettingCheckBox("关闭窗口时最小化到系统托盘");
            _launchAtStartupCheckBox = CreateSettingCheckBox("开机自动启动");
            _launchAtStartupCheckBox.CheckedChanged -= OnGeneralSettingChanged;
            _launchAtStartupCheckBox.CheckedChanged += OnLaunchAtStartupChanged;

            row2.Controls.Add(_mapNumPadCheckBox);
            row2.Controls.Add(_showFloatCheckBox);
            row2.Controls.Add(_minimizeToTrayCheckBox);
            row2.Controls.Add(_launchAtStartupCheckBox);

            rows.Controls.Add(row1, 0, 0);
            rows.Controls.Add(row2, 0, 1);

            card.Controls.Add(rows);
            return card;
        }

        private Control BuildStatusBar()
        {
            _statusBarPanel = new Panel();
            _statusBarPanel.Dock = DockStyle.Fill;
            _statusBarPanel.Height = 32;
            _statusBarPanel.BackColor = Color.FromArgb(234, 239, 246);
            _statusBarPanel.Padding = new Padding(10, 0, 10, 0);
            _statusBarPanel.Margin = new Padding(0);

            _versionLabel = new Label();
            _versionLabel.AutoSize = true;
            _versionLabel.Dock = DockStyle.Right;
            _versionLabel.TextAlign = ContentAlignment.MiddleRight;
            _versionLabel.ForeColor = UiTheme.TextMuted;
            _versionLabel.Font = UiTheme.CreateFont(8.5f, FontStyle.Regular);
            _versionLabel.Text = "QuickInsert v1.0";

            _statusBarLabel = new Label();
            _statusBarLabel.Dock = DockStyle.Fill;
            _statusBarLabel.TextAlign = ContentAlignment.MiddleLeft;
            _statusBarLabel.ForeColor = UiTheme.TextSecondary;
            _statusBarLabel.Font = UiTheme.CreateFont(9f, FontStyle.Regular);
            _statusBarLabel.AutoEllipsis = true;
            _statusBarLabel.Text = "就绪";

            _statusBarPanel.Controls.Add(_statusBarLabel);
            _statusBarPanel.Controls.Add(_versionLabel);
            return _statusBarPanel;
        }

        private void InitializeTrayIcon()
        {
            _trayMenu = new ContextMenuStrip();

            _trayToggleItem = new ToolStripMenuItem();
            _trayToggleItem.Font = UiTheme.CreateFont(9f, FontStyle.Bold);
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
            _decisionEngine = new HookDecisionEngine(null);
            _textInserter = new TextInserter();
            _textInserter.ErrorOccurred += OnTextInserterError;

            _hookManager = new KeyboardHookManager(_decisionEngine);
            _hookManager.ToggleRequested += OnHookToggleRequested;
            _hookManager.InsertRequested += OnHookInsertRequested;

            _floatingForm = new FloatingStatusForm();
            _floatingForm.PositionCommitted += OnFloatingPositionCommitted;

            _saveDebounceTimer = new Timer();
            _saveDebounceTimer.Interval = 250;
            _saveDebounceTimer.Tick += delegate
            {
                _saveDebounceTimer.Stop();
                FlushConfigToDisk();
            };

            _focusPollTimer = new Timer();
            _focusPollTimer.Interval = 250;
            _focusPollTimer.Tick += OnFocusPollTick;
        }

        private void LoadConfigAndBindUi()
        {
            ConfigLoadResult loadResult = _configManager.Load();
            _config = loadResult.Config;

            if (!_smokeTestMode)
            {
                // 同步系统开机自启真实状态
                _config.LaunchAtStartup = StartupManager.IsEnabled();
            }

            if (loadResult.RecoveredFromCorruption && !string.IsNullOrEmpty(loadResult.WarningMessage))
            {
                _lastStatusAlert = loadResult.WarningMessage;
            }

            BindConfigToControls();
            _floatingForm.ApplySavedPosition(_config.FloatX, _config.FloatY);
            SyncDecisionSnapshot();
            RefreshMasterStateUi();
        }

        protected override void OnLoad(EventArgs e)
        {
            base.OnLoad(e);
            ApplySafeWorkspaceSplitLayout();
            AdjustKeyListColumns();

            try
            {
                _hookManager.Install();
            }
            catch (Exception ex)
            {
                _lastStatusAlert = "全局键盘钩子安装失败：" + ex.Message;
                UpdateStatusBar();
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
            UpdateStatusBar();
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
            FlushConfigToDisk();

            if (!_smokeTestMode &&
                !_allowRealExit &&
                e.CloseReason == CloseReason.UserClosing &&
                _config != null &&
                _config.MinimizeToTrayOnClose)
            {
                e.Cancel = true;
                Hide();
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

        /// <summary>
        /// 供 --smoke-test 模式调用的真机初始化自检，不弹窗、不留副作用。
        /// </summary>
        public void RunSmokeSelfCheck()
        {
            if (!IsHookInstalled)
            {
                throw new InvalidOperationException("全局键盘钩子未能成功安装。");
            }
            if (KeyListItemCount != 36)
            {
                throw new InvalidOperationException("期望加载 36 个按键配置项，实际为 " + KeyListItemCount);
            }
            if (_activeTrayIcon == null || _inactiveTrayIcon == null || _trayIcon == null || _trayMenu == null)
            {
                throw new InvalidOperationException("系统托盘与动态矢量图标初始化不完整。");
            }

            // 验证浮标窗口句柄与无焦点状态更新正常
            _floatingForm.UpdateStatus("默认预设", "F8", false);
            _floatingForm.CreateControl();

            // 验证开启与关闭总开关、浮标显隐、快照切换均无异常
            SetQuickInsertEnabled(true);
            if (!_isQuickInsertEnabled)
            {
                throw new InvalidOperationException("无法开启单键快录模式。");
            }
            SetQuickInsertEnabled(false);
            if (_isQuickInsertEnabled)
            {
                throw new InvalidOperationException("无法关闭单键快录模式。");
            }

            // 验证载入演示预设、切换预设并落盘到临时配置
            PresetGroup demo = ConfigManager.CreateDemoPreset(_config.Presets);
            _config.Presets.Add(demo);
            SwitchActivePreset(demo.Id);

            ConfigLoadResult reloaded = _configManager.Load();
            if (reloaded.Config == null || reloaded.Config.Presets.Count < 2)
            {
                throw new InvalidOperationException("配置保存后重新加载校验失败。");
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

            if (_saveDebounceTimer != null)
            {
                _saveDebounceTimer.Stop();
                _saveDebounceTimer.Dispose();
                _saveDebounceTimer = null;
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

            DisposeIconSafe(ref _activeAppIcon);
            DisposeIconSafe(ref _inactiveAppIcon);
            DisposeIconSafe(ref _activeTrayIcon);
            DisposeIconSafe(ref _inactiveTrayIcon);
        }

        private static void DisposeIconSafe(ref Icon icon)
        {
            if (icon != null)
            {
                icon.Dispose();
                icon = null;
            }
        }

        public void RestoreAndActivateWindow()
        {
            if (!Visible)
            {
                Show();
            }
            if (WindowState == FormWindowState.Minimized)
            {
                WindowState = FormWindowState.Normal;
            }
            TopMost = true;
            TopMost = false;
            Activate();
        }

        private void ToggleQuickInsertMode()
        {
            SetQuickInsertEnabled(!_isQuickInsertEnabled);
        }

        private void SetQuickInsertEnabled(bool enabled)
        {
            if (InvokeRequired)
            {
                BeginInvoke(new Action<bool>(SetQuickInsertEnabled), enabled);
                return;
            }

            _isQuickInsertEnabled = enabled;
            if (!enabled)
            {
                _decisionEngine.ResetPressedState();
            }
            SyncDecisionSnapshot();
            RefreshMasterStateUi();
        }

        private void SyncDecisionSnapshot()
        {
            if (_decisionEngine == null || _config == null)
            {
                return;
            }
            _decisionEngine.UpdateSnapshot(TriggerSnapshot.FromConfig(_config, _isQuickInsertEnabled));
        }

        private void RefreshMasterStateUi()
        {
            string hotkeyLabel = KeyCatalog.GetToggleHotkeyShortLabel(_config != null ? _config.ToggleHotkey : null);
            PresetGroup activePreset = _config != null ? _config.GetActivePreset() : null;
            string presetName = activePreset != null ? activePreset.Name : "默认预设";

            _hotkeyBadgeLabel.Text = "全局热键：" + hotkeyLabel;

            if (_isQuickInsertEnabled)
            {
                _toggleMasterButton.Text = "● 单键快录已开启（点击关闭）";
                _toggleMasterButton.BackColor = UiTheme.AccentGreen;
                _toggleMasterButton.ForeColor = Color.White;
                _toggleMasterButton.FlatAppearance.MouseOverBackColor = UiTheme.AccentGreenHover;
                _toggleMasterButton.FlatAppearance.MouseDownBackColor = Color.FromArgb(22, 101, 52);

                Icon = _activeAppIcon;
                if (_trayIcon != null)
                {
                    _trayIcon.Icon = _activeTrayIcon;
                    _trayIcon.Text = TruncateTrayTooltip(string.Format("QuickInsert [开启] · {0} · {1}关闭", presetName, hotkeyLabel));
                }
                if (_trayToggleItem != null)
                {
                    _trayToggleItem.Text = string.Format("关闭单键快录 ({0})", hotkeyLabel);
                    _trayToggleItem.Checked = true;
                }
            }
            else
            {
                _toggleMasterButton.Text = "○ 单键快录已关闭（点击开启）";
                _toggleMasterButton.BackColor = UiTheme.OffButtonBack;
                _toggleMasterButton.ForeColor = Color.White;
                _toggleMasterButton.FlatAppearance.MouseOverBackColor = UiTheme.OffButtonHover;
                _toggleMasterButton.FlatAppearance.MouseDownBackColor = Color.FromArgb(15, 23, 42);

                Icon = _inactiveAppIcon;
                if (_trayIcon != null)
                {
                    _trayIcon.Icon = _inactiveTrayIcon;
                    _trayIcon.Text = TruncateTrayTooltip(string.Format("QuickInsert [关闭] · {0} · {1}开启", presetName, hotkeyLabel));
                }
                if (_trayToggleItem != null)
                {
                    _trayToggleItem.Text = string.Format("开启单键快录 ({0})", hotkeyLabel);
                    _trayToggleItem.Checked = false;
                }
            }

            UpdateFloatingIndicator();
            UpdateStatusBar();
        }

        private void UpdateFloatingIndicator()
        {
            if (_floatingForm == null || _config == null)
            {
                return;
            }

            if (_isQuickInsertEnabled && _config.ShowFloatingIndicator)
            {
                PresetGroup activePreset = _config.GetActivePreset();
                string presetName = activePreset != null ? activePreset.Name : "默认预设";
                string hotkeyLabel = KeyCatalog.GetToggleHotkeyShortLabel(_config.ToggleHotkey);
                _floatingForm.UpdateStatus(presetName, hotkeyLabel, _isSelfForeground);

                if (!_smokeTestMode)
                {
                    _floatingForm.ShowNoActivate();
                }
            }
            else
            {
                _floatingForm.HideSafely();
            }
        }

        private void UpdateStatusBar()
        {
            if (_statusBarPanel == null || _statusBarLabel == null || _config == null)
            {
                return;
            }

            if (_isQuickInsertEnabled && _isSelfForeground)
            {
                _statusBarPanel.BackColor = UiTheme.WarnBack;
                _statusBarLabel.ForeColor = UiTheme.WarnText;
                _statusBarLabel.Text = "⚠ 当前焦点在本程序窗口，单键拦截已自动暂停，可安全编辑映射内容；切换到其他输入框后单键快录立即生效";
                return;
            }

            if (!string.IsNullOrEmpty(_lastStatusAlert))
            {
                _statusBarPanel.BackColor = UiTheme.WarnBack;
                _statusBarLabel.ForeColor = UiTheme.WarnText;
                _statusBarLabel.Text = "⚠ " + _lastStatusAlert;
                return;
            }

            PresetGroup preset = _config.GetActivePreset();
            int activeCount = preset != null ? preset.CountActive() : 0;
            string modeText = _isQuickInsertEnabled ? "已开启" : "已关闭";

            _statusBarPanel.BackColor = Color.FromArgb(234, 239, 246);
            _statusBarLabel.ForeColor = UiTheme.TextSecondary;
            _statusBarLabel.Text = string.Format(
                "快录状态：{0}  ·  当前预设：{1}（已启用 {2} / 36 键）  ·  配置文件：{3}",
                modeText,
                preset != null ? preset.Name : "默认预设",
                activeCount,
                Path.GetFileName(_configManager.ConfigFilePath));
        }

        private void BindConfigToControls()
        {
            _suppressUiEvents = true;
            try
            {
                RebuildPresetSelectors();

                _clickBeforeInsertCheckBox.Checked = _config.ClickBeforeInsert;
                _mapNumPadCheckBox.Checked = _config.MapNumPadDigits;
                _showFloatCheckBox.Checked = _config.ShowFloatingIndicator;
                _minimizeToTrayCheckBox.Checked = _config.MinimizeToTrayOnClose;
                _launchAtStartupCheckBox.Checked = _config.LaunchAtStartup;

                string normalizedHotkey = KeyCatalog.NormalizeToggleHotkeyName(_config.ToggleHotkey);
                for (int i = 0; i < _toggleHotkeyComboBox.Items.Count; i++)
                {
                    ToggleHotkeyOption opt = _toggleHotkeyComboBox.Items[i] as ToggleHotkeyOption;
                    if (opt != null && string.Equals(opt.Name, normalizedHotkey, StringComparison.OrdinalIgnoreCase))
                    {
                        _toggleHotkeyComboBox.SelectedIndex = i;
                        break;
                    }
                }

                _insertModeComboBox.SelectedIndex = _config.GetInsertMode() == InsertMode.UnicodeTyping ? 1 : 0;
                int delay = _config.ClipboardRestoreDelayMs;
                if (delay < (int)_restoreDelayNumeric.Minimum) delay = (int)_restoreDelayNumeric.Minimum;
                if (delay > (int)_restoreDelayNumeric.Maximum) delay = (int)_restoreDelayNumeric.Maximum;
                _restoreDelayNumeric.Value = delay;
                _restoreDelayNumeric.Enabled = (_config.GetInsertMode() == InsertMode.ClipboardPaste);
            }
            finally
            {
                _suppressUiEvents = false;
            }

            UpdateFilterButtonsVisual();
            RebuildKeyListView();
            LoadSelectedKeyIntoEditor();
        }

        private void RebuildPresetSelectors()
        {
            _presetComboBox.Items.Clear();
            int selectedIdx = 0;
            for (int i = 0; i < _config.Presets.Count; i++)
            {
                PresetGroup group = _config.Presets[i];
                _presetComboBox.Items.Add(group);
                if (string.Equals(group.Id, _config.ActivePresetId, StringComparison.OrdinalIgnoreCase))
                {
                    selectedIdx = i;
                }
            }
            if (_presetComboBox.Items.Count > 0)
            {
                _presetComboBox.SelectedIndex = selectedIdx;
            }

            RebuildTrayPresetMenu();
        }

        private void RebuildTrayPresetMenu()
        {
            if (_trayPresetMenuItem == null || _config == null)
            {
                return;
            }

            _trayPresetMenuItem.DropDownItems.Clear();
            for (int i = 0; i < _config.Presets.Count; i++)
            {
                PresetGroup group = _config.Presets[i];
                string capturedId = group.Id;
                ToolStripMenuItem item = new ToolStripMenuItem(group.Name);
                item.Checked = string.Equals(group.Id, _config.ActivePresetId, StringComparison.OrdinalIgnoreCase);
                item.Click += delegate { SwitchActivePreset(capturedId); };
                _trayPresetMenuItem.DropDownItems.Add(item);
            }
        }

        private void SwitchActivePreset(string presetId)
        {
            FlushConfigToDisk();
            _config.ActivePresetId = presetId;
            _config.Normalize();
            ScheduleConfigSave(true);

            _suppressUiEvents = true;
            try
            {
                RebuildPresetSelectors();
            }
            finally
            {
                _suppressUiEvents = false;
            }

            RebuildKeyListView();
            LoadSelectedKeyIntoEditor();
            SyncDecisionSnapshot();
            RefreshMasterStateUi();
        }

        private void RebuildKeyListView()
        {
            if (_config == null || _keyListView == null)
            {
                return;
            }

            PresetGroup preset = _config.GetActivePreset();
            string keyword = _searchTextBox != null ? _searchTextBox.Text.Trim() : string.Empty;
            IList<KeyDefinition> allKeys = KeyCatalog.GetAllKeys();

            UpdateFilterButtonsCounts(preset);

            _keyListView.BeginUpdate();
            try
            {
                _keyListView.Items.Clear();
                ListViewItem itemToSelect = null;

                for (int i = 0; i < allKeys.Count; i++)
                {
                    KeyDefinition def = allKeys[i];
                    KeyMapping mapping = preset.FindMapping(def.KeyId);

                    if (!MatchesFilter(def, mapping, _currentFilter))
                    {
                        continue;
                    }
                    if (!MatchesKeyword(def, mapping, keyword))
                    {
                        continue;
                    }

                    ListViewItem lvi = CreateKeyListItem(def, mapping);
                    _keyListView.Items.Add(lvi);

                    if (string.Equals(def.KeyId, _selectedKeyId, StringComparison.OrdinalIgnoreCase))
                    {
                        itemToSelect = lvi;
                    }
                }

                if (itemToSelect == null && _keyListView.Items.Count > 0)
                {
                    itemToSelect = _keyListView.Items[0];
                    _selectedKeyId = (string)itemToSelect.Tag;
                }

                if (itemToSelect != null)
                {
                    itemToSelect.Selected = true;
                    itemToSelect.Focused = true;
                }
            }
            finally
            {
                _keyListView.EndUpdate();
            }

            AdjustKeyListColumns();
        }

        private static bool MatchesFilter(KeyDefinition def, KeyMapping mapping, KeyFilterMode filter)
        {
            switch (filter)
            {
                case KeyFilterMode.Configured:
                    return mapping != null && mapping.HasEffectiveContent();
                case KeyFilterMode.Digits:
                    return def.IsDigit;
                case KeyFilterMode.Letters:
                    return !def.IsDigit;
                default:
                    return true;
            }
        }

        private static bool MatchesKeyword(KeyDefinition def, KeyMapping mapping, string keyword)
        {
            if (string.IsNullOrEmpty(keyword))
            {
                return true;
            }

            if (def.KeyId.IndexOf(keyword, StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return true;
            }
            if (mapping != null)
            {
                if (!string.IsNullOrEmpty(mapping.Label) &&
                    mapping.Label.IndexOf(keyword, StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    return true;
                }
                if (!string.IsNullOrEmpty(mapping.Content) &&
                    mapping.Content.IndexOf(keyword, StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    return true;
                }
            }
            return false;
        }

        private static ListViewItem CreateKeyListItem(KeyDefinition def, KeyMapping mapping)
        {
            ListViewItem item = new ListViewItem(def.KeyId);
            item.Tag = def.KeyId;
            item.SubItems.Add(mapping != null ? (mapping.Label ?? string.Empty) : string.Empty);
            item.SubItems.Add(FormatPreviewText(mapping != null ? mapping.Content : string.Empty));
            item.SubItems.Add(FormatStatusText(mapping));
            return item;
        }

        private void RefreshSingleKeyListRow(string keyId)
        {
            PresetGroup preset = _config.GetActivePreset();
            KeyMapping mapping = preset.FindMapping(keyId);
            UpdateFilterButtonsCounts(preset);

            for (int i = 0; i < _keyListView.Items.Count; i++)
            {
                ListViewItem item = _keyListView.Items[i];
                if (string.Equals((string)item.Tag, keyId, StringComparison.OrdinalIgnoreCase))
                {
                    item.SubItems[1].Text = mapping != null ? (mapping.Label ?? string.Empty) : string.Empty;
                    item.SubItems[2].Text = FormatPreviewText(mapping != null ? mapping.Content : string.Empty);
                    item.SubItems[3].Text = FormatStatusText(mapping);
                    _keyListView.Invalidate(item.Bounds);
                    return;
                }
            }
        }

        private void UpdateFilterButtonsCounts(PresetGroup preset)
        {
            int configured = preset != null ? preset.CountConfigured() : 0;
            _filterAllButton.Text = "全部 (36)";
            _filterConfiguredButton.Text = string.Format("已配置 ({0})", configured);
        }

        private void UpdateFilterButtonsVisual()
        {
            UiTheme.StyleFilterTabButton(_filterAllButton, _currentFilter == KeyFilterMode.All);
            UiTheme.StyleFilterTabButton(_filterConfiguredButton, _currentFilter == KeyFilterMode.Configured);
            UiTheme.StyleFilterTabButton(_filterDigitsButton, _currentFilter == KeyFilterMode.Digits);
            UiTheme.StyleFilterTabButton(_filterLettersButton, _currentFilter == KeyFilterMode.Letters);
        }

        private void LoadSelectedKeyIntoEditor()
        {
            if (_config == null)
            {
                return;
            }

            if (!KeyCatalog.IsSupportedKeyId(_selectedKeyId))
            {
                _selectedKeyId = "1";
            }

            KeyDefinition def = KeyCatalog.GetDefinition(_selectedKeyId);
            PresetGroup preset = _config.GetActivePreset();
            KeyMapping mapping = preset.FindMapping(_selectedKeyId);

            _suppressUiEvents = true;
            try
            {
                _editorKeyBadge.Text = def.KeyId;
                _editorKeyTitle.Text = "按键 " + def.KeyId;
                if (def.IsDigit)
                {
                    _editorKeySubTitle.Text = _config.MapNumPadDigits
                        ? string.Format("主键盘数字 {0}（已同步小键盘 NumPad {0}）", def.KeyId)
                        : string.Format("仅主键盘数字 {0}（未开启小键盘同步）", def.KeyId);
                }
                else
                {
                    _editorKeySubTitle.Text = string.Format("字母键 {0}（不分大小写）", def.KeyId);
                }

                bool hasContent = mapping != null && mapping.HasEffectiveContent();
                _editorEnabledCheckBox.Checked = mapping == null ? true : mapping.Enabled;
                _editorLabelTextBox.Text = mapping != null ? (mapping.Label ?? string.Empty) : string.Empty;
                _editorContentTextBox.Text = mapping != null ? (mapping.Content ?? string.Empty) : string.Empty;

                _editorKeyBadge.BackColor = (hasContent && _editorEnabledCheckBox.Checked)
                    ? UiTheme.AccentGreen
                    : UiTheme.AccentBlue;

                UpdateEditorStats(_editorContentTextBox.Text);
                _editorSaveHintLabel.Text = "已自动保存";
                _editorSaveHintLabel.ForeColor = UiTheme.AccentGreen;
            }
            finally
            {
                _suppressUiEvents = false;
            }
        }

        private void UpdateEditorStats(string content)
        {
            if (string.IsNullOrEmpty(content))
            {
                _editorStatsLabel.Text = "共 0 字符 · 0 行";
                return;
            }

            string normalized = TextInserter.NormalizeLineEndings(content, false);
            int lines = 1;
            for (int i = 0; i < normalized.Length; i++)
            {
                if (normalized[i] == '\n')
                {
                    lines++;
                }
            }
            _editorStatsLabel.Text = string.Format("共 {0} 字符 · {1} 行", normalized.Length, lines);
        }

        private void ApplyEditorChangesToCurrentKey()
        {
            if (_config == null || !KeyCatalog.IsSupportedKeyId(_selectedKeyId))
            {
                return;
            }

            PresetGroup preset = _config.GetActivePreset();
            string label = _editorLabelTextBox.Text;
            string content = _editorContentTextBox.Text;
            bool enabled = _editorEnabledCheckBox.Checked;

            preset.SetMapping(_selectedKeyId, label, content, enabled);

            bool active = enabled && !string.IsNullOrEmpty(content);
            _editorKeyBadge.BackColor = active ? UiTheme.AccentGreen : UiTheme.AccentBlue;

            UpdateEditorStats(content);
            RefreshSingleKeyListRow(_selectedKeyId);
            SyncDecisionSnapshot();
            UpdateStatusBar();
            ScheduleConfigSave(false);
        }

        private void ScheduleConfigSave(bool immediate)
        {
            _dirtyConfig = true;
            if (immediate)
            {
                if (_saveDebounceTimer != null)
                {
                    _saveDebounceTimer.Stop();
                }
                FlushConfigToDisk();
            }
            else
            {
                _editorSaveHintLabel.Text = "保存中…";
                _editorSaveHintLabel.ForeColor = UiTheme.TextMuted;
                if (_saveDebounceTimer != null)
                {
                    _saveDebounceTimer.Stop();
                    _saveDebounceTimer.Start();
                }
            }
        }

        private void FlushConfigToDisk()
        {
            if (!_dirtyConfig || _config == null)
            {
                return;
            }

            try
            {
                _configManager.Save(_config);
                _dirtyConfig = false;
                if (_editorSaveHintLabel != null && !_editorSaveHintLabel.IsDisposed)
                {
                    _editorSaveHintLabel.Text = "已自动保存";
                    _editorSaveHintLabel.ForeColor = UiTheme.AccentGreen;
                }
            }
            catch (Exception ex)
            {
                _lastStatusAlert = "保存配置文件失败：" + ex.Message;
                UpdateStatusBar();
            }
        }

        #region 事件处理

        private void OnHookToggleRequested(object sender, EventArgs e)
        {
            if (IsDisposed)
            {
                return;
            }
            try
            {
                BeginInvoke(new Action(ToggleQuickInsertMode));
            }
            catch
            {
                // 窗体关闭过程中忽略异步回调
            }
        }

        private void OnHookInsertRequested(string keyId, string text)
        {
            if (_textInserter == null || _config == null || string.IsNullOrEmpty(text))
            {
                return;
            }

            InsertJob job = new InsertJob
            {
                Text = text,
                Mode = _config.GetInsertMode(),
                ClipboardRestoreDelayMs = _config.ClipboardRestoreDelayMs,
                ClickBeforeInsert = _config.ClickBeforeInsert,
                ClickFocusDelayMs = _config.ClickFocusDelayMs
            };
            _textInserter.Enqueue(job);
        }

        private void OnTextInserterError(string message)
        {
            if (IsDisposed)
            {
                return;
            }
            try
            {
                BeginInvoke(new Action(delegate
                {
                    _lastStatusAlert = message;
                    UpdateStatusBar();
                }));
            }
            catch
            {
            }
        }

        private void OnFocusPollTick(object sender, EventArgs e)
        {
            if (_hookManager == null)
            {
                return;
            }

            bool nowSelf = _hookManager.IsSelfWindowForeground();
            if (nowSelf != _isSelfForeground)
            {
                _isSelfForeground = nowSelf;
                UpdateFloatingIndicator();
                UpdateStatusBar();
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
            ScheduleConfigSave(false);
        }

        private void OnPresetSelectionChanged(object sender, EventArgs e)
        {
            if (_suppressUiEvents)
            {
                return;
            }
            PresetGroup selected = _presetComboBox.SelectedItem as PresetGroup;
            if (selected != null && !string.Equals(selected.Id, _config.ActivePresetId, StringComparison.OrdinalIgnoreCase))
            {
                SwitchActivePreset(selected.Id);
            }
        }

        private void OnNewPresetClicked(object sender, EventArgs e)
        {
            using (PresetNameDialog dlg = new PresetNameDialog("新建预设", "请输入新预设名称：", ""))
            {
                if (dlg.ShowDialog(this) != DialogResult.OK)
                {
                    return;
                }

                FlushConfigToDisk();
                PresetGroup created = new PresetGroup();
                created.Name = dlg.PresetName;
                _config.Presets.Add(created);
                SwitchActivePreset(created.Id);
            }
        }

        private void OnRenamePresetClicked(object sender, EventArgs e)
        {
            PresetGroup active = _config.GetActivePreset();
            using (PresetNameDialog dlg = new PresetNameDialog("重命名预设", "请输入新的预设名称：", active.Name))
            {
                if (dlg.ShowDialog(this) != DialogResult.OK)
                {
                    return;
                }

                active.Name = dlg.PresetName;
                ScheduleConfigSave(true);

                _suppressUiEvents = true;
                try
                {
                    RebuildPresetSelectors();
                }
                finally
                {
                    _suppressUiEvents = false;
                }
                RefreshMasterStateUi();
            }
        }

        private void OnClonePresetClicked(object sender, EventArgs e)
        {
            PresetGroup active = _config.GetActivePreset();
            using (PresetNameDialog dlg = new PresetNameDialog("复制当前预设", "请输入复制后的新预设名称：", active.Name + " 副本"))
            {
                if (dlg.ShowDialog(this) != DialogResult.OK)
                {
                    return;
                }

                FlushConfigToDisk();
                PresetGroup cloned = active.Clone(dlg.PresetName);
                _config.Presets.Add(cloned);
                SwitchActivePreset(cloned.Id);
            }
        }

        private void OnDeletePresetClicked(object sender, EventArgs e)
        {
            if (_config.Presets.Count <= 1)
            {
                MessageBox.Show(this, "至少需要保留一个预设分组，无法删除最后一个预设。", "提示", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            PresetGroup active = _config.GetActivePreset();
            DialogResult confirm = MessageBox.Show(
                this,
                string.Format("确定要删除预设“{0}”及其全部按键映射吗？此操作不可撤销。", active.Name),
                "确认删除预设",
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Warning);

            if (confirm != DialogResult.Yes)
            {
                return;
            }

            _config.Presets.Remove(active);
            SwitchActivePreset(_config.Presets[0].Id);
        }

        private void OnLoadDemoPresetClicked(object sender, EventArgs e)
        {
            FlushConfigToDisk();
            PresetGroup demo = ConfigManager.CreateDemoPreset(_config.Presets);
            _config.Presets.Add(demo);
            SwitchActivePreset(demo.Id);
            _lastStatusAlert = null;
            UpdateStatusBar();
        }

        private void OnKeyListSelectedIndexChanged(object sender, EventArgs e)
        {
            if (_keyListView.SelectedItems.Count == 0)
            {
                return;
            }

            string newKeyId = (string)_keyListView.SelectedItems[0].Tag;
            if (!string.Equals(newKeyId, _selectedKeyId, StringComparison.OrdinalIgnoreCase))
            {
                FlushConfigToDisk();
                _selectedKeyId = newKeyId;
                LoadSelectedKeyIntoEditor();
            }
        }

        private void OnKeyListDoubleClicked(object sender, EventArgs e)
        {
            if (_keyListView.SelectedItems.Count == 0)
            {
                return;
            }
            PresetGroup preset = _config.GetActivePreset();
            KeyMapping mapping = preset.FindMapping(_selectedKeyId);
            if (mapping == null || !mapping.HasEffectiveContent())
            {
                _editorContentTextBox.Focus();
                return;
            }
            _editorEnabledCheckBox.Checked = !mapping.Enabled;
        }

        private void OnEditorFieldChanged(object sender, EventArgs e)
        {
            if (_suppressUiEvents)
            {
                return;
            }
            ApplyEditorChangesToCurrentKey();
        }

        private void OnEditorContentChanged(object sender, EventArgs e)
        {
            if (_suppressUiEvents)
            {
                return;
            }

            // 首次给空键位输入文本时，自动保持勾选启用，避免配置后忘记勾选
            PresetGroup preset = _config.GetActivePreset();
            KeyMapping existing = preset.FindMapping(_selectedKeyId);
            if (existing == null && !string.IsNullOrEmpty(_editorContentTextBox.Text) && !_editorEnabledCheckBox.Checked)
            {
                _suppressUiEvents = true;
                _editorEnabledCheckBox.Checked = true;
                _suppressUiEvents = false;
            }

            ApplyEditorChangesToCurrentKey();
        }

        private void OnEditorContentKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Control && e.KeyCode == Keys.A)
            {
                _editorContentTextBox.SelectAll();
                e.SuppressKeyPress = true;
            }
        }

        private void OnClearCurrentKeyClicked(object sender, EventArgs e)
        {
            PresetGroup preset = _config.GetActivePreset();
            preset.ClearMapping(_selectedKeyId);

            _suppressUiEvents = true;
            try
            {
                _editorLabelTextBox.Text = string.Empty;
                _editorContentTextBox.Text = string.Empty;
                _editorEnabledCheckBox.Checked = true;
                _editorKeyBadge.BackColor = UiTheme.AccentBlue;
                UpdateEditorStats(string.Empty);
            }
            finally
            {
                _suppressUiEvents = false;
            }

            if (_currentFilter == KeyFilterMode.Configured)
            {
                RebuildKeyListView();
            }
            else
            {
                RefreshSingleKeyListRow(_selectedKeyId);
            }

            SyncDecisionSnapshot();
            UpdateStatusBar();
            ScheduleConfigSave(true);
        }

        private void OnGeneralSettingChanged(object sender, EventArgs e)
        {
            if (_suppressUiEvents || _config == null)
            {
                return;
            }

            _config.ClickBeforeInsert = _clickBeforeInsertCheckBox.Checked;
            _config.MapNumPadDigits = _mapNumPadCheckBox.Checked;
            _config.ShowFloatingIndicator = _showFloatCheckBox.Checked;
            _config.MinimizeToTrayOnClose = _minimizeToTrayCheckBox.Checked;

            ToggleHotkeyOption selectedHotkey = _toggleHotkeyComboBox.SelectedItem as ToggleHotkeyOption;
            if (selectedHotkey != null)
            {
                _config.ToggleHotkey = selectedHotkey.Name;
            }

            InsertMode selectedMode = _insertModeComboBox.SelectedIndex == 1
                ? InsertMode.UnicodeTyping
                : InsertMode.ClipboardPaste;
            _config.SetInsertMode(selectedMode);
            _restoreDelayNumeric.Enabled = (selectedMode == InsertMode.ClipboardPaste);
            _config.ClipboardRestoreDelayMs = (int)_restoreDelayNumeric.Value;

            // 更新当前编辑面板副标题（反映小键盘同步状态）
            LoadSelectedKeyIntoEditor();
            SyncDecisionSnapshot();
            RefreshMasterStateUi();
            ScheduleConfigSave(true);
        }

        private void OnLaunchAtStartupChanged(object sender, EventArgs e)
        {
            if (_suppressUiEvents || _config == null)
            {
                return;
            }

            bool target = _launchAtStartupCheckBox.Checked;
            try
            {
                if (!_smokeTestMode)
                {
                    StartupManager.SetEnabled(target);
                }
                _config.LaunchAtStartup = target;
                ScheduleConfigSave(true);
            }
            catch (Exception ex)
            {
                _suppressUiEvents = true;
                _launchAtStartupCheckBox.Checked = !target;
                _suppressUiEvents = false;
                MessageBox.Show(this, "设置开机自启失败：" + ex.Message, "错误", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private void OnImportConfigClicked(object sender, EventArgs e)
        {
            using (OpenFileDialog dlg = new OpenFileDialog())
            {
                dlg.Title = "导入 QuickInsert 配置文件";
                dlg.Filter = "JSON 配置文件 (*.json)|*.json|所有文件 (*.*)|*.*";
                if (dlg.ShowDialog(this) != DialogResult.OK)
                {
                    return;
                }

                try
                {
                    AppConfig imported = _configManager.ImportFromFile(dlg.FileName);
                    // 保留当前本机的开机自启实际状态，避免导入他人配置误改注册表
                    imported.LaunchAtStartup = _config.LaunchAtStartup;
                    _config = imported;
                    _configManager.Save(_config);
                    _dirtyConfig = false;
                    _lastStatusAlert = null;

                    BindConfigToControls();
                    _floatingForm.ApplySavedPosition(_config.FloatX, _config.FloatY);
                    SyncDecisionSnapshot();
                    RefreshMasterStateUi();

                    MessageBox.Show(this, "配置导入成功，已立即生效。", "导入完成", MessageBoxButtons.OK, MessageBoxIcon.Information);
                }
                catch (Exception ex)
                {
                    MessageBox.Show(this, "导入配置失败：" + ex.Message, "导入错误", MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
            }
        }

        private void OnExportConfigClicked(object sender, EventArgs e)
        {
            FlushConfigToDisk();
            using (SaveFileDialog dlg = new SaveFileDialog())
            {
                dlg.Title = "导出 QuickInsert 配置文件";
                dlg.Filter = "JSON 配置文件 (*.json)|*.json";
                dlg.FileName = "quickinsert.backup.json";
                if (dlg.ShowDialog(this) != DialogResult.OK)
                {
                    return;
                }

                try
                {
                    _configManager.ExportToFile(_config, dlg.FileName);
                    MessageBox.Show(this, "配置已成功导出至：\r\n" + dlg.FileName, "导出完成", MessageBoxButtons.OK, MessageBoxIcon.Information);
                }
                catch (Exception ex)
                {
                    MessageBox.Show(this, "导出配置失败：" + ex.Message, "导出错误", MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
            }
        }

        private void OnOpenConfigDirectoryClicked(object sender, EventArgs e)
        {
            FlushConfigToDisk();
            string dir = Path.GetDirectoryName(_configManager.ConfigFilePath);
            if (!string.IsNullOrEmpty(dir) && Directory.Exists(dir))
            {
                Process.Start("explorer.exe", "\"" + dir + "\"");
            }
        }

        #endregion

        #region 自绘键位列表

        private void AdjustKeyListColumns()
        {
            if (_keyListView == null || _keyListView.Columns.Count < 4)
            {
                return;
            }

            int totalWidth = _keyListView.ClientSize.Width;
            if (totalWidth <= 200)
            {
                return;
            }

            int fixedCols = 60 + 104 + 68;
            int previewCol = Math.Max(120, totalWidth - fixedCols - 4);
            _keyListView.Columns[0].Width = 60;
            _keyListView.Columns[1].Width = 104;
            _keyListView.Columns[2].Width = previewCol;
            _keyListView.Columns[3].Width = 68;
        }

        private void OnKeyListDrawColumnHeader(object sender, DrawListViewColumnHeaderEventArgs e)
        {
            using (SolidBrush bg = new SolidBrush(UiTheme.PageBack))
            {
                e.Graphics.FillRectangle(bg, e.Bounds);
            }
            using (Pen border = new Pen(UiTheme.CardBorder))
            {
                e.Graphics.DrawLine(border, e.Bounds.Left, e.Bounds.Bottom - 1, e.Bounds.Right, e.Bounds.Bottom - 1);
            }

            TextFormatFlags flags = TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix;
            if (e.Header.TextAlign == HorizontalAlignment.Center)
            {
                flags |= TextFormatFlags.HorizontalCenter;
            }
            else
            {
                flags |= TextFormatFlags.Left;
            }

            Rectangle textRect = new Rectangle(e.Bounds.X + 6, e.Bounds.Y, Math.Max(0, e.Bounds.Width - 12), e.Bounds.Height);
            TextRenderer.DrawText(e.Graphics, e.Header.Text, Font, textRect, UiTheme.TextSecondary, flags);
        }

        private void OnKeyListDrawItem(object sender, DrawListViewItemEventArgs e)
        {
            // 行背景与选中指示条在 DrawItem 绘制，各列内容在 DrawSubItem 绘制
            Color bgColor = e.Item.Selected ? UiTheme.AccentBlueSoft : Color.White;
            using (SolidBrush bg = new SolidBrush(bgColor))
            {
                e.Graphics.FillRectangle(bg, e.Bounds);
            }

            if (e.Item.Selected)
            {
                using (SolidBrush bar = new SolidBrush(UiTheme.AccentBlue))
                {
                    e.Graphics.FillRectangle(bar, e.Bounds.Left, e.Bounds.Top, 3, e.Bounds.Height);
                }
            }

            using (Pen sep = new Pen(Color.FromArgb(241, 245, 249)))
            {
                e.Graphics.DrawLine(sep, e.Bounds.Left, e.Bounds.Bottom - 1, e.Bounds.Right, e.Bounds.Bottom - 1);
            }
        }

        private void OnKeyListDrawSubItem(object sender, DrawListViewSubItemEventArgs e)
        {
            string keyId = (string)e.Item.Tag;
            PresetGroup preset = _config != null ? _config.GetActivePreset() : null;
            KeyMapping mapping = preset != null ? preset.FindMapping(keyId) : null;

            bool hasContent = mapping != null && mapping.HasEffectiveContent();
            bool isEnabled = mapping != null && mapping.IsActiveForTrigger();

            if (e.ColumnIndex == 0)
            {
                // 第 1 列：圆角按键徽章
                e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
                int badgeW = 30;
                int badgeH = 22;
                int bx = e.Bounds.X + (e.Bounds.Width - badgeW) / 2;
                int by = e.Bounds.Y + (e.Bounds.Height - badgeH) / 2;
                RectangleF badgeRect = new RectangleF(bx, by, badgeW, badgeH);

                Color fillColor;
                Color textColor;
                if (isEnabled)
                {
                    fillColor = UiTheme.AccentGreen;
                    textColor = Color.White;
                }
                else if (hasContent)
                {
                    fillColor = UiTheme.DisabledBadgeBack;
                    textColor = UiTheme.DisabledBadgeText;
                }
                else
                {
                    fillColor = Color.FromArgb(241, 245, 249);
                    textColor = UiTheme.TextSecondary;
                }

                using (GraphicsPath path = IconFactory.CreateRoundedRectPath(badgeRect, 5f))
                using (SolidBrush brush = new SolidBrush(fillColor))
                {
                    e.Graphics.FillPath(brush, path);
                }

                using (Font badgeFont = UiTheme.CreateFont(9f, FontStyle.Bold))
                {
                    TextRenderer.DrawText(
                        e.Graphics,
                        keyId,
                        badgeFont,
                        new Rectangle(bx, by, badgeW, badgeH),
                        textColor,
                        TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
                }
                return;
            }

            if (e.ColumnIndex == 1)
            {
                string labelText = e.SubItem.Text;
                Color color = string.IsNullOrEmpty(labelText) ? UiTheme.TextMuted : UiTheme.TextPrimary;
                string display = string.IsNullOrEmpty(labelText) ? "—" : labelText;
                Rectangle rect = new Rectangle(e.Bounds.X + 6, e.Bounds.Y, Math.Max(0, e.Bounds.Width - 10), e.Bounds.Height);
                TextRenderer.DrawText(
                    e.Graphics,
                    display,
                    Font,
                    rect,
                    color,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
                return;
            }

            if (e.ColumnIndex == 2)
            {
                string preview = e.SubItem.Text;
                Color color = hasContent ? UiTheme.TextSecondary : UiTheme.TextMuted;
                string display = hasContent ? preview : "（未配置）";
                Rectangle rect = new Rectangle(e.Bounds.X + 6, e.Bounds.Y, Math.Max(0, e.Bounds.Width - 10), e.Bounds.Height);
                TextRenderer.DrawText(
                    e.Graphics,
                    display,
                    Font,
                    rect,
                    color,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
                return;
            }

            if (e.ColumnIndex == 3)
            {
                string statusText = e.SubItem.Text;
                Color statusColor = isEnabled
                    ? UiTheme.AccentGreen
                    : (hasContent ? UiTheme.DisabledBadgeText : UiTheme.TextMuted);

                TextRenderer.DrawText(
                    e.Graphics,
                    statusText,
                    Font,
                    e.Bounds,
                    statusColor,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
            }
        }

        #endregion

        #region 控件与格式化辅助

        private Button CreateCompactButton(string text, int width)
        {
            Button btn = new Button();
            btn.Text = text;
            btn.Size = new Size(width, 28);
            btn.Margin = new Padding(0, 1, 6, 0);
            UiTheme.StyleSecondaryButton(btn);
            return btn;
        }

        private Button CreateFilterButton(string text, KeyFilterMode mode)
        {
            Button btn = new Button();
            btn.Text = text;
            btn.AutoSize = true;
            btn.MinimumSize = new Size(76, 28);
            btn.Padding = new Padding(6, 0, 6, 0);
            btn.Margin = new Padding(0, 0, 6, 0);
            btn.Click += delegate
            {
                _currentFilter = mode;
                UpdateFilterButtonsVisual();
                RebuildKeyListView();
                LoadSelectedKeyIntoEditor();
            };
            return btn;
        }

        private static Label CreateSettingLabel(string text)
        {
            Label lbl = new Label();
            lbl.AutoSize = true;
            lbl.Text = text;
            lbl.ForeColor = UiTheme.TextSecondary;
            lbl.Margin = new Padding(0, 5, 4, 0);
            return lbl;
        }

        private CheckBox CreateSettingCheckBox(string text)
        {
            CheckBox cb = new CheckBox();
            cb.AutoSize = true;
            cb.Text = text;
            cb.ForeColor = UiTheme.TextPrimary;
            cb.Margin = new Padding(0, 2, 18, 0);
            cb.Cursor = Cursors.Hand;
            cb.CheckedChanged += OnGeneralSettingChanged;
            return cb;
        }

        private static string FormatPreviewText(string content)
        {
            if (string.IsNullOrEmpty(content))
            {
                return string.Empty;
            }
            string singleLine = TextInserter.NormalizeLineEndings(content, false)
                .Replace("\n", " ↵ ")
                .Replace("\t", " ");
            return singleLine.Length > 120 ? singleLine.Substring(0, 120) + "…" : singleLine;
        }

        private static string FormatStatusText(KeyMapping mapping)
        {
            if (mapping == null || !mapping.HasEffectiveContent())
            {
                return "未配置";
            }
            return mapping.Enabled ? "已启用" : "已禁用";
        }

        private static string TruncateTrayTooltip(string text)
        {
            if (string.IsNullOrEmpty(text))
            {
                return "QuickInsert";
            }
            // WinForms NotifyIcon.Text 上限为 63 字符
            return text.Length <= 63 ? text : text.Substring(0, 62) + "…";
        }

        #endregion
    }
}
