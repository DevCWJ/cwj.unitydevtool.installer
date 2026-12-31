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
    /// 눌러도 Unity의 포커스를 가져오지 않는 테두리 없는 창
    /// </summary>
    internal class PassiveForm : Form
    {
        protected PassiveForm()
        {
            FormBorderStyle = FormBorderStyle.None;
            AutoScaleMode = AutoScaleMode.None;
            ShowInTaskbar = false;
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
    }

    /// <summary>
    /// 멈춘 창 위의 대기 커서를 막는 보이지 않는 창
    /// 커서는 마우스 아래 창의 프로세스가 정하므로 Stop 버튼 자리만 뚫어 둠
    /// </summary>
    internal sealed class CursorShield : PassiveForm
    {
        private Rectangle _hole = new Rectangle(-1, -1, 0, 0);
        private Size _size;

        internal CursorShield()
        {
            //완전히 투명하면 마우스가 통과하므로 불투명도를 1/255로 둠
            Opacity = 0.005;
        }

        /// <summary>
        /// 마우스를 통과시킬 자리를 정함
        /// </summary>
        /// <param name="size">창 크기</param>
        /// <param name="hole">창 왼쪽 위 기준 영역</param>
        internal void SetHole(Size size, Rectangle hole)
        {
            if (_size == size && _hole == hole)
            {
                return;
            }
            _size = size;
            _hole = hole;
            var region = new Region(new Rectangle(Point.Empty, size));
            region.Exclude(hole);
            var old = Region;
            Region = region;
            if (old != null)
            {
                old.Dispose();
            }
        }
    }

    /// <summary>
    /// Unity main thread가 멈춘 동안 Installer 창의 한 줄 상식, 게이지, 로그 자리에 겹쳐 보이는 창
    /// 멈췄는지는 WaitState의 heartbeat로 판단
    /// </summary>
    internal sealed class WaitOverlay : PassiveForm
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
        //Unity ScrollView가 휠 한 칸에 움직이는 거리
        private const int WheelStep = 60;
        private const int WheelDelta = 120;
        private const int ThumbWidth = 7;
        private const int MinThumbHeight = 14;

        private readonly WaitState _state;
        private readonly Process _unity;
        private readonly string _directory;
        private readonly System.Windows.Forms.Timer _timer = new System.Windows.Forms.Timer();
        private readonly Stopwatch _clock = Stopwatch.StartNew();
        private Bitmap _ring;
        private Font _font;
        private string[] _tips = new string[0];
        private long _tipsVersion = -1;
        private string[] _logRows = new string[0];
        private long _logVersion = -1;
        private long _shownTip, _shownLogScroll;
        private int _thumbGrab;
        private readonly CursorShield _shield = new CursorShield();
        private bool _isShown;
        private double _shownAt, _stalledAt, _activeAt, _movedAt;
        private Rectangle _screenArea;
        private WaitSlot _hovered, _pressed;

        private bool IsDark { get { return _state[WaitSlot.IsDark] != 0; } }
        private bool HasBar { get { return _state[WaitSlot.Bar + 2] > 0; } }
        private bool HasLog { get { return _state[WaitSlot.Log + 2] > 0; } }
        private long MaxLogScroll { get { return Math.Max(0, _state[WaitSlot.LogHeight] - _state[WaitSlot.Log + 3]); } }
        private long LogScroll { get { return Math.Min(MaxLogScroll, _state[WaitSlot.LogScroll]); } }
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
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint |
                ControlStyles.Opaque, true);
            _timer.Interval = HiddenIntervalMs;
            _timer.Tick += OnTick;
            _timer.Start();
        }

        protected override void Dispose(bool isDisposing)
        {
            if (isDisposing)
            {
                _timer.Dispose();
                _shield.Dispose();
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
                bool isTipsRead = ReadLines(WaitState.TipsFileName, WaitSlot.TipsVersion, ref _tipsVersion, ref _tips);
                bool isLogRead = ReadLines(WaitState.LogFileName, WaitSlot.LogVersion, ref _logVersion, ref _logRows);
                if (isTipsRead || isLogRead)
                {
                    Invalidate();
                }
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
            area = ToScreen(view, GetWindowArea());
            return area.Width > 0 && area.Height > 0;
        }

        private static Rectangle ToScreen(IntPtr view, Rectangle rect)
        {
            var origin = new Point();
            Native.ClientToScreen(view, ref origin);
            rect.Offset(origin);
            return rect;
        }

        private Rectangle GetRect(WaitSlot slot)
        {
            return new Rectangle((int)_state[slot], (int)_state[slot + 1], (int)_state[slot + 2], (int)_state[slot + 3]);
        }

        private Rectangle GetWindowArea()
        {
            var area = Rectangle.Union(GetRect(WaitSlot.Tip), GetRect(WaitSlot.Next));
            if (HasBar)
            {
                area = Rectangle.Union(area, GetRect(WaitSlot.Bar));
            }
            return HasLog ? Rectangle.Union(area, GetRect(WaitSlot.Log)) : area;
        }

        private Rectangle GetLocalRect(WaitSlot slot)
        {
            var rect = GetRect(slot);
            var area = GetWindowArea();
            rect.Offset(-area.X, -area.Y);
            return rect;
        }

        /// <summary>
        /// Unity가 새로 쓴 파일이면 다시 읽음
        /// </summary>
        /// <param name="fileName">상태 폴더 안의 파일 이름</param>
        /// <param name="slot">파일을 쓸 때마다 증가하는 칸</param>
        /// <param name="readVersion">마지막으로 읽은 버전</param>
        /// <param name="lines">읽은 내용</param>
        /// <returns>새로 읽었으면 true</returns>
        private bool ReadLines(string fileName, WaitSlot slot, ref long readVersion, ref string[] lines)
        {
            long version = _state[slot];
            //아직 쓴 적이 없으면 이전 실행의 파일이 남아 있을 수 있음
            if (version == readVersion || version == 0)
            {
                return false;
            }
            try
            {
                using (var stream = new FileStream(Path.Combine(_directory, fileName), FileMode.Open,
                    FileAccess.Read, FileShare.ReadWrite))
                using (var reader = new StreamReader(stream))
                {
                    lines = reader.ReadToEnd().Split('\n');
                }
                readVersion = version;
                return true;
            }
            catch (IOException)
            {
                //Unity가 쓰는 중이면 다음 tick에 다시 읽음
                return false;
            }
        }

        private void ShowAbove(IntPtr root, Rectangle area, double now)
        {
            //응답 없는 창은 Windows가 같은 자리에 만든 대체 창으로 가려짐
            var ghost = Native.GhostWindowFromHungWindow(root);
            var target = ghost == IntPtr.Zero ? root : ghost;
            var content = GetRect(WaitSlot.Content);
            if (content.Width > 0)
            {
                var stop = GetRect(WaitSlot.Stop);
                stop.Offset(-content.X, -content.Y);
                _shield.SetHole(content.Size, stop);
                Native.PlaceAbove(_shield, target, ToScreen((IntPtr)_state[WaitSlot.ViewHandle], content));
                target = _shield.Handle;
            }
            else
            {
                Native.ShowWindow(_shield.Handle, Native.SW_HIDE);
            }
            Native.PlaceAbove(this, target, area);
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
            if (_shownTip != _state[WaitSlot.TipIndex] || _shownLogScroll != LogScroll)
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
            Native.ShowWindow(_shield.Handle, Native.SW_HIDE);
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
                if (HasLog && e.ClipRectangle.IntersectsWith(GetLocalRect(WaitSlot.Log)))
                {
                    DrawLog(g, text);
                }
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

        private void DrawLog(Graphics g, Brush text)
        {
            var view = GetLocalRect(WaitSlot.Log);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (var path = CreateRoundRect(view, Math.Max(2, (int)Math.Round(6 * PixelScale))))
            using (var border = new Pen(ToColor(WaitState.GetLogBorder(IsDark))))
            using (var brush = new SolidBrush(ToColor(WaitState.GetLogBack(IsDark))))
            {
                g.FillPath(brush, path);
                g.DrawPath(border, path);
            }

            _shownLogScroll = LogScroll;
            //EditorStyles.label의 padding
            float paddingX = 2 * PixelScale;
            float paddingY = PixelScale;
            float rowHeight = (_state[WaitSlot.LogHeight] - paddingY * 2) / _logRows.Length;
            float width = view.Width - paddingX * 2 - _state[WaitSlot.LogScrollbarWidth];
            g.SetClip(view, CombineMode.Intersect);
            using (var format = new StringFormat(StringFormat.GenericTypographic))
            {
                format.LineAlignment = StringAlignment.Center;
                //LineLimit이 있으면 글꼴 높이보다 낮은 행이 그려지지 않음
                format.FormatFlags = StringFormatFlags.NoWrap | StringFormatFlags.NoClip;
                for (int i = 0; i < _logRows.Length; i++)
                {
                    float y = view.Y + paddingY + rowHeight * i - _shownLogScroll;
                    if (y + rowHeight > view.Y && y < view.Bottom)
                    {
                        DrawLogRow(g, _logRows[i], text, new RectangleF(view.X + paddingX, y, width, rowHeight), format);
                    }
                }
            }
            g.ResetClip();

            var thumb = GetLogThumb();
            if (thumb.Height > 0)
            {
                using (var path = CreateRoundRect(thumb, thumb.Width - 1))
                using (var brush = new SolidBrush(ToColor(WaitState.GetScrollThumb(IsDark, _hovered == WaitSlot.Log))))
                {
                    g.FillPath(brush, path);
                }
            }
            g.SmoothingMode = SmoothingMode.None;
        }

        /// <summary>
        /// 글꼴이 달라 폭을 넘는 행은 다시 줄바꿈하지 않고 가로로 줄여 창과 행 수를 맞춤
        /// </summary>
        /// <param name="g">그릴 대상</param>
        /// <param name="row">한 행의 글자</param>
        /// <param name="brush">글자색</param>
        /// <param name="rect">행의 자리</param>
        /// <param name="format">줄바꿈하지 않는 형식</param>
        private void DrawLogRow(Graphics g, string row, Brush brush, RectangleF rect, StringFormat format)
        {
            float width = g.MeasureString(row, _font, PointF.Empty, format).Width;
            float scale = Math.Min(1f, rect.Width / Math.Max(1f, width));
            var saved = g.Transform;
            g.TranslateTransform(rect.X, rect.Y);
            g.ScaleTransform(scale, 1f);
            g.DrawString(row, _font, brush, new RectangleF(0, 0, rect.Width / scale, rect.Height), format);
            g.Transform = saved;
            saved.Dispose();
        }

        private Rectangle GetLogScrollbar()
        {
            var view = GetLocalRect(WaitSlot.Log);
            int width = (int)_state[WaitSlot.LogScrollbarWidth];
            return HasLog && MaxLogScroll > 0 ? new Rectangle(view.Right - width, view.Y, width, view.Height) : Rectangle.Empty;
        }

        /// <summary>
        /// 로그 스크롤바의 손잡이 자리
        /// </summary>
        /// <returns>스크롤할 것이 없으면 빈 영역</returns>
        private Rectangle GetLogThumb()
        {
            var bar = GetLogScrollbar();
            if (bar.IsEmpty)
            {
                return bar;
            }
            int margin = (int)Math.Round(PixelScale);
            bar.Inflate(0, -margin);
            int width = (int)Math.Round(ThumbWidth * PixelScale);
            int height = Math.Max((int)(MinThumbHeight * PixelScale), (int)(bar.Height * (long)bar.Height / _state[WaitSlot.LogHeight]));
            int y = bar.Y + (int)((bar.Height - height) * LogScroll / MaxLogScroll);
            return new Rectangle(bar.X + (bar.Width - width) / 2, y, width, height);
        }

        private void SetLogScroll(long scroll)
        {
            scroll = Math.Max(0, Math.Min(MaxLogScroll, scroll));
            if (scroll == _state[WaitSlot.LogScroll])
            {
                return;
            }
            _state[WaitSlot.LogScroll] = scroll;
            _state[WaitSlot.IsLogAtBottom] = scroll == MaxLogScroll ? 1 : 0;
            _state[WaitSlot.IsLogScrolled] = 1;
            Invalidate();
        }

        private static GraphicsPath CreateRoundRect(Rectangle rect, int diameter)
        {
            var path = new GraphicsPath();
            int right = rect.Right - 1 - diameter;
            int bottom = rect.Bottom - 1 - diameter;
            path.AddArc(rect.X, rect.Y, diameter, diameter, 180, 90);
            path.AddArc(right, rect.Y, diameter, diameter, 270, 90);
            path.AddArc(right, bottom, diameter, diameter, 0, 90);
            path.AddArc(rect.X, bottom, diameter, diameter, 90, 90);
            path.CloseFigure();
            return path;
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
            int diameter = Math.Max(2, (int)Math.Round(6 * PixelScale));
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (var path = CreateRoundRect(rect, diameter))
            using (var border = new Pen(ToColor(isDark ? 0x2A2A2A : 0xA8A8A8)))
            using (var brush = new SolidBrush(ToColor(back)))
            {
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

        /// <summary>
        /// 마우스가 가리키는 버튼, 로그 스크롤바의 손잡이는 WaitSlot.Log
        /// </summary>
        /// <param name="point">이 창 기준 좌표</param>
        /// <returns>없으면 WaitSlot.Layout</returns>
        private WaitSlot FindButton(Point point)
        {
            if (GetLogThumb().Contains(point))
            {
                return WaitSlot.Log;
            }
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
            if (_pressed != WaitSlot.Log)
            {
                SetHovered(FindButton(e.Location));
                return;
            }
            var bar = GetLogScrollbar();
            int margin = (int)Math.Round(PixelScale);
            int range = bar.Height - margin * 2 - GetLogThumb().Height;
            if (range > 0)
            {
                SetLogScroll((e.Y - _thumbGrab - bar.Y - margin) * MaxLogScroll / range);
            }
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            if (HasLog && GetLocalRect(WaitSlot.Log).Contains(e.Location))
            {
                SetLogScroll(LogScroll - (long)Math.Round(e.Delta * WheelStep * PixelScale / WheelDelta));
            }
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
                var thumb = GetLogThumb();
                _thumbGrab = e.Y - thumb.Y;
                if (_pressed == WaitSlot.Layout && GetLogScrollbar().Contains(e.Location))
                {
                    int page = GetLocalRect(WaitSlot.Log).Height;
                    SetLogScroll(LogScroll + (e.Y < thumb.Y ? -page : page));
                }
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
            bool isTipButton = pressed == WaitSlot.Prev || pressed == WaitSlot.Next;
            if (isTipButton && pressed == FindButton(e.Location) && _tips.Length > 0)
            {
                int offset = pressed == WaitSlot.Next ? 1 : -1;
                _state[WaitSlot.TipIndex] = (_state[WaitSlot.TipIndex] + offset + _tips.Length) % _tips.Length;
            }
            Invalidate();
        }
    }

    internal static class Native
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

        /// <summary>
        /// 다른 프로세스의 창 바로 위에 활성화하지 않고 표시
        /// </summary>
        /// <param name="form">표시할 창</param>
        /// <param name="target">바로 아래에 둘 창</param>
        /// <param name="area">화면 pixel 좌표</param>
        internal static void PlaceAbove(Form form, IntPtr target, Rectangle area)
        {
            var window = form.Handle;
            if (IsWindowVisible(window) && GetWindow(window, GW_HWNDNEXT) == target && form.Bounds == area)
            {
                return;
            }
            var above = GetWindow(target, GW_HWNDPREV);
            if (above == window)
            {
                above = GetWindow(window, GW_HWNDPREV);
            }
            //topmost 창 뒤에 넣으면 이 창도 topmost가 될 수 있음
            bool isTop = above == IntPtr.Zero || (GetWindowLong(above, GWL_EXSTYLE) & WS_EX_TOPMOST) != 0;
            SetWindowPos(window, isTop ? IntPtr.Zero : above, area.X, area.Y, area.Width, area.Height,
                SWP_NOACTIVATE | SWP_SHOWWINDOW | SWP_NOOWNERZORDER);
        }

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
