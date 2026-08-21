using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace LenovoControl
{
    internal enum PrivacyOsdKind
    {
        Microphone,
        Camera
    }

    /// <summary>
    /// A focus-free, reusable privacy status overlay. Drawing the symbols in code
    /// keeps them sharp at every display scale and avoids loading a white bitmap
    /// before the transparent window is ready.
    /// </summary>
    internal sealed class PrivacyOsdForm : Form
    {
        private const int WsExToolWindow = 0x00000080;
        private const int WsExNoActivate = 0x08000000;
        private const int HwndTopmost = -1;
        private const uint SwpNoActivate = 0x0010;
        private const uint SwpShowWindow = 0x0040;
        private const double MaximumOpacity = 0.94;
        private const int FadeInMilliseconds = 130;
        private const int HoldMilliseconds = 900;
        private const int FadeOutMilliseconds = 210;

        private readonly Timer _animationTimer;
        private readonly Font _titleFont;
        private readonly Font _stateFont;
        private PrivacyOsdKind _kind;
        private bool _enabled;
        private int _animationStarted;

        internal PrivacyOsdForm()
        {
            Text = "Quick Control Battery Gauge status";
            ClientSize = new Size(190, 142);
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.Manual;
            ShowInTaskbar = false;
            TopMost = true;
            BackColor = Color.FromArgb(19, 24, 33);
            Opacity = 0;
            AutoScaleMode = AutoScaleMode.Dpi;
            DoubleBuffered = true;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            UpdateStyles();
            ApplyRoundedRegion();

            _titleFont = new Font("Segoe UI Semibold", 9.25f, FontStyle.Bold, GraphicsUnit.Point);
            _stateFont = new Font("Segoe UI", 8.25f, FontStyle.Regular, GraphicsUnit.Point);
            _animationTimer = new Timer();
            _animationTimer.Interval = 16;
            _animationTimer.Tick += Animate;
        }

        protected override bool ShowWithoutActivation
        {
            get { return true; }
        }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams parameters = base.CreateParams;
                parameters.ExStyle |= WsExToolWindow | WsExNoActivate;
                return parameters;
            }
        }

        internal void ShowMicrophone(bool enabled)
        {
            ShowState(PrivacyOsdKind.Microphone, enabled);
        }

        internal void ShowCamera(bool enabled)
        {
            ShowState(PrivacyOsdKind.Camera, enabled);
        }

        private void ShowState(PrivacyOsdKind kind, bool enabled)
        {
            if (IsDisposed) return;

            _kind = kind;
            _enabled = enabled;
            PositionNearScreenCentre();
            _animationStarted = Environment.TickCount;
            Opacity = 0;
            Invalidate();

            if (!Visible)
            {
                Show();
            }
            SetWindowPos(Handle, new IntPtr(HwndTopmost), Left, Top, Width, Height,
                SwpNoActivate | SwpShowWindow);
            _animationTimer.Start();
        }

        private void Animate(object sender, EventArgs e)
        {
            int elapsed = unchecked(Environment.TickCount - _animationStarted);
            if (elapsed < 0) elapsed = 0;

            if (elapsed < FadeInMilliseconds)
            {
                Opacity = MaximumOpacity * elapsed / FadeInMilliseconds;
                return;
            }

            int fadeOutStart = FadeInMilliseconds + HoldMilliseconds;
            if (elapsed < fadeOutStart)
            {
                Opacity = MaximumOpacity;
                return;
            }

            int fadeElapsed = elapsed - fadeOutStart;
            if (fadeElapsed < FadeOutMilliseconds)
            {
                Opacity = MaximumOpacity * (1.0 - ((double)fadeElapsed / FadeOutMilliseconds));
                return;
            }

            _animationTimer.Stop();
            Opacity = 0;
            Hide();
        }

        private void PositionNearScreenCentre()
        {
            Rectangle area = Screen.FromPoint(Cursor.Position).WorkingArea;
            Left = area.Left + ((area.Width - Width) / 2);
            Top = area.Top + ((area.Height - Height) / 2);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics graphics = e.Graphics;
            graphics.SmoothingMode = SmoothingMode.AntiAlias;
            graphics.PixelOffsetMode = PixelOffsetMode.HighQuality;

            using (GraphicsPath background = RoundedRectangle(new Rectangle(1, 1, Width - 3, Height - 3), 18))
            using (SolidBrush shadow = new SolidBrush(Color.FromArgb(38, 48, 64)))
            using (Pen border = new Pen(Color.FromArgb(58, 70, 89), 1f))
            {
                graphics.FillPath(shadow, background);
                graphics.DrawPath(border, background);
            }

            Rectangle iconBounds = new Rectangle((Width - 54) / 2, 17, 54, 54);
            if (_kind == PrivacyOsdKind.Microphone)
            {
                DrawMicrophone(graphics, iconBounds, !_enabled);
            }
            else
            {
                DrawCamera(graphics, iconBounds, !_enabled);
            }

            string title = _kind == PrivacyOsdKind.Microphone ? "MICROPHONE" : "CAMERA";
            TextRenderer.DrawText(graphics, title, _titleFont,
                new Rectangle(8, 79, Width - 16, 22), Color.White,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
            TextRenderer.DrawText(graphics, _enabled ? "ON" : "OFF", _stateFont,
                new Rectangle(8, 103, Width - 16, 20), Color.FromArgb(225, 235, 244),
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
        }

        private static void DrawMicrophone(Graphics graphics, Rectangle bounds, bool crossed)
        {
            using (Pen pen = new Pen(Color.White, 4f))
            {
                pen.StartCap = LineCap.Round;
                pen.EndCap = LineCap.Round;
                Rectangle capsule = new Rectangle(bounds.Left + 19, bounds.Top + 5, 16, 29);
                graphics.DrawArc(pen, capsule, 0, 360);
                graphics.DrawArc(pen, bounds.Left + 12, bounds.Top + 17, 30, 25, 0, 180);
                graphics.DrawLine(pen, bounds.Left + 27, bounds.Top + 41, bounds.Left + 27, bounds.Top + 48);
                graphics.DrawLine(pen, bounds.Left + 18, bounds.Top + 49, bounds.Left + 36, bounds.Top + 49);
                if (crossed)
                {
                    using (Pen slash = new Pen(Color.White, 5f))
                    {
                        slash.StartCap = LineCap.Round;
                        slash.EndCap = LineCap.Round;
                        graphics.DrawLine(slash, bounds.Left + 8, bounds.Top + 7, bounds.Right - 7, bounds.Bottom - 6);
                    }
                }
            }
        }

        private static void DrawCamera(Graphics graphics, Rectangle bounds, bool crossed)
        {
            using (Pen pen = new Pen(Color.White, 4f))
            using (GraphicsPath body = RoundedRectangle(new Rectangle(bounds.Left + 4, bounds.Top + 15, 46, 33), 7))
            {
                pen.StartCap = LineCap.Round;
                pen.EndCap = LineCap.Round;
                pen.LineJoin = LineJoin.Round;
                graphics.DrawPath(pen, body);
                graphics.DrawLines(pen, new[]
                {
                    new Point(bounds.Left + 14, bounds.Top + 15),
                    new Point(bounds.Left + 18, bounds.Top + 8),
                    new Point(bounds.Left + 34, bounds.Top + 8),
                    new Point(bounds.Left + 38, bounds.Top + 15)
                });
                graphics.DrawEllipse(pen, bounds.Left + 18, bounds.Top + 21, 18, 18);
                using (Brush flash = new SolidBrush(Color.White))
                    graphics.FillEllipse(flash, bounds.Left + 41, bounds.Top + 21, 4, 4);
                if (crossed)
                {
                    using (Pen slash = new Pen(Color.White, 5f))
                    {
                        slash.StartCap = LineCap.Round;
                        slash.EndCap = LineCap.Round;
                        graphics.DrawLine(slash, bounds.Left + 7, bounds.Top + 7, bounds.Right - 5, bounds.Bottom - 5);
                    }
                }
            }
        }

        private void ApplyRoundedRegion()
        {
            using (GraphicsPath path = RoundedRectangle(new Rectangle(0, 0, Width, Height), 18))
            {
                Region = new Region(path);
            }
        }

        private static GraphicsPath RoundedRectangle(Rectangle rectangle, int radius)
        {
            int diameter = radius * 2;
            GraphicsPath path = new GraphicsPath();
            path.AddArc(rectangle.Left, rectangle.Top, diameter, diameter, 180, 90);
            path.AddArc(rectangle.Right - diameter, rectangle.Top, diameter, diameter, 270, 90);
            path.AddArc(rectangle.Right - diameter, rectangle.Bottom - diameter, diameter, diameter, 0, 90);
            path.AddArc(rectangle.Left, rectangle.Bottom - diameter, diameter, diameter, 90, 90);
            path.CloseFigure();
            return path;
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _animationTimer.Dispose();
                _titleFont.Dispose();
                _stateFont.Dispose();
            }
            base.Dispose(disposing);
        }

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool SetWindowPos(IntPtr windowHandle, IntPtr insertAfter,
            int x, int y, int width, int height, uint flags);
    }
}
