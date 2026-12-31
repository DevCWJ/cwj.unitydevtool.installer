using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

namespace CWJ.UnityDevToolSetup
{
    /// <summary>
    /// Unity main thread가 멈춘 동안 Installer 창의 게이지와 한 줄 상식 자리에 겹쳐 보이는 창
    /// 멈췄는지는 WaitState의 heartbeat로 판단
    /// </summary>
    internal sealed class WaitOverlay : Form
    {
        private const int HiddenIntervalMs = 50;
        private const int ShownIntervalMs = 33;
        private const double StallSeconds = 0.3;
        //설치가 끝난 뒤에는 창을 계속 그리지 않아 Unity가 비활성 상태이면 heartbeat 간격이 길어짐
        private const double IdleStallSeconds = 1;
        private const double HideDelaySeconds = 0.15;
        private const double IdleExitSeconds = 30;
        private const double MaxShownSeconds = 600;
        private const int FontSize = 12;

        private readonly WaitState _state;
        private readonly Process _unity;
        private readonly string _directory;
        private readonly System.Windows.Forms.Timer _timer = new System.Windows.Forms.Timer();
        private readonly Stopwatch _clock = Stopwatch.StartNew();
        private Bitmap _ring;
        private Font _font;
        private string[] _tips = new string[0];
        private long _tipsVersion = -1;
        private long _shownTip;
        private bool _isShown;
        private double _shownAt, _stalledAt, _activeAt, _movedAt;
        private Rectangle _screenArea;
        private WaitSlot _hovered, _pressed;

        private bool IsDark { get { return _state[WaitSlot.IsDark] != 0; } }
        private bool HasBar { get { return _state[WaitSlot.Bar + 2] > 0; } }
        private float PixelScale { get { return _state[WaitSlot.ScalePermille] / 1000f; } }

        [STAThread]
        private static void Main(string[] args)
        {
            Native.SetProcessDpiAwarenessContext(Native.PerMonitorAwareV2);
            string directory = Path.GetFullPath(args[0]);
            bool isFirst;
            using (new Mutex(true, "UnityDevToolSetup.WaitOverlay." + directory.ToLowerInvariant().Replace('\\', '/'), out isFirst))
            {
                if (!isFirst)
                {
                    return;
                }
                using (var state = new WaitState(directory))
                {
                    int unityId = (int)state[WaitSlot.UnityId];
                    if (!state.IsOwnedBy(unityId))
                    {
                        return;
                    }
                    state[WaitSlot.OverlayId] = Process.GetCurrentProcess().Id;
                    try
                    {
                        using (var unity = Process.GetProcessById(unityId))
                        using (var overlay = new WaitOverlay(state, unity, directory))
                        {
                            overlay.CreateHandle();
                            Application.Run();
                        }
                    }
                    finally
                    {
                        if (state.IsOwnedBy(unityId))
                        {
                            state[WaitSlot.OverlayId] = 0;
                        }
                    }
                }
            }
        }

        private WaitOverlay(WaitState state, Process unity, string directory)
        {
            _state = state;
            _unity = unity;
            _directory = directory;
            FormBorderStyle = FormBorderStyle.None;
            AutoScaleMode = AutoScaleMode.None;
            ShowInTaskbar = false;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint |
                ControlStyles.Opaque, true);
            _timer.Interval = HiddenIntervalMs;
            _timer.Tick += OnTick;
            _timer.Start();
        }

        protected override CreateParams CreateParams
        {
            get
            {
                var value = base.CreateParams;
                value.ExStyle |= Native.WS_EX_NOACTIVATE | Native.WS_EX_TOOLWINDOW;
                return value;
            }
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == Native.WM_MOUSEACTIVATE)
            {
                m.Result = (IntPtr)Native.MA_NOACTIVATE;
                return;
            }
            base.WndProc(ref m);
        }

        protected override void Dispose(bool isDisposing)
        {
            if (isDisposing)
            {
                _timer.Dispose();
                if (_font != null)
                {
                    _font.Dispose();
                }
                if (_ring != null)
                {
                    _ring.Dispose();
                }
            }
            base.Dispose(isDisposing);
        }

        private void OnTick(object sender, EventArgs e)
        {
            double now = _clock.Elapsed.TotalSeconds;
            bool isRunning = _state[WaitSlot.IsRunning] != 0;
            IntPtr root;
            Rectangle area;
            bool isPlaced = TryGetArea(out root, out area);
            if (area != _screenArea)
            {
                _screenArea = area;
                _movedAt = now;
            }

            double stallSeconds = isRunning ? StallSeconds : IdleStallSeconds;
            bool isStalled = DateTime.UtcNow.Ticks - _state[WaitSlot.HeartbeatTicks] > stallSeconds * TimeSpan.TicksPerSecond;
            if (isStalled)
            {
                _stalledAt = now;
            }
            //창을 끌고 있는 동안에는 겹치지 않음
            bool isMoving = now - _movedAt < stallSeconds;
            //Unity가 창을 다시 그릴 때까지 남겨 두어 깜빡임을 줄임
            bool canShow = isPlaced && !isMoving && (isStalled || _isShown && now - _stalledAt < HideDelaySeconds);
            if (canShow)
            {
                ReadTips();
                ShowAbove(root, area, now);
            }
            else if (_isShown)
            {
                HideOverlay();
            }

            //자리가 없어도 Unity가 설치를 진행 중이면 기다림, 창이 닫히면 heartbeat도 끊김
            if (isRunning && (isPlaced || !isStalled) || _isShown)
            {
                _activeAt = now;
            }
            if (_unity.HasExited || !_state.IsOwnedBy(_unity.Id) || now - _activeAt > IdleExitSeconds ||
                _isShown && now - _shownAt > MaxShownSeconds)
            {
                HideOverlay();
                _timer.Stop();
                Application.Exit();
            }
        }

        /// <summary>
        /// Installer 창이 보이는 상태이면 겹칠 영역을 화면 좌표로 구함
        /// </summary>
        /// <param name="root">Installer 창이 들어 있는 최상위 창</param>
        /// <param name="area">화면 pixel 좌표</param>
        /// <returns>탭 뒤에 숨었거나 닫혔거나 최소화되었으면 false</returns>
        private bool TryGetArea(out IntPtr root, out Rectangle area)
        {
            area = Rectangle.Empty;
            var view = (IntPtr)_state[WaitSlot.ViewHandle];
            root = Native.GetAncestor(view, Native.GA_ROOT);
            uint processId;
            Native.GetWindowThreadProcessId(view, out processId);
            if (_state[WaitSlot.IsShown] == 0 || processId != _state[WaitSlot.UnityId] || !Native.IsWindowVisible(view) ||
                Native.IsIconic(root))
            {
                return false;
            }
            //다른 가상 데스크톱에 있는 창
            int cloaked;
            Native.DwmGetWindowAttribute(root, Native.DWMWA_CLOAKED, out cloaked, sizeof(int));
            if (cloaked != 0)
            {
                return false;
            }
            var origin = new Point();
            Native.ClientToScreen(view, ref origin);
            area = GetWindowArea();
            area.Offset(origin);
            return area.Width > 0 && area.Height > 0;
        }

        private Rectangle GetRect(WaitSlot slot)
        {
            return new Rectangle((int)_state[slot], (int)_state[slot + 1], (int)_state[slot + 2], (int)_state[slot + 3]);
        }

        private Rectangle GetWindowArea()
        {
            var area = Rectangle.Union(GetRect(WaitSlot.Tip), GetRect(WaitSlot.Next));
            return HasBar ? Rectangle.Union(area, GetRect(WaitSlot.Bar)) : area;
        }

        private Rectangle GetLocalRect(WaitSlot slot)
        {
            var rect = GetRect(slot);
            var area = GetWindowArea();
            rect.Offset(-area.X, -area.Y);
            return rect;
        }

        private void ReadTips()
        {
            long version = _state[WaitSlot.TipsVersion];
            if (version == _tipsVersion)
            {
                return;
            }
            try
            {
                using (var stream = new FileStream(Path.Combine(_directory, WaitState.TipsFileName), FileMode.Open,
                    FileAccess.Read, FileShare.ReadWrite))
                using (var reader = new StreamReader(stream))
                {
                    _tips = reader.ReadToEnd().Split('\n');
                }
                _tipsVersion = version;
            }
            catch (IOException)
            {
                //Unity가 쓰는 중이면 다음 tick에 다시 읽음
            }
        }

        private void ShowAbove(IntPtr root, Rectangle area, double now)
        {
            //응답 없는 창은 Windows가 같은 자리에 만든 대체 창으로 가려짐
            var ghost = Native.GhostWindowFromHungWindow(root);
            var target = ghost == IntPtr.Zero ? root : ghost;
            if (!_isShown || Native.GetWindow(Handle, Native.GW_HWNDNEXT) != target || Bounds != area)
            {
                var above = Native.GetWindow(target, Native.GW_HWNDPREV);
                if (above == Handle)
                {
                    above = Native.GetWindow(Handle, Native.GW_HWNDPREV);
                }
                //topmost 창 뒤에 넣으면 이 창도 topmost가 될 수 있음
                bool isTop = above == IntPtr.Zero ||
                    (Native.GetWindowLong(above, Native.GWL_EXSTYLE) & Native.WS_EX_TOPMOST) != 0;
                Native.SetWindowPos(Handle, isTop ? IntPtr.Zero : above, area.X, area.Y, area.Width, area.Height,
                    Native.SWP_NOACTIVATE | Native.SWP_SHOWWINDOW | Native.SWP_NOOWNERZORDER);
            }
            if (!_isShown)
            {
                _isShown = true;
                _shownAt = now;
                _timer.Interval = ShownIntervalMs;
                PrepareResources();
                Invalidate();
                //첫 화면이 검게 보이지 않게 바로 그림
                Update();
            }
            else if (HasBar)
            {
                Invalidate(GetLocalRect(WaitSlot.Bar));
            }
            if (_shownTip != _state[WaitSlot.TipIndex])
            {
                Invalidate();
            }
        }

        private void HideOverlay()
        {
            _isShown = false;
            _hovered = _pressed = WaitSlot.Layout;
            _timer.Interval = HiddenIntervalMs;
            Native.ShowWindow(Handle, Native.SW_HIDE);
        }

        private void PrepareResources()
        {
            float size = FontSize * PixelScale;
            if (_font == null || _font.Size != size)
            {
                if (_font != null)
                {
                    _font.Dispose();
                }
                //Unity의 Inter는 GDI+에서 한글이 더 넓은 글꼴로 대체되어 폭이 비슷한 시스템 글꼴을 사용
                _font = new Font("Segoe UI", size, GraphicsUnit.Pixel);
            }

            int ringSize = Math.Max(1, (int)Math.Round(WaitState.SpinnerSize * PixelScale));
            if (_ring != null && _ring.Width == ringSize)
            {
                return;
            }
            if (_ring != null)
            {
                _ring.Dispose();
            }
            _ring = new Bitmap(ringSize, ringSize, PixelFormat.Format32bppArgb);
            var color = ToColor(WaitState.GetTextColor(IsDark));
            for (int y = 0; y < ringSize; y++)
            {
                for (int x = 0; x < ringSize; x++)
                {
                    _ring.SetPixel(x, y, Color.FromArgb((int)(WaitState.GetSpinnerAlpha(x, y, ringSize) * 255), color));
                }
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            if (_font == null)
            {
                return;
            }
            var g = e.Graphics;
            g.TextRenderingHint = TextRenderingHint.AntiAlias;
            g.Clear(IsDark ? Color.FromArgb(0x38, 0x38, 0x38) : Color.FromArgb(0xC8, 0xC8, 0xC8));
            using (var text = new SolidBrush(ToColor(WaitState.GetTextColor(IsDark))))
            {
                if (HasBar)
                {
                    DrawBar(g, text);
                }
                _shownTip = _state[WaitSlot.TipIndex];
                if (_shownTip >= 0 && _shownTip < _tips.Length)
                {
                    var rect = GetLocalRect(WaitSlot.Tip);
                    DrawText(g, _tips[_shownTip], text, rect, StringAlignment.Near);
                }
                DrawButton(g, WaitSlot.Prev, "Prev");
                DrawButton(g, WaitSlot.Next, "Next");
            }
        }

        private void DrawBar(Graphics g, Brush text)
        {
            var bar = GetLocalRect(WaitSlot.Bar);
            long step = _state[WaitSlot.Step];
            long stepCount = Math.Max(1, _state[WaitSlot.StepCount]);
            var fill = bar;
            fill.Width = (int)Math.Round(bar.Width * (step - 1f) / stepCount);
            using (var brush = new SolidBrush(ToColor(WaitState.GetBarBack(IsDark))))
            {
                g.FillRectangle(brush, bar);
                brush.Color = ToColor(WaitState.GetBarFill(IsDark));
                g.FillRectangle(brush, fill);
            }
            DrawText(g, WaitState.GetBarText(step, stepCount, _state[WaitSlot.StartTicks]), text, bar, StringAlignment.Center);

            float half = _ring.Width * 0.5f;
            g.InterpolationMode = InterpolationMode.HighQualityBilinear;
            g.TranslateTransform(bar.X + WaitState.SpinnerMargin * PixelScale + half, bar.Y + bar.Height * 0.5f);
            g.RotateTransform(WaitState.GetSpinAngle());
            g.DrawImage(_ring, -half, -half, _ring.Width, _ring.Height);
            g.ResetTransform();
        }

        private void DrawButton(Graphics g, WaitSlot slot, string label)
        {
            bool isDark = IsDark;
            bool isHovered = _hovered == slot;
            bool isPressed = isHovered && _pressed == slot;
            int back = isDark ? 0x585858 : 0xE4E4E4;
            if (isPressed)
            {
                back = isDark ? 0x46607C : 0x96C3FB;
            }
            else if (isHovered)
            {
                back = isDark ? 0x676767 : 0xECECEC;
            }

            var rect = GetLocalRect(slot);
            int radius = Math.Max(2, (int)Math.Round(6 * PixelScale));
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (var path = new GraphicsPath())
            using (var border = new Pen(ToColor(isDark ? 0x2A2A2A : 0xA8A8A8)))
            using (var brush = new SolidBrush(ToColor(back)))
            {
                int right = rect.Right - 1 - radius;
                int bottom = rect.Bottom - 1 - radius;
                path.AddArc(rect.X, rect.Y, radius, radius, 180, 90);
                path.AddArc(right, rect.Y, radius, radius, 270, 90);
                path.AddArc(right, bottom, radius, radius, 0, 90);
                path.AddArc(rect.X, bottom, radius, radius, 90, 90);
                path.CloseFigure();
                g.FillPath(brush, path);
                g.DrawPath(border, path);
                g.SmoothingMode = SmoothingMode.None;
                brush.Color = ToColor(isDark ? 0xE9E9E9 : 0x090909);
                DrawText(g, label, brush, rect, StringAlignment.Center);
            }
        }

        private void DrawText(Graphics g, string value, Brush brush, Rectangle rect, StringAlignment alignment)
        {
            using (var format = new StringFormat(StringFormat.GenericTypographic))
            {
                format.Alignment = alignment;
                format.LineAlignment = StringAlignment.Center;
                format.Trimming = StringTrimming.EllipsisCharacter;
                format.FormatFlags &= ~StringFormatFlags.NoClip;
                int padding = (int)Math.Round(2 * PixelScale);
                rect.Inflate(-padding, 0);
                g.DrawString(value, _font, brush, rect, format);
            }
        }

        private static Color ToColor(int rgb)
        {
            return Color.FromArgb(255, Color.FromArgb(rgb));
        }

        private WaitSlot FindButton(Point point)
        {
            if (GetLocalRect(WaitSlot.Prev).Contains(point))
            {
                return WaitSlot.Prev;
            }
            return GetLocalRect(WaitSlot.Next).Contains(point) ? WaitSlot.Next : WaitSlot.Layout;
        }

        private void SetHovered(WaitSlot slot)
        {
            if (_hovered != slot)
            {
                _hovered = slot;
                Invalidate();
            }
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            SetHovered(FindButton(e.Location));
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            SetHovered(WaitSlot.Layout);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left)
            {
                _hovered = _pressed = FindButton(e.Location);
                Invalidate();
            }
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Left)
            {
                return;
            }
            var pressed = _pressed;
            _pressed = WaitSlot.Layout;
            if (pressed != WaitSlot.Layout && pressed == FindButton(e.Location) && _tips.Length > 0)
            {
                int offset = pressed == WaitSlot.Next ? 1 : -1;
                _state[WaitSlot.TipIndex] = (_state[WaitSlot.TipIndex] + offset + _tips.Length) % _tips.Length;
            }
            Invalidate();
        }

        private static class Native
        {
            internal static readonly IntPtr PerMonitorAwareV2 = (IntPtr)(-4);
            internal const int WS_EX_TOPMOST = 0x8;
            internal const int WS_EX_TOOLWINDOW = 0x80;
            internal const int WS_EX_NOACTIVATE = 0x8000000;
            internal const int WM_MOUSEACTIVATE = 0x21;
            internal const int MA_NOACTIVATE = 3;
            internal const int GWL_EXSTYLE = -20;
            internal const uint GA_ROOT = 2;
            internal const uint GW_HWNDNEXT = 2;
            internal const uint GW_HWNDPREV = 3;
            internal const int DWMWA_CLOAKED = 14;
            internal const uint SWP_NOACTIVATE = 0x10;
            internal const uint SWP_SHOWWINDOW = 0x40;
            internal const uint SWP_NOOWNERZORDER = 0x200;
            internal const int SW_HIDE = 0;

            [DllImport("user32.dll")]
            internal static extern bool SetProcessDpiAwarenessContext(IntPtr context);

            [DllImport("user32.dll")]
            internal static extern IntPtr GetAncestor(IntPtr window, uint flags);

            [DllImport("user32.dll")]
            internal static extern IntPtr GetWindow(IntPtr window, uint command);

            [DllImport("user32.dll")]
            internal static extern uint GetWindowThreadProcessId(IntPtr window, out uint processId);

            [DllImport("user32.dll")]
            internal static extern bool IsWindowVisible(IntPtr window);

            [DllImport("user32.dll")]
            internal static extern bool IsIconic(IntPtr window);

            [DllImport("user32.dll")]
            internal static extern bool ClientToScreen(IntPtr window, ref Point point);

            [DllImport("user32.dll")]
            internal static extern int GetWindowLong(IntPtr window, int index);

            [DllImport("user32.dll")]
            internal static extern bool SetWindowPos(IntPtr window, IntPtr insertAfter, int x, int y, int width, int height, uint flags);

            [DllImport("user32.dll")]
            internal static extern bool ShowWindow(IntPtr window, int command);

            //문서에 없지만 Windows Vista부터 user32가 export함
            [DllImport("user32.dll")]
            internal static extern IntPtr GhostWindowFromHungWindow(IntPtr window);

            [DllImport("dwmapi.dll")]
            internal static extern int DwmGetWindowAttribute(IntPtr window, int attribute, out int value, int size);
        }
    }
}
