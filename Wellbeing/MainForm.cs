using System.ComponentModel;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text.Json;
using Wellbeing.Controls;
using Wellbeing.Services;

namespace Wellbeing
{
    public partial class MainForm : Form
    {
        private sealed record BreakSchedulePreset(string Label, int IntervalMinutes, int DurationMinutes)
        {
            public override string ToString() => Label;
        }

        private static readonly BreakSchedulePreset[] SchedulePresets =
        {
            new("25分ごとに 5分", 25, 5),
            new("30分ごとに 5分", 30, 5),
            new("45分ごとに 5分", 45, 5),
            new("50分ごとに 5分", 50, 5),
            new("60分ごとに 10分", 60, 10),
            new("カスタム設定", 0, 0)
        };

        private static readonly Color CanvasColor = Color.FromArgb(245, 247, 246);
        private static readonly Color InkColor = Color.FromArgb(35, 48, 44);
        private static readonly Color MutedColor = Color.FromArgb(115, 128, 122);
        private static readonly Color AccentColor = Color.FromArgb(54, 133, 103);
        private static readonly Color EyeAccentColor = Color.FromArgb(58, 124, 165);
        private static readonly Color SubtleButtonColor = Color.FromArgb(236, 241, 238);
        private static readonly Color WarningColor = Color.FromArgb(209, 102, 78);

        private readonly System.Windows.Forms.Timer _timer = new() { Interval = 1000 };
        private readonly GrayscaleController _grayscale = new();
        private readonly string _dataPath = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "Wellbeing",
            "activity.json");

        private ActivityData _data = new();
        private DateTime _lastSample;
        private string _currentDateKey = TodayKey();
        private DateTime _selectedWeekStart = GetWeekStartMonday(DateTime.Today);
        private long _activeStreakSeconds;
        private long _nextReminderAtSeconds;
        private long _eyesightStreakSeconds;
        private long _nextEyesightReminderAtSeconds;
        private long _secondsSinceSave;
        private DateTime? _breakEndsAt;
        private DateTime? _eyesightBreakEndsAt;
        private bool _movementPromptOpen;
        private bool _eyesightPromptOpen;
        private bool _saveErrorShown;
        private bool _isInitializing = true;
        private bool _isSyncingSchedule;

        // Issue #6: Sound notifications, non-blocking toasts, and system tray residency
        private CheckBox _soundToggle = null!;
        private ReminderToastForm? _activeToast;
        private ReminderToastForm? _eyesightCountdownToast;
        private NotifyIcon _trayIcon = null!;
        private ToolStripMenuItem _trayMovementItem = null!;
        private ToolStripMenuItem _trayEyesightItem = null!;
        private ToolStripMenuItem _trayGrayscaleItem = null!;
        private Icon? _appIcon;
        private bool _allowExit;
        private bool _trayHintShown;

        private Label _dateLabel = null!;
        private Label _usageValue = null!;
        private Label _usageCaption = null!;
        private Label _streakValue = null!;
        private Label _goalValue = null!;
        private Label _goalCaption = null!;
        private Label _statusLabel = null!;
        private Label _breakButtonLabel = null!;
        private ProgressBar _goalProgress = null!;

        // Issue #5: Movement reminders & break schedule
        private CheckBox _movementToggle = null!;
        private ComboBox _scheduleSelector = null!;
        private NumericUpDown _breakIntervalInput = null!;
        private NumericUpDown _breakDurationInput = null!;

        // Issue #4: Eyesight reminders
        private CheckBox _eyesightToggle = null!;
        private ComboBox _eyesightIntervalSelector = null!;
        private ComboBox _eyesightDurationSelector = null!;
        private Label _eyesightStatusLabel = null!;
        private Label _eyesightButtonLabel = null!;

        // Issue #1: Screen time tracking toggle, weekly chart, and history management
        private CheckBox _trackingToggle = null!;
        private ComboBox _retentionSelector = null!;
        private WeeklyChartControl _weeklyChart = null!;
        private Label _weekRangeLabel = null!;
        private Label _weekAverageLabel = null!;
        private Button _prevWeekButton = null!;
        private Button _nextWeekButton = null!;
        private Button _thisWeekButton = null!;

        // Issue #2: Daily screen time limit
        private CheckBox _dailyLimitToggle = null!;
        private ComboBox _dailyLimitSelector = null!;

        // Issue #3: Grayscale on daily limit
        private CheckBox _grayscaleToggle = null!;
        private Button _grayscaleTestButton = null!;
        private Panel _grayscaleBanner = null!;
        private Label _grayscaleBannerLabel = null!;
        private Button _grayscaleDismissButton = null!;
        private bool _grayscaleTestActive;
        private string? _grayscaleSuppressedDate;

        [StructLayout(LayoutKind.Sequential)]
        private struct LastInputInfo
        {
            public uint Size;
            public uint Time;
        }

        [DllImport("user32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool GetLastInputInfo(ref LastInputInfo info);

        [DllImport("user32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool DestroyIcon(IntPtr handle);

        public MainForm()
        {
            InitializeComponent();
            LoadData();
            InitializeTrayIcon();
            BuildDashboard();
            _isInitializing = false;
            _lastSample = DateTime.Now;
            _nextReminderAtSeconds = _data.BreakIntervalMinutes * 60L;
            _nextEyesightReminderAtSeconds = _data.EyesightIntervalMinutes * 60L;
            _timer.Tick += OnTimerTick;
            _timer.Start();
            FormClosing += OnMainFormClosing;
            FormClosed += OnMainFormClosed;
            EvaluateGrayscaleState();
            RefreshDashboard();
        }

        private void InitializeTrayIcon()
        {
            _appIcon = CreateAppIcon();
            Icon = _appIcon;

            var menu = new ContextMenuStrip();
            var openItem = new ToolStripMenuItem("ダッシュボードを開く", null, (_, _) => RestoreFromTray());
            _trayMovementItem = new ToolStripMenuItem("運動休憩を始める", null, (_, _) => ToggleBreak());
            _trayEyesightItem = new ToolStripMenuItem("目の休憩を始める", null, (_, _) => ToggleEyesightBreak());
            _trayGrayscaleItem = new ToolStripMenuItem("グレースケールを一時解除", null, (_, _) => DismissGrayscale())
            {
                Visible = false
            };
            var exitItem = new ToolStripMenuItem("終了", null, (_, _) => ExitApplication());

            menu.Items.Add(openItem);
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(_trayMovementItem);
            menu.Items.Add(_trayEyesightItem);
            menu.Items.Add(_trayGrayscaleItem);
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(exitItem);

            _trayIcon = new NotifyIcon
            {
                Icon = _appIcon,
                Text = "Wellbeing - デジタルウェルビーイング",
                ContextMenuStrip = menu,
                Visible = true
            };
            _trayIcon.DoubleClick += (_, _) => RestoreFromTray();
        }

        private static Icon CreateAppIcon()
        {
            using var bitmap = new Bitmap(32, 32);
            using (var g = Graphics.FromImage(bitmap))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.Clear(Color.Transparent);
                using var bgBrush = new SolidBrush(AccentColor);
                g.FillEllipse(bgBrush, 2, 2, 28, 28);
                using var font = new Font("Yu Gothic UI", 13F, FontStyle.Bold);
                using var textBrush = new SolidBrush(Color.White);
                var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
                g.DrawString("W", font, textBrush, new RectangleF(0, 1, 32, 30), sf);
            }

            var hIcon = bitmap.GetHicon();
            try
            {
                return (Icon)Icon.FromHandle(hIcon).Clone();
            }
            finally
            {
                DestroyIcon(hIcon);
            }
        }

        private void RestoreFromTray()
        {
            Show();
            if (WindowState == FormWindowState.Minimized)
            {
                WindowState = FormWindowState.Normal;
            }
            Activate();
            RefreshDashboard();
        }

        private void ExitApplication()
        {
            _allowExit = true;
            Close();
        }

        private void OnMainFormClosing(object? sender, FormClosingEventArgs e)
        {
            if (!_allowExit && e.CloseReason == CloseReason.UserClosing)
            {
                e.Cancel = true;
                Hide();
                if (!_trayHintShown)
                {
                    _trayHintShown = true;
                    _trayIcon.ShowBalloonTip(
                        3000,
                        "Wellbeing はバックグラウンドで実行中です",
                        "タスクトレイアイコンからいつでもダッシュボードを開いたり終了したりできます。",
                        ToolTipIcon.Info);
                }
                return;
            }

            SaveData();
        }

        private void OnMainFormClosed(object? sender, FormClosedEventArgs e)
        {
            _timer.Stop();
            _timer.Dispose();
            _activeToast?.Close();
            _eyesightCountdownToast?.Close();
            _grayscale.Dispose();
            SaveData();
            _trayIcon.Visible = false;
            _trayIcon.Dispose();
            _appIcon?.Dispose();
        }

        private void BuildDashboard()
        {
            Text = "Wellbeing - デジタルウェルビーイング";
            StartPosition = FormStartPosition.CenterScreen;
            MinimumSize = new Size(960, 680);
            ClientSize = new Size(1140, 820);
            BackColor = CanvasColor;
            Font = new Font("Yu Gothic UI", 10F);

            var shell = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                BackColor = CanvasColor,
                ColumnCount = 2,
                RowCount = 1,
                Margin = Padding.Empty
            };
            shell.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 244));
            shell.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            shell.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            var sidebar = BuildSidebar();
            var content = new Panel { Dock = DockStyle.Fill, Padding = new Padding(34, 24, 34, 26), AutoScroll = true };
            shell.Controls.Add(sidebar, 0, 0);
            shell.Controls.Add(content, 1, 0);
            Controls.Add(shell);

            var layout = new TableLayoutPanel
            {
                Dock = DockStyle.Top,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                ColumnCount = 1,
                RowCount = 5,
                BackColor = CanvasColor,
                Margin = Padding.Empty
            };
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 86));
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 156));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 294));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 210));
            layout.Controls.Add(BuildHeader(), 0, 0);
            layout.Controls.Add(BuildGrayscaleBanner(), 0, 1);
            layout.Controls.Add(BuildStats(), 0, 2);
            layout.Controls.Add(BuildWeeklyHistoryCard(), 0, 3);
            layout.Controls.Add(BuildDetails(), 0, 4);
            content.Controls.Add(layout);
        }

        private Control BuildSidebar()
        {
            var sidebar = new Panel
            {
                Dock = DockStyle.Fill,
                BackColor = Color.FromArgb(25, 45, 38),
                Padding = new Padding(24, 30, 20, 20),
                AutoScroll = true
            };
            var brand = MakeLabel("wellbeing", 21, Color.White, true);
            brand.Location = new Point(24, 28);
            brand.AutoSize = true;
            sidebar.Controls.Add(brand);

            var subtitle = MakeLabel("毎日の心地よいデジタル習慣", 9, Color.FromArgb(188, 206, 197));
            subtitle.Location = new Point(25, 66);
            subtitle.AutoSize = true;
            sidebar.Controls.Add(subtitle);

            var menuTitle = MakeLabel("今日の記録", 10, Color.FromArgb(150, 178, 165), true);
            menuTitle.Location = new Point(25, 122);
            menuTitle.AutoSize = true;
            sidebar.Controls.Add(menuTitle);

            var tracker = MakeLabel("●  スクリーンタイム", 11, Color.White, true);
            tracker.Location = new Point(25, 154);
            tracker.AutoSize = true;
            sidebar.Controls.Add(tracker);

            _trackingToggle = new CheckBox
            {
                Text = "スクリーンタイムを記録する",
                Checked = _data.ScreenTimeTrackingEnabled,
                Location = new Point(25, 188),
                AutoSize = true,
                ForeColor = Color.FromArgb(224, 236, 230),
                BackColor = Color.Transparent,
                Font = new Font("Yu Gothic UI", 9.5F)
            };
            _trackingToggle.CheckedChanged += (_, _) =>
            {
                if (_isInitializing) return;
                _data.ScreenTimeTrackingEnabled = _trackingToggle.Checked;
                SaveData();
                RefreshDashboard();
            };
            sidebar.Controls.Add(_trackingToggle);

            var limitTitle = MakeLabel("1日の上限", 10, Color.FromArgb(150, 178, 165), true);
            limitTitle.Location = new Point(25, 232);
            limitTitle.AutoSize = true;
            sidebar.Controls.Add(limitTitle);

            _dailyLimitToggle = new CheckBox
            {
                Text = "上限を有効にする",
                Checked = _data.DailyLimitEnabled,
                Location = new Point(25, 260),
                AutoSize = true,
                ForeColor = Color.FromArgb(224, 236, 230),
                BackColor = Color.Transparent,
                Font = new Font("Yu Gothic UI", 9.5F)
            };
            _dailyLimitToggle.CheckedChanged += (_, _) =>
            {
                if (_isInitializing) return;
                _data.DailyLimitEnabled = _dailyLimitToggle.Checked;
                _dailyLimitSelector.Enabled = _data.DailyLimitEnabled;
                _grayscaleToggle.Enabled = _data.DailyLimitEnabled;
                EvaluateGrayscaleState();
                SaveData();
                RefreshDashboard();
            };
            sidebar.Controls.Add(_dailyLimitToggle);

            _dailyLimitSelector = new ComboBox
            {
                DropDownStyle = ComboBoxStyle.DropDownList,
                Font = new Font("Yu Gothic UI", 9.5F),
                Location = new Point(25, 290),
                Width = 186,
                BackColor = Color.FromArgb(39, 62, 53),
                ForeColor = Color.White,
                FlatStyle = FlatStyle.Flat,
                Enabled = _data.DailyLimitEnabled
            };
            for (var minutes = 60; minutes <= 12 * 60; minutes += 30)
            {
                var h = minutes / 60;
                var m = minutes % 60;
                _dailyLimitSelector.Items.Add(m == 0 ? $"{h} 時間" : $"{h} 時間 {m} 分");
            }
            _dailyLimitSelector.SelectedIndex = Math.Clamp((_data.DailyLimitMinutes - 60) / 30, 0, _dailyLimitSelector.Items.Count - 1);
            _dailyLimitSelector.SelectedIndexChanged += (_, _) =>
            {
                if (_isInitializing || _dailyLimitSelector.SelectedIndex < 0) return;
                _data.DailyLimitMinutes = 60 + _dailyLimitSelector.SelectedIndex * 30;
                EvaluateGrayscaleState();
                SaveData();
                RefreshDashboard();
            };
            sidebar.Controls.Add(_dailyLimitSelector);

            _grayscaleToggle = new CheckBox
            {
                Text = "到達時に画面をグレースケール化",
                Checked = _data.GrayscaleOnLimitEnabled,
                Enabled = _data.DailyLimitEnabled,
                Location = new Point(25, 326),
                AutoSize = true,
                ForeColor = Color.FromArgb(224, 236, 230),
                BackColor = Color.Transparent,
                Font = new Font("Yu Gothic UI", 9F)
            };
            _grayscaleToggle.CheckedChanged += (_, _) =>
            {
                if (_isInitializing) return;
                _data.GrayscaleOnLimitEnabled = _grayscaleToggle.Checked;
                EvaluateGrayscaleState();
                SaveData();
                RefreshDashboard();
            };
            sidebar.Controls.Add(_grayscaleToggle);

            _grayscaleTestButton = new Button
            {
                Text = "グレースケールをテスト",
                Location = new Point(25, 354),
                Size = new Size(186, 32),
                FlatStyle = FlatStyle.Flat,
                BackColor = Color.FromArgb(39, 62, 53),
                ForeColor = Color.White,
                Font = new Font("Yu Gothic UI", 9F, FontStyle.Bold),
                Cursor = Cursors.Hand
            };
            _grayscaleTestButton.FlatAppearance.BorderSize = 0;
            _grayscaleTestButton.Click += (_, _) => ToggleGrayscaleTest();
            sidebar.Controls.Add(_grayscaleTestButton);

            var reminderTitle = MakeLabel("運動・休憩リマインダー", 10, Color.FromArgb(150, 178, 165), true);
            reminderTitle.Location = new Point(25, 404);
            reminderTitle.AutoSize = true;
            sidebar.Controls.Add(reminderTitle);

            _movementToggle = new CheckBox
            {
                Text = "運動リマインダーを有効にする",
                Checked = _data.MovementReminderEnabled,
                Location = new Point(25, 430),
                AutoSize = true,
                ForeColor = Color.FromArgb(224, 236, 230),
                BackColor = Color.Transparent,
                Font = new Font("Yu Gothic UI", 9F)
            };
            _movementToggle.CheckedChanged += (_, _) =>
            {
                if (_isInitializing) return;
                _data.MovementReminderEnabled = _movementToggle.Checked;
                UpdateMovementScheduleControlStates();
                if (_data.MovementReminderEnabled)
                {
                    _nextReminderAtSeconds = _activeStreakSeconds + _data.BreakIntervalMinutes * 60L;
                }
                SaveData();
                RefreshDashboard();
            };
            sidebar.Controls.Add(_movementToggle);

            _scheduleSelector = new ComboBox
            {
                DropDownStyle = ComboBoxStyle.DropDownList,
                Font = new Font("Yu Gothic UI", 9.5F),
                Location = new Point(25, 458),
                Width = 186,
                BackColor = Color.FromArgb(39, 62, 53),
                ForeColor = Color.White,
                FlatStyle = FlatStyle.Flat
            };
            foreach (var preset in SchedulePresets)
            {
                _scheduleSelector.Items.Add(preset);
            }
            _scheduleSelector.SelectedIndexChanged += (_, _) =>
            {
                if (_isInitializing || _isSyncingSchedule) return;
                if (_scheduleSelector.SelectedItem is BreakSchedulePreset preset && preset.IntervalMinutes > 0)
                {
                    _isSyncingSchedule = true;
                    _breakIntervalInput.Value = preset.IntervalMinutes;
                    _breakDurationInput.Value = preset.DurationMinutes;
                    _isSyncingSchedule = false;
                    ApplyMovementSchedule(preset.IntervalMinutes, preset.DurationMinutes);
                }
            };
            sidebar.Controls.Add(_scheduleSelector);

            var intervalCaption = MakeLabel("間隔(分)", 8.5F, Color.FromArgb(188, 206, 197));
            intervalCaption.Location = new Point(25, 492);
            intervalCaption.AutoSize = true;
            sidebar.Controls.Add(intervalCaption);

            _breakIntervalInput = new NumericUpDown
            {
                Location = new Point(25, 512),
                Width = 86,
                Minimum = 10,
                Maximum = 120,
                Increment = 5,
                Value = Math.Clamp(_data.BreakIntervalMinutes, 10, 120),
                BackColor = Color.FromArgb(39, 62, 53),
                ForeColor = Color.White,
                Font = new Font("Yu Gothic UI", 9.5F)
            };
            _breakIntervalInput.ValueChanged += (_, _) =>
            {
                if (_isInitializing || _isSyncingSchedule) return;
                ApplyMovementSchedule((int)_breakIntervalInput.Value, (int)_breakDurationInput.Value);
                SelectMatchingSchedulePreset();
            };
            sidebar.Controls.Add(_breakIntervalInput);

            var durationCaption = MakeLabel("休憩(分)", 8.5F, Color.FromArgb(188, 206, 197));
            durationCaption.Location = new Point(125, 492);
            durationCaption.AutoSize = true;
            sidebar.Controls.Add(durationCaption);

            _breakDurationInput = new NumericUpDown
            {
                Location = new Point(125, 512),
                Width = 86,
                Minimum = 1,
                Maximum = 30,
                Increment = 1,
                Value = Math.Clamp(_data.BreakDurationMinutes, 1, 30),
                BackColor = Color.FromArgb(39, 62, 53),
                ForeColor = Color.White,
                Font = new Font("Yu Gothic UI", 9.5F)
            };
            _breakDurationInput.ValueChanged += (_, _) =>
            {
                if (_isInitializing || _isSyncingSchedule) return;
                ApplyMovementSchedule((int)_breakIntervalInput.Value, (int)_breakDurationInput.Value);
                SelectMatchingSchedulePreset();
            };
            sidebar.Controls.Add(_breakDurationInput);

            SelectMatchingSchedulePreset();
            UpdateMovementScheduleControlStates();

            var eyesightTitle = MakeLabel("目の休憩リマインダー", 10, Color.FromArgb(150, 178, 165), true);
            eyesightTitle.Location = new Point(25, 558);
            eyesightTitle.AutoSize = true;
            sidebar.Controls.Add(eyesightTitle);

            _eyesightToggle = new CheckBox
            {
                Text = "目の休憩を有効にする",
                Checked = _data.EyesightReminderEnabled,
                Location = new Point(25, 586),
                AutoSize = true,
                ForeColor = Color.FromArgb(224, 236, 230),
                BackColor = Color.Transparent,
                Font = new Font("Yu Gothic UI", 9.5F)
            };
            _eyesightToggle.CheckedChanged += (_, _) =>
            {
                if (_isInitializing) return;
                _data.EyesightReminderEnabled = _eyesightToggle.Checked;
                _eyesightIntervalSelector.Enabled = _data.EyesightReminderEnabled;
                _eyesightDurationSelector.Enabled = _data.EyesightReminderEnabled;
                if (_data.EyesightReminderEnabled)
                {
                    _nextEyesightReminderAtSeconds = _eyesightStreakSeconds + _data.EyesightIntervalMinutes * 60L;
                }
                SaveData();
                RefreshDashboard();
            };
            sidebar.Controls.Add(_eyesightToggle);

            _eyesightIntervalSelector = new ComboBox
            {
                DropDownStyle = ComboBoxStyle.DropDownList,
                Font = new Font("Yu Gothic UI", 9.5F),
                Location = new Point(25, 616),
                Width = 98,
                BackColor = Color.FromArgb(39, 62, 53),
                ForeColor = Color.White,
                FlatStyle = FlatStyle.Flat,
                Enabled = _data.EyesightReminderEnabled
            };
            _eyesightIntervalSelector.Items.AddRange(new object[] { "15 分ごと", "20 分ごと", "30 分ごと" });
            _eyesightIntervalSelector.SelectedIndex = _data.EyesightIntervalMinutes switch { 15 => 0, 30 => 2, _ => 1 };
            _eyesightIntervalSelector.SelectedIndexChanged += (_, _) =>
            {
                if (_isInitializing) return;
                _data.EyesightIntervalMinutes = _eyesightIntervalSelector.SelectedIndex switch { 0 => 15, 2 => 30, _ => 20 };
                _nextEyesightReminderAtSeconds = _eyesightStreakSeconds + _data.EyesightIntervalMinutes * 60L;
                SaveData();
                RefreshDashboard();
            };
            sidebar.Controls.Add(_eyesightIntervalSelector);

            _eyesightDurationSelector = new ComboBox
            {
                DropDownStyle = ComboBoxStyle.DropDownList,
                Font = new Font("Yu Gothic UI", 9.5F),
                Location = new Point(131, 616),
                Width = 80,
                BackColor = Color.FromArgb(39, 62, 53),
                ForeColor = Color.White,
                FlatStyle = FlatStyle.Flat,
                Enabled = _data.EyesightReminderEnabled
            };
            _eyesightDurationSelector.Items.AddRange(new object[] { "20 秒", "30 秒" });
            _eyesightDurationSelector.SelectedIndex = _data.EyesightBreakSeconds >= 30 ? 1 : 0;
            _eyesightDurationSelector.SelectedIndexChanged += (_, _) =>
            {
                if (_isInitializing) return;
                _data.EyesightBreakSeconds = _eyesightDurationSelector.SelectedIndex == 1 ? 30 : 20;
                SaveData();
                RefreshDashboard();
            };
            sidebar.Controls.Add(_eyesightDurationSelector);

            var notificationTitle = MakeLabel("通知とサウンド", 10, Color.FromArgb(150, 178, 165), true);
            notificationTitle.Location = new Point(25, 668);
            notificationTitle.AutoSize = true;
            sidebar.Controls.Add(notificationTitle);

            _soundToggle = new CheckBox
            {
                Text = "休憩の開始・終了時に通知音",
                Checked = _data.SoundEnabled,
                Location = new Point(25, 696),
                AutoSize = true,
                ForeColor = Color.FromArgb(224, 236, 230),
                BackColor = Color.Transparent,
                Font = new Font("Yu Gothic UI", 9F)
            };
            _soundToggle.CheckedChanged += (_, _) =>
            {
                if (_isInitializing) return;
                _data.SoundEnabled = _soundToggle.Checked;
                SaveData();
            };
            sidebar.Controls.Add(_soundToggle);

            var historyTitle = MakeLabel("履歴データの管理", 10, Color.FromArgb(150, 178, 165), true);
            historyTitle.Location = new Point(25, 738);
            historyTitle.AutoSize = true;
            sidebar.Controls.Add(historyTitle);

            var retentionCaption = MakeLabel("自動保持期間", 8.5F, Color.FromArgb(188, 206, 197));
            retentionCaption.Location = new Point(25, 766);
            retentionCaption.AutoSize = true;
            sidebar.Controls.Add(retentionCaption);

            _retentionSelector = new ComboBox
            {
                DropDownStyle = ComboBoxStyle.DropDownList,
                Font = new Font("Yu Gothic UI", 9.5F),
                Location = new Point(25, 788),
                Width = 186,
                BackColor = Color.FromArgb(39, 62, 53),
                ForeColor = Color.White,
                FlatStyle = FlatStyle.Flat
            };
            _retentionSelector.Items.AddRange(new object[] { "30 日間", "90 日間", "180 日間", "365 日間" });
            _retentionSelector.SelectedIndex = _data.HistoryRetentionDays switch
            {
                30 => 0,
                180 => 2,
                365 => 3,
                _ => 1
            };
            _retentionSelector.SelectedIndexChanged += (_, _) =>
            {
                if (_isInitializing) return;
                _data.HistoryRetentionDays = _retentionSelector.SelectedIndex switch
                {
                    0 => 30,
                    2 => 180,
                    3 => 365,
                    _ => 90
                };
                PruneOldHistory();
                SaveData();
                RefreshDashboard();
            };
            sidebar.Controls.Add(_retentionSelector);

            var clearHistoryButton = new Button
            {
                Text = "履歴をすべてクリア",
                Location = new Point(25, 830),
                Size = new Size(186, 34),
                FlatStyle = FlatStyle.Flat,
                BackColor = Color.FromArgb(47, 68, 60),
                ForeColor = Color.FromArgb(245, 210, 202),
                Font = new Font("Yu Gothic UI", 9F, FontStyle.Bold),
                Cursor = Cursors.Hand
            };
            clearHistoryButton.FlatAppearance.BorderSize = 0;
            clearHistoryButton.Click += (_, _) => ConfirmAndClearHistory();
            sidebar.Controls.Add(clearHistoryButton);

            var privacy = MakeLabel("利用時間はこのPC内に保存されます。\nウィンドウを閉じてもトレイで計測を継続します。", 8.5F, Color.FromArgb(171, 190, 181));
            privacy.Location = new Point(25, 878);
            privacy.Size = new Size(192, 60);
            sidebar.Controls.Add(privacy);
            return sidebar;
        }

        private Control BuildHeader()
        {
            var panel = new Panel { Dock = DockStyle.Fill, Size = new Size(800, 86), BackColor = CanvasColor };
            var title = MakeLabel("今日のウェルビーイング", 22, InkColor, true);
            title.Location = new Point(0, 4);
            title.AutoSize = true;
            panel.Controls.Add(title);

            _dateLabel = MakeLabel(DateTime.Now.ToString("yyyy年M月d日 (ddd)"), 10, MutedColor);
            _dateLabel.Location = new Point(2, 46);
            _dateLabel.AutoSize = true;
            panel.Controls.Add(_dateLabel);

            var greeting = MakeLabel("自分のペースで、心地よい一日を。", 10, MutedColor);
            greeting.Dock = DockStyle.Right;
            greeting.TextAlign = ContentAlignment.MiddleRight;
            greeting.AutoSize = true;
            greeting.Padding = new Padding(0, 0, 4, 16);
            panel.Controls.Add(greeting);
            return panel;
        }

        private Control BuildGrayscaleBanner()
        {
            _grayscaleBanner = new Panel
            {
                Dock = DockStyle.Top,
                Height = 46,
                BackColor = Color.FromArgb(250, 236, 232),
                Margin = new Padding(0, 0, 0, 12),
                Visible = false
            };

            _grayscaleBannerLabel = MakeLabel("スクリーンタイム上限に達したため、画面をグレースケール表示にしています。", 9.5F, WarningColor, true);
            _grayscaleBannerLabel.Location = new Point(16, 13);
            _grayscaleBannerLabel.AutoSize = true;
            _grayscaleBanner.Controls.Add(_grayscaleBannerLabel);

            _grayscaleDismissButton = MakeSecondaryButton("今日は一時解除", 124, 30);
            _grayscaleDismissButton.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            _grayscaleDismissButton.Location = new Point(_grayscaleBanner.Width - 140, 8);
            _grayscaleDismissButton.Click += (_, _) => DismissGrayscale();
            _grayscaleBanner.Controls.Add(_grayscaleDismissButton);

            return _grayscaleBanner;
        }

        private Control BuildStats()
        {
            var cards = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 3, RowCount = 1, BackColor = CanvasColor, Padding = new Padding(0, 0, 0, 10) };
            for (var i = 0; i < 3; i++) cards.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 33.333F));
            cards.Controls.Add(BuildStatCard("今日のPC利用時間", "アプリ起動中に計測中", out _usageValue, out _usageCaption), 0, 0);
            cards.Controls.Add(BuildStatCard("連続利用", "こまめな休憩を意識", out _streakValue, out _), 1, 0);
            var activeCard = BuildStatCard("1日の上限", "目安: 8時間以内", out _goalValue, out _goalCaption, marginRight: 0);
            _goalValue.Text = "8 時間";
            _goalProgress = new ProgressBar { Location = new Point(20, 108), Size = new Size(190, 8), Maximum = 100, Style = ProgressBarStyle.Continuous, ForeColor = AccentColor };
            activeCard.Controls.Add(_goalProgress);
            cards.Controls.Add(activeCard, 2, 0);
            return cards;
        }

        private Control BuildStatCard(string heading, string caption, out Label value, out Label note, int marginRight = 14)
        {
            var card = new Panel { Dock = DockStyle.Fill, BackColor = Color.White, Margin = new Padding(0, 0, marginRight, 0), Padding = new Padding(20) };
            var title = MakeLabel(heading, 10, MutedColor, true);
            title.Location = new Point(20, 16);
            title.AutoSize = true;
            card.Controls.Add(title);
            value = MakeLabel("0 分", 23, InkColor, true);
            value.Location = new Point(20, 44);
            value.AutoSize = true;
            card.Controls.Add(value);
            note = MakeLabel(caption, 9, MutedColor);
            note.Location = new Point(20, 84);
            note.AutoSize = true;
            card.Controls.Add(note);
            return card;
        }

        private Control BuildWeeklyHistoryCard()
        {
            var card = new Panel
            {
                Dock = DockStyle.Fill,
                BackColor = Color.White,
                Margin = new Padding(0, 4, 0, 14),
                Padding = new Padding(22, 16, 22, 14)
            };

            var topBar = new Panel { Dock = DockStyle.Top, Height = 46, BackColor = Color.White };

            var title = MakeLabel("週間スクリーンタイム", 13, InkColor, true);
            title.Location = new Point(0, 0);
            title.AutoSize = true;
            topBar.Controls.Add(title);

            _weekAverageLabel = MakeLabel("1日平均: 0 分", 9.5F, AccentColor, true);
            _weekAverageLabel.Location = new Point(2, 24);
            _weekAverageLabel.AutoSize = true;
            topBar.Controls.Add(_weekAverageLabel);

            var navFlow = new FlowLayoutPanel
            {
                Dock = DockStyle.Right,
                AutoSize = true,
                FlowDirection = FlowDirection.LeftToRight,
                WrapContents = false,
                Padding = new Padding(0, 4, 0, 0),
                BackColor = Color.White
            };

            _prevWeekButton = MakeSecondaryButton("◀ 前週", 76, 30);
            _prevWeekButton.Click += (_, _) => ShiftSelectedWeek(-7);

            _weekRangeLabel = MakeLabel("", 9.5F, InkColor, true);
            _weekRangeLabel.AutoSize = true;
            _weekRangeLabel.Padding = new Padding(8, 6, 8, 0);

            _nextWeekButton = MakeSecondaryButton("次週 ▶", 76, 30);
            _nextWeekButton.Click += (_, _) => ShiftSelectedWeek(7);

            _thisWeekButton = MakeSecondaryButton("今週", 56, 30);
            _thisWeekButton.Click += (_, _) => ResetSelectedWeek();

            navFlow.Controls.Add(_prevWeekButton);
            navFlow.Controls.Add(_weekRangeLabel);
            navFlow.Controls.Add(_nextWeekButton);
            navFlow.Controls.Add(_thisWeekButton);
            topBar.Controls.Add(navFlow);

            _weeklyChart = new WeeklyChartControl { Dock = DockStyle.Fill };

            card.Controls.Add(_weeklyChart);
            card.Controls.Add(topBar);
            return card;
        }

        private Control BuildDetails()
        {
            var row = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, BackColor = CanvasColor, Padding = Padding.Empty };
            row.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
            row.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));

            var breakCard = new Panel { Dock = DockStyle.Fill, BackColor = Color.White, Margin = new Padding(0, 0, 14, 0), Padding = new Padding(22) };
            var breakTitle = MakeLabel("運動・休憩リマインダー", 13, InkColor, true);
            breakTitle.Location = new Point(22, 20);
            breakTitle.AutoSize = true;
            breakCard.Controls.Add(breakTitle);
            _statusLabel = MakeLabel("休憩間隔に達するとお知らせします。", 10, MutedColor);
            _statusLabel.Location = new Point(22, 56);
            _statusLabel.Size = new Size(340, 44);
            breakCard.Controls.Add(_statusLabel);
            var breakButton = new Button
            {
                Location = new Point(22, 114),
                Size = new Size(196, 40),
                FlatStyle = FlatStyle.Flat,
                BackColor = AccentColor,
                ForeColor = Color.White,
                Font = new Font("Yu Gothic UI", 10, FontStyle.Bold),
                Cursor = Cursors.Hand
            };
            breakButton.FlatAppearance.BorderSize = 0;
            _breakButtonLabel = MakeLabel("5分休憩を始める", 10, Color.White, true);
            _breakButtonLabel.AutoSize = false;
            _breakButtonLabel.TextAlign = ContentAlignment.MiddleCenter;
            _breakButtonLabel.Dock = DockStyle.Fill;
            breakButton.Controls.Add(_breakButtonLabel);
            breakButton.Click += (_, _) => ToggleBreak();
            breakCard.Controls.Add(breakButton);
            row.Controls.Add(breakCard, 0, 0);

            var eyesightCard = new Panel { Dock = DockStyle.Fill, BackColor = Color.White, Margin = Padding.Empty, Padding = new Padding(22) };
            var eyesightTitle = MakeLabel("目の休憩リマインダー", 13, InkColor, true);
            eyesightTitle.Location = new Point(22, 20);
            eyesightTitle.AutoSize = true;
            eyesightCard.Controls.Add(eyesightTitle);
            _eyesightStatusLabel = MakeLabel("目の休憩リマインダーはOFFです。", 10, MutedColor);
            _eyesightStatusLabel.Location = new Point(22, 56);
            _eyesightStatusLabel.Size = new Size(340, 44);
            eyesightCard.Controls.Add(_eyesightStatusLabel);
            var eyesightButton = new Button
            {
                Location = new Point(22, 114),
                Size = new Size(210, 40),
                FlatStyle = FlatStyle.Flat,
                BackColor = EyeAccentColor,
                ForeColor = Color.White,
                Font = new Font("Yu Gothic UI", 10, FontStyle.Bold),
                Cursor = Cursors.Hand
            };
            eyesightButton.FlatAppearance.BorderSize = 0;
            _eyesightButtonLabel = MakeLabel("20秒の目の休憩を始める", 10, Color.White, true);
            _eyesightButtonLabel.AutoSize = false;
            _eyesightButtonLabel.TextAlign = ContentAlignment.MiddleCenter;
            _eyesightButtonLabel.Dock = DockStyle.Fill;
            eyesightButton.Controls.Add(_eyesightButtonLabel);
            eyesightButton.Click += (_, _) => ToggleEyesightBreak();
            eyesightCard.Controls.Add(eyesightButton);
            row.Controls.Add(eyesightCard, 1, 0);
            return row;
        }

        private void OnTimerTick(object? sender, EventArgs e)
        {
            var now = DateTime.Now;
            var elapsed = Math.Clamp((long)Math.Round((now - _lastSample).TotalSeconds), 1, 5);
            _lastSample = now;

            var today = TodayKey();
            if (today != _currentDateKey)
            {
                var wasCurrentWeek = _selectedWeekStart == GetWeekStartMonday(DateTime.Today.AddDays(-1));
                _currentDateKey = today;
                _grayscaleSuppressedDate = null;
                _activeStreakSeconds = 0;
                _eyesightStreakSeconds = 0;
                _nextReminderAtSeconds = _data.BreakIntervalMinutes * 60L;
                _nextEyesightReminderAtSeconds = _data.EyesightIntervalMinutes * 60L;
                if (wasCurrentWeek)
                {
                    _selectedWeekStart = GetWeekStartMonday(DateTime.Today);
                }
                PruneOldHistory();
                EvaluateGrayscaleState();
                SaveData();
            }

            if (_eyesightBreakEndsAt.HasValue)
            {
                var remaining = _eyesightBreakEndsAt.Value - now;
                if (remaining <= TimeSpan.Zero)
                {
                    FinishEyesightBreak(notifyCompletion: true);
                }
                else
                {
                    _eyesightCountdownToast?.UpdateContent(
                        "目の休憩中",
                        $"遠くを見て目を休めましょう。あと {Math.Ceiling(remaining.TotalSeconds):0} 秒");
                }
            }

            if (_breakEndsAt.HasValue)
            {
                if (now >= _breakEndsAt.Value)
                {
                    FinishBreak(notifyCompletion: true);
                }
            }
            else if (GetIdleMilliseconds() <= 120_000)
            {
                if (_data.ScreenTimeTrackingEnabled)
                {
                    _data.DailySeconds.TryGetValue(today, out var seconds);
                    seconds += elapsed;
                    _data.DailySeconds[today] = seconds;
                    CheckDailyLimitReached(today, seconds);
                }

                if (!_eyesightBreakEndsAt.HasValue)
                {
                    _activeStreakSeconds += elapsed;
                    _eyesightStreakSeconds += elapsed;
                }

                if (_data.MovementReminderEnabled
                    && !_movementPromptOpen
                    && _activeStreakSeconds >= _nextReminderAtSeconds)
                {
                    PromptMovementBreak();
                }
                else if (_data.EyesightReminderEnabled
                    && !_eyesightPromptOpen
                    && !_eyesightBreakEndsAt.HasValue
                    && _eyesightStreakSeconds >= _nextEyesightReminderAtSeconds)
                {
                    PromptEyesightBreak();
                }
            }
            else
            {
                _activeStreakSeconds = 0;
                _eyesightStreakSeconds = 0;
                _nextReminderAtSeconds = _data.BreakIntervalMinutes * 60L;
                _nextEyesightReminderAtSeconds = _data.EyesightIntervalMinutes * 60L;
            }

            _secondsSinceSave += elapsed;
            if (_secondsSinceSave >= 60)
            {
                _secondsSinceSave = 0;
                SaveData();
            }
            RefreshDashboard();
        }

        private static uint GetIdleMilliseconds()
        {
            var info = new LastInputInfo { Size = (uint)Marshal.SizeOf<LastInputInfo>() };
            if (!GetLastInputInfo(ref info))
                throw new Win32Exception(Marshal.GetLastWin32Error());
            return unchecked((uint)Environment.TickCount - info.Time);
        }

        private void ToggleBreak()
        {
            if (_breakEndsAt.HasValue)
            {
                FinishBreak(notifyCompletion: false);
            }
            else
            {
                StartBreak();
            }
        }

        private void StartBreak()
        {
            _breakEndsAt = DateTime.Now.AddMinutes(_data.BreakDurationMinutes);
            _activeStreakSeconds = 0;
            _nextReminderAtSeconds = _data.BreakIntervalMinutes * 60L;
            SoundNotifier.PlayBreakStart(_data.SoundEnabled);
            RefreshDashboard();
        }

        private void FinishBreak(bool notifyCompletion)
        {
            _breakEndsAt = null;
            _activeStreakSeconds = 0;
            _nextReminderAtSeconds = _data.BreakIntervalMinutes * 60L;
            RefreshDashboard();

            if (notifyCompletion)
            {
                SoundNotifier.PlayBreakEnd(_data.SoundEnabled);
                ShowToast(
                    "休憩が終了しました",
                    "リフレッシュできましたか？無理のないペースで作業を再開しましょう。",
                    AccentColor,
                    Array.Empty<ToastAction>(),
                    autoCloseSeconds: 8);
            }
        }

        private void ApplyMovementSchedule(int intervalMinutes, int durationMinutes)
        {
            _data.BreakIntervalMinutes = Math.Clamp(intervalMinutes, 10, 120);
            _data.BreakDurationMinutes = Math.Clamp(durationMinutes, 1, 30);
            _nextReminderAtSeconds = _activeStreakSeconds + _data.BreakIntervalMinutes * 60L;
            SaveData();
            RefreshDashboard();
        }

        private void SelectMatchingSchedulePreset()
        {
            var matched = SchedulePresets.Length - 1;
            for (var i = 0; i < SchedulePresets.Length - 1; i++)
            {
                if (SchedulePresets[i].IntervalMinutes == _data.BreakIntervalMinutes
                    && SchedulePresets[i].DurationMinutes == _data.BreakDurationMinutes)
                {
                    matched = i;
                    break;
                }
            }
            _isSyncingSchedule = true;
            _scheduleSelector.SelectedIndex = matched;
            _isSyncingSchedule = false;
        }

        private void UpdateMovementScheduleControlStates()
        {
            _scheduleSelector.Enabled = _data.MovementReminderEnabled;
            _breakIntervalInput.Enabled = _data.MovementReminderEnabled;
            _breakDurationInput.Enabled = _data.MovementReminderEnabled;
        }

        private void PromptMovementBreak()
        {
            _movementPromptOpen = true;
            SoundNotifier.PlayBreakStart(_data.SoundEnabled);

            var toast = ShowToast(
                "運動・休憩の時間です",
                $"少し画面から離れて、{_data.BreakDurationMinutes}分ほど体を動かして休憩しませんか？",
                AccentColor,
                new[]
                {
                    new ToastAction("休憩する", true, () =>
                    {
                        _movementPromptOpen = false;
                        StartBreak();
                    }),
                    new ToastAction("後で通知 (5分)", false, () =>
                    {
                        _movementPromptOpen = false;
                        _nextReminderAtSeconds = _activeStreakSeconds + 5 * 60L;
                        RefreshDashboard();
                    }),
                    new ToastAction("スキップ", false, () =>
                    {
                        _movementPromptOpen = false;
                        _nextReminderAtSeconds = _activeStreakSeconds + _data.BreakIntervalMinutes * 60L;
                        RefreshDashboard();
                    })
                },
                autoCloseSeconds: 30);

            toast.FormClosed += (_, _) =>
            {
                if (_movementPromptOpen)
                {
                    _movementPromptOpen = false;
                    _nextReminderAtSeconds = _activeStreakSeconds + 5 * 60L;
                    RefreshDashboard();
                }
            };
        }

        private void PromptEyesightBreak()
        {
            _eyesightPromptOpen = true;
            SoundNotifier.PlayBreakStart(_data.SoundEnabled);

            var seconds = _data.EyesightBreakSeconds;
            var toast = ShowToast(
                "目の休憩の時間です",
                $"画面から目を離して、遠くを {seconds} 秒ほど眺めて目を休めましょう。",
                EyeAccentColor,
                new[]
                {
                    new ToastAction($"{seconds}秒休憩する", true, () =>
                    {
                        _eyesightPromptOpen = false;
                        StartEyesightBreak();
                    }),
                    new ToastAction("後で通知 (5分)", false, () =>
                    {
                        _eyesightPromptOpen = false;
                        _nextEyesightReminderAtSeconds = _eyesightStreakSeconds + 5 * 60L;
                        RefreshDashboard();
                    }),
                    new ToastAction("スキップ", false, () =>
                    {
                        _eyesightPromptOpen = false;
                        _nextEyesightReminderAtSeconds = _eyesightStreakSeconds + _data.EyesightIntervalMinutes * 60L;
                        RefreshDashboard();
                    })
                },
                autoCloseSeconds: 25);

            toast.FormClosed += (_, _) =>
            {
                if (_eyesightPromptOpen)
                {
                    _eyesightPromptOpen = false;
                    _nextEyesightReminderAtSeconds = _eyesightStreakSeconds + 5 * 60L;
                    RefreshDashboard();
                }
            };
        }

        private ReminderToastForm ShowToast(
            string title,
            string message,
            Color accentColor,
            IReadOnlyList<ToastAction> actions,
            int autoCloseSeconds)
        {
            if (_activeToast is not null && !_activeToast.IsDisposed)
            {
                _activeToast.Close();
            }

            var toast = new ReminderToastForm(title, message, accentColor, actions, autoCloseSeconds);
            _activeToast = toast;
            toast.Show();
            return toast;
        }

        private void ToggleEyesightBreak()
        {
            if (_eyesightBreakEndsAt.HasValue)
            {
                FinishEyesightBreak(notifyCompletion: false);
            }
            else
            {
                StartEyesightBreak();
            }
        }

        private void StartEyesightBreak()
        {
            var seconds = _data.EyesightBreakSeconds;
            _eyesightBreakEndsAt = DateTime.Now.AddSeconds(seconds);
            _eyesightStreakSeconds = 0;
            _nextEyesightReminderAtSeconds = _data.EyesightIntervalMinutes * 60L;
            SoundNotifier.PlayBreakStart(_data.SoundEnabled);

            if (_activeToast is not null && !_activeToast.IsDisposed)
            {
                _activeToast.Close();
            }
            if (_eyesightCountdownToast is not null && !_eyesightCountdownToast.IsDisposed)
            {
                _eyesightCountdownToast.Close();
            }

            _eyesightCountdownToast = new ReminderToastForm(
                "目の休憩中",
                $"遠くを見て目を休めましょう。あと {seconds} 秒",
                EyeAccentColor,
                new[] { new ToastAction("終了する", false, () => FinishEyesightBreak(notifyCompletion: false)) },
                autoCloseSeconds: seconds + 5);
            _eyesightCountdownToast.Show();
            RefreshDashboard();
        }

        private void FinishEyesightBreak(bool notifyCompletion)
        {
            _eyesightBreakEndsAt = null;
            _eyesightStreakSeconds = 0;
            _nextEyesightReminderAtSeconds = _data.EyesightIntervalMinutes * 60L;

            if (_eyesightCountdownToast is not null && !_eyesightCountdownToast.IsDisposed)
            {
                _eyesightCountdownToast.Close();
                _eyesightCountdownToast = null;
            }

            RefreshDashboard();

            if (notifyCompletion)
            {
                SoundNotifier.PlayBreakEnd(_data.SoundEnabled);
                ShowToast(
                    "目の休憩が完了しました",
                    "作業に戻ることができます。",
                    EyeAccentColor,
                    Array.Empty<ToastAction>(),
                    autoCloseSeconds: 6);
            }
        }

        private void ShiftSelectedWeek(int deltaDays)
        {
            var currentWeekStart = GetWeekStartMonday(DateTime.Today);
            var candidate = _selectedWeekStart.AddDays(deltaDays);
            if (candidate > currentWeekStart)
            {
                candidate = currentWeekStart;
            }
            _selectedWeekStart = candidate;
            RefreshDashboard();
        }

        private void ResetSelectedWeek()
        {
            _selectedWeekStart = GetWeekStartMonday(DateTime.Today);
            RefreshDashboard();
        }

        private void ConfirmAndClearHistory()
        {
            var confirm = MessageBox.Show(
                this,
                "保存されているすべてのスクリーンタイム履歴を削除しますか？\nこの操作は取り消せません。",
                "履歴のクリア",
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Warning);

            if (confirm != DialogResult.Yes) return;

            _data.DailySeconds.Clear();
            _data.LastLimitNotifiedDate = null;
            _grayscaleSuppressedDate = null;
            EvaluateGrayscaleState();
            SaveData();
            RefreshDashboard();
        }

        private void CheckDailyLimitReached(string today, long secondsToday)
        {
            if (!_data.DailyLimitEnabled) return;

            var limitSeconds = _data.DailyLimitMinutes * 60L;
            if (secondsToday < limitSeconds)
            {
                return;
            }

            EvaluateGrayscaleState();

            if (_data.LastLimitNotifiedDate == today)
            {
                return;
            }

            _data.LastLimitNotifiedDate = today;
            SaveData();
            NotifyDailyLimitReached();
        }

        private void NotifyDailyLimitReached()
        {
            SoundNotifier.PlayLimitReached(_data.SoundEnabled);
            var limitText = FormatDuration(TimeSpan.FromMinutes(_data.DailyLimitMinutes));
            var body = _data.GrayscaleOnLimitEnabled
                ? $"今日のスクリーンタイムが上限（{limitText}）に達しました。画面をグレースケールに切り替えます。"
                : $"今日のスクリーンタイムが上限（{limitText}）に達しました。そろそろPCから離れて目を休めましょう。";
            ShowToast(
                "1日のスクリーンタイム上限に達しました",
                body,
                WarningColor,
                new[]
                {
                    new ToastAction("ダッシュボードを開く", true, RestoreFromTray),
                    new ToastAction("閉じる", false, () => { })
                },
                autoCloseSeconds: 20);
        }

        private void EvaluateGrayscaleState()
        {
            var today = TodayKey();
            _data.DailySeconds.TryGetValue(today, out var secondsToday);
            var limitReached = _data.DailyLimitEnabled && secondsToday >= _data.DailyLimitMinutes * 60L;
            var suppressedToday = _grayscaleSuppressedDate == today;

            var shouldEnable = _grayscaleTestActive
                || (_data.GrayscaleOnLimitEnabled && limitReached && !suppressedToday);

            if (shouldEnable)
            {
                if (!_grayscale.IsActive)
                {
                    _grayscale.Enable();
                }
            }
            else if (_grayscale.IsActive)
            {
                _grayscale.Disable();
            }
        }

        private void ToggleGrayscaleTest()
        {
            _grayscaleTestActive = !_grayscaleTestActive;
            EvaluateGrayscaleState();
            if (_grayscaleTestActive && !_grayscale.IsActive && !string.IsNullOrEmpty(_grayscale.LastError))
            {
                _grayscaleTestActive = false;
                MessageBox.Show(this, _grayscale.LastError, "グレースケールの適用エラー", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
            RefreshDashboard();
        }

        private void DismissGrayscale()
        {
            if (_grayscaleTestActive)
            {
                _grayscaleTestActive = false;
            }
            else
            {
                _grayscaleSuppressedDate = TodayKey();
            }
            EvaluateGrayscaleState();
            RefreshDashboard();
        }

        private void PruneOldHistory()
        {
            if (_data.HistoryRetentionDays <= 0 || _data.DailySeconds.Count == 0) return;

            var cutoff = DateTime.Today.AddDays(-_data.HistoryRetentionDays);
            var keysToRemove = new List<string>();
            foreach (var key in _data.DailySeconds.Keys)
            {
                if (DateTime.TryParseExact(key, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date)
                    && date < cutoff)
                {
                    keysToRemove.Add(key);
                }
            }

            foreach (var key in keysToRemove)
            {
                _data.DailySeconds.Remove(key);
            }
        }

        private void RefreshDashboard()
        {
            _dateLabel.Text = DateTime.Now.ToString("yyyy年M月d日 (ddd)");

            _data.DailySeconds.TryGetValue(TodayKey(), out var secondsToday);
            _usageValue.Text = FormatDuration(TimeSpan.FromSeconds(secondsToday));
            _usageCaption.Text = _data.ScreenTimeTrackingEnabled ? "アプリ起動中に計測中" : "記録は一時停止中";
            _usageCaption.ForeColor = _data.ScreenTimeTrackingEnabled ? MutedColor : WarningColor;

            _streakValue.Text = FormatDuration(TimeSpan.FromSeconds(_activeStreakSeconds));

            _grayscaleBanner.Visible = _grayscale.IsActive;
            if (_grayscale.IsActive)
            {
                _grayscaleBannerLabel.Text = _grayscaleTestActive
                    ? "グレースケールのテスト表示が有効です。"
                    : "スクリーンタイム上限に達したため、画面をグレースケール表示にしています。";
                _grayscaleDismissButton.Text = _grayscaleTestActive ? "テストを終了" : "今日は一時解除";
            }
            _grayscaleTestButton.Text = _grayscaleTestActive ? "テストを解除" : "グレースケールをテスト";

            if (_data.DailyLimitEnabled)
            {
                var limitSeconds = _data.DailyLimitMinutes * 60L;
                _goalValue.Text = FormatDuration(TimeSpan.FromMinutes(_data.DailyLimitMinutes));
                _goalProgress.Value = Math.Clamp((int)(secondsToday * 100 / Math.Max(1, limitSeconds)), 0, 100);
                _goalProgress.Visible = true;
                if (secondsToday >= limitSeconds)
                {
                    _goalCaption.Text = "本日の上限に到達しました";
                    _goalCaption.ForeColor = WarningColor;
                }
                else
                {
                    _goalCaption.Text = $"残り {FormatDuration(TimeSpan.FromSeconds(limitSeconds - secondsToday))}";
                    _goalCaption.ForeColor = MutedColor;
                }
            }
            else
            {
                _goalValue.Text = "OFF";
                _goalCaption.Text = "上限設定は無効です";
                _goalCaption.ForeColor = MutedColor;
                _goalProgress.Value = 0;
                _goalProgress.Visible = false;
            }

            // Weekly chart & summary
            var currentWeekStart = GetWeekStartMonday(DateTime.Today);
            var weekEnd = _selectedWeekStart.AddDays(6);
            _weekRangeLabel.Text = $"{_selectedWeekStart:yyyy/M/d} - {weekEnd:M/d}";
            _nextWeekButton.Enabled = _selectedWeekStart < currentWeekStart;
            _thisWeekButton.Enabled = _selectedWeekStart < currentWeekStart;

            long weekTotalSeconds = 0;
            var daysCounted = 0;
            for (var i = 0; i < 7; i++)
            {
                var date = _selectedWeekStart.AddDays(i);
                if (date > DateTime.Today) break;
                daysCounted++;
                if (_data.DailySeconds.TryGetValue(date.ToString("yyyy-MM-dd"), out var s))
                {
                    weekTotalSeconds += s;
                }
            }

            var avgSeconds = daysCounted > 0 ? weekTotalSeconds / daysCounted : 0;
            _weekAverageLabel.Text = $"1日平均: {FormatDuration(TimeSpan.FromSeconds(avgSeconds))}（合計: {FormatDuration(TimeSpan.FromSeconds(weekTotalSeconds))}）";
            _weeklyChart.SetData(_selectedWeekStart, _data.DailySeconds, _data.DailyLimitEnabled, _data.DailyLimitMinutes);

            if (_breakEndsAt.HasValue)
            {
                var remaining = _breakEndsAt.Value - DateTime.Now;
                _statusLabel.Text = $"休憩中です。あと {Math.Max(0, (int)remaining.TotalMinutes):D2}:{Math.Max(0, remaining.Seconds):D2}";
                _breakButtonLabel.Text = "休憩を終了する";
                _trayMovementItem.Text = "運動休憩を終了する";
            }
            else if (!_data.MovementReminderEnabled)
            {
                _statusLabel.Text = "運動リマインダーはOFFです。必要なときに手動で休憩できます。";
                _breakButtonLabel.Text = $"{_data.BreakDurationMinutes}分休憩を始める";
                _trayMovementItem.Text = $"{_data.BreakDurationMinutes}分の運動休憩を始める";
            }
            else
            {
                var minsLeft = Math.Max(0, (int)Math.Ceiling((_nextReminderAtSeconds - _activeStreakSeconds) / 60.0));
                _statusLabel.Text = $"{_data.BreakIntervalMinutes}分ごとに{_data.BreakDurationMinutes}分休憩（次のお知らせまで約 {minsLeft} 分）";
                _breakButtonLabel.Text = $"{_data.BreakDurationMinutes}分休憩を始める";
                _trayMovementItem.Text = $"{_data.BreakDurationMinutes}分の運動休憩を始める";
            }

            if (_eyesightBreakEndsAt.HasValue)
            {
                var remSeconds = Math.Max(0, (int)Math.Ceiling((_eyesightBreakEndsAt.Value - DateTime.Now).TotalSeconds));
                _eyesightStatusLabel.Text = $"目の休憩中です。遠くを見て目を休めましょう（あと {remSeconds} 秒）";
                _eyesightButtonLabel.Text = "目の休憩を終了する";
                _trayEyesightItem.Text = "目の休憩を終了する";
            }
            else if (!_data.EyesightReminderEnabled)
            {
                _eyesightStatusLabel.Text = "目の休憩リマインダーはOFFです。サイドバーから有効にできます。";
                _eyesightButtonLabel.Text = $"{_data.EyesightBreakSeconds}秒の目の休憩を始める";
                _trayEyesightItem.Text = $"{_data.EyesightBreakSeconds}秒の目の休憩を始める";
            }
            else
            {
                var minsLeft = Math.Max(0, (int)Math.Ceiling((_nextEyesightReminderAtSeconds - _eyesightStreakSeconds) / 60.0));
                _eyesightStatusLabel.Text = $"{_data.EyesightIntervalMinutes}分ごとに{_data.EyesightBreakSeconds}秒休憩（次のお知らせまで約 {minsLeft} 分）";
                _eyesightButtonLabel.Text = $"{_data.EyesightBreakSeconds}秒の目の休憩を始める";
                _trayEyesightItem.Text = $"{_data.EyesightBreakSeconds}秒の目の休憩を始める";
            }

            _trayGrayscaleItem.Visible = _grayscale.IsActive;
            var trayText = $"Wellbeing - 今日: {FormatDuration(TimeSpan.FromSeconds(secondsToday))}";
            _trayIcon.Text = trayText.Length <= 63 ? trayText : trayText[..63];
        }

        private static string FormatDuration(TimeSpan duration)
        {
            var totalMinutes = Math.Max(0, (int)duration.TotalMinutes);
            return totalMinutes >= 60
                ? $"{totalMinutes / 60}時間 {totalMinutes % 60}分"
                : $"{totalMinutes} 分";
        }

        private static string TodayKey() => DateTime.Now.ToString("yyyy-MM-dd");

        private static DateTime GetWeekStartMonday(DateTime date)
        {
            var diff = (7 + (date.DayOfWeek - DayOfWeek.Monday)) % 7;
            return date.Date.AddDays(-diff);
        }

        private static Label MakeLabel(string text, float size, Color color, bool bold = false) => new()
        {
            Text = text,
            Font = new Font("Yu Gothic UI", size, bold ? FontStyle.Bold : FontStyle.Regular),
            ForeColor = color,
            BackColor = Color.Transparent
        };

        private static Button MakeSecondaryButton(string text, int width, int height)
        {
            var btn = new Button
            {
                Text = text,
                Size = new Size(width, height),
                FlatStyle = FlatStyle.Flat,
                BackColor = SubtleButtonColor,
                ForeColor = InkColor,
                Font = new Font("Yu Gothic UI", 9F, FontStyle.Bold),
                Cursor = Cursors.Hand
            };
            btn.FlatAppearance.BorderSize = 0;
            return btn;
        }

        private void LoadData()
        {
            if (!File.Exists(_dataPath)) return;
            try
            {
                var loaded = JsonSerializer.Deserialize<ActivityData>(File.ReadAllText(_dataPath));
                if (loaded is null || loaded.DailySeconds is null)
                    throw new JsonException("保存データの形式が正しくありません。");
                _data = loaded;
                _data.BreakIntervalMinutes = Math.Clamp(_data.BreakIntervalMinutes, 10, 120);
                _data.BreakDurationMinutes = Math.Clamp(_data.BreakDurationMinutes, 1, 30);
                if (_data.HistoryRetentionDays is not (30 or 90 or 180 or 365))
                    _data.HistoryRetentionDays = 90;
                _data.DailyLimitMinutes = Math.Clamp(_data.DailyLimitMinutes, 60, 12 * 60);
                if (_data.EyesightIntervalMinutes is not (15 or 20 or 30))
                    _data.EyesightIntervalMinutes = 20;
                if (_data.EyesightBreakSeconds is not (20 or 30))
                    _data.EyesightBreakSeconds = 20;
                PruneOldHistory();
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or JsonException)
            {
                MessageBox.Show($"利用記録を読み込めませんでした。新しい記録を開始します。\n{exception.Message}",
                    "記録の読み込みエラー", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                _data = new ActivityData();
            }
        }

        private void SaveData()
        {
            try
            {
                PruneOldHistory();
                var directory = Path.GetDirectoryName(_dataPath)!;
                Directory.CreateDirectory(directory);
                File.WriteAllText(_dataPath, JsonSerializer.Serialize(_data));
                _saveErrorShown = false;
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                if (!_saveErrorShown)
                {
                    _saveErrorShown = true;
                    MessageBox.Show($"利用記録を保存できませんでした。\n{exception.Message}",
                        "記録の保存エラー", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                }
            }
        }

        private sealed class ActivityData
        {
            public ActivityData() { }

            public Dictionary<string, long> DailySeconds { get; set; } = new();
            public bool MovementReminderEnabled { get; set; } = true;
            public int BreakIntervalMinutes { get; set; } = 50;
            public int BreakDurationMinutes { get; set; } = 5;
            public bool ScreenTimeTrackingEnabled { get; set; } = true;
            public int HistoryRetentionDays { get; set; } = 90;
            public bool DailyLimitEnabled { get; set; } = true;
            public int DailyLimitMinutes { get; set; } = 480;
            public string? LastLimitNotifiedDate { get; set; }
            public bool GrayscaleOnLimitEnabled { get; set; } = false;
            public bool EyesightReminderEnabled { get; set; } = false;
            public int EyesightIntervalMinutes { get; set; } = 20;
            public int EyesightBreakSeconds { get; set; } = 20;
            public bool SoundEnabled { get; set; } = true;
        }
    }
}
