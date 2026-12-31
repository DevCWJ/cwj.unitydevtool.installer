using System;
using System.IO;
using System.IO.MemoryMappedFiles;

namespace CWJ.UnityDevToolSetup
{
    /// <summary>
    /// WaitState 파일의 칸, 순서를 바꾸면 WaitState.LayoutVersion도 올릴 것
    /// 영역은 X, Y, Width, Height 네 칸을 쓰며 Installer 창이 그려지는 HWND 기준 pixel
    /// Log로 시작하는 길이도 pixel, IsLogScrolled는 exe가 켜고 창이 스크롤 위치를 이어받으면 끔
    /// </summary>
    internal enum WaitSlot
    {
        Layout,
        UnityId,
        OverlayId,
        HeartbeatTicks,
        ViewHandle,
        IsShown,
        IsRunning,
        IsDark,
        ScalePermille,
        StartTicks,
        Step,
        StepCount,
        TipIndex,
        TipsVersion,
        LogVersion,
        LogHeight,
        LogScroll,
        LogScrollbarWidth,
        IsLogScrolled,
        IsLogAtBottom,
        Bar,
        Tip = Bar + 4,
        Prev = Tip + 4,
        Next = Prev + 4,
        Log = Next + 4,
        Stop = Log + 4,
        Content = Stop + 4,
        End = Content + 4,
    }

    /// <summary>
    /// Installer 창과 WaitOverlay.exe가 memory-mapped file로 함께 쓰는 상태
    /// 두 화면이 같아 보이도록 색, 회전 각도, 문구도 여기서 정함
    /// exe도 이 파일을 포함해 빌드하므로 C# 5 문법과 .NET 기본 타입만 사용할 것
    /// </summary>
    internal sealed class WaitState : IDisposable
    {
        internal const string FileName = "wait.state";
        internal const string TipsFileName = "tips.txt";
        //창에서 줄바꿈된 모양 그대로 한 행씩
        internal const string LogFileName = "log.txt";
        internal const int SpinnerSize = 14;
        internal const int SpinnerMargin = 6;
        internal const float SpinSeconds = 1f;
        private const long LayoutVersion = 2;
        private const int SlotSize = sizeof(long);

        private readonly MemoryMappedFile _file;
        private readonly MemoryMappedViewAccessor _view;

        internal WaitState(string directory)
        {
            int size = (int)WaitSlot.End * SlotSize;
            var stream = new FileStream(Path.Combine(directory, FileName), FileMode.OpenOrCreate,
                FileAccess.ReadWrite, FileShare.ReadWrite);
            //Unity의 Mono는 capacity보다 짧은 파일을 늘리지 않고 예외를 던짐
            if (stream.Length < size)
            {
                stream.SetLength(size);
            }
            _file = MemoryMappedFile.CreateFromFile(stream, null, size, MemoryMappedFileAccess.ReadWrite,
                HandleInheritability.None, false);
            _view = _file.CreateViewAccessor(0, size);
        }

        internal long this[WaitSlot slot]
        {
            get { return _view.ReadInt64((int)slot * SlotSize); }
            set { _view.Write((int)slot * SlotSize, value); }
        }

        /// <summary>
        /// 이 Unity 프로세스가 지금 버전으로 만든 상태인지 여부
        /// </summary>
        /// <param name="unityId">Unity 프로세스 id</param>
        /// <returns>false면 Reset한 뒤 써야 함</returns>
        internal bool IsOwnedBy(int unityId)
        {
            return this[WaitSlot.Layout] == LayoutVersion && this[WaitSlot.UnityId] == unityId;
        }

        internal void Reset(int unityId)
        {
            for (var slot = WaitSlot.Layout; slot < WaitSlot.End; slot++)
            {
                this[slot] = 0;
            }
            this[WaitSlot.UnityId] = unityId;
            this[WaitSlot.Layout] = LayoutVersion;
        }

        public void Dispose()
        {
            _view.Dispose();
            _file.Dispose();
        }

        /// <summary>
        /// 시각만으로 정해 두 프로세스의 회전 위치를 맞춤
        /// </summary>
        /// <returns>시계 방향 각도, 0 이상 360 미만</returns>
        internal static float GetSpinAngle()
        {
            long period = (long)(SpinSeconds * TimeSpan.TicksPerSecond);
            return DateTime.UtcNow.Ticks % period * 360f / period;
        }

        /// <summary>
        /// 끝으로 갈수록 옅어지는 원형 띠의 불투명도
        /// </summary>
        /// <param name="x">왼쪽부터 센 pixel</param>
        /// <param name="y">위부터 센 pixel</param>
        /// <param name="size">한 변의 pixel 수</param>
        /// <returns>0에서 1</returns>
        internal static float GetSpinnerAlpha(int x, int y, int size)
        {
            float radius = size * 0.5f;
            float dx = x + 0.5f - radius;
            float dy = y + 0.5f - radius;
            float distance = (float)Math.Sqrt(dx * dx + dy * dy);
            float thickness = radius * 0.26f;
            float edge = thickness * 0.5f + 0.5f - Math.Abs(distance - (radius - thickness * 0.5f - 1f));
            double turn = Math.Atan2(dy, dx) / (Math.PI * 2);
            float fade = (float)(turn < 0 ? turn + 1 : turn);
            return Math.Max(0f, Math.Min(1f, edge)) * (0.12f + 0.88f * fade);
        }

        internal static string GetBarText(long step, long stepCount, long startTicks)
        {
            return step + "/" + stepCount + " 단계, " + FormatElapsed(startTicks);
        }

        internal static string FormatElapsed(long startTicks)
        {
            int seconds = (int)new TimeSpan(DateTime.UtcNow.Ticks - startTicks).TotalSeconds;
            return seconds < 60 ? seconds + "초" : seconds / 60 + "분 " + seconds % 60 + "초";
        }

        //0xRRGGBB
        internal static int GetBarBack(bool isDark)
        {
            return isDark ? 0x303030 : 0xB4B4B4;
        }

        internal static int GetBarFill(bool isDark)
        {
            return isDark ? 0x20467C : 0x7FAEE6;
        }

        internal static int GetTextColor(bool isDark)
        {
            return isDark ? 0xD2D2D2 : 0x090909;
        }

        //EditorStyles.helpBox와 스크롤바의 색
        internal static int GetLogBack(bool isDark)
        {
            return isDark ? 0x404040 : 0xCFCFCF;
        }

        internal static int GetLogBorder(bool isDark)
        {
            return isDark ? 0x232323 : 0xA9A9A9;
        }

        internal static int GetScrollThumb(bool isDark, bool isHovered)
        {
            if (isHovered)
            {
                return isDark ? 0x686868 : 0x8E8E8E;
            }
            return isDark ? 0x5F5F5F : 0x9A9A9A;
        }
    }
}
