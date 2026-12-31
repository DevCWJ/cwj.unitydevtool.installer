using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using CWJ.InstallerAppr;
using static CWJ.UnityDevToolSetup.ToolPanel;

namespace CWJ.UnityDevToolSetup
{
    internal sealed class SetupWindow : EditorWindow
    {
        private SetupCatalog _catalog;
        private List<ApiLevelRow> _rows;
        private string _error, _report;
        private List<InputDefineRow> _inputRows;
        private int _handler;
        private Vector2 _scroll;
        //domain reload가 null을 빈 GUIStyle로 되살려 글자가 검게 보이므로 직렬화하지 않음
        [NonSerialized] private GUIStyle _badge, _logStyle, _tipStyle, _barStyle;
        private static readonly GUIContent PrepareButton = new GUIContent("Prepare", "설치 환경을 확인하고 Root에 EditorCache를 준비합니다.");
        private static readonly GUIContent InstallButton = new GUIContent("Install UnityDevTool", "UnityDevTool을 설치합니다.");
        private Guid _checkedGuid;
        private double _nextTick;
        private Vector2 _logScroll;
        private float _logBottom;
        //domain reload로 멈춘 동안 WaitOverlay.exe에서 올려 둔 위치를 유지하도록 직렬화함
        private bool _isLogAtBottom = true;
        [NonSerialized] private int _logVersion;
        private const string LogControl = "CWJ.UnityDevToolSetup.Log";
        [NonSerialized] private int _logFocus;
        [NonSerialized] private int _drawnLogVersion;
        [NonSerialized] private string[] _logRows;
        [NonSerialized] private int _logRowsVersion;
        [NonSerialized] private float _logRowsWidth;
        [NonSerialized] private WaitArea _waitArea;
        //로그 6줄
        private const float MaxLogHeight = 90f;
        private const float BarHeight = 22f;
        private const float TipHeight = 34f;
        private const float TipButtonWidth = 50f;
        private const float ButtonGap = 2f;
        private const double SpinInterval = 1 / 30.0;
        private double _nextSpin;
        [NonSerialized] private bool _isVisible;
        [NonSerialized] private bool _isToolInstalled;
        [NonSerialized] private bool _isInitialized;
        [NonSerialized] private bool _rechecking;
        [NonSerialized] private bool _hasCheckedGuid;
        [NonSerialized] private bool _hasCache;
        [NonSerialized] private string _activationCode = "";
        private string _approvalStatus;
        private bool _lastApproved;

        [MenuItem("CWJ/Package/UnityDevTool Installer", priority = 51)]
        internal static void Open()
        {
            bool exists = HasOpenInstances<SetupWindow>();
            var window = GetWindow<SetupWindow>("UnityDevTool Installer");
            if (exists || window.docked)
                return;

            var bounds = EditorGUIUtility.GetMainWindowPosition();
            var size = Vector2.Min(new Vector2(580, 880), bounds.size);
            window.position = new Rect(bounds.center - size * 0.5f, size);
        }

        private static Color StatusColor(bool passed)
        {
            if (EditorGUIUtility.isProSkin)
                return passed ? new Color(0.40f, 0.86f, 0.56f) : new Color(1f, 0.76f, 0.36f);
            return passed ? new Color(0.06f, 0.46f, 0.21f) : new Color(0.65f, 0.32f, 0.03f);
        }

        private void Section(SetupStep step, bool passed)
        {
            Section(EditorGUILayout.GetControlRect(false, 26), step, passed);
        }

        private void Section(Rect rect, SetupStep step, bool passed)
        {
            var color = StatusColor(passed);
            EditorGUI.DrawRect(rect, new Color(0.5f, 0.5f, 0.5f, 0.13f));
            EditorGUI.DrawRect(new Rect(rect.x, rect.y, 3, rect.height), color);
            rect.xMin += 8;
            rect.xMax -= 8;
            GUI.Label(rect, AutoSetup.GetTitle(step), EditorStyles.boldLabel);
            _badge ??= new GUIStyle(EditorStyles.boldLabel) { alignment = TextAnchor.MiddleRight };
            _badge.normal.textColor = color;
            bool isActive = AutoSetup.IsRunning && AutoSetup.CurrentStep == step;
            GUI.Label(rect, passed ? "PASS" : isActive ? "진행 중" : "확인 필요", _badge);
        }

        /// <summary>
        /// 확인 결과 한 줄을 그림
        /// </summary>
        /// <param name = "passed">확인을 통과했는지 여부</param>
        /// <param name = "text">" / "로 이은 항목과 값</param>
        /// <param name = "note">" : " 뒤에 붙일 상태나 설명, 없으면 null</param>
        private static void CheckRow(bool passed, string text, string note = null)
        {
            using var row = new EditorGUILayout.HorizontalScope();
            DrawCheck(passed);
            GUILayout.Label(note == null ? text : text + " : " + note, EditorStyles.wordWrappedLabel);
        }

        private static void DrawCheck(bool passed)
        {
            GUILayout.Space(6);
            var box = GUILayoutUtility.GetRect(18, EditorGUIUtility.singleLineHeight, GUILayout.Width(18));
            if (Event.current.type == EventType.Repaint)
            {
                EditorStyles.toggle.Draw(box, GUIContent.none, false, false, passed, false);
            }
        }

        private void OnEnable()
        {
            _hasCheckedGuid = _rechecking = _isInitialized = false;
            EditorApplication.update += Tick;
        }

        //domain reload 직후의 OnEnable에서는 PlayerSettings를 읽지 못해 첫 update에서 읽음
        private void Initialize()
        {
            _isInitialized = true;
            _logVersion = SetupLog.Version;
            RefreshRoot();
            PackageInventory.Refresh(RepaintIfOpen);
            Recheck();
            CheckGit();
        }

        private void OnDisable()
        {
            PackageInventory.CancelCallback(FinishRecheck);
            EditorApplication.update -= Tick;
            WaitSpinner.Stop();
            WaitOverlay.Close();
        }

        private void OnBecameInvisible()
        {
            _isVisible = false;
            WaitOverlay.Hide();
        }

        private void Tick()
        {
            if (!_isInitialized)
            {
                Initialize();
                return;
            }
            if (WaitOverlay.Tick())
            {
                Repaint();
            }
            if (WaitOverlay.TryTakeLogScroll(out float logScroll, out bool isLogAtBottom))
            {
                _logScroll.y = logScroll;
                _isLogAtBottom = isLogAtBottom;
                Repaint();
            }
            Spin();
            if (EditorApplication.timeSinceStartup < _nextTick)
                return;

            _nextTick = EditorApplication.timeSinceStartup + 0.25;
            if (_logVersion != SetupLog.Version)
            {
                //창 밖에서 진행된 단계의 결과를 다시 읽음
                _logVersion = SetupLog.Version;
                RefreshRoot();
                Recheck();
            }
            UpdateApproval();
        }

        /// <summary>
        /// 자동 진행 중이고 창이 보일 때만 계속 다시 그림
        /// </summary>
        private void Spin()
        {
            if (!AutoSetup.IsRunning || !_isVisible)
            {
                WaitSpinner.Stop();
                return;
            }
            WaitSpinner.Play();
            if (EditorApplication.timeSinceStartup >= _nextSpin)
            {
                _nextSpin = EditorApplication.timeSinceStartup + SpinInterval;
                Repaint();
            }
        }

        private void BeginRecheck()
        {
            if (HasRoot)
            {
                EditorCacheSetup.Ensure(CacheDirectory);
                _hasCache = EditorCacheSetup.IsReady(CacheDirectory);
            }

            _report = null;
            _activationCode = "";
            _checkedGuid = PlayerSettings.productGUID;
            _hasCheckedGuid = false;
            _rechecking = true;
            CheckGit();
            PackageInventory.Refresh(FinishRecheck);
        }

        private void CheckGit()
        {
            if (_catalog != null && _error == null)
            {
                GitAccess.Check(_catalog.toolSpec, RepaintIfOpen);
            }
        }

        private void FinishRecheck()
        {
            _rechecking = false;
            Recheck();
            if (AutoSetup.IsRunning)
                return;
            if (_error == null && PackageInventory.IsReady && !ProjectPreparation.IsRunning &&
                _inputRows.Any(row => row.IsNeeded) && PackageInventory.Find(PackageInventory.InputSystemId) != null)
            {
                if (!InputDefinePlan.Apply(out _report))
                    return;
                Recheck();
            }
            if (_checkedGuid != PlayerSettings.productGUID || GetToolInstallBlocker() != null)
                return;

            _hasCheckedGuid = true;
            Approval.RequestInstallerApproval();
            UpdateApproval();
        }

        private bool CanInstall => _hasCheckedGuid && _checkedGuid == PlayerSettings.productGUID &&
            Approval.IsConfigured && !Approval.IsChecking && Approval.CanInstall && GetToolInstallBlocker() == null;

        private void UpdateApproval()
        {
            if (!_hasCheckedGuid)
                return;

            if (_checkedGuid != PlayerSettings.productGUID)
            {
                _hasCheckedGuid = false;
                _activationCode = "";
                Repaint();
                return;
            }

            var status = Approval.Status;
            var canInstall = Approval.CanInstall;
            if (!string.Equals(_approvalStatus, status, StringComparison.Ordinal) || _lastApproved != canInstall)
            {
                _approvalStatus = status;
                _lastApproved = canInstall;
                Repaint();
            }
        }

        private void RepaintIfOpen()
        {
            if (this)
            {
                Repaint();
            }
        }
        private void OnProjectChange()
        {
            if (!_isInitialized)
                return;

            RefreshRoot();
            Recheck();
        }

        private void Recheck()
        {
            _existingCache = RootFolder.FindExistingCache();
            _hasCache = EditorCacheSetup.IsReady(CacheDirectory);
            _catalog = null;
            try
            {
                _catalog = PackageInventory.ReadCatalog();
                _catalog.toolSpec = InstallerSource.ResolveToolSpec(_catalog.toolSpec);
                _catalog.Validate(out _error);
            }
            catch (Exception ex)
            {
                _error = "Installer 설정을 읽지 못했습니다. " + ex.Message;
                Debug.LogException(ex);
            }
            //PackageInventory는 Editor를 켠 직후와 새로고침 중에 비어 있음
            _isToolInstalled = !string.IsNullOrEmpty(_catalog?.toolId) &&
                UnityEditor.PackageManager.PackageInfo.FindForAssetPath("Packages/" + _catalog.toolId) != null;
            _rows = ApiLevelPlan.Read();
            _inputRows = InputDefinePlan.Read(out _handler);
            Repaint();
        }

        /// <summary>
        /// 설정 변경과 설치 버튼을 막아야 하는지 여부
        /// </summary>
        private static bool IsLocked => AutoSetup.IsRunning || PackageQueue.IsBusy || ProjectPreparation.IsRunning ||
            EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling || EditorApplication.isUpdating;

        private bool IsAllDone => _error == null && PackageInventory.IsReady &&
            AutoSetup.FindNextStep(_catalog, _rows, _inputRows, _hasCache) == SetupStep.None;

        private void OnGUI()
        {
            if (!_isInitialized)
                return;

            if (Event.current.type == EventType.Repaint)
            {
                _isVisible = true;
            }
            DrawProgress();
            _scroll = EditorGUILayout.BeginScrollView(_scroll);
            DrawGit();
            GUILayout.Space(6);
            var isPass = ApiLevelPlan.IsPass(_rows);
            Section(SetupStep.ApiLevel, isPass);
            DrawApi(isPass);
            GUILayout.Space(6);
            DrawRoot();
            GUILayout.Space(6);
            DrawRequired(isPass);
            GUILayout.Space(6);
            DrawInput();
            GUILayout.Space(6);
            DrawTmp();
            GUILayout.Space(6);
            DrawTool();
            EditorGUILayout.EndScrollView();
        }

        private void DrawProgress()
        {
            GUILayout.Space(4);
            string guide = GetGuide(out var type);
            EditorGUILayout.HelpBox(guide, type);
            _waitArea = default;
            if (AutoSetup.IsRunning || _isToolInstalled)
            {
                DrawWaitArea(AutoSetup.IsRunning);
            }
            if (AutoSetup.IsWaitingForCode)
            {
                DrawActivationCode();
            }
            DrawLog();
            DrawAutoButton();
            GUILayout.Space(6);
            if (Event.current.type == EventType.Repaint)
            {
                SendWaitArea();
            }
        }

        /// <summary>
        /// 이번에 그린 자리를 WaitOverlay.exe에 알림
        /// </summary>
        private void SendWaitArea()
        {
            if (_waitArea.Tip.height <= 0)
            {
                WaitOverlay.Hide();
                return;
            }
            if (AutoSetup.IsWaitingForCode)
            {
                //게이지와 로그 사이의 코드 입력 칸을 가리지 않음
                _waitArea.Log = Rect.zero;
            }
            else if (AutoSetup.IsRunning)
            {
                _waitArea.Content = new Rect(0, 0, position.width, position.height);
            }
            WaitOverlay.SetArea(this, _waitArea, _logRows);
        }

        /// <summary>
        /// 지금 무엇을 하는 중인지, 사용자가 무엇을 해야 하는지 정함
        /// </summary>
        /// <param name="type">HelpBox에 표시할 아이콘</param>
        /// <returns>안내 문장</returns>
        private string GetGuide(out MessageType type)
        {
            type = MessageType.Error;
            if (_error != null)
                return _error;

            string waitReason = AutoSetup.GetWaitReason();
            type = MessageType.Warning;
            if (EditorApplication.isPlayingOrWillChangePlaymode)
                return AutoSetup.IsRunning ? "Play 모드를 종료하세요. 종료하면 이어서 진행합니다." : "Play 모드를 종료하세요.";
            if (AutoSetup.IsWaitingForCode)
                return "6자리 활성화 코드를 입력하고 Confirm을 누르세요. 확인되면 자동으로 이어집니다.\n" + Approval.Status;

            type = MessageType.Info;
            if (AutoSetup.IsRunning)
            {
                string title = AutoSetup.CurrentStep == SetupStep.None ? "준비 중" : AutoSetup.GetTitle(AutoSetup.CurrentStep);
                return "설치 중입니다. 완료될 때까지 기다려 주세요.\n현재 작업 : " + title +
                    (waitReason == null ? "" : ", " + waitReason);
            }
            if (waitReason != null)
                return waitReason + "입니다. 끝날 때까지 기다려 주세요.";

            if (IsAllDone)
            {
                if (!EditorUtility.scriptCompilationFailed)
                    return "설치가 완료되었습니다. 이 창을 닫아도 됩니다.";
                type = MessageType.Warning;
                return "설치는 완료되었지만 컴파일 오류가 있습니다. Console을 확인하세요.";
            }
            if (AutoSetup.Failure.Length > 0)
            {
                type = MessageType.Error;
                return AutoSetup.Failure + "\n해결한 뒤 Auto Install을 다시 누르면 남은 항목부터 진행합니다.";
            }
            return "Auto Install을 누르면 남은 세팅과 설치를 순서대로 끝까지 진행합니다.";
        }

        /// <summary>
        /// 내용 높이만큼 차지하고 MaxLogHeight를 넘으면 스크롤
        /// 새 줄이 오면 맨 아래로 내리고, 위로 올려 읽는 중이면 위치를 유지
        /// </summary>
        private void DrawLog()
        {
            string text = SetupLog.Text;
            if (text.Length == 0)
            {
                return;
            }
            _logStyle ??= new GUIStyle(EditorStyles.label) { wordWrap = true, alignment = TextAnchor.UpperLeft };
            //좌우 여백 3씩, 스크롤바와의 간격 2
            float width = Mathf.Max(1, position.width - GUI.skin.verticalScrollbar.fixedWidth - 8);
            float textHeight = Mathf.Ceil(_logStyle.CalcHeight(new GUIContent(text), width));
            var view = EditorGUILayout.GetControlRect(false, Mathf.Min(MaxLogHeight, textHeight));
            //Layout, Used 이벤트의 view는 실제 크기가 아님
            bool hasRect = Event.current.type != EventType.Layout && Event.current.type != EventType.Used;
            float height = Mathf.Max(view.height, textHeight);
            if (hasRect)
            {
                _logBottom = height - view.height;
            }
            if (_isLogAtBottom)
            {
                _logScroll.y = _logBottom;
            }
            GUI.Box(view, GUIContent.none, EditorStyles.helpBox);
            _logScroll = GUI.BeginScrollView(view, _logScroll, new Rect(0, 0, width, height));
            DrawLogText(new Rect(0, 0, width, height), text);
            GUI.EndScrollView();
            _isLogAtBottom = _logScroll.y >= _logBottom - 1;
            if (Event.current.type == EventType.Repaint)
            {
                RefreshLogRows(text, width);
                _waitArea.Log = view;
                _waitArea.LogHeight = height;
                _waitArea.LogScroll = _logScroll.y;
                _waitArea.LogScrollbarWidth = GUI.skin.verticalScrollbar.fixedWidth;
            }
        }

        /// <summary>
        /// WaitOverlay.exe는 글꼴이 달라 줄바꿈 위치가 어긋나므로 이 창에서 줄바꿈된 행을 구해 넘김
        /// </summary>
        /// <param name="text">로그 전체</param>
        /// <param name="width">글자가 들어가는 폭</param>
        private void RefreshLogRows(string text, float width)
        {
            if (_logRows != null && _logRowsVersion == SetupLog.Version && _logRowsWidth == width)
            {
                return;
            }
            _logRowsVersion = SetupLog.Version;
            _logRowsWidth = width;
            var rows = new List<string>();
            float rowHeight = _logStyle.CalcHeight(new GUIContent("가"), width) - _logStyle.padding.vertical;
            foreach (string line in text.Split('\n'))
            {
                AddLogRows(rows, line, width, rowHeight);
            }
            _logRows = rows.ToArray();
        }

        private void AddLogRows(List<string> rows, string line, float width, float rowHeight)
        {
            var content = new GUIContent(line);
            float fullHeight = _logStyle.CalcHeight(content, width);
            float height = fullHeight - _logStyle.padding.vertical;
            int count = Mathf.RoundToInt(height / rowHeight);
            int start = 0;
            for (int i = 1; i < count; i++)
            {
                //행의 왼쪽 끝을 누른 것으로 보고 그 행의 첫 글자를 찾음
                var rowStart = new Vector2(0, _logStyle.padding.top + height * (i + 0.5f) / count);
                int end = _logStyle.GetCursorStringIndex(new Rect(0, 0, width, fullHeight), content, rowStart);
                if (end <= start || end >= line.Length)
                {
                    break;
                }
                rows.Add(line.Substring(start, end - start));
                start = end;
            }
            rows.Add(line.Substring(start));
        }

        /// <summary>
        /// 포커스를 가진 SelectableLabel은 포커스를 받을 때 복사한 글자만 그려, 그 뒤에 추가된 줄의 자리가 빈칸이 됨
        /// 줄이 추가되면 포커스를 잠깐 떼어 새 글자를 복사하게 함, 선택한 범위는 유지됨
        /// </summary>
        /// <param name="rect">글자 전체가 들어가는 영역</param>
        /// <param name="text">로그 전체</param>
        private void DrawLogText(Rect rect, string text)
        {
            int focus = GUIUtility.keyboardControl;
            bool isOutdated = _drawnLogVersion != SetupLog.Version && _logFocus != 0 && _logFocus == focus;
            _drawnLogVersion = SetupLog.Version;
            if (isOutdated)
            {
                GUIUtility.keyboardControl = 0;
            }
            GUI.SetNextControlName(LogControl);
            EditorGUI.SelectableLabel(rect, text, _logStyle);
            if (isOutdated)
            {
                GUIUtility.keyboardControl = focus;
            }
            _logFocus = GUI.GetNameOfFocusedControl() == LogControl ? GUIUtility.keyboardControl : 0;
        }

        private void DrawAutoButton()
        {
            if (AutoSetup.IsRunning)
            {
                if (GUILayout.Button("Stop", GUILayout.Height(28)))
                {
                    AutoSetup.Stop();
                    GUIUtility.ExitGUI();
                }
                if (Event.current.type == EventType.Repaint)
                {
                    _waitArea.Stop = GUILayoutUtility.GetLastRect();
                }
                return;
            }
            using var disabled = new EditorGUI.DisabledScope(_error != null || IsAllDone ||
                EditorApplication.isPlayingOrWillChangePlaymode);
            if (GUILayout.Button("Auto Install", GUILayout.Height(28)))
            {
                if (EditorUtility.DisplayDialog("UnityDevTool 자동 설치",
                    "API Compatibility Level, Root, 필수 패키지, Input Define, TMP Essential Resources를 준비하고 UnityDevTool을 설치합니다.\n진행하시겠습니까?",
                    "설치", "취소"))
                {
                    AutoSetup.Start(RootPath);
                }
                GUIUtility.ExitGUI();
            }
        }

        /// <summary>
        /// 한 줄 상식과 게이지, Editor가 멈춘 동안에는 WaitOverlay.exe가 로그까지 같은 자리에 같은 모양으로 그림
        /// </summary>
        /// <param name="hasBar">게이지를 표시할지 여부</param>
        private void DrawWaitArea(bool hasBar)
        {
            if (WaitTips.Count > 0)
            {
                DrawTip();
            }
            if (hasBar)
            {
                _waitArea.Bar = EditorGUILayout.GetControlRect(false, BarHeight);
                DrawBar(_waitArea.Bar);
            }
        }

        private void DrawTip()
        {
            _tipStyle ??= new GUIStyle(EditorStyles.wordWrappedLabel) { alignment = TextAnchor.MiddleLeft };
            var content = new GUIContent(WaitTips.Current);
            float buttonsWidth = (TipButtonWidth + ButtonGap) * 2;
            float textHeight = _tipStyle.CalcHeight(content, Mathf.Max(1, position.width - 6 - buttonsWidth));
            var row = EditorGUILayout.GetControlRect(false, Mathf.Max(TipHeight, textHeight));
            var tip = new Rect(row.x, row.y, row.width - buttonsWidth, row.height);
            var prev = new Rect(tip.xMax + ButtonGap, row.y, TipButtonWidth, TipHeight);
            var next = new Rect(prev.xMax + ButtonGap, row.y, TipButtonWidth, TipHeight);
            GUI.Label(tip, content, _tipStyle);
            if (GUI.Button(prev, "Prev"))
            {
                WaitTips.Move(-1);
            }
            if (GUI.Button(next, "Next"))
            {
                WaitTips.Move(1);
            }
            _waitArea.Tip = tip;
            _waitArea.Prev = prev;
            _waitArea.Next = next;
        }

        private void DrawBar(Rect rect)
        {
            if (Event.current.type != EventType.Repaint)
            {
                return;
            }
            _barStyle ??= new GUIStyle(EditorStyles.label) { alignment = TextAnchor.MiddleCenter };
            bool isDark = EditorGUIUtility.isProSkin;
            int step = AutoSetup.DisplayStep;
            var fill = new Rect(rect.x, rect.y, rect.width * (step - 1f) / AutoSetup.StepCount, rect.height);
            EditorGUI.DrawRect(rect, ToColor(WaitState.GetBarBack(isDark)));
            EditorGUI.DrawRect(fill, ToColor(WaitState.GetBarFill(isDark)));
            GUI.Label(rect, WaitState.GetBarText(step, AutoSetup.StepCount, AutoSetup.StartTicks), _barStyle);
            WaitSpinner.Draw(new Rect(rect.x + WaitState.SpinnerMargin, rect.center.y - WaitState.SpinnerSize * 0.5f,
                WaitState.SpinnerSize, WaitState.SpinnerSize), ToColor(WaitState.GetTextColor(isDark)));
        }

        private static Color ToColor(int rgb)
        {
            return new Color32((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb, 255);
        }

        private void DrawActivationCode()
        {
            using var codeRow = new EditorGUILayout.HorizontalScope();
            _activationCode = EditorGUILayout.PasswordField("활성화 코드", _activationCode);
            using var disabled = new EditorGUI.DisabledScope(!Approval.IsValidActivationCode(_activationCode));
            if (GUILayout.Button("Confirm", GUILayout.Width(85)))
            {
                Approval.RequestApproval(_activationCode);
                _activationCode = "";
            }
        }

        /// <summary>
        /// git 설치와 본체 저장소 접근을 표시
        /// 접근이 안 돼도 Install UnityDevTool은 막지 않음, Package Manager는 로그인 창을 띄울 수 있음
        /// </summary>
        private void DrawGit()
        {
            bool needsAccess = PackageInventory.Find(_catalog?.toolId) == null;
            bool canRead = GitAccess.AccessError == null;
            Section(SetupStep.Git, GitAccess.IsInstalled && (canRead || !needsAccess));
            if (!GitAccess.IsInstalled)
            {
                CheckRow(false, "Git", GitAccess.HasResult ? "설치 필요" : "확인 중…");
                if (GitAccess.HasResult)
                    EditorGUILayout.HelpBox(GitAccess.InstallHint, MessageType.Warning);
                return;
            }
            CheckRow(true, "Git / " + GitAccess.Version);
            if (!needsAccess)
                return;

            CheckRow(canRead, "저장소 접근", canRead ? "확인됨" : GitAccess.AccessError);
            if (canRead)
                return;

            EditorGUILayout.HelpBox("터미널에서 아래 명령을 실행해 로그인한 뒤 Auto Install을 누르세요.\n" +
                GitAccess.LoginCommand, MessageType.Warning);
            if (GUILayout.Button("Copy Command"))
            {
                EditorGUIUtility.systemCopyBuffer = GitAccess.LoginCommand;
            }
        }

        private void DrawApi(bool isPass)
        {
            foreach (var row in _rows)
            {
                if (row.IsBlocked)
                {
                    CheckRow(row.IsMatch, $"{row.OwnerName} / {row.TargetName}", row.BlockReason);
                    continue;
                }
                string level = row.Current.ToString();
                if (row.IsInherited)
                    level += " (inherited)";
                if (!row.IsMatch)
                    level += " → .NET Framework";
                CheckRow(row.IsMatch, $"{row.OwnerName} / {row.TargetName} / {level}");
            }
            if (!isPass)
            {
                EditorGUILayout.LabelField(_rows.Count(row => row.IsMatch) + "/" + _rows.Count);
                EditorGUILayout.LabelField("기본값을 변경하면 별도 설정이 없는 플랫폼에도 적용됩니다.", EditorStyles.wordWrappedLabel);
                using (new EditorGUI.DisabledScope(IsLocked || _rows.Any(row => row.IsBlocked)))
                {
                    if (GUILayout.Button("Set .NET Framework"))
                    {
                        ApiLevelWriter.Apply(_rows, out _report);
                        Recheck();
                    }
                }
            }
            if (!string.IsNullOrEmpty(_report))
            {
                EditorGUILayout.HelpBox(_report, MessageType.Info);
            }
        }

        private void DrawRequired(bool isPass)
        {
            var packages = _catalog?.required ?? Array.Empty<SetupCatalog.Package>();
            var title = EditorGUILayout.GetControlRect(false, 26);
            bool allInstalled = PackageInventory.IsReady && _error == null && packages.Length > 0;
            ShowError(PackageInventory.ErrorMessage);
            if (!PackageQueue.HasTarget(_catalog?.toolId))
            {
                ShowError(PackageQueue.LastError);
            }

            foreach (var package in packages)
            {
                if (package == null)
                {
                    allInstalled = false;
                    continue;
                }
                bool isSatisfied = PackageInventory.IsSatisfied(package, out var status, out var hide);
                allInstalled &= isSatisfied;
                if (hide)
                    continue;
                CheckRow(isSatisfied, package.displayName + " / " + status);
                if (!isSatisfied)
                {
                    using (new EditorGUI.DisabledScope(!isPass || IsLocked || !PackageInventory.IsReady || _error != null))
                    {
                        if (GUILayout.Button("Install"))
                        {
                            PackageQueue.Add(new[] { package.id }, new[] { package.spec }, RepaintIfOpen);
                        }
                    }
                }
            }
            Section(title, SetupStep.Packages, allInstalled);
        }

        private void DrawInput()
        {
            bool blocked = _inputRows.Any(row => row.BlockReason != null);
            bool needsDefine = _inputRows.Any(row => row.IsNeeded);
            Section(SetupStep.InputDefine, !blocked && !needsDefine && _handler >= 0 && _handler <= 2);
            string handler = _handler switch { 0 => "Old", 1 => "New", 2 => "Both", _ => "Unknown" };
            CheckRow(_handler >= 0 && _handler <= 2, "Active Input Handling / " + handler,
                _handler == 0 || _handler == 2 ? "현재 프로젝트의 입력 설정을 유지합니다." : null);
            foreach (var row in _inputRows)
            {
                string status = row.HasSymbol ? "이미 추가됨" : row.IsNeeded ? "추가 필요" : "추가할 필요 없음";
                if (row.BlockReason != null)
                {
                    status = "설정 불가, " + row.BlockReason;
                }
                string owner = row.OwnerName == ApiLevelPlan.DefaultOwner ? "기본 프로젝트 설정" : row.OwnerName;
                CheckRow(row.BlockReason == null && !row.IsNeeded, owner + " / " + row.TargetName, status);
            }
            if (!blocked && needsDefine)
            {
                using var disabled = new EditorGUI.DisabledScope(IsLocked);
                if (GUILayout.Button(InputDefinePlan.Symbol + " 추가"))
                {
                    InputDefinePlan.Apply(out _report);
                    Recheck();
                }
            }
        }

        /// <summary>
        /// UnityDevTool 설치에 꼭 필요하지 않으므로 본체가 있으면 TMP가 없어도 PASS로 표시
        /// </summary>
        private void DrawTmp()
        {
            bool isReady = TmpEssentials.IsReady;
            Section(SetupStep.TmpEssentials, isReady || _isToolInstalled);
            string note = isReady ? "준비됨"
                : TmpEssentials.IsPartial ? "일부만 있어 자동으로 가져오지 않습니다."
                : "없음, " + TmpEssentials.MenuPath + "로도 가져올 수 있습니다.";
            CheckRow(isReady, "TMP Essential Resources", note);
        }

        private string GetToolInstallBlocker()
        {
            if (_error != null)
            {
                return _error;
            }
            if (EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isUpdating)
            {
                return "편집 모드 및 프로젝트 로딩 완료 대기중....";
            }
            if (PackageInventory.Find(_catalog.toolId) != null)
            {
                return "UnityDevTool 설치 완료.";
            }
            if (GitAccess.HasResult && !GitAccess.IsInstalled)
            {
                return GitAccess.InstallHint;
            }
            if (!HasRoot)
                return "Assets 아래의 SideAssets 또는 SideAsset 폴더를 선택하십시오.";
            if (!_hasCache)
            {
                return PrepareButton.text + "를 눌러 Root에 EditorCache를 생성하십시오.";
            }
            if (!ApiLevelPlan.IsPass(_rows))
            {
                return "API 레벨 설정을 완료하십시오.";
            }
            if (PackageQueue.IsBusy || ProjectPreparation.IsRunning || !PackageInventory.IsReady)
            {
                return PackageInventory.ErrorMessage ?? "패키지 확인중...";
            }
            if (_catalog.required.Any(package => !PackageInventory.IsSatisfied(package, out _)) ||
                _inputRows.Any(row => row.BlockReason != null || row.IsNeeded))
            {
                return "필수 패키지 세팅을 완료하십시오.";
            }
            return EditorApplication.isCompiling || EditorUtility.scriptCompilationFailed
                ? "Compile 로딩 대기중..."
                : null;
        }

        private string _existingCache;

        private const float RootFieldWidth = 180f;
        [SerializeField] private DefaultAsset _root;
        [SerializeField] private bool _manualRoot;

        private void RefreshRoot()
        {
            if (_manualRoot && HasRoot) return;
            _manualRoot = false;
            string path = AutoSetup.IsRunning ? AutoSetup.RootPath : RootFolder.Find();
            _root = path == null ? null : AssetDatabase.LoadAssetAtPath<DefaultAsset>(path);
        }

        private bool HasRoot => _root && RootFolder.IsRoot(AssetDatabase.GetAssetPath(_root));

        private string RootPath => HasRoot ? AssetDatabase.GetAssetPath(_root) : null;

        private string CacheDirectory => HasRoot ? EditorCacheSetup.GetDirectory(RootPath, _existingCache) : null;

        private void DrawRoot()
        {
            Section(SetupStep.Root, HasRoot && _hasCache);
            bool isLocked = IsLocked || PackageInventory.Find(_catalog?.toolId) != null;
            DefaultAsset folder;
            bool isChanged;
            using (new EditorGUILayout.HorizontalScope())
            {
                DrawCheck(HasRoot);
                GUILayout.Label(HasRoot ? "Root / " + RootPath : "Root : EditorCache를 둘 폴더를 선택하세요.", EditorStyles.wordWrappedLabel);
                using (new EditorGUI.DisabledScope(isLocked))
                {
                    EditorGUI.BeginChangeCheck();
                    folder = (DefaultAsset)EditorGUILayout.ObjectField(_root, typeof(DefaultAsset), false, GUILayout.Width(RootFieldWidth));
                    isChanged = EditorGUI.EndChangeCheck();
                }
            }
            using var disabled = new EditorGUI.DisabledScope(isLocked);
            if (isChanged)
            {
                _manualRoot = true;
                _root = folder && RootFolder.IsRoot(AssetDatabase.GetAssetPath(folder)) ? folder : null;
                _hasCheckedGuid = false;
                _hasCache = EditorCacheSetup.IsReady(CacheDirectory);
            }
            if (HasRoot)
            {
                //Root 밖에서 찾은 캐시만 재사용으로 표시함
                bool isReused = CacheDirectory != EditorCacheSetup.GetDirectory(RootPath, null);
                string state = _hasCache ? (isReused ? "기존 설정 재사용" : "준비됨") : "Prepare 필요";
                CheckRow(_hasCache, "EditorCache / " + CacheDirectory, state);
            }
        }

        private void DrawTool()
        {
            var id = _catalog?.toolId;
            bool ready = _hasCheckedGuid && _checkedGuid == PlayerSettings.productGUID && Approval.IsConfigured;
            var tool = PackageInventory.Find(id);
            string reason = GetToolInstallBlocker();
            bool canInstall = CanInstall;
            Section(SetupStep.Tool, tool != null);
            ShowError(PackageQueue.HasTarget(id) ? PackageQueue.LastError : null);
            if (tool != null)
            {
                CheckRow(true, $"Installed {tool.version} ({tool.source})");
                if (!string.IsNullOrEmpty(tool.git?.hash))
                    CheckRow(true, "Commit / " + tool.git.hash);
                return;
            }

            CheckRow(false, "UnityDevTool", "설치 필요");
            //자동 진행 중의 코드 입력은 최상단에 표시
            if (reason == null && ready && !canInstall && !AutoSetup.IsRunning)
            {
                if (Approval.RequiresCode)
                    DrawActivationCode();
                else if (!Approval.IsChecking && !string.IsNullOrEmpty(Approval.Status))
                    EditorGUILayout.HelpBox(Approval.Status, MessageType.Warning);
            }
            DrawInstallActions(reason, canInstall);
        }

        private void DrawInstallActions(string reason, bool canInstall)
        {
            bool busy = _rechecking || GitAccess.IsChecking || Approval.IsChecking || IsLocked;
            using (new EditorGUILayout.HorizontalScope())
            {
                using (new EditorGUI.DisabledScope(busy))
                    if (GUILayout.Button(PrepareButton, GUILayout.MinWidth(74))) BeginRecheck();

                GUILayout.FlexibleSpace();

                var install = new GUIContent(InstallButton.text, reason ?? InstallButton.tooltip);
                using (new EditorGUI.DisabledScope(!canInstall || IsLocked))
                    if (GUILayout.Button(install, GUILayout.MinWidth(144))) InstallUnityDevTool();
            }
        }

        private void InstallUnityDevTool()
        {
            if (!EditorUtility.DisplayDialog("UnityDevTool 설치", "현재 프로젝트에 UnityDevTool을 설치하시겠습니까?", "설치", "취소"))
                return;

            Recheck();
            if (CanInstall && !AutoSetup.RequestToolInstall(_catalog, RootPath, RepaintIfOpen, out string error))
            {
                EditorUtility.DisplayDialog("Root 경로 저장 실패", error, "확인");
            }
        }
    }
}
