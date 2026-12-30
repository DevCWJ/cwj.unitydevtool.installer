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
        private GUIStyle _badge;
        private static readonly GUIContent PrepareButton = new GUIContent("Prepare", "설치 환경을 확인하고 Root에 EditorCache를 준비합니다.");
        private static readonly GUIContent InstallButton = new GUIContent("Install UnityDevTool", "UnityDevTool을 설치합니다.");
        private Guid _checkedGuid;
        private double _nextApprovalUpdate;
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
            var size = Vector2.Min(new Vector2(580, 760), bounds.size);
            window.position = new Rect(bounds.center - size * 0.5f, size);
        }

        private static Color StatusColor(bool passed)
        {
            if (EditorGUIUtility.isProSkin)
                return passed ? new Color(0.40f, 0.86f, 0.56f) : new Color(1f, 0.76f, 0.36f);
            return passed ? new Color(0.06f, 0.46f, 0.21f) : new Color(0.65f, 0.32f, 0.03f);
        }

        private void Section(string title, bool passed)
        {
            Section(EditorGUILayout.GetControlRect(false, 26), title, passed);
        }

        private void Section(Rect rect, string title, bool passed)
        {
            var color = StatusColor(passed);
            EditorGUI.DrawRect(rect, new Color(0.5f, 0.5f, 0.5f, 0.13f));
            EditorGUI.DrawRect(new Rect(rect.x, rect.y, 3, rect.height), color);
            rect.xMin += 8;
            rect.xMax -= 8;
            GUI.Label(rect, title, EditorStyles.boldLabel);
            _badge ??= new GUIStyle(EditorStyles.boldLabel) { alignment = TextAnchor.MiddleRight };
            _badge.normal.textColor = color;
            GUI.Label(rect, passed ? "PASS" : "확인 필요", _badge);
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
            _hasCheckedGuid = _rechecking = false;
            RefreshRoot();
            PackageQueue.RestoreAfterReload();
            PackageInventory.Refresh(RepaintIfOpen);
            Recheck();
            CheckGit();
            EditorApplication.update += UpdateApproval;
        }

        private void OnDisable()
        {
            PackageInventory.CancelCallback(FinishRecheck);
            EditorApplication.update -= UpdateApproval;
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
            if (!_hasCheckedGuid || EditorApplication.timeSinceStartup < _nextApprovalUpdate)
                return;

            _nextApprovalUpdate = EditorApplication.timeSinceStartup + 0.25;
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
            RefreshRoot();
            Recheck();
        }

        private void Recheck()
        {
            _existingCache = FindExistingCache();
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
            _rows = ApiLevelPlan.Read();
            _inputRows = InputDefinePlan.Read(out _handler);
            Repaint();
        }

        private void OnGUI()
        {
            _scroll = EditorGUILayout.BeginScrollView(_scroll);
            if (_error != null)
            {
                EditorGUILayout.HelpBox(_error, MessageType.Error);
            }
            if (EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling || EditorApplication.isUpdating)
            {
                EditorGUILayout.HelpBox("플레이 모드를 종료하고 Compile 및 Import가 완료될 때까지 기다리세요.", MessageType.Info);
                EditorGUILayout.EndScrollView();
                return;
            }
            var isPass = ApiLevelPlan.IsPass(_rows);
            Section("1. API Compatibility Level", isPass);
            DrawApi(isPass);
            GUILayout.Space(6);
            DrawRequired(isPass);
            GUILayout.Space(6);
            DrawInput();
            GUILayout.Space(6);
            DrawRoot();
            GUILayout.Space(6);
            DrawTool();
            EditorGUILayout.EndScrollView();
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
                using (new EditorGUI.DisabledScope(ProjectPreparation.IsRunning || _rows.Any(row => row.IsBlocked)))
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
            if (PackageQueue.TargetId != _catalog?.toolId)
            {
                ShowError(PackageQueue.LastError);
            }

            allInstalled &= GitAccess.IsInstalled;
            if (GitAccess.IsInstalled)
            {
                CheckRow(true, "Git / " + GitAccess.Version);
            }
            else
            {
                CheckRow(false, "Git", GitAccess.HasResult ? "설치 필요" : "확인 중…");
            }
            if (GitAccess.HasResult && !GitAccess.IsInstalled)
            {
                EditorGUILayout.HelpBox(GitAccess.InstallHint, MessageType.Warning);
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

                    using (new EditorGUI.DisabledScope(!isPass || (PackageQueue.IsBusy || ProjectPreparation.IsRunning) || !PackageInventory.IsReady || _error != null))
                    {
                        if (GUILayout.Button("Install"))
                        {
                            PackageQueue.Add(package.id, package.spec, RepaintIfOpen);
                        }
                    }
                }
            }
            Section(title, "2. Required Packages", allInstalled);
        }

        private void DrawInput()
        {
            bool blocked = _inputRows.Any(row => row.BlockReason != null);
            bool needsDefine = _inputRows.Any(row => row.IsNeeded);
            Section("3. Input Define", !blocked && !needsDefine && _handler >= 0 && _handler <= 2);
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
            if (!blocked && needsDefine && !ProjectPreparation.IsRunning && GUILayout.Button(InputDefinePlan.Symbol + " 추가"))
            {
                InputDefinePlan.Apply(out _report);
                Recheck();
            }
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

        private static string FindExistingCache()
        {
            foreach (string guid in AssetDatabase.FindAssets("ScriptableObjectStore", new[] { "Assets" }))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                if (path.EndsWith("/ScriptableObjectStore.asset", StringComparison.Ordinal))
                    return path.Substring(0, path.LastIndexOf('/'));
            }
            return null;
        }

        private const string RootSetting = "ProjectSettings/CWJ.UnityDevToolRoot.txt";
        private const float RootFieldWidth = 180f;
        [SerializeField] private DefaultAsset _root;
        [SerializeField] private bool _manualRoot;

        private static bool IsRoot(string path) =>
            !string.IsNullOrEmpty(path) && path.StartsWith("Assets/", StringComparison.Ordinal) &&
            (path.EndsWith("/SideAssets", StringComparison.Ordinal) || path.EndsWith("/SideAsset", StringComparison.Ordinal)) &&
            AssetDatabase.IsValidFolder(path);

        private static string DefaultRootPath()
        {
            const string standard = "Assets/SideAssets";
            const string legacy = "Assets/SideAsset";
            if (!AssetDatabase.IsValidFolder(standard))
                return AssetDatabase.IsValidFolder(legacy) ? legacy : null;
            if (AssetDatabase.IsValidFolder(legacy) && !HasRootContent(standard) && HasRootContent(legacy))
                return legacy;
            return standard;
        }

        private static bool HasRootContent(string folder)
        {
            foreach (var entry in System.IO.Directory.EnumerateFileSystemEntries(folder))
                if (!entry.EndsWith(".meta", System.StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        private void RefreshRoot()
        {
            if (_manualRoot && HasRoot) return;
            _manualRoot = false;
            _root = FindRoot();
        }

        private static DefaultAsset FindRoot()
        {
            if (System.IO.File.Exists(RootSetting))
            {
                var path = AssetDatabase.GUIDToAssetPath(System.IO.File.ReadAllText(RootSetting).Trim());
                if (IsRoot(path)) return AssetDatabase.LoadAssetAtPath<DefaultAsset>(path);
            }
            var root = DefaultRootPath();
            return root == null ? null : AssetDatabase.LoadAssetAtPath<DefaultAsset>(root);
        }

        private bool HasRoot => _root && IsRoot(AssetDatabase.GetAssetPath(_root));

        private string CacheDirectory => HasRoot ? EditorCacheSetup.GetDirectory(AssetDatabase.GetAssetPath(_root), _existingCache) : null;

        private void DrawRoot()
        {
            Section("4. Root", HasRoot && _hasCache);
            bool isLocked = PackageQueue.IsBusy || PackageInventory.Find(_catalog?.toolId) != null;
            DefaultAsset folder;
            bool isChanged;
            using (new EditorGUILayout.HorizontalScope())
            {
                DrawCheck(HasRoot);
                GUILayout.Label(HasRoot ? "Root / " + AssetDatabase.GetAssetPath(_root) : "Root : EditorCache를 둘 폴더를 선택하세요.", EditorStyles.wordWrappedLabel);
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
                _root = folder && IsRoot(AssetDatabase.GetAssetPath(folder)) ? folder : null;
                _hasCheckedGuid = false;
                _hasCache = EditorCacheSetup.IsReady(CacheDirectory);
            }
            if (HasRoot)
            {
                //Root 밖에서 찾은 캐시만 재사용으로 표시함
                bool isReused = CacheDirectory != EditorCacheSetup.GetDirectory(AssetDatabase.GetAssetPath(_root), null);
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
            Section("5. UnityDevTool", tool != null);
            ShowError(PackageQueue.TargetId == id ? PackageQueue.LastError : null);
            if (tool != null)
            {
                CheckRow(true, $"Installed {tool.version} ({tool.source})");
                if (!string.IsNullOrEmpty(tool.git?.hash))
                    CheckRow(true, "Commit / " + tool.git.hash);
                return;
            }

            CheckRow(false, "UnityDevTool", "설치 필요");
            DrawRepositoryAccess();
            if (reason == null && ready && !canInstall)
            {
                if (Approval.RequiresCode)
                {
                    using var codeRow = new EditorGUILayout.HorizontalScope();
                    _activationCode = EditorGUILayout.PasswordField("활성화 코드", _activationCode);
                    using var disabled = new EditorGUI.DisabledScope(!Approval.IsValidActivationCode(_activationCode));
                    if (GUILayout.Button("코드 확인", GUILayout.Width(85)))
                    {
                        Approval.RequestApproval(_activationCode);
                        _activationCode = "";
                    }
                }
                else if (!Approval.IsChecking && !string.IsNullOrEmpty(Approval.Status))
                    EditorGUILayout.HelpBox(Approval.Status, MessageType.Warning);
            }
            DrawInstallActions(reason, canInstall, ready && Approval.RequiresCode);
        }

        /// <summary>
        /// 본체 저장소를 이 PC의 git으로 읽을 수 있는지 표시함
        /// 실패해도 Install은 막지 않음, Package Manager는 로그인 창을 띄울 수 있음
        /// </summary>
        private static void DrawRepositoryAccess()
        {
            if (!GitAccess.HasResult || !GitAccess.IsInstalled)
            {
                return;
            }
            bool canRead = GitAccess.AccessError == null;
            CheckRow(canRead, "저장소 접근", canRead ? "확인됨" : GitAccess.AccessError);
            if (canRead)
            {
                return;
            }
            EditorGUILayout.HelpBox("터미널에서 아래 명령을 실행해 로그인한 뒤 " + PrepareButton.text + "를 다시 누르세요.\n" +
                GitAccess.LoginCommand, MessageType.Warning);
            if (GUILayout.Button("명령 복사"))
            {
                EditorGUIUtility.systemCopyBuffer = GitAccess.LoginCommand;
            }
        }

        private void DrawInstallActions(string reason, bool canInstall, bool requiresCode)
        {
            bool busy = _rechecking || GitAccess.IsChecking || Approval.IsChecking || PackageQueue.IsBusy || ProjectPreparation.IsRunning;
            string hint = canInstall ? InstallButton.text + " 눌러 설치" : busy ? "확인 중…" :
                requiresCode ? "6자리 활성화 코드를 입력하고 코드 확인을 누르세요." : PrepareButton.text + " 버튼 클릭";
            if (reason != null && !busy)
                hint = reason + "\n" + PrepareButton.text + " 버튼 클릭";

            EditorGUILayout.HelpBox(hint, MessageType.Info);
            using (new EditorGUILayout.HorizontalScope())
            {
                using (new EditorGUI.DisabledScope(busy))
                    if (GUILayout.Button(PrepareButton, GUILayout.MinWidth(74))) BeginRecheck();

                GUILayout.FlexibleSpace();

                using (new EditorGUI.DisabledScope(!canInstall))
                    if (GUILayout.Button(InstallButton, GUILayout.MinWidth(144))) InstallUnityDevTool();
            }
        }

        private void InstallUnityDevTool()
        {
            if (!EditorUtility.DisplayDialog("UnityDevTool 설치", "현재 프로젝트에 UnityDevTool을 설치하시겠습니까?", "설치", "취소"))
                return;

            Recheck();
            if (CanInstall)
            {
                try
                {
                    System.IO.File.WriteAllText(RootSetting, AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(_root)));
                }
                catch (Exception ex)
                {
                    EditorUtility.DisplayDialog("Root 경로 저장 실패", ex.Message, "확인");
                    return;
                }
                Approval.MarkInstalling();
                PackageQueue.Add(_catalog.toolId, _catalog.toolSpec, RepaintIfOpen);
            }
        }
    }
}
