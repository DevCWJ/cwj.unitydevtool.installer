using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using CWJ.InstallerApproval;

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
        private const string GuidDisclosure =
            "온라인 승인을 요청하면 이 Unity 프로젝트의 제품 GUID와 입력한 활성화 코드가 승인 서버로 전송됩니다.";

        private Guid _checkedGuid;
        private double _nextApprovalUpdate;
        private bool _hasCheckedGuid;
        [System.NonSerialized] private string _activationCode = "";
        private string _approvalStatus;
        private bool _canInstall;

        [MenuItem("CWJ/Package/UnityDevTool Installer", priority = 51)]
        internal static void Open() => GetWindow<SetupWindow>("UnityDevTool Installer");

        private void OnEnable()
        {
            PackageQueue.RestoreAfterReload();
            PackageInventory.Refresh(RepaintIfOpen);
            Recheck();
            EditorApplication.update += UpdateApproval;
        }

        private void OnDisable()
        {
            EditorApplication.update -= UpdateApproval;
        }

        private void UpdateApproval()
        {
            if (EditorApplication.timeSinceStartup < _nextApprovalUpdate)
            {
                return;
            }

            _nextApprovalUpdate = EditorApplication.timeSinceStartup + 0.25;
            if (GetToolInstallBlocker() != null)
            {
                return;
            }

            var guid = PlayerSettings.productGUID;
            if (!_hasCheckedGuid || !_checkedGuid.Equals(guid))
            {
                _checkedGuid = guid;
                _hasCheckedGuid = true;
                _activationCode = "";
                Approval.Check();
            }

            var status = Approval.Status;
            var canInstall = Approval.CanInstall;
            if (!string.Equals(_approvalStatus, status, StringComparison.Ordinal) || _canInstall != canInstall)
            {
                _approvalStatus = status;
                _canInstall = canInstall;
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
        private void OnProjectChange() => Recheck();

        private void Recheck()
        {
            _catalog = null;
            try
            {
                _catalog = SetupCatalog.Read();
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
            EditorGUILayout.LabelField(isPass ? "1. API Compatibility Level PASS" : "1. API Compatibility Level", EditorStyles.boldLabel);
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
                EditorGUILayout.LabelField("Changing the default affects targets without an explicit value.", EditorStyles.wordWrappedLabel);
                using (new EditorGUI.DisabledScope(ProjectPreparation.IsRunning || _rows.Any(row => row.IsBlocked)))
                {
                    if (GUILayout.Button("Set .NET Framework"))
                    {
                        ApiLevelWriter.Apply(_rows, out _report);
                        Recheck();
                    }
                }
            }
            if (GUILayout.Button("Recheck"))
            {
                _report = null;
                if (!(PackageQueue.IsBusy || ProjectPreparation.IsRunning))
                {
                    PackageInventory.Refresh(RepaintIfOpen);
                }
                Recheck();
            }
            if (!string.IsNullOrEmpty(_report))
            {
                EditorGUILayout.HelpBox(_report, MessageType.Info);
            }
            DrawRequired(isPass);
            DrawInput();
            DrawTool();
            EditorGUILayout.EndScrollView();
        }

        private void DrawRequired(bool isPass)
        {
            var titleRect = EditorGUILayout.GetControlRect();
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
                bool isSatisfied = PackageInventory.IsSatisfied(package, out var status);
                allInstalled &= isSatisfied;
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
            EditorGUI.LabelField(titleRect, allInstalled ? "2. Required Packages PASS" : "2. Required Packages", EditorStyles.boldLabel);
        }

        private void DrawInput()
        {
            bool blocked = _inputRows.Any(row => row.BlockReason != null);
            bool needsDefine = _inputRows.Any(row => row.IsNeeded);
            EditorGUILayout.LabelField(!blocked && !needsDefine ? "3. Input Define PASS" : "3. Input Define", EditorStyles.boldLabel);
            string handler = _handler switch { 0 => "Old", 1 => "New", 2 => "Both", _ => "Unknown" };
            EditorGUILayout.LabelField("Active Input Handling: " + handler);
            if (_handler == 0 || _handler == 2)
            {
                EditorGUILayout.LabelField("Project setting is kept as is.");
            }
            foreach (var row in _inputRows)
            {
                string status = row.HasSymbol ? "Present" : "Absent";
                if (row.BlockReason != null)
                {
                    status = "Blocked: " + row.BlockReason;
                }
                EditorGUILayout.LabelField(row.OwnerName + " / " + row.TargetName + " / " + status, EditorStyles.wordWrappedLabel);
            }
            if (!blocked && needsDefine && !ProjectPreparation.IsRunning && GUILayout.Button("Add " + InputDefinePlan.Symbol))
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

        private void DrawTool()
        {
            var tool = PackageInventory.Find(_catalog?.toolId);
            EditorGUILayout.LabelField(tool != null ? "4. UnityDevTool PASS" : "4. UnityDevTool", EditorStyles.boldLabel);
            if (PackageQueue.TargetId == _catalog?.toolId)
            {
                ShowError(PackageQueue.LastError);
            }
            var spec = _catalog?.Selected?.toolSpec;
            int separator = spec?.LastIndexOf('#') ?? -1;
            if (separator >= 0 && separator + 1 < spec.Length)
            {
                EditorGUILayout.LabelField("Installer target", spec.Substring(separator + 1), EditorStyles.wordWrappedLabel);
            }
            if (tool != null)
            {
                EditorGUILayout.LabelField($"Installed {tool.version} ({tool.source})");
                if (!string.IsNullOrEmpty(tool.git?.hash))
                    EditorGUILayout.LabelField("Installed commit", tool.git.hash, EditorStyles.wordWrappedLabel);
                EditorGUILayout.LabelField("Project approval is shown in CWJ/Project Approval.", EditorStyles.wordWrappedLabel);
                return;
            }

            string reason = GetToolInstallBlocker();
            if (Approval.IsConfigured)
            {
                EditorGUILayout.LabelField(GuidDisclosure, EditorStyles.wordWrappedLabel);
            }
            if (!Approval.IsConfigured || reason == null)
            {
                EditorGUILayout.HelpBox(Approval.Status, MessageType.Info);
            }
            if (reason == null && Approval.IsConfigured && !Approval.IsChecking && !Approval.CanInstall)
            {
                var guid = PlayerSettings.productGUID;
                if (!_hasCheckedGuid || !_checkedGuid.Equals(guid))
                {
                    _checkedGuid = guid;
                    _hasCheckedGuid = true;
                    _activationCode = "";
                    Approval.Check();
                }

                _activationCode = EditorGUILayout.PasswordField("Activation code", _activationCode);
                using (new EditorGUI.DisabledScope(!Approval.IsValidActivationCode(_activationCode)))
                {
                    if (GUILayout.Button("Confirm project approval"))
                    {
                        Approval.RequestApproval(_activationCode);
                        _activationCode = "";
                    }
                }
            }
            using (new EditorGUI.DisabledScope(reason != null || !Approval.CanInstall))
            {
                if (GUILayout.Button("Install UnityDevTool"))
                {
                    InstallUnityDevTool();
                }
            }
            if (reason != null)
            {
                EditorGUILayout.HelpBox(reason, MessageType.Info);
            }
        }

        private void InstallUnityDevTool()
        {
            Recheck();
            if (GetToolInstallBlocker() == null && Approval.CanInstall)
            {
                Approval.MarkInstalling();
                PackageQueue.Add(_catalog.toolId, _catalog.Selected.toolSpec, RepaintIfOpen);
            }
        }

        private static void ShowError(string error)
        {
            if (!string.IsNullOrEmpty(error))
            {
                EditorGUILayout.HelpBox(error, MessageType.Error);
            }
        }
    }
}
