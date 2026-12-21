using System.ComponentModel;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Text.Json;

namespace Wellbeing
{
    public partial class MainForm : Form
    {
        private static readonly Color CanvasColor = Color.FromArgb(245, 247, 246);
        private static readonly Color InkColor = Color.FromArgb(35, 48, 44);
        private static readonly Color MutedColor = Color.FromArgb(115, 128, 122);
        private static readonly Color AccentColor = Color.FromArgb(54, 133, 103);
        private readonly System.Windows.Forms.Timer _timer = new() { Interval = 1000 };
        private readonly string _dataPath = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "Wellbeing",
            "activity.json");
        private ActivityData _data = new();
        private DateTime _lastSample;
        private long _activeStreakSeconds;
        private long _nextReminderAtSeconds;
        private long _secondsSinceSave;
        private DateTime? _breakEndsAt;
        private bool _saveErrorShown;
        private Label _usageValue = null!;
        private Label _streakValue = null!;
        private Label _statusLabel = null!;
        private Label _breakButtonLabel = null!;
        private Label _goalText = null!;
        private ProgressBar _goalProgress = null!;
        private ComboBox _intervalSelector = null!;

        // Tray icon members (placeholder)
        private NotifyIcon? _trayIcon;
        private ToolStripMenuItem? _trayMovementItem;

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
            InitializeTrayIcon();
            BuildDashboard();
            _lastSample = DateTime.Now;
            _nextReminderAtSeconds = _data.BreakIntervalMinutes * 60L;
            _timer.Tick += OnTimerTick;
            _timer.Start();
            FormClosed += (_, _) =>
            {
                _timer.Stop();
                SaveData();
            };
            RefreshDashboard();
        }

        private void InitializeTrayIcon()
        {
            // Stub: initializes tray icon members
        }

        private void BuildDashboard()
        {
            Text = "Wellbeing - デジタルウェルビーイング";
            StartPosition = FormStartPosition.CenterScreen;
            MinimumSize = new Size(920, 660);
            ClientSize = new Size(1120, 760);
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
            var content = new Panel { Dock = DockStyle.Fill, Padding = new Padding(34, 26, 34, 28), AutoScroll = true };
            shell.Controls.Add(sidebar, 0, 0);
            shell.Controls.Add(content, 1, 0);
            Controls.Add(shell);

            var layout = new TableLayoutPanel
            {
                Dock = DockStyle.Top,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                ColumnCount = 1,
                RowCount = 3,
                BackColor = CanvasColor,
                Margin = Padding.Empty
            };
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 96));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 168));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 260));
            layout.Controls.Add(BuildHeader(), 0, 0);
            layout.Controls.Add(BuildStats(), 0, 1);
            layout.Controls.Add(BuildDetails(), 0, 2);
            content.Controls.Add(layout);
        }

        private Control BuildSidebar()
        {
            var sidebar = new Panel { Dock = DockStyle.Left, Width = 244, BackColor = Color.FromArgb(25, 45, 38), Padding = new Padding(24, 30, 20, 20) };
            var brand = MakeLabel("wellbeing", 21, Color.White, true);
            brand.Location = new Point(24, 30);
            brand.AutoSize = true;
            sidebar.Controls.Add(brand);

            var subtitle = MakeLabel("毎日の心地よいデジタル習慣", 9, Color.FromArgb(188, 206, 197));
            subtitle.Location = new Point(25, 68);
            subtitle.AutoSize = true;
            sidebar.Controls.Add(subtitle);

            var menuTitle = MakeLabel("今日の記録", 10, Color.FromArgb(150, 178, 165), true);
            menuTitle.Location = new Point(25, 138);
            menuTitle.AutoSize = true;
            sidebar.Controls.Add(menuTitle);

            var tracker = MakeLabel("●  スクリーンタイム", 11, Color.White, true);
            tracker.Location = new Point(25, 174);
            tracker.AutoSize = true;
            sidebar.Controls.Add(tracker);

            var reminderTitle = MakeLabel("休憩リマインダー", 10, Color.FromArgb(150, 178, 165), true);
            reminderTitle.Location = new Point(25, 246);
            reminderTitle.AutoSize = true;
            sidebar.Controls.Add(reminderTitle);

            _intervalSelector = new ComboBox
            {
                DropDownStyle = ComboBoxStyle.DropDownList,
                Font = new Font("Yu Gothic UI", 10),
                Location = new Point(25, 276),
                Width = 170,
                BackColor = Color.FromArgb(39, 62, 53),
                ForeColor = Color.White,
                FlatStyle = FlatStyle.Flat
            };
            _intervalSelector.Items.AddRange(new object[] { "25 分ごと", "50 分ごと", "60 分ごと" });
            _intervalSelector.SelectedIndex = _data.BreakIntervalMinutes == 25 ? 0 : _data.BreakIntervalMinutes == 60 ? 2 : 1;
            _intervalSelector.SelectedIndexChanged += (_, _) =>
            {
                _data.BreakIntervalMinutes = _intervalSelector.SelectedIndex switch { 0 => 25, 2 => 60, _ => 50 };
                _nextReminderAtSeconds = _activeStreakSeconds + _data.BreakIntervalMinutes * 60L;
                SaveData();
                RefreshDashboard();
            };
            sidebar.Controls.Add(_intervalSelector);

            var privacy = MakeLabel("利用時間はこのPC内に保存されます。\nアプリ起動中の操作を計測します。", 9, Color.FromArgb(171, 190, 181));
            privacy.Location = new Point(25, 340);
            privacy.Size = new Size(190, 52);
            sidebar.Controls.Add(privacy);
            return sidebar;
        }

        private Control BuildHeader()
        {
            var panel = new Panel { Dock = DockStyle.Fill, BackColor = CanvasColor };
            var title = MakeLabel("今日のウェルビーイング", 22, InkColor, true);
            title.Location = new Point(0, 8);
            title.AutoSize = true;
            panel.Controls.Add(title);

            var date = MakeLabel(DateTime.Now.ToString("yyyy年M月d日 (ddd)"), 10, MutedColor);
            date.Location = new Point(2, 48);
            date.AutoSize = true;
            panel.Controls.Add(date);

            var greeting = MakeLabel("自分のペースで、心地よい一日を。", 10, MutedColor);
            greeting.AutoSize = true;
            greeting.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            greeting.Location = new Point(620, 25);
            panel.Controls.Add(greeting);
            return panel;
        }

        private Control BuildStats()
        {
            var cards = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 3, RowCount = 1, BackColor = CanvasColor, Padding = new Padding(0, 4, 0, 4) };
            for (var i = 0; i < 3; i++) cards.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 33.333F));
            cards.Controls.Add(BuildStatCard("今日のPC利用時間", "アプリ起動中に計測", out _usageValue), 0, 0);
            cards.Controls.Add(BuildStatCard("連続利用", "こまめな休憩を意識", out _streakValue), 1, 0);
            var activeCard = BuildStatCard("今日の目標", "目安: 8時間以内", out var goalValue);
            goalValue.Text = "8 時間";
            _goalProgress = new ProgressBar { Location = new Point(20, 111), Size = new Size(190, 8), Maximum = 100, Style = ProgressBarStyle.Continuous, ForeColor = AccentColor };
            activeCard.Controls.Add(_goalProgress);
            cards.Controls.Add(activeCard, 2, 0);
            return cards;
        }

        private Control BuildStatCard(string heading, string caption, out Label value)
        {
            var card = new Panel { Dock = DockStyle.Fill, BackColor = Color.White, Margin = new Padding(0, 0, 14, 0), Padding = new Padding(20) };
            var title = MakeLabel(heading, 10, MutedColor, true);
            title.Location = new Point(20, 18);
            title.AutoSize = true;
            card.Controls.Add(title);
            value = MakeLabel("0 分", 23, InkColor, true);
            value.Location = new Point(20, 47);
            value.AutoSize = true;
            card.Controls.Add(value);
            var note = MakeLabel(caption, 9, MutedColor);
            note.Location = new Point(20, 87);
            note.AutoSize = true;
            card.Controls.Add(note);
            return card;
        }

        private Control BuildDetails()
        {
            var row = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, BackColor = CanvasColor, Padding = new Padding(0, 14, 0, 0) };
            row.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 55));
            row.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 45));

            var goalCard = new Panel { Dock = DockStyle.Fill, BackColor = Color.White, Margin = new Padding(0, 0, 14, 0), Padding = new Padding(22) };
            var goalTitle = MakeLabel("バランスを整える", 13, InkColor, true);
            goalTitle.Location = new Point(22, 22);
            goalTitle.AutoSize = true;
            goalCard.Controls.Add(goalTitle);
            var goalDescription = MakeLabel("休憩をはさみながら、無理のないペースで過ごしましょう。\nこのアプリは起動中のPC操作時間を記録します。", 10, MutedColor);
            goalDescription.Location = new Point(22, 58);
            goalDescription.Size = new Size(390, 48);
            goalCard.Controls.Add(goalDescription);
            _goalText = MakeLabel("今日の利用時間: 0 分", 10, AccentColor, true);
            _goalText.Location = new Point(22, 127);
            _goalText.AutoSize = true;
            goalCard.Controls.Add(_goalText);
            row.Controls.Add(goalCard, 0, 0);

            var breakCard = new Panel { Dock = DockStyle.Fill, BackColor = Color.White, Margin = new Padding(0), Padding = new Padding(22) };
            var breakTitle = MakeLabel("ひと休みしませんか？", 13, InkColor, true);
            breakTitle.Location = new Point(22, 22);
            breakTitle.AutoSize = true;
            breakCard.Controls.Add(breakTitle);
            _statusLabel = MakeLabel("休憩間隔に達するとお知らせします。", 10, MutedColor);
            _statusLabel.Location = new Point(22, 60);
            _statusLabel.Size = new Size(300, 40);
            breakCard.Controls.Add(_statusLabel);
            var breakButton = new Button
            {
                Location = new Point(22, 116),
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
                var today = TodayKey();
                _data.DailySeconds.TryGetValue(today, out var seconds);
                _data.DailySeconds[today] = seconds + elapsed;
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

        private void RefreshDashboard()
        {
            _data.DailySeconds.TryGetValue(TodayKey(), out var secondsToday);
            _usageValue.Text = FormatDuration(TimeSpan.FromSeconds(secondsToday));
            _streakValue.Text = FormatDuration(TimeSpan.FromSeconds(_activeStreakSeconds));
            _goalText.Text = $"今日の利用時間: {FormatDuration(TimeSpan.FromSeconds(secondsToday))}";
            _goalProgress.Value = Math.Clamp((int)(secondsToday * 100 / (8 * 60 * 60)), 0, 100);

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

        private static Label MakeLabel(string text, float size, Color color, bool bold = false) => new()
        {
            Text = text,
            Font = new Font("Yu Gothic UI", size, bold ? FontStyle.Bold : FontStyle.Regular),
            ForeColor = color,
            BackColor = Color.Transparent
        };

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
        }
    }
}
