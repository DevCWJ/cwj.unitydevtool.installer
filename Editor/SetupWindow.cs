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
        private Vector2 _scroll;

        [MenuItem("Tools/CWJ/UnityDevTool Setup")]
        internal static void Open() => GetWindow<SetupWindow>("UnityDevTool Setup");

        private void OnEnable() => Recheck();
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
                using (new EditorGUI.DisabledScope(_rows.Any(row => row.IsBlocked)))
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
                Recheck();
            }
            if (!string.IsNullOrEmpty(_report))
            {
                EditorGUILayout.HelpBox(_report, MessageType.Info);
            }
            EditorGUILayout.LabelField("2. Required Packages", EditorStyles.boldLabel);
            if (!isPass)
            {
                EditorGUILayout.HelpBox("Complete step 1 first.", MessageType.Info);
            }
            foreach (var package in _catalog?.required ?? Array.Empty<SetupCatalog.Package>())
            {
                EditorGUILayout.LabelField(package?.displayName + " / " + package?.minVersion);
            }
            using (new EditorGUI.DisabledScope(true)) { GUILayout.Button("Install Required Packages"); }
            EditorGUILayout.LabelField("3. UnityDevTool", EditorStyles.boldLabel);
            if (!isPass)
            {
                EditorGUILayout.HelpBox("Complete step 1 first.", MessageType.Info);
            }
            if (_error == null)
            {
                EditorGUILayout.LabelField(_catalog.Selected.toolSpec, EditorStyles.wordWrappedLabel);
            }
            using (new EditorGUI.DisabledScope(true)) { GUILayout.Button("Install UnityDevTool"); }
            EditorGUILayout.EndScrollView();
        }
    }
}
