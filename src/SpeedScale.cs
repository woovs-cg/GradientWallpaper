using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.Windows.Forms;

namespace GradientWallpaper
{
    internal sealed class SpeedScale : Control
    {
        private const int Step = 25;
        private const int LastStop = 11;
        private Language language = Language.Default;
        private int value = 100;

        public SpeedScale()
        {
            SetStyle(ControlStyles.Selectable | ControlStyles.ResizeRedraw, true);
            DoubleBuffered = true;
            TabStop = true;
            Cursor = Cursors.Hand;
            AccessibleRole = AccessibleRole.Slider;
            Font = new Font("Segoe UI", 8);
        }

        public event EventHandler ValueChanged;

        public int Value
        {
            get { return value; }
            set
            {
                int snapped = Snap(value);
                if (this.value == snapped) return;
                this.value = snapped;
                Invalidate();
                if (ValueChanged != null) ValueChanged(this, EventArgs.Empty);
                AccessibilityNotifyClients(AccessibleEvents.ValueChange, -1);
            }
        }

        public static int Snap(int value)
        {
            int bounded = Math.Max(Step, Math.Min(Step * (LastStop + 1), value));
            return ((bounded + Step / 2) / Step) * Step;
        }

        public void SetLanguage(Language selected)
        {
            language = selected;
            AccessibleName = language[TextKey.Speed];
            Invalidate();
        }

        public string Format(int value)
        {
            return (value / 100m).ToString("0.##", language.Culture) + "×";
        }

        private int Inset { get { return Height * 19 / 47; } }
        private int RailWidth { get { return Math.Max(1, Width - 2 * Inset); } }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics graphics = e.Graphics;
            graphics.SmoothingMode = SmoothingMode.AntiAlias;
            Color rail = Enabled ? Color.FromArgb(108, 105, 132) : Color.FromArgb(73, 75, 88);
            Color active = Enabled ? ForeColor : Color.FromArgb(123, 125, 138);
            Color text = Enabled ? Color.FromArgb(200, 198, 218) : Color.FromArgb(146, 148, 161);
            int y = Height * 11 / 47;
            int knob = Inset + RailWidth * (value / Step - 1) / LastStop;

            using (var railPen = new Pen(rail, Math.Max(2, Height * 3 / 47)))
            using (var activePen = new Pen(active, railPen.Width))
            using (var tickPen = new Pen(active))
            using (var thumb = new SolidBrush(active))
            {
                graphics.DrawLine(railPen, Inset, y, Width - Inset, y);
                if (Enabled) graphics.DrawLine(activePen, Inset, y, knob, y);
                for (int i = 0; i <= LastStop; i++)
                {
                    int x = Inset + RailWidth * i / LastStop;
                    graphics.DrawLine(tickPen, x, y + Height * 7 / 47, x, y + Height * 13 / 47);
                    int stop = (i + 1) * Step;
                    var box = new Rectangle(x - Inset, Height * 28 / 47, Inset * 2 + 1, Height * 18 / 47);
                    TextRenderer.DrawText(graphics, Format(stop), Font, box, stop == value ? active : text,
                        TextFormatFlags.NoPadding | TextFormatFlags.SingleLine |
                        TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
                }
                int radius = Math.Max(4, Height * 7 / 47);
                graphics.FillEllipse(thumb, knob - radius, y - radius, radius * 2, radius * 2);
            }
            if (Focused) ControlPaint.DrawFocusRectangle(graphics, ClientRectangle, active, BackColor);
        }

        private void SelectAt(int x)
        {
            int stop = (int)Math.Round((x - Inset) * (double)LastStop / RailWidth, MidpointRounding.AwayFromZero);
            Value = (1 + stop) * Step;
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left) return;
            Focus();
            Capture = true;
            SelectAt(e.X);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (Capture && e.Button == MouseButtons.Left) SelectAt(e.X);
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
                case Keys.Home: case Keys.End: return true;
                default: return base.IsInputKey(keyData);
            }
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            switch (e.KeyCode)
            {
                case Keys.Left: case Keys.Down: Value -= Step; break;
                case Keys.Right: case Keys.Up: Value += Step; break;
                case Keys.Home: Value = Step; break;
                case Keys.End: Value = Step * (LastStop + 1); break;
                default: return;
            }
            e.Handled = true;
        }

        protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
        protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }
        protected override void OnEnabledChanged(EventArgs e) { base.OnEnabledChanged(e); Invalidate(); }

        protected override AccessibleObject CreateAccessibilityInstance() { return new SpeedAccess(this); }

        private sealed class SpeedAccess : ControlAccessibleObject
        {
            private readonly SpeedScale scale;
            public SpeedAccess(SpeedScale scale) : base(scale) { this.scale = scale; }
            public override string Value
            {
                get { return scale.Format(scale.Value); }
                set
                {
                    decimal multiplier;
                    if (scale.Enabled && value != null && decimal.TryParse(value.TrimEnd('×'),
                        NumberStyles.Number, scale.language.Culture, out multiplier) && multiplier >= 0.25m && multiplier <= 3m)
                        scale.Value = (int)Math.Round(multiplier * 100);
                }
            }
        }
    }
}
