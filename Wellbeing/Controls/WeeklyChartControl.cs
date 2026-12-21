using System.Drawing.Drawing2D;

namespace Wellbeing.Controls
{
    public sealed class WeeklyChartControl : Control
    {
        private static readonly Color InkColor = Color.FromArgb(35, 48, 44);
        private static readonly Color MutedColor = Color.FromArgb(115, 128, 122);
        private static readonly Color GridColor = Color.FromArgb(232, 237, 234);
        private static readonly Color BarDefaultColor = Color.FromArgb(148, 188, 169);
        private static readonly Color BarTodayColor = Color.FromArgb(54, 133, 103);
        private static readonly Color BarOverLimitColor = Color.FromArgb(209, 102, 78);
        private static readonly Color LimitLineColor = Color.FromArgb(209, 102, 78);

        private readonly RectangleF[] _barHitRects = new RectangleF[7];
        private readonly long[] _daySeconds = new long[7];
        private readonly DateTime[] _dates = new DateTime[7];
        private bool _dailyLimitEnabled;
        private int _dailyLimitMinutes = 480;
        private int _hoveredIndex = -1;

        public WeeklyChartControl()
        {
            DoubleBuffered = true;
            ResizeRedraw = true;
            BackColor = Color.White;
            Font = new Font("Yu Gothic UI", 9F);
            MinimumSize = new Size(320, 170);
        }

        public void SetData(
            DateTime weekStartMonday,
            IReadOnlyDictionary<string, long> dailySeconds,
            bool dailyLimitEnabled = false,
            int dailyLimitMinutes = 480)
        {
            _dailyLimitEnabled = dailyLimitEnabled;
            _dailyLimitMinutes = Math.Max(60, dailyLimitMinutes);

            for (var i = 0; i < 7; i++)
            {
                var date = weekStartMonday.Date.AddDays(i);
                _dates[i] = date;
                var key = date.ToString("yyyy-MM-dd");
                _daySeconds[i] = dailySeconds.TryGetValue(key, out var sec) ? Math.Max(0, sec) : 0;
            }

            Invalidate();
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            var nextHover = -1;
            for (var i = 0; i < 7; i++)
            {
                if (_barHitRects[i].Contains(e.Location))
                {
                    nextHover = i;
                    break;
                }
            }

            if (nextHover != _hoveredIndex)
            {
                _hoveredIndex = nextHover;
                Invalidate();
            }
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            if (_hoveredIndex != -1)
            {
                _hoveredIndex = -1;
                Invalidate();
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(BackColor);

            const float leftPad = 44f;
            const float rightPad = 14f;
            const float topPad = 24f;
            const float bottomPad = 42f;

            var chartWidth = Math.Max(60f, Width - leftPad - rightPad);
            var chartHeight = Math.Max(60f, Height - topPad - bottomPad);
            var chartRect = new RectangleF(leftPad, topPad, chartWidth, chartHeight);

            long maxSeconds = 4 * 3600;
            foreach (var sec in _daySeconds)
            {
                if (sec > maxSeconds) maxSeconds = sec;
            }
            if (_dailyLimitEnabled)
            {
                var limitSec = _dailyLimitMinutes * 60L;
                if (limitSec > maxSeconds) maxSeconds = limitSec;
            }

            var maxHours = Math.Max(2, (int)Math.Ceiling(maxSeconds / 3600.0));
            if (maxHours % 2 != 0) maxHours++;
            var scaleSeconds = maxHours * 3600.0;

            using var gridPen = new Pen(GridColor, 1f);
            using var axisBrush = new SolidBrush(MutedColor);
            using var smallFont = new Font("Yu Gothic UI", 8.5F);
            using var boldSmallFont = new Font("Yu Gothic UI", 8.5F, FontStyle.Bold);

            const int gridSteps = 4;
            for (var step = 0; step <= gridSteps; step++)
            {
                var ratio = step / (float)gridSteps;
                var y = chartRect.Bottom - chartRect.Height * ratio;
                g.DrawLine(gridPen, chartRect.Left, y, chartRect.Right, y);

                var hoursLabel = $"{Math.Round(maxHours * ratio):0}h";
                var labelSize = g.MeasureString(hoursLabel, smallFont);
                g.DrawString(hoursLabel, smallFont, axisBrush, chartRect.Left - labelSize.Width - 6f, y - labelSize.Height / 2f);
            }

            var slotWidth = chartRect.Width / 7f;
            var barWidth = Math.Clamp(slotWidth * 0.46f, 16f, 44f);
            var today = DateTime.Today;
            var limitSeconds = _dailyLimitMinutes * 60L;

            for (var i = 0; i < 7; i++)
            {
                var slotLeft = chartRect.Left + i * slotWidth;
                var barX = slotLeft + (slotWidth - barWidth) / 2f;
                var seconds = _daySeconds[i];
                var barHeight = seconds > 0
                    ? Math.Max(4f, (float)(seconds / scaleSeconds * chartRect.Height))
                    : 0f;
                var barY = chartRect.Bottom - barHeight;

                _barHitRects[i] = new RectangleF(slotLeft, chartRect.Top, slotWidth, chartRect.Height + bottomPad);

                var isToday = _dates[i].Date == today;
                var isOverLimit = _dailyLimitEnabled && seconds >= limitSeconds && seconds > 0;
                var baseColor = isOverLimit ? BarOverLimitColor : isToday ? BarTodayColor : BarDefaultColor;
                if (_hoveredIndex == i)
                {
                    baseColor = ControlPaint.Dark(baseColor, 0.08f);
                }

                if (barHeight > 0f)
                {
                    using var barBrush = new SolidBrush(baseColor);
                    using var path = CreateTopRoundedRect(new RectangleF(barX, barY, barWidth, barHeight), 5f);
                    g.FillPath(barBrush, path);
                }
                else
                {
                    using var stubBrush = new SolidBrush(GridColor);
                    g.FillRectangle(stubBrush, barX, chartRect.Bottom - 2f, barWidth, 2f);
                }

                var dayName = GetJapaneseDayName(_dates[i].DayOfWeek);
                var dateText = $"{_dates[i]:M/d}";
                var labelFont = isToday ? boldSmallFont : smallFont;
                using var labelBrush = new SolidBrush(isToday ? InkColor : MutedColor);
                var daySize = g.MeasureString(dayName, labelFont);
                var dateSize = g.MeasureString(dateText, smallFont);
                g.DrawString(dayName, labelFont, labelBrush, slotLeft + (slotWidth - daySize.Width) / 2f, chartRect.Bottom + 6f);
                g.DrawString(dateText, smallFont, axisBrush, slotLeft + (slotWidth - dateSize.Width) / 2f, chartRect.Bottom + 22f);

                if (_hoveredIndex == i || (isToday && _hoveredIndex == -1 && seconds > 0))
                {
                    var valueText = FormatCompactDuration(seconds);
                    var valueSize = g.MeasureString(valueText, boldSmallFont);
                    var textX = Math.Clamp(
                        slotLeft + (slotWidth - valueSize.Width) / 2f,
                        chartRect.Left,
                        chartRect.Right - valueSize.Width);
                    var textY = Math.Max(2f, barY - valueSize.Height - 4f);
                    using var textBrush = new SolidBrush(InkColor);
                    g.DrawString(valueText, boldSmallFont, textBrush, textX, textY);
                }
            }

            if (_dailyLimitEnabled)
            {
                var limitRatio = Math.Clamp((float)(limitSeconds / scaleSeconds), 0f, 1f);
                var limitY = chartRect.Bottom - chartRect.Height * limitRatio;
                using var limitPen = new Pen(LimitLineColor, 1.5f) { DashStyle = DashStyle.Dash };
                g.DrawLine(limitPen, chartRect.Left, limitY, chartRect.Right, limitY);

                var limitLabel = $"上限 {FormatCompactDuration(limitSeconds)}";
                var limitSize = g.MeasureString(limitLabel, boldSmallFont);
                var badgeX = chartRect.Right - limitSize.Width - 6f;
                var badgeY = Math.Max(2f, limitY - limitSize.Height - 2f);
                using var badgeBg = new SolidBrush(Color.FromArgb(230, 255, 255, 255));
                using var limitBrush = new SolidBrush(LimitLineColor);
                g.FillRectangle(badgeBg, badgeX - 2f, badgeY, limitSize.Width + 4f, limitSize.Height);
                g.DrawString(limitLabel, boldSmallFont, limitBrush, badgeX, badgeY);
            }
        }

        private static GraphicsPath CreateTopRoundedRect(RectangleF rect, float radius)
        {
            var path = new GraphicsPath();
            var r = Math.Min(radius, Math.Min(rect.Width / 2f, rect.Height));
            if (r <= 0.5f)
            {
                path.AddRectangle(rect);
                return path;
            }

            var d = r * 2f;
            path.AddArc(rect.Left, rect.Top, d, d, 180, 90);
            path.AddArc(rect.Right - d, rect.Top, d, d, 270, 90);
            path.AddLine(rect.Right, rect.Bottom, rect.Left, rect.Bottom);
            path.CloseFigure();
            return path;
        }

        private static string GetJapaneseDayName(DayOfWeek day) => day switch
        {
            DayOfWeek.Monday => "月",
            DayOfWeek.Tuesday => "火",
            DayOfWeek.Wednesday => "水",
            DayOfWeek.Thursday => "木",
            DayOfWeek.Friday => "金",
            DayOfWeek.Saturday => "土",
            DayOfWeek.Sunday => "日",
            _ => ""
        };

        private static string FormatCompactDuration(long seconds)
        {
            var totalMinutes = (int)Math.Max(0, seconds / 60);
            if (totalMinutes >= 60)
            {
                var h = totalMinutes / 60;
                var m = totalMinutes % 60;
                return m > 0 ? $"{h}時間{m}分" : $"{h}時間";
            }
            return $"{totalMinutes}分";
        }
    }
}
