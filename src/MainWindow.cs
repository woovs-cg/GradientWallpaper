using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace GradientWallpaper
{
    internal sealed class MainWindow : Form
    {
        private static readonly Color Canvas = Color.FromArgb(17, 19, 28);
        private static readonly Color Surface = Color.FromArgb(26, 29, 42);
        private static readonly Color White = Color.FromArgb(247, 245, 255);
        private static readonly Color Muted = Color.FromArgb(182, 184, 205);
        private static readonly Color Accent = Color.FromArgb(206, 191, 255);
        private static readonly Color Alert = Color.FromArgb(255, 174, 183);

        private readonly Preview preview;
        private readonly DayTrack track;
        private readonly Button live;
        private readonly Button toggle;
        private readonly CheckBox startup;
        private readonly Label status;
        private readonly NotifyIcon tray;
        private readonly ToolStripMenuItem trayToggle;
        private readonly Timer timer;
        private readonly ContextMenuStrip menu;
        private readonly Icon appIcon;

        private bool enabled;
        private bool applying;
        private bool exiting;
        private bool followsClock = true;
        private DateTime? appliedMinute;
        private DateTime retryAt;
        private string error;
        private int revision;
        private bool changingStartup;

        public MainWindow()
        {
            SuspendLayout();
            AutoScaleMode = AutoScaleMode.Dpi;
            AutoScaleDimensions = new SizeF(96, 96);
            ClientSize = new Size(864, 622);
            FormBorderStyle = FormBorderStyle.FixedSingle;
            MaximizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            BackColor = Canvas;
            ForeColor = White;
            Font = new Font("Segoe UI", 10);
            Text = "Gradient Wallpaper";
            appIcon = CreateIcon();
            Icon = appIcon;

            AddLabel(this, "Gradient Wallpaper", 32, 20, 800, 53, 30, White, FontStyle.Bold);
            AddLabel(this, "Градиентные обои по местному времени", 34, 77, 796, 25, 11, Muted);

            preview = new Preview { Bounds = new Rectangle(32, 123, 800, 276), TabStop = false };
            Controls.Add(preview);

            var panel = new Panel { Bounds = new Rectangle(32, 418, 800, 115), BackColor = Surface };
            Controls.Add(panel);
            AddLabel(panel, "Суточный цикл", 18, 10, 420, 30, 12, White, FontStyle.Bold);
            live = MakeButton("К текущему времени", new Rectangle(589, 8, 193, 34), Surface, Accent);
            live.Click += (sender, args) => { followsClock = true; RefreshPreview(); };
            panel.Controls.Add(live);
            track = new DayTrack { Bounds = new Rectangle(18, 48, 764, 58), TabIndex = 0 };
            live.TabIndex = 1;
            track.Scrubbed += () => { followsClock = false; RefreshPreview(); };
            panel.Controls.Add(track);

            startup = new CheckBox
            {
                Text = "Запускать с Windows",
                Location = new Point(32, 548),
                Size = new Size(340, 29),
                ForeColor = White,
                TabIndex = 1
            };
            Controls.Add(startup);
            status = AddLabel(this, "", 33, 580, 565, 23, 9.5f, Muted);
            toggle = MakeButton("", new Rectangle(624, 553, 208, 47), Accent, Canvas);
            toggle.Font = new Font(Font, FontStyle.Bold);
            toggle.TabIndex = 2;
            toggle.Click += (sender, args) => Toggle();
            Controls.Add(toggle);

            menu = new ContextMenuStrip();
            menu.Items.Add("Открыть Gradient Wallpaper", null, (sender, args) => Open());
            trayToggle = new ToolStripMenuItem("", null, (sender, args) => Toggle());
            menu.Items.Add(trayToggle);
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add("Выход", null, (sender, args) => { exiting = true; Close(); });
            tray = new NotifyIcon { Icon = appIcon, Visible = true, ContextMenuStrip = menu };
            tray.MouseClick += (sender, args) => { if (args.Button == MouseButtons.Left) Open(); };

            try
            {
                enabled = Desktop.Enabled;
                startup.Checked = Desktop.StartWithWindows;
            }
            catch (Exception ex) { SetError("Не удалось прочитать настройки", ex); }
            startup.CheckedChanged += (sender, args) => ChangeStartup();
            UpdateState();

            timer = new Timer { Interval = 2000 };
            timer.Tick += (sender, args) => Tick();
            timer.Start();
            ResumeLayout(false);
        }

        protected override void OnLoad(EventArgs e)
        {
            base.OnLoad(e);
            Rectangle available = Screen.FromControl(this).WorkingArea;
            if (Width <= available.Width && Height <= available.Height) return;
            AutoScroll = true;
            Size = new Size(Math.Min(Width, available.Width), Math.Min(Height, available.Height));
            CenterToScreen();
        }

        public void Open()
        {
            if (exiting) return;
            Show();
            if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal;
            RefreshPreview();
            Activate();
        }

        private void Tick()
        {
            if (Visible && WindowState != FormWindowState.Minimized && followsClock) RefreshPreview();
            UpdateWallpaper();
        }

        private void RefreshPreview()
        {
            int minute = followsClock ? Sky.Minute(DateTime.Now) : track.Minute;
            track.Minute = minute;
            preview.ShowTime(minute, followsClock);
            live.Enabled = !followsClock;
        }

        private void ChangeStartup()
        {
            if (changingStartup) return;
            try
            {
                Desktop.StartWithWindows = startup.Checked;
                error = null;
            }
            catch (Exception ex)
            {
                SetError("Не удалось изменить автозапуск", ex);
                changingStartup = true;
                startup.Checked = !startup.Checked;
                changingStartup = false;
            }
            UpdateState();
        }

        private void Toggle()
        {
            try
            {
                Desktop.Enabled = !enabled;
                enabled = !enabled;
                revision++;
                appliedMinute = null;
                retryAt = DateTime.MinValue;
                error = null;
            }
            catch (Exception ex) { SetError("Не удалось сохранить настройку", ex); }
            UpdateState();
            UpdateWallpaper();
        }

        private async void UpdateWallpaper()
        {
            DateTime now = DateTime.Now;
            var stamp = now.AddTicks(-(now.Ticks % TimeSpan.TicksPerMinute));
            if (exiting || !enabled || applying || appliedMinute == stamp || DateTime.UtcNow < retryAt) return;

            int generation = revision;
            applying = true;
            UpdateState();
            try
            {
                var display = Screen.PrimaryScreen.Bounds.Size;
                string path = Desktop.NextPath();
                await Task.Run(() => Desktop.Render(path, Sky.Minute(stamp), display));
                if (exiting || generation != revision) return;
                Desktop.Apply(path);
                appliedMinute = stamp;
                error = null;
            }
            catch (Exception ex)
            {
                if (exiting || generation != revision) return;
                SetError("Не удалось обновить обои. Отключите и включите их снова.", ex);
                retryAt = DateTime.UtcNow.AddMinutes(1);
                if (!Visible)
                    tray.ShowBalloonTip(5000, "Gradient Wallpaper", error, ToolTipIcon.Warning);
            }
            finally
            {
                applying = false;
                if (!exiting) UpdateState();
            }
        }

        private void SetError(string message, Exception exception)
        {
            error = message;
            System.Diagnostics.Trace.TraceError(exception.ToString());
        }

        private void UpdateState()
        {
            string action = enabled ? "Приостановить обои" : "Включить обои";
            toggle.Text = action;
            trayToggle.Text = action;
            status.ForeColor = error == null ? Muted : Alert;
            status.Text = error ?? (enabled
                ? (appliedMinute.HasValue ? "Обои активны · обновление каждую минуту" : "Подготовка обоев…")
                : "Обновление обоев выключено");
            tray.Text = enabled ? "Gradient Wallpaper · включено" : "Gradient Wallpaper · пауза";
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (!exiting && e.CloseReason == CloseReason.UserClosing)
            {
                e.Cancel = true;
                Hide();
            }
            else
            {
                exiting = true;
                tray.Visible = false;
                timer.Stop();
            }
            base.OnFormClosing(e);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                if (timer != null) timer.Dispose();
                if (tray != null) tray.Dispose();
                if (menu != null) menu.Dispose();
            }
            base.Dispose(disposing);
            if (disposing && appIcon != null) appIcon.Dispose();
        }

        private static Label AddLabel(Control parent, string text, int x, int y, int w, int h,
            float size, Color color, FontStyle style = FontStyle.Regular)
        {
            var label = new Label
            {
                Text = text, Bounds = new Rectangle(x, y, w, h),
                Font = new Font("Segoe UI", size, style), ForeColor = color,
                AutoEllipsis = true, TextAlign = ContentAlignment.MiddleLeft
            };
            parent.Controls.Add(label);
            return label;
        }

        private static Button MakeButton(string text, Rectangle bounds, Color fill, Color color)
        {
            var button = new Button
            {
                Text = text, Bounds = bounds, FlatStyle = FlatStyle.Flat,
                UseVisualStyleBackColor = false, BackColor = fill, ForeColor = color,
                Cursor = Cursors.Hand
            };
            button.FlatAppearance.BorderColor = Color.FromArgb(107, 103, 136);
            button.FlatAppearance.MouseOverBackColor = Color.FromArgb(
                Math.Min(255, fill.R + 15), Math.Min(255, fill.G + 15), Math.Min(255, fill.B + 15));
            return button;
        }

        [DllImport("user32.dll")]
        private static extern bool DestroyIcon(IntPtr icon);

        private static Icon CreateIcon()
        {
            using (Bitmap bitmap = Sky.Render(32, 32, 1100))
            {
                IntPtr handle = bitmap.GetHicon();
                try { using (Icon original = Icon.FromHandle(handle)) return (Icon)original.Clone(); }
                finally { DestroyIcon(handle); }
            }
        }

        internal sealed class Preview : Control
        {
            private Bitmap image;
            private int minute = -1;
            private bool live;
            private readonly Font clockFont = new Font("Segoe UI", 30, FontStyle.Bold);
            private readonly Font captionFont = new Font("Segoe UI", 10);

            public Preview()
            {
                DoubleBuffered = true;
                AccessibleRole = AccessibleRole.Graphic;
                AccessibleName = "Предпросмотр обоев";
            }

            public void ShowTime(int value, bool followsClock)
            {
                if (minute != value)
                {
                    Bitmap next = Sky.Render(400, 140, value);
                    if (image != null) image.Dispose();
                    image = next;
                    minute = value;
                }
                else if (live == followsClock) return;
                live = followsClock;
                AccessibleDescription = Sky.Clock(value) + ", " + Sky.Phase(value);
                Invalidate();
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                if (image == null) return;
                Graphics g = e.Graphics;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.InterpolationMode = InterpolationMode.HighQualityBilinear;
                var bounds = new Rectangle(0, 0, Width - 1, Height - 1);
                using (var shape = Rounded(bounds, Scaled(16)))
                {
                    GraphicsState state = g.Save();
                    g.SetClip(shape);
                    g.DrawImage(image, ClientRectangle);
                    g.Restore(state);
                    using (var edge = new Pen(Color.FromArgb(85, Color.White)))
                        g.DrawPath(edge, shape);
                }
                var ticket = new Rectangle(Scaled(22), Height - Scaled(105), Scaled(224), Scaled(83));
                using (var shape = Rounded(ticket, Scaled(12)))
                using (var shade = new SolidBrush(Color.FromArgb(225, 18, 19, 35)))
                    g.FillPath(shade, shape);
                TextRenderer.DrawText(g, Sky.Clock(minute), clockFont,
                    new Point(ticket.Left + Scaled(12), ticket.Top + Scaled(2)), White);
                TextRenderer.DrawText(g, Sky.Phase(minute) + "  ·  " + (live ? "Сейчас" : "Предпросмотр"),
                    captionFont, new Point(ticket.Left + Scaled(13), ticket.Top + Scaled(52)), White);
            }

            private int Scaled(int size) { return size * Width / 800; }

            private static GraphicsPath Rounded(Rectangle r, int radius)
            {
                int d = Math.Max(2, radius * 2);
                var path = new GraphicsPath();
                path.AddArc(r.Left, r.Top, d, d, 180, 90);
                path.AddArc(r.Right - d, r.Top, d, d, 270, 90);
                path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
                path.AddArc(r.Left, r.Bottom - d, d, d, 90, 90);
                path.CloseFigure();
                return path;
            }

            protected override void Dispose(bool disposing)
            {
                if (disposing)
                {
                    if (image != null) image.Dispose();
                    clockFont.Dispose();
                    captionFont.Dispose();
                }
                base.Dispose(disposing);
            }
        }

        internal sealed class DayTrack : Control
        {
            private static readonly int[] Ticks = { 0, 360, 720, 1080, 1440 };
            private static readonly Color[] Strip = BuildStrip();
            private int minute;
            public event Action Scrubbed;

            public DayTrack()
            {
                SetStyle(ControlStyles.Selectable, true);
                DoubleBuffered = true;
                TabStop = true;
                Cursor = Cursors.Hand;
                AccessibleName = "Время предпросмотра";
                AccessibleDescription = "Стрелки меняют время на 15 минут, Page Up и Page Down — на час.";
                AccessibleRole = AccessibleRole.Slider;
                BackColor = Surface;
                Font = new Font("Segoe UI", 9);
            }

            public int Minute
            {
                get { return minute; }
                set
                {
                    if (value == minute) return;
                    minute = value;
                    Invalidate();
                }
            }

            private int Inset { get { return Math.Max(10, Height * 20 / 58); } }
            private int Range { get { return Math.Max(1, Width - 2 * Inset - 1); } }

            protected override void OnPaint(PaintEventArgs e)
            {
                var g = e.Graphics;
                int y = Height * 8 / 58;
                int depth = Height * 15 / 58;
                using (var brush = new SolidBrush(Color.Empty))
                {
                    for (int i = 0; i < Strip.Length; i++)
                    {
                        brush.Color = Strip[i];
                        int x = Inset + i * Range / Strip.Length;
                        int next = Inset + (i + 1) * Range / Strip.Length;
                        g.FillRectangle(brush, x, y, next - x + 1, depth);
                    }
                }
                using (var edge = new Pen(Color.FromArgb(119, 113, 145)))
                    g.DrawRectangle(edge, Inset, y, Range, depth);

                foreach (int tick in Ticks)
                {
                    int x = Inset + Range * tick / 1440;
                    var labelBounds = new Rectangle(x - Inset, Height / 2, Inset * 2, Height / 2);
                    TextRenderer.DrawText(g, Sky.Clock(tick), Font, labelBounds, Muted,
                        TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter |
                        TextFormatFlags.NoPadding | TextFormatFlags.SingleLine);
                }

                int markerX = Inset + Range * minute / 1440;
                int markerSize = Height * 19 / 58;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                var marker = new Rectangle(markerX - markerSize / 2, y + (depth - markerSize) / 2,
                    markerSize, markerSize);
                using (var outline = new Pen(Canvas, 2))
                using (var fill = new SolidBrush(White))
                {
                    g.FillEllipse(fill, marker);
                    g.DrawEllipse(outline, marker);
                }
                if (Focused) ControlPaint.DrawFocusRectangle(g, ClientRectangle, Accent, Surface);
            }

            private static Color[] BuildStrip()
            {
                var colors = new Color[144];
                for (int i = 0; i < colors.Length; i++)
                    colors[i] = Sky.TimelineColor(i * 1440 / colors.Length);
                return colors;
            }

            protected override void OnMouseDown(MouseEventArgs e)
            {
                base.OnMouseDown(e);
                if (e.Button != MouseButtons.Left) return;
                Focus();
                Capture = true;
                Scrub((e.X - Inset) * 1440 / Range);
            }

            protected override void OnMouseMove(MouseEventArgs e)
            {
                base.OnMouseMove(e);
                if (Capture && e.Button == MouseButtons.Left) Scrub((e.X - Inset) * 1440 / Range);
            }

            protected override void OnMouseUp(MouseEventArgs e)
            {
                base.OnMouseUp(e);
                if (e.Button == MouseButtons.Left) Capture = false;
            }

            protected override bool IsInputKey(Keys keyData)
            {
                switch (keyData)
                {
                    case Keys.Left: case Keys.Right: case Keys.Up: case Keys.Down:
                    case Keys.PageUp: case Keys.PageDown: case Keys.Home: case Keys.End: return true;
                    default: return base.IsInputKey(keyData);
                }
            }

            protected override void OnKeyDown(KeyEventArgs e)
            {
                base.OnKeyDown(e);
                switch (e.KeyCode)
                {
                    case Keys.Left: case Keys.Down: Scrub(minute - 15); break;
                    case Keys.Right: case Keys.Up: Scrub(minute + 15); break;
                    case Keys.PageUp: Scrub(minute + 60); break;
                    case Keys.PageDown: Scrub(minute - 60); break;
                    case Keys.Home: Scrub(0); break;
                    case Keys.End: Scrub(1439); break;
                    default: return;
                }
                e.Handled = true;
            }

            protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
            protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }

            protected override AccessibleObject CreateAccessibilityInstance() { return new TimeAccess(this); }

            private sealed class TimeAccess : ControlAccessibleObject
            {
                private readonly DayTrack track;
                public TimeAccess(DayTrack track) : base(track) { this.track = track; }
                public override string Value
                {
                    get { return Sky.Clock(track.Minute); }
                    set
                    {
                        TimeSpan time;
                        if (TimeSpan.TryParse(value, out time) && time.TotalMinutes >= 0 && time.TotalMinutes < 1440)
                            track.Scrub((int)time.TotalMinutes);
                    }
                }
            }

            private void Scrub(int value)
            {
                Minute = Math.Max(0, Math.Min(1439, value));
                if (Scrubbed != null) Scrubbed();
                AccessibilityNotifyClients(AccessibleEvents.ValueChange, -1);
            }
        }
    }
}
