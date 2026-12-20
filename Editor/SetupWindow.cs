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
        private Guid _checkedGuid;
        private double _nextApprovalUpdate;
        [NonSerialized] private bool _rechecking;
        [NonSerialized] private bool _hasCheckedGuid;
        [NonSerialized] private readonly ToolPanel _panel = new ToolPanel();
        private string _approvalStatus;
        private bool _lastApproved;

        [MenuItem("CWJ/Package/UnityDevTool Installer", priority = 51)]
        internal static void Open() => GetWindow<SetupWindow>("UnityDevTool Installer");

        private void OnEnable()
        {
            _hasCheckedGuid = _rechecking = false;
            RefreshRoot();
            PackageQueue.RestoreAfterReload();
            PackageInventory.Refresh(RepaintIfOpen);
            Recheck();
            EditorApplication.update += UpdateApproval;
        }

        private void OnDisable()
        {
            PackageInventory.CancelCallback(FinishRecheck);
            EditorApplication.update -= UpdateApproval;
        }

        private void BeginRecheck()
        {
            _report = null;
            _panel.ActivationCode = "";
            _checkedGuid = PlayerSettings.productGUID;
            _hasCheckedGuid = false;
            _rechecking = true;
            PackageInventory.Refresh(FinishRecheck);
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
                _panel.ActivationCode = "";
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
            _catalog = null;
            try
            {
                _catalog = PackageInventory.ReadCatalog();
                _catalog.Validate(out _error);
            }
            catch (Exception ex)
            {
                _error = ex.Message;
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
                EditorGUILayout.HelpBox("Exit Play Mode and wait for compilation and import to finish.", MessageType.Info);
                EditorGUILayout.EndScrollView();
                return;
            }
            var isPass = ApiLevelPlan.IsPass(_rows);
            DrawHeader("1. API Compatibility Level", isPass);
            using (new EditorGUI.IndentLevelScope()) DrawApi(isPass);
            GUILayout.Space(10);
            DrawRequired(isPass);
            GUILayout.Space(10);
            DrawInput();
            GUILayout.Space(10);
            DrawRoot();
            GUILayout.Space(10);
            DrawTool();
            EditorGUILayout.EndScrollView();
        }

        private void DrawApi(bool isPass)
        {
            foreach (var row in _rows)
            {
                var status = row.IsBlocked ? "Blocked: " + row.BlockReason : row.IsMatch ? "Pass" : "Mismatch";
                EditorGUILayout.LabelField(row.OwnerName + " / " + row.TargetName + " / " +
                    (row.IsBlocked ? "Unknown" : row.Current.ToString()) +
                    (row.IsInherited ? " (inherited)" : "") + " / " + status, EditorStyles.wordWrappedLabel);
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
            var titleRect = EditorGUILayout.GetControlRect();
            using var indent = new EditorGUI.IndentLevelScope();
            bool allInstalled = PackageInventory.IsReady && _error == null && _catalog?.required?.Length > 0;
            ShowError(PackageInventory.ErrorMessage);
            if (PackageQueue.TargetId != _catalog?.toolId)
            {
                ShowError(PackageQueue.LastError);
            }

            foreach (var package in _catalog?.required ?? Array.Empty<SetupCatalog.Package>())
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
                EditorGUILayout.LabelField(package.displayName + " / " + status, EditorStyles.wordWrappedLabel);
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
            GUI.Label(titleRect, allInstalled ? "2. Required Packages  PASS" : "2. Required Packages", EditorStyles.boldLabel);
        }

        private void DrawInput()
        {
            bool blocked = _inputRows.Any(row => row.BlockReason != null);
            bool needsDefine = _inputRows.Any(row => row.IsNeeded);
            DrawHeader("3. Input Define", !blocked && !needsDefine);
            using var indent = new EditorGUI.IndentLevelScope();
            string handler = _handler switch { 0 => "Old", 1 => "New", 2 => "Both", _ => "Unknown" };
            EditorGUILayout.LabelField("Active Input Handling: " + handler);
            if (_handler == 0 || _handler == 2)
            {
                EditorGUILayout.LabelField("현재 프로젝트의 입력 설정을 유지합니다.");
            }
            foreach (var row in _inputRows)
            {
                string status = row.HasSymbol ? "이미 추가됨" : row.IsNeeded ? "추가 필요" : "추가할 필요 없음";
                if (row.BlockReason != null)
                {
                    status = "설정 불가: " + row.BlockReason;
                }
                string owner = row.OwnerName == ApiLevelPlan.DefaultOwner ? "기본 프로젝트 설정" : row.OwnerName;
                EditorGUILayout.LabelField(owner + " / " + row.TargetName + " / " + status, EditorStyles.wordWrappedLabel);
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
                return "Wait for Edit Mode and project import to finish.";
            }
            if (PackageInventory.Find(_catalog.toolId) != null)
            {
                return "UnityDevTool is installed.";
            }
            if (!HasRoot)
                return "Assets 아래의 SideAssets 또는 SideAsset 폴더를 선택해 주세요.";
            if (!ApiLevelPlan.IsPass(_rows))
            {
                return "Complete the API level settings.";
            }
            if (PackageQueue.IsBusy || ProjectPreparation.IsRunning || !PackageInventory.IsReady)
            {
                return PackageInventory.ErrorMessage ?? "Checking packages...";
            }
            if (_catalog.required.Any(package => !PackageInventory.IsSatisfied(package, out _)) ||
                _inputRows.Any(row => row.BlockReason != null || row.IsNeeded))
            {
                return "Complete required packages and input settings.";
            }
            return EditorApplication.isCompiling || EditorUtility.scriptCompilationFailed
                ? "Waiting for successful compilation."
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

        private void DrawRoot()
        {
            DrawHeader("4. Root", HasRoot);
            using var indent = new EditorGUI.IndentLevelScope();
            EditorGUILayout.LabelField("Root, EditorCache 파일을 둘 위치입니다. (SideAssets 폴더를 선택해주세요)", EditorStyles.wordWrappedLabel);
            using var disabled = new EditorGUI.DisabledScope(PackageQueue.IsBusy || PackageInventory.Find(_catalog?.toolId) != null);
            EditorGUI.BeginChangeCheck();
            var folder = (DefaultAsset)EditorGUILayout.ObjectField("Root", _root, typeof(DefaultAsset), false);
            if (EditorGUI.EndChangeCheck())
            {
                _manualRoot = true;
                _root = folder && IsRoot(AssetDatabase.GetAssetPath(folder)) ? folder : null;
                _hasCheckedGuid = false;
            }
            EditorGUILayout.LabelField("경로", HasRoot ? AssetDatabase.GetAssetPath(_root) : "null");
            if (!string.IsNullOrEmpty(_existingCache))
                EditorGUILayout.LabelField("기존 설정 재사용", _existingCache, EditorStyles.wordWrappedLabel);
        }

        private void DrawTool()
        {
            var id = _catalog?.toolId;
            bool ready = _hasCheckedGuid && _checkedGuid == PlayerSettings.productGUID && Approval.IsConfigured;
            var result = _panel.DrawTool(PackageInventory.Find(id),
                PackageQueue.TargetId == id ? PackageQueue.LastError : null,
                GetToolInstallBlocker(), ready, CanInstall,
                _rechecking || PackageQueue.IsBusy || ProjectPreparation.IsRunning, position.width);

            if (result == ToolPanel.Command.Recheck) BeginRecheck();
            else if (result == ToolPanel.Command.Install) InstallUnityDevTool();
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
                PackageQueue.Add(_catalog.toolId, _catalog.Selected.toolSpec, RepaintIfOpen);
            }
        }
    }
}
