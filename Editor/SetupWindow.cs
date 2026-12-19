using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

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

        [MenuItem("CWJ/Package/UnityDevTool Installer", priority = 51)]
        internal static void Open() => GetWindow<SetupWindow>("UnityDevTool Installer");

        private void OnEnable()
        {
            PackageQueue.RestoreAfterReload();
            PackageInventory.Refresh(RepaintIfOpen);
            Recheck();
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
            EditorGUILayout.LabelField("1. Api Compatibility Level", EditorStyles.boldLabel);
            foreach (var row in _rows)
            {
                var status = row.IsBlocked ? "Blocked: " + row.BlockReason : row.IsMatch ? "Pass" : "Mismatch";
                EditorGUILayout.LabelField(row.OwnerName + " / " + row.TargetName + " / " +
                    (row.IsBlocked ? "Unknown" : row.Current.ToString()) +
                    (row.IsInherited ? " (inherited)" : "") + " / " + status, EditorStyles.wordWrappedLabel);
            }
            var isPass = ApiLevelPlan.IsPass(_rows);
            EditorGUILayout.LabelField(isPass ? "Pass" : _rows.Count(row => row.IsMatch) + "/" + _rows.Count);
            if (!isPass)
            {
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
            bool hasRequired = DrawRequired(isPass);
            bool isInputPass = DrawInput();
            DrawTool(isPass, hasRequired, isInputPass);
            EditorGUILayout.EndScrollView();
        }

        private bool DrawRequired(bool isPass)
        {
            EditorGUILayout.LabelField("2. Required Packages", EditorStyles.boldLabel);
            ShowError(PackageInventory.ErrorMessage);
            if (PackageQueue.TargetId != _catalog?.toolId)
            {
                ShowError(PackageQueue.LastError);
            }
            bool hasRequired = PackageInventory.IsReady && _error == null;
            foreach (var package in _catalog?.required ?? Array.Empty<SetupCatalog.Package>())
            {
                if (package == null)
                {
                    continue;
                }
                bool isSatisfied = PackageInventory.IsSatisfied(package, out var status);
                EditorGUILayout.LabelField(package.displayName + " / " + status, EditorStyles.wordWrappedLabel);
                if (!isSatisfied)
                {
                    hasRequired = false;
                    using (new EditorGUI.DisabledScope(!isPass || (PackageQueue.IsBusy || ProjectPreparation.IsRunning) || !PackageInventory.IsReady || _error != null))
                    {
                        if (GUILayout.Button("Install"))
                        {
                            PackageQueue.Add(package.id, package.spec, RepaintIfOpen);
                        }
                    }
                }
            }
            return hasRequired;
        }

        private bool DrawInput()
        {
            EditorGUILayout.LabelField("3. Input Define", EditorStyles.boldLabel);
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
            if (_inputRows.Any(row => row.BlockReason != null))
            {
                return false;
            }
            if (_inputRows.Any(row => row.IsNeeded))
            {
                if (!ProjectPreparation.IsRunning && GUILayout.Button("Add " + InputDefinePlan.Symbol))
                {
                    InputDefinePlan.Apply(out _report);
                    Recheck();
                }
                return false;
            }
            EditorGUILayout.LabelField("Pass");
            return true;
        }

        private void DrawTool(bool isPass, bool hasRequired, bool isInputPass)
        {
            EditorGUILayout.LabelField("4. UnityDevTool", EditorStyles.boldLabel);
            if (PackageQueue.TargetId == _catalog?.toolId)
            {
                ShowError(PackageQueue.LastError);
            }
            var tool = PackageInventory.Find(_catalog?.toolId);
            if (tool != null)
            {
                EditorGUILayout.LabelField($"Installed {tool.version} ({tool.source})");
                return;
            }
            string reason = _error;
            if (reason == null)
            {
                if (!isPass)
                {
                    reason = "Complete the API level settings.";
                }
                else if ((PackageQueue.IsBusy || ProjectPreparation.IsRunning) || !PackageInventory.IsReady)
                {
                    reason = PackageInventory.ErrorMessage ?? "Checking packages...";
                }
                else if (!hasRequired || !isInputPass)
                {
                    reason = "Complete required packages and input settings.";
                }
                else if (EditorApplication.isCompiling || EditorUtility.scriptCompilationFailed)
                {
                    reason = "Waiting for successful compilation.";
                }
            }
            using (new EditorGUI.DisabledScope(reason != null))
            {
                if (GUILayout.Button("Install UnityDevTool"))
                {
                    PackageQueue.Add(_catalog.toolId, _catalog.Selected.toolSpec, RepaintIfOpen);
                }
            }
            if (reason != null)
            {
                EditorGUILayout.HelpBox(reason, MessageType.Info);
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
