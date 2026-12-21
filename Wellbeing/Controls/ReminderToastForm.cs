namespace Wellbeing.Controls
{
    public sealed record ToastAction(string Label, bool IsPrimary, Action Callback);

    public sealed class ReminderToastForm : Form
    {
        private const int WsExNoActivate = 0x08000000;
        private const int WsExTopMost = 0x00000008;
        private const int WsExToolWindow = 0x00000080;

        private readonly Label _titleLabel;
        private readonly Label _messageLabel;
        private readonly System.Windows.Forms.Timer _autoCloseTimer = new();
        private bool _actionInvoked;

        protected override bool ShowWithoutActivation => true;

        protected override CreateParams CreateParams
        {
            get
            {
                var cp = base.CreateParams;
                cp.ExStyle |= WsExNoActivate | WsExTopMost | WsExToolWindow;
                return cp;
            }
        }

        public ReminderToastForm(
            string title,
            string message,
            Color accentColor,
            IReadOnlyList<ToastAction> actions,
            int autoCloseSeconds = 30)
        {
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.Manual;
            ShowInTaskbar = false;
            TopMost = true;
            BackColor = Color.White;
            Font = new Font("Yu Gothic UI", 9.5F);
            Size = new Size(376, actions.Count > 0 ? 156 : 112);

            var borderPanel = new Panel
            {
                Dock = DockStyle.Fill,
                BackColor = Color.White,
                Padding = new Padding(1)
            };
            borderPanel.Paint += (_, e) =>
            {
                using var pen = new Pen(Color.FromArgb(212, 222, 217), 1);
                e.Graphics.DrawRectangle(pen, 0, 0, borderPanel.Width - 1, borderPanel.Height - 1);
            };
            Controls.Add(borderPanel);

            var accentBar = new Panel
            {
                Dock = DockStyle.Left,
                Width = 6,
                BackColor = accentColor
            };
            borderPanel.Controls.Add(accentBar);

            var closeButton = new Button
            {
                Text = "×",
                Size = new Size(28, 28),
                Location = new Point(Width - 36, 6),
                FlatStyle = FlatStyle.Flat,
                ForeColor = Color.FromArgb(115, 128, 122),
                BackColor = Color.White,
                Cursor = Cursors.Hand,
                TabStop = false
            };
            closeButton.FlatAppearance.BorderSize = 0;
            closeButton.Click += (_, _) => Close();
            borderPanel.Controls.Add(closeButton);

            _titleLabel = new Label
            {
                Text = title,
                Font = new Font("Yu Gothic UI", 10.5F, FontStyle.Bold),
                ForeColor = Color.FromArgb(35, 48, 44),
                Location = new Point(18, 14),
                Size = new Size(Width - 62, 24),
                AutoEllipsis = true
            };
            borderPanel.Controls.Add(_titleLabel);

            _messageLabel = new Label
            {
                Text = message,
                Font = new Font("Yu Gothic UI", 9.5F),
                ForeColor = Color.FromArgb(88, 102, 96),
                Location = new Point(18, 42),
                Size = new Size(Width - 34, 48)
            };
            borderPanel.Controls.Add(_messageLabel);

            if (actions.Count > 0)
            {
                var buttonFlow = new FlowLayoutPanel
                {
                    Location = new Point(18, 102),
                    Size = new Size(Width - 32, 38),
                    FlowDirection = FlowDirection.LeftToRight,
                    WrapContents = false,
                    BackColor = Color.White
                };

                foreach (var action in actions)
                {
                    var btn = new Button
                    {
                        Text = action.Label,
                        AutoSize = true,
                        MinimumSize = new Size(84, 32),
                        Height = 32,
                        Padding = new Padding(8, 0, 8, 0),
                        Margin = new Padding(0, 0, 8, 0),
                        FlatStyle = FlatStyle.Flat,
                        Cursor = Cursors.Hand,
                        Font = new Font("Yu Gothic UI", 9F, action.IsPrimary ? FontStyle.Bold : FontStyle.Regular),
                        BackColor = action.IsPrimary ? accentColor : Color.FromArgb(238, 242, 240),
                        ForeColor = action.IsPrimary ? Color.White : Color.FromArgb(35, 48, 44),
                        TabStop = false
                    };
                    btn.FlatAppearance.BorderSize = 0;
                    btn.Click += (_, _) =>
                    {
                        if (_actionInvoked) return;
                        _actionInvoked = true;
                        Close();
                        action.Callback();
                    };
                    buttonFlow.Controls.Add(btn);
                }

                borderPanel.Controls.Add(buttonFlow);
            }

            PositionBottomRight();

            if (autoCloseSeconds > 0)
            {
                _autoCloseTimer.Interval = autoCloseSeconds * 1000;
                _autoCloseTimer.Tick += (_, _) =>
                {
                    _autoCloseTimer.Stop();
                    if (!IsDisposed) Close();
                };
                _autoCloseTimer.Start();
            }

            FormClosed += (_, _) => _autoCloseTimer.Dispose();
        }

        public void UpdateContent(string title, string message)
        {
            if (IsDisposed) return;
            _titleLabel.Text = title;
            _messageLabel.Text = message;
        }

        public void PositionBottomRight(int verticalOffset = 0)
        {
            var area = Screen.PrimaryScreen?.WorkingArea ?? new Rectangle(0, 0, 1280, 720);
            Location = new Point(area.Right - Width - 18, area.Bottom - Height - 18 - verticalOffset);
        }
    }
}
