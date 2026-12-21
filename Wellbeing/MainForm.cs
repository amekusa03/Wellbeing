using System.ComponentModel;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text.Json;
using Wellbeing.Controls;
using Wellbeing.Services;

namespace Wellbeing
{
    public partial class MainForm : Form
    {
        private static readonly Color CanvasColor = Color.FromArgb(245, 247, 246);
        private static readonly Color InkColor = Color.FromArgb(35, 48, 44);
        private static readonly Color MutedColor = Color.FromArgb(115, 128, 122);
        private static readonly Color AccentColor = Color.FromArgb(54, 133, 103);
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
        private long _secondsSinceSave;
        private DateTime? _breakEndsAt;
        private bool _saveErrorShown;
        private bool _isInitializing = true;

        private Label _dateLabel = null!;
        private Label _usageValue = null!;
        private Label _usageCaption = null!;
        private Label _streakValue = null!;
        private Label _goalValue = null!;
        private Label _goalCaption = null!;
        private Label _statusLabel = null!;
        private Label _breakButtonLabel = null!;
        private Label _goalText = null!;
        private ProgressBar _goalProgress = null!;
        private ComboBox _intervalSelector = null!;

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

        public MainForm()
        {
            InitializeComponent();
            LoadData();
            BuildDashboard();
            _isInitializing = false;
            _lastSample = DateTime.Now;
            _nextReminderAtSeconds = _data.BreakIntervalMinutes * 60L;
            _timer.Tick += OnTimerTick;
            _timer.Start();
            FormClosed += (_, _) =>
            {
                _timer.Stop();
                _grayscale.Dispose();
                SaveData();
            };
            EvaluateGrayscaleState();
            RefreshDashboard();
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

            var reminderTitle = MakeLabel("休憩リマインダー", 10, Color.FromArgb(150, 178, 165), true);
            reminderTitle.Location = new Point(25, 404);
            reminderTitle.AutoSize = true;
            sidebar.Controls.Add(reminderTitle);

            _intervalSelector = new ComboBox
            {
                DropDownStyle = ComboBoxStyle.DropDownList,
                Font = new Font("Yu Gothic UI", 10),
                Location = new Point(25, 434),
                Width = 186,
                BackColor = Color.FromArgb(39, 62, 53),
                ForeColor = Color.White,
                FlatStyle = FlatStyle.Flat
            };
            _intervalSelector.Items.AddRange(new object[] { "25 分ごと", "50 分ごと", "60 分ごと" });
            _intervalSelector.SelectedIndex = _data.BreakIntervalMinutes == 25 ? 0 : _data.BreakIntervalMinutes == 60 ? 2 : 1;
            _intervalSelector.SelectedIndexChanged += (_, _) =>
            {
                if (_isInitializing) return;
                _data.BreakIntervalMinutes = _intervalSelector.SelectedIndex switch { 0 => 25, 2 => 60, _ => 50 };
                _nextReminderAtSeconds = _activeStreakSeconds + _data.BreakIntervalMinutes * 60L;
                SaveData();
                RefreshDashboard();
            };
            sidebar.Controls.Add(_intervalSelector);

            var historyTitle = MakeLabel("履歴データの管理", 10, Color.FromArgb(150, 178, 165), true);
            historyTitle.Location = new Point(25, 490);
            historyTitle.AutoSize = true;
            sidebar.Controls.Add(historyTitle);

            var retentionCaption = MakeLabel("自動保持期間", 8.5F, Color.FromArgb(188, 206, 197));
            retentionCaption.Location = new Point(25, 518);
            retentionCaption.AutoSize = true;
            sidebar.Controls.Add(retentionCaption);

            _retentionSelector = new ComboBox
            {
                DropDownStyle = ComboBoxStyle.DropDownList,
                Font = new Font("Yu Gothic UI", 9.5F),
                Location = new Point(25, 540),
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
                Location = new Point(25, 582),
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

            var privacy = MakeLabel("利用時間はこのPC内に保存されます。\nアプリ起動中の操作を計測します。", 9, Color.FromArgb(171, 190, 181));
            privacy.Location = new Point(25, 634);
            privacy.Size = new Size(190, 52);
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
            row.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 55));
            row.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 45));

            var goalCard = new Panel { Dock = DockStyle.Fill, BackColor = Color.White, Margin = new Padding(0, 0, 14, 0), Padding = new Padding(22) };
            var goalTitle = MakeLabel("バランスを整える", 13, InkColor, true);
            goalTitle.Location = new Point(22, 20);
            goalTitle.AutoSize = true;
            goalCard.Controls.Add(goalTitle);
            var goalDescription = MakeLabel("休憩をはさみながら、無理のないペースで過ごしましょう。\nこのアプリは起動中のPC操作時間を記録します。", 10, MutedColor);
            goalDescription.Location = new Point(22, 54);
            goalDescription.Size = new Size(390, 48);
            goalCard.Controls.Add(goalDescription);
            _goalText = MakeLabel("今日の利用時間: 0 分", 10, AccentColor, true);
            _goalText.Location = new Point(22, 120);
            _goalText.AutoSize = true;
            goalCard.Controls.Add(_goalText);
            row.Controls.Add(goalCard, 0, 0);

            var breakCard = new Panel { Dock = DockStyle.Fill, BackColor = Color.White, Margin = new Padding(0), Padding = new Padding(22) };
            var breakTitle = MakeLabel("ひと休みしませんか？", 13, InkColor, true);
            breakTitle.Location = new Point(22, 20);
            breakTitle.AutoSize = true;
            breakCard.Controls.Add(breakTitle);
            _statusLabel = MakeLabel("休憩間隔に達するとお知らせします。", 10, MutedColor);
            _statusLabel.Location = new Point(22, 56);
            _statusLabel.Size = new Size(300, 40);
            breakCard.Controls.Add(_statusLabel);
            var breakButton = new Button
            {
                Location = new Point(22, 112),
                Size = new Size(190, 40),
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
            row.Controls.Add(breakCard, 1, 0);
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
                if (wasCurrentWeek)
                {
                    _selectedWeekStart = GetWeekStartMonday(DateTime.Today);
                }
                PruneOldHistory();
                EvaluateGrayscaleState();
                SaveData();
            }

            if (_breakEndsAt.HasValue)
            {
                if (now >= _breakEndsAt.Value)
                {
                    _breakEndsAt = null;
                    _activeStreakSeconds = 0;
                    _nextReminderAtSeconds = _data.BreakIntervalMinutes * 60L;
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

                _activeStreakSeconds += elapsed;
                if (_activeStreakSeconds >= _nextReminderAtSeconds)
                {
                    var result = MessageBox.Show(this,
                        "少し画面から離れて、5分休憩しませんか？", "休憩の時間です",
                        MessageBoxButtons.YesNo, MessageBoxIcon.Information);
                    if (result == DialogResult.Yes)
                    {
                        StartBreak();
                    }
                    else
                    {
                        _nextReminderAtSeconds = _activeStreakSeconds + 10 * 60;
                    }
                }
            }
            else
            {
                _activeStreakSeconds = 0;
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
                _breakEndsAt = null;
                _activeStreakSeconds = 0;
                _nextReminderAtSeconds = _data.BreakIntervalMinutes * 60L;
            }
            else
            {
                StartBreak();
            }
            RefreshDashboard();
        }

        private void StartBreak()
        {
            _breakEndsAt = DateTime.Now.AddMinutes(5);
            _activeStreakSeconds = 0;
            _nextReminderAtSeconds = _data.BreakIntervalMinutes * 60L;
            RefreshDashboard();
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
            var limitText = FormatDuration(TimeSpan.FromMinutes(_data.DailyLimitMinutes));
            var body = _data.GrayscaleOnLimitEnabled
                ? $"今日のスクリーンタイムが設定した上限（{limitText}）に達しました。\n画面をグレースケール表示に切り替えます。"
                : $"今日のスクリーンタイムが設定した上限（{limitText}）に達しました。\nそろそろPCから離れて目を休めましょう。";
            MessageBox.Show(
                this,
                body,
                "1日のスクリーンタイム上限に達しました",
                MessageBoxButtons.OK,
                MessageBoxIcon.Information);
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
            _goalText.Text = $"今日の利用時間: {FormatDuration(TimeSpan.FromSeconds(secondsToday))}";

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
            }
            else
            {
                _statusLabel.Text = $"次のお知らせまで約 {Math.Max(0, _nextReminderAtSeconds - _activeStreakSeconds) / 60} 分";
                _breakButtonLabel.Text = "5分休憩を始める";
            }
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
                if (_data.BreakIntervalMinutes is not (25 or 50 or 60))
                    _data.BreakIntervalMinutes = 50;
                if (_data.HistoryRetentionDays is not (30 or 90 or 180 or 365))
                    _data.HistoryRetentionDays = 90;
                _data.DailyLimitMinutes = Math.Clamp(_data.DailyLimitMinutes, 60, 12 * 60);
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
            public int BreakIntervalMinutes { get; set; } = 50;
            public bool ScreenTimeTrackingEnabled { get; set; } = true;
            public int HistoryRetentionDays { get; set; } = 90;
            public bool DailyLimitEnabled { get; set; } = true;
            public int DailyLimitMinutes { get; set; } = 480;
            public string? LastLimitNotifiedDate { get; set; }
            public bool GrayscaleOnLimitEnabled { get; set; } = false;
        }
    }
}
