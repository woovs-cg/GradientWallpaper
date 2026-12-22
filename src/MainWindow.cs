using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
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
        private readonly CheckBox energySaver;
        private readonly SpeedScale speed;
        private readonly Label speedValue;
        private readonly Label status;
        private readonly Label subtitle;
        private readonly Label dayCycle;
        private readonly LanguagePicker languagePicker;
        private readonly NotifyIcon tray;
        private readonly ToolStripMenuItem trayToggle;
        private readonly ToolStripMenuItem trayOpen;
        private readonly ToolStripMenuItem trayExit;
        private readonly Timer timer;
        private readonly Timer frameTimer;
        private readonly ContextMenuStrip menu;
        private readonly Icon appIcon;
        private readonly Bitmap brandImage;

        private Language language = Language.Default;
        private bool enabled;
        private bool animated;
        private LiveWallpaper liveWallpaper;
        private DateTime nextLiveAttempt;
        private bool liveUnavailable;
        private readonly Stopwatch motionTime = Stopwatch.StartNew();
        private double phaseAtChange;
        private int motionSpeed = 100;
        private bool applying;
        private bool exiting;
        private bool followsClock = true;
        private DateTime? appliedMinute;
        private DateTime retryAt;
        private TextKey? error;
        private int revision;
        private bool syncingSettings;

        public MainWindow()
        {
            SuspendLayout();
            AutoScaleMode = AutoScaleMode.Dpi;
            AutoScaleDimensions = new SizeF(96, 96);
            ClientSize = new Size(864, 680);
            FormBorderStyle = FormBorderStyle.FixedSingle;
            MaximizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            BackColor = Canvas;
            ForeColor = White;
            Font = new Font("Segoe UI", 10);
            Text = AppInfo.DisplayName;
            appIcon = CreateIcon();
            Icon = appIcon;

            brandImage = appIcon.ToBitmap();
            Controls.Add(new PictureBox
            {
                Bounds = new Rectangle(32, 32, 49, 49), Image = brandImage,
                SizeMode = PictureBoxSizeMode.Zoom, TabStop = false
            });
            AddLabel(this, AppInfo.DisplayName, 96, 21, 550, 53, 29, White, FontStyle.Bold);
            subtitle = AddLabel(this, "", 98, 73, 540, 25, 10.5f, Muted);
            languagePicker = new LanguagePicker
            {
                Bounds = new Rectangle(650, 32, 182, 44), BackColor = Canvas, TabIndex = 0
            };
            languagePicker.LanguageChosen += ChangeLanguage;
            Controls.Add(languagePicker);

            preview = new Preview { Bounds = new Rectangle(32, 115, 800, 242), TabStop = false };
            Controls.Add(preview);

            var panel = new Panel { Bounds = new Rectangle(32, 372, 800, 115), BackColor = Surface, TabIndex = 1 };
            Controls.Add(panel);
            dayCycle = AddLabel(panel, "", 18, 16, 420, 30, 12, White, FontStyle.Bold, autoSize: true);
            live = new ClockButton
            {
                Bounds = new Rectangle(553, 8, 229, 34),
                BackColor = Surface, Cursor = Cursors.Hand
            };
            live.Click += (sender, args) => { followsClock = true; RefreshPreview(); };
            panel.Controls.Add(live);
            track = new DayTrack { Bounds = new Rectangle(18, 48, 764, 58), TabIndex = 0 };
            live.TabIndex = 1;
            track.Scrubbed += () => { followsClock = false; RefreshPreview(); };
            panel.Controls.Add(track);

            var settings = new Panel { Bounds = new Rectangle(32, 503, 800, 87), BackColor = Surface, TabIndex = 2 };
            Controls.Add(settings);
            energySaver = new CheckBox
            {
                Bounds = new Rectangle(18, 25, 291, 38),
                ForeColor = White, TabIndex = 0
            };
            settings.Controls.Add(energySaver);

            speedValue = AddLabel(settings, "", 333, 5, 450, 26, 10, White, FontStyle.Bold, autoSize: true);
            speed = new SpeedScale
            {
                Bounds = new Rectangle(320, 29, 468, 47), BackColor = Surface,
                ForeColor = Accent, TabIndex = 1
            };
            settings.Controls.Add(speed);

            startup = new CheckBox
            {
                Location = new Point(32, 608),
                Size = new Size(340, 29),
                ForeColor = White,
                TabIndex = 3
            };
            Controls.Add(startup);
            status = AddLabel(this, "", 33, 640, 578, 23, 9.5f, Muted);
            toggle = MakeButton("", new Rectangle(624, 612, 208, 47), Accent, Canvas);
            toggle.Font = new Font(Font, FontStyle.Bold);
            toggle.TabIndex = 4;
            toggle.Click += (sender, args) => Toggle();
            Controls.Add(toggle);

            menu = new ContextMenuStrip();
            trayOpen = new ToolStripMenuItem("", null, (sender, args) => Open());
            menu.Items.Add(trayOpen);
            trayToggle = new ToolStripMenuItem("", null, (sender, args) => Toggle());
            menu.Items.Add(trayToggle);
            menu.Items.Add(new ToolStripSeparator());
            trayExit = new ToolStripMenuItem("", null, (sender, args) => { exiting = true; Close(); });
            menu.Items.Add(trayExit);
            tray = new NotifyIcon { Icon = appIcon, Visible = true, ContextMenuStrip = menu };
            tray.MouseClick += (sender, args) => { if (args.Button == MouseButtons.Left) Open(); };

            try
            {
                enabled = Desktop.Enabled;
                animated = Desktop.Animated;
                motionSpeed = Desktop.MotionSpeed;
                startup.Checked = Desktop.StartWithWindows;
                language = Language.Find(Desktop.LanguageCode);
            }
            catch (Exception ex) { SetError(TextKey.SettingsRead, ex); }
            energySaver.Checked = !animated;
            speed.Value = motionSpeed;
            startup.CheckedChanged += (sender, args) => ChangeStartup();
            energySaver.CheckedChanged += (sender, args) => ChangeMode();
            speed.ValueChanged += (sender, args) => ChangeSpeed();
            ApplyLanguage(language);

            frameTimer = new Timer { Interval = 40 };
            frameTimer.Tick += (sender, args) => Animate();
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

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            if (SystemInformation.HighContrast) return;

            const int useImmersiveDarkMode = 20;
            const int captionColor = 35;
            const int textColor = 36;
            int dark = 1;
            int caption = ColorTranslator.ToWin32(Canvas);
            int text = ColorTranslator.ToWin32(White);
            DwmSetWindowAttribute(Handle, useImmersiveDarkMode, ref dark, sizeof(int));
            DwmSetWindowAttribute(Handle, captionColor, ref caption, sizeof(int));
            DwmSetWindowAttribute(Handle, textColor, ref text, sizeof(int));
        }

        public void Open()
        {
            if (exiting) return;
            Show();
            if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal;
            RefreshPreview();
            SyncFrameTimer();
            Activate();
        }

        private void Tick()
        {
            if (PreviewVisible && !animated && followsClock) RefreshPreview();
            if (animated && enabled)
            {
                try
                {
                    if (liveWallpaper != null && !liveWallpaper.RefreshPlacement()) StopLive();
                    if (liveWallpaper == null && DateTime.UtcNow >= nextLiveAttempt)
                    {
                        liveWallpaper = LiveWallpaper.Attach(DateTime.Now.TimeOfDay.TotalMinutes, MotionPhase);
                        liveUnavailable = false;
                        error = null;
                        revision++;
                        UpdateState();
                    }
                }
                catch (Exception ex) { LiveFailed(ex); }
            }
            SyncFrameTimer();
            UpdateWallpaper();
        }

        private bool PreviewVisible { get { return Visible && WindowState != FormWindowState.Minimized; } }
        private double MotionPhase
        {
            get { return (phaseAtChange + motionTime.Elapsed.TotalSeconds * 2 * Math.PI * motionSpeed / 3200) % (2 * Math.PI); }
        }

        private void Animate()
        {
            double phase = MotionPhase;
            try
            {
                if (liveWallpaper != null) liveWallpaper.DrawFrame(DateTime.Now.TimeOfDay.TotalMinutes, phase);
            }
            catch (Exception ex) { LiveFailed(ex); }
            if (PreviewVisible) RefreshPreview();
        }

        private void SyncFrameTimer()
        {
            if (frameTimer != null)
                frameTimer.Enabled = !exiting && animated && (liveWallpaper != null || PreviewVisible);
        }

        private void StopLive()
        {
            if (liveWallpaper == null) return;
            liveWallpaper.Dispose();
            liveWallpaper = null;
            appliedMinute = null;
        }

        private void LiveFailed(Exception exception)
        {
            StopLive();
            Trace.TraceError(exception.ToString());
            liveUnavailable = true;
            nextLiveAttempt = DateTime.UtcNow.AddSeconds(10);
            UpdateState();
        }

        private void RefreshPreview()
        {
            double minute = followsClock ? DateTime.Now.TimeOfDay.TotalMinutes : track.Minute;
            track.Minute = (int)minute;
            preview.ShowTime(animated ? minute : (int)minute, followsClock, animated, animated ? MotionPhase : 0);
            live.Enabled = !followsClock;
        }

        private void ChangeLanguage(Language requested)
        {
            if (requested == language) return;
            try
            {
                Desktop.LanguageCode = requested.Culture.Name;
                if (error == TextKey.LanguageSave) error = null;
            }
            catch (Exception ex) { SetError(TextKey.LanguageSave, ex); }
            ApplyLanguage(requested);
        }

        private void ApplyLanguage(Language selected)
        {
            language = selected;
            languagePicker.SelectLanguage(selected);
            subtitle.Text = language[TextKey.Subtitle];
            dayCycle.Text = language[TextKey.DayCycle];
            live.Text = language[TextKey.BackToNow];
            energySaver.Text = language[TextKey.EnergySaver];
            startup.Text = language[TextKey.Startup];
            trayOpen.Text = String.Format(language.Culture, language[TextKey.Open], AppInfo.DisplayName);
            trayExit.Text = language[TextKey.Exit];
            track.SetLanguage(language);
            speed.SetLanguage(language);
            preview.SetLanguage(language);
            RefreshPreview();
            UpdateState();
        }

        private void ChangeMode()
        {
            if (syncingSettings) return;
            try
            {
                bool requested = !energySaver.Checked;
                Desktop.Animated = requested;
                animated = requested;
                ResetWallpaperUpdate();
            }
            catch (Exception ex)
            {
                SetError(TextKey.ModeSave, ex);
                syncingSettings = true;
                energySaver.Checked = !animated;
                syncingSettings = false;
            }
            RefreshPreview();
            UpdateState();
            Tick();
        }

        private void ChangeSpeed()
        {
            if (syncingSettings) return;
            try
            {
                Desktop.MotionSpeed = speed.Value;
                phaseAtChange = MotionPhase;
                motionTime.Restart();
                motionSpeed = speed.Value;
                error = null;
            }
            catch (Exception ex)
            {
                SetError(TextKey.SpeedSave, ex);
                syncingSettings = true;
                speed.Value = motionSpeed;
                syncingSettings = false;
            }
            UpdateState();
        }

        private void ChangeStartup()
        {
            if (syncingSettings) return;
            try
            {
                Desktop.StartWithWindows = startup.Checked;
                error = null;
            }
            catch (Exception ex)
            {
                SetError(TextKey.StartupSave, ex);
                syncingSettings = true;
                startup.Checked = !startup.Checked;
                syncingSettings = false;
            }
            UpdateState();
        }

        private void Toggle()
        {
            try
            {
                Desktop.Enabled = !enabled;
                enabled = !enabled;
                ResetWallpaperUpdate();
            }
            catch (Exception ex) { SetError(TextKey.EnabledSave, ex); }
            UpdateState();
            Tick();
        }

        private void ResetWallpaperUpdate()
        {
            StopLive();
            revision++;
            appliedMinute = null;
            retryAt = DateTime.MinValue;
            nextLiveAttempt = DateTime.MinValue;
            liveUnavailable = false;
            error = null;
        }

        private async void UpdateWallpaper()
        {
            DateTime now = DateTime.Now;
            var stamp = now.AddTicks(-(now.Ticks % TimeSpan.TicksPerMinute));
            if (exiting || !enabled || liveWallpaper != null || applying ||
                appliedMinute == stamp || DateTime.UtcNow < retryAt) return;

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
                SetError(TextKey.WallpaperError, ex);
                retryAt = DateTime.UtcNow.AddMinutes(1);
                if (!Visible)
                    tray.ShowBalloonTip(5000, AppInfo.DisplayName, language[TextKey.WallpaperError], ToolTipIcon.Warning);
            }
            finally
            {
                applying = false;
                if (!exiting) UpdateState();
            }
        }

        private void SetError(TextKey message, Exception exception)
        {
            error = message;
            System.Diagnostics.Trace.TraceError(exception.ToString());
        }

        private void UpdateState()
        {
            string action = language[enabled ? TextKey.Pause : TextKey.Enable];
            toggle.Text = action;
            trayToggle.Text = action;
            speed.Enabled = animated;
            speedValue.ForeColor = animated ? White : Muted;
            string speedLabel = language[TextKey.Speed];
            speedValue.Text = animated ? speedLabel + "  ·  " + speed.Format(motionSpeed) : speedLabel;
            status.ForeColor = error != null || liveUnavailable ? Alert : Muted;
            status.Text = language[error ?? (liveUnavailable
                ? TextKey.LiveFallback
                : enabled
                    ? liveWallpaper != null ? TextKey.LiveActive
                        : appliedMinute.HasValue ? TextKey.EcoActive : TextKey.Pending
                    : TextKey.Disabled)];
            tray.Text = enabled ? AppInfo.DisplayName + " · " + language[TextKey.On] : AppInfo.DisplayName;
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (!exiting && e.CloseReason == CloseReason.UserClosing)
            {
                e.Cancel = true;
                Hide();
                SyncFrameTimer();
            }
            else
            {
                exiting = true;
                tray.Visible = false;
                timer.Stop();
                frameTimer.Stop();
                StopLive();
            }
            base.OnFormClosing(e);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                if (timer != null) timer.Dispose();
                if (frameTimer != null) frameTimer.Dispose();
                StopLive();
                if (tray != null) tray.Dispose();
                if (menu != null) menu.Dispose();
            }
            base.Dispose(disposing);
            if (disposing)
            {
                if (appIcon != null) appIcon.Dispose();
                if (brandImage != null) brandImage.Dispose();
            }
        }

        private static Label AddLabel(Control parent, string text, int x, int y, int w, int h,
            float size, Color color, FontStyle style = FontStyle.Regular, bool autoSize = false)
        {
            var label = new Label
            {
                Text = text, Bounds = new Rectangle(x, y, w, h),
                Font = new Font("Segoe UI", size, style), ForeColor = color,
                AutoSize = autoSize, AutoEllipsis = !autoSize, TextAlign = ContentAlignment.MiddleLeft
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

        internal static GraphicsPath Rounded(Rectangle r, int radius)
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

        private sealed class ClockButton : Button
        {
            private bool hovered;
            private bool pressed;

            public ClockButton()
            {
                FlatStyle = FlatStyle.Flat;
                DoubleBuffered = true;
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                Graphics graphics = e.Graphics;
                graphics.Clear(BackColor);
                graphics.SmoothingMode = SmoothingMode.AntiAlias;
                var bounds = Rectangle.Inflate(ClientRectangle, -1, -1);
                Color fill = Enabled
                    ? pressed ? Color.FromArgb(63, 55, 88)
                        : hovered ? Color.FromArgb(53, 47, 75) : Color.FromArgb(43, 39, 62)
                    : Color.FromArgb(32, 35, 50);
                bool keyboardFocus = Focused && ShowFocusCues;
                Color border = keyboardFocus ? Accent
                    : Enabled ? Color.FromArgb(126, 113, 167) : Color.FromArgb(69, 72, 94);
                using (var shape = Rounded(bounds, Math.Max(4, Height / 5)))
                using (var background = new SolidBrush(fill))
                using (var outline = new Pen(border, keyboardFocus ? 2 : 1))
                {
                    graphics.FillPath(background, shape);
                    graphics.DrawPath(outline, shape);
                }
                TextRenderer.DrawText(graphics, Text, Font, bounds, Enabled ? Accent : Muted,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine);
            }

            protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); hovered = true; Invalidate(); }
            protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); hovered = false; Invalidate(); }
            protected override void OnMouseDown(MouseEventArgs e)
            {
                base.OnMouseDown(e);
                pressed = e.Button == MouseButtons.Left;
                Invalidate();
            }
            protected override void OnMouseCaptureChanged(EventArgs e)
            {
                base.OnMouseCaptureChanged(e);
                pressed = false;
                Invalidate();
            }
        }

        [DllImport("user32.dll")]
        private static extern bool DestroyIcon(IntPtr icon);

        [DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr window, int attribute, ref int value, int size);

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
            private bool animated;
            private Language language = Language.Default;
            private string caption = "";
            private int captionWidth;
            private readonly Font clockFont = new Font("Segoe UI", 30, FontStyle.Bold);
            private readonly Font captionFont = new Font("Segoe UI", 10);

            public Preview()
            {
                DoubleBuffered = true;
                AccessibleRole = AccessibleRole.Graphic;
            }

            public void SetLanguage(Language selected)
            {
                language = selected;
                AccessibleName = selected[TextKey.Preview];
                if (minute >= 0) UpdateCaption();
                Invalidate();
            }

            public void ShowTime(double value, bool followsClock, bool animate, double phase)
            {
                int displayedMinute = (int)value;
                if (minute != displayedMinute || animated != animate || animate)
                    Sky.Paint(image ?? (image = new Bitmap(480, 145, PixelFormat.Format24bppRgb)), value, phase);
                else if (live == followsClock) return;
                animated = animate;
                if (minute != displayedMinute || live != followsClock)
                {
                    live = followsClock;
                    minute = displayedMinute;
                    UpdateCaption();
                }
                Invalidate();
            }

            private void UpdateCaption()
            {
                string phase = language[Sky.Phase(minute)];
                caption = phase + "  ·  " + language[live ? TextKey.Now : TextKey.Preview];
                captionWidth = TextRenderer.MeasureText(caption, captionFont).Width;
                AccessibleDescription = Sky.Clock(minute) + " · " + phase;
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
                var ticket = new Rectangle(Scaled(22), Height - Scaled(105),
                    Math.Min(Width - Scaled(44), Math.Max(Scaled(224), captionWidth + Scaled(30))), Scaled(83));
                using (var shape = Rounded(ticket, Scaled(12)))
                using (var shade = new SolidBrush(Color.FromArgb(225, 18, 19, 35)))
                    g.FillPath(shade, shape);
                TextRenderer.DrawText(g, Sky.Clock(minute), clockFont,
                    new Point(ticket.Left + Scaled(12), ticket.Top + Scaled(2)), White);
                TextRenderer.DrawText(g, caption, captionFont,
                    new Point(ticket.Left + Scaled(13), ticket.Top + Scaled(52)), White);
            }

            private int Scaled(int size) { return size * Width / 800; }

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
                AccessibleRole = AccessibleRole.Slider;
                BackColor = Surface;
                Font = new Font("Segoe UI", 9);
            }

            public void SetLanguage(Language language)
            {
                AccessibleName = language[TextKey.PreviewTime];
                AccessibleDescription = language[TextKey.PreviewHelp];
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
