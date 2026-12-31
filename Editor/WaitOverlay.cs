using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using UnityEditor;
using UnityEngine;
using PackageInfo = UnityEditor.PackageManager.PackageInfo;

namespace CWJ.UnityDevToolSetup
{
    /// <summary>
    /// 자동 설치 중 Editor가 멈춰도 게이지와 한 줄 상식을 쓸 수 있게 WaitOverlay.exe에 상태를 넘김
    /// Windows가 아니거나 실행하지 못하면 Installer 창의 표시만 사용
    /// </summary>
    internal static class WaitOverlay
    {
        //PackageCache의 exe를 바로 실행하면 설치 중 폴더 교체가 막히므로 복사해 실행
        private const string Folder = "Library/UnityDevToolSetup";
        private const string ExeName = "WaitOverlay.exe";
        private const string StartedKey = "CWJ.UnityDevToolSetup.WaitOverlay.Started";
        private const string FailedKey = "CWJ.UnityDevToolSetup.WaitOverlay.Failed";

        private static readonly int UnityId = Process.GetCurrentProcess().Id;
        //Unity는 창마다 활성 탭의 타입 이름을 제목으로 쓰는 자식 창을 만듦
        private const string ContainerClass = "UnityContainerWndClass";
        private const string ViewClass = "UnityGUIViewWndClass";
        private static readonly string ViewTitle = typeof(SetupWindow).FullName;
        private static IntPtr _container;

        private static WaitState _state;
        private static string[] _sentTips;
        private static long _sentTipIndex;

        /// <summary>
        /// Editor가 멈추지 않았음을 알리고 상식 번호를 맞춤, update마다 호출할 것
        /// </summary>
        /// <returns>멈춘 동안 넘긴 상식을 이어받아 창을 다시 그려야 하면 true</returns>
        internal static bool Tick()
        {
            bool isRunning = AutoSetup.IsRunning;
            if (Application.platform != RuntimePlatform.WindowsEditor || SessionState.GetBool(FailedKey, false) ||
                _state == null && !isRunning && !SessionState.GetBool(StartedKey, false))
            {
                return false;
            }
            try
            {
                if (_state == null)
                {
                    Open();
                }
                bool isTipChanged = SyncTip();
                _state[WaitSlot.IsRunning] = isRunning ? 1 : 0;
                _state[WaitSlot.HeartbeatTicks] = DateTime.UtcNow.Ticks;
                if (_state[WaitSlot.OverlayId] == 0)
                {
                    if (!isRunning)
                    {
                        SessionState.EraseBool(StartedKey);
                        Close();
                    }
                    else if (_state[WaitSlot.IsShown] != 0)
                    {
                        StartProcess();
                    }
                }
                return isTipChanged;
            }
            catch (Exception ex)
            {
                Fail(ex.GetBaseException().Message);
                return false;
            }
        }

        /// <summary>
        /// 겹칠 자리를 알림, Repaint 이벤트에서만 호출할 것
        /// </summary>
        /// <param name="window">Installer 창</param>
        /// <param name="bar">게이지 영역, 표시하지 않으면 빈 Rect</param>
        /// <param name="tip">상식 문장 영역</param>
        /// <param name="prev">Prev 버튼 영역</param>
        /// <param name="next">Next 버튼 영역</param>
        internal static void SetArea(EditorWindow window, Rect bar, Rect tip, Rect prev, Rect next)
        {
            if (_state == null)
            {
                return;
            }
            //탭 전환이나 도킹 직후에는 잠깐 없을 수 있어 다음 Repaint에서 다시 찾음
            var view = FindView();
            if (view == IntPtr.Zero)
            {
                Hide();
                return;
            }

            //모니터마다 배율이 다르면 화면 좌표를 pixel로 바꿀 수 없어 자식 창 기준으로 넘김
            var offset = window.rootVisualElement.worldBound.position;
            _state[WaitSlot.ViewHandle] = view.ToInt64();
            _state[WaitSlot.IsDark] = EditorGUIUtility.isProSkin ? 1 : 0;
            _state[WaitSlot.ScalePermille] = Mathf.RoundToInt(EditorGUIUtility.pixelsPerPoint * 1000);
            _state[WaitSlot.StartTicks] = AutoSetup.StartTicks;
            _state[WaitSlot.Step] = AutoSetup.DisplayStep;
            _state[WaitSlot.StepCount] = AutoSetup.StepCount;
            SetRect(WaitSlot.Bar, bar, offset);
            SetRect(WaitSlot.Tip, tip, offset);
            SetRect(WaitSlot.Prev, prev, offset);
            SetRect(WaitSlot.Next, next, offset);
            _state[WaitSlot.IsShown] = 1;
        }

        /// <summary>
        /// Installer 창이 닫히거나 다른 탭 뒤로 숨으면 호출
        /// </summary>
        internal static void Hide()
        {
            if (_state != null)
            {
                _state[WaitSlot.IsShown] = 0;
            }
        }

        /// <summary>
        /// 상태 파일만 닫음, WaitOverlay.exe는 domain reload 중에도 계속 표시
        /// </summary>
        internal static void Close()
        {
            _state?.Dispose();
            _state = null;
            _sentTips = null;
        }

        private static void Open()
        {
            Directory.CreateDirectory(Folder);
            _state = new WaitState(Folder);
            _sentTipIndex = WaitTips.Index;
            if (!_state.IsOwnedBy(UnityId))
            {
                _state.Reset(UnityId);
                _state[WaitSlot.TipIndex] = _sentTipIndex;
            }
            else if (!IsAlive((int)_state[WaitSlot.OverlayId]))
            {
                _state[WaitSlot.OverlayId] = 0;
            }
        }

        private static bool IsAlive(int processId)
        {
            try
            {
                using var process = Process.GetProcessById(processId);
                return !process.HasExited;
            }
            catch (ArgumentException)
            {
                return false;
            }
        }

        private static bool SyncTip()
        {
            if (_sentTips != WaitTips.Tips)
            {
                _sentTips = WaitTips.Tips;
                File.WriteAllText(Folder + "/" + WaitState.TipsFileName, string.Join("\n", _sentTips));
                _state[WaitSlot.TipsVersion]++;
            }
            if (WaitTips.Index != _sentTipIndex)
            {
                _state[WaitSlot.TipIndex] = _sentTipIndex = WaitTips.Index;
                return false;
            }
            if (_state[WaitSlot.TipIndex] == _sentTipIndex)
            {
                return false;
            }
            WaitTips.Index = (int)_state[WaitSlot.TipIndex];
            _sentTipIndex = WaitTips.Index;
            return true;
        }

        /// <summary>
        /// Installer 창이 그려지는 자식 창을 찾음, 마지막으로 찾은 최상위 창부터 확인
        /// </summary>
        /// <returns>보이는 창이 없으면 IntPtr.Zero</returns>
        private static IntPtr FindView()
        {
            var view = FindViewIn(_container);
            if (view != IntPtr.Zero)
            {
                return view;
            }
            _container = IntPtr.Zero;
            while ((_container = FindWindowEx(IntPtr.Zero, _container, ContainerClass, null)) != IntPtr.Zero)
            {
                GetWindowThreadProcessId(_container, out uint processId);
                view = processId == UnityId ? FindViewIn(_container) : IntPtr.Zero;
                if (view != IntPtr.Zero)
                {
                    return view;
                }
            }
            return IntPtr.Zero;
        }

        private static IntPtr FindViewIn(IntPtr container)
        {
            //부모가 0이면 바탕 화면의 창을 찾게 됨
            var view = container == IntPtr.Zero ? IntPtr.Zero : FindWindowEx(container, IntPtr.Zero, ViewClass, ViewTitle);
            return IsWindowVisible(view) ? view : IntPtr.Zero;
        }

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr FindWindowEx(IntPtr parent, IntPtr childAfter, string className, string title);

        [DllImport("user32.dll")]
        private static extern uint GetWindowThreadProcessId(IntPtr window, out uint processId);

        [DllImport("user32.dll")]
        private static extern bool IsWindowVisible(IntPtr window);

        private static void StartProcess()
        {
            var package = PackageInfo.FindForAssembly(typeof(WaitOverlay).Assembly);
            if (package == null)
            {
                throw new FileNotFoundException("Installer 패키지의 경로를 찾지 못했습니다.");
            }
            byte[] exe = File.ReadAllBytes(Path.Combine(package.resolvedPath, "WaitOverlay~", ExeName));
            string directory = Path.GetFullPath(Folder);
            string path = Path.Combine(directory, ExeName);
            if (!File.Exists(path) || !File.ReadAllBytes(path).SequenceEqual(exe))
            {
                File.WriteAllBytes(path, exe);
            }
            //Unity가 연 파일 handle을 물려받지 않게 shell로 실행
            using var process = Process.Start(new ProcessStartInfo(path, "\"" + directory + "\"") { UseShellExecute = true });
            if (process == null)
            {
                throw new InvalidOperationException(ExeName + "가 시작되지 않았습니다.");
            }
            _state[WaitSlot.OverlayId] = process.Id;
            SessionState.SetBool(StartedKey, true);
        }

        private static void SetRect(WaitSlot slot, Rect rect, Vector2 offset)
        {
            float scale = EditorGUIUtility.pixelsPerPoint;
            int x = Mathf.RoundToInt((rect.x + offset.x) * scale);
            int y = Mathf.RoundToInt((rect.y + offset.y) * scale);
            _state[slot] = x;
            _state[slot + 1] = y;
            _state[slot + 2] = rect.width <= 0 ? 0 : Mathf.RoundToInt((rect.xMax + offset.x) * scale) - x;
            _state[slot + 3] = rect.height <= 0 ? 0 : Mathf.RoundToInt((rect.yMax + offset.y) * scale) - y;
        }

        private static void Fail(string reason)
        {
            SessionState.SetBool(FailedKey, true);
            Hide();
            Close();
            SetupLog.Add("Editor가 멈춘 동안에는 진행 표시와 한 줄 상식도 멈춥니다. " + reason);
        }
    }
}
