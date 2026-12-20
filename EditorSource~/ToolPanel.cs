using UnityEditor;
using UnityEngine;
using CWJ.InstallerAppr;
using PackageInfo = UnityEditor.PackageManager.PackageInfo;

namespace CWJ.UnityDevToolSetup
{
    internal sealed class ToolPanel
    {
        internal string ActivationCode = "";
        private GUIStyle _statusStyle;
        private static readonly GUIContent RecheckButton = new GUIContent("Recheck", "설치 조건과 온라인 승인 상태를 다시 확인합니다.");
        private static readonly GUIContent ConfirmButton = new GUIContent("코드 확인", "입력한 활성화 코드를 온라인으로 확인합니다.");

        internal static void DrawHeader(string title, bool passed)
        {
            EditorGUILayout.LabelField(passed ? title + "  PASS" : title, EditorStyles.boldLabel);
        }

        internal static void ShowError(string error)
        {
            if (!string.IsNullOrEmpty(error))
            {
                EditorGUILayout.HelpBox(error, MessageType.Error);
            }
        }

        internal void DrawTool(PackageInfo tool, string error, string reason, bool ready,
            bool canInstall)
        {
            DrawHeader("5. UnityDevTool", tool != null);
            ShowError(error);
            if (tool != null)
            {
                EditorGUILayout.LabelField($"Installed {tool.version} ({tool.source})");
                if (!string.IsNullOrEmpty(tool.git?.hash))
                    EditorGUILayout.LabelField("Installed commit", tool.git.hash, EditorStyles.wordWrappedLabel);
                return;
            }

            if (reason == null && ready && !canInstall && Approval.RequiresCode)
            {
                using var codeRow = new EditorGUILayout.HorizontalScope();
                ActivationCode = EditorGUILayout.PasswordField("활성화 코드", ActivationCode);
                using (new EditorGUI.DisabledScope(!Approval.IsValidActivationCode(ActivationCode)))
                {
                    if (GUILayout.Button(ConfirmButton, GUILayout.Width(85)))
                    {
                        Approval.RequestApproval(ActivationCode);
                        ActivationCode = "";
                    }
                }
            }
            else if (ready && reason == null && !canInstall && !Approval.IsChecking && !string.IsNullOrEmpty(Approval.Status))
                EditorGUILayout.HelpBox(Approval.Status, MessageType.Warning);
        }
    }
