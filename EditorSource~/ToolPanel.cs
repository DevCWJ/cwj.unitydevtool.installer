using UnityEditor;
using UnityEngine;
using CWJ.InstallerAppr;
using PackageInfo = UnityEditor.PackageManager.PackageInfo;

namespace CWJ.UnityDevToolSetup
{
    internal sealed class ToolPanel
    {
        internal enum Command { None, Recheck, Install }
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

        internal Command DrawTool(PackageInfo tool, string error, string reason, bool ready,
            bool canInstall, bool processing, float width)
        {
            DrawHeader("5. UnityDevTool", tool != null);
            ShowError(error);
            if (tool != null)
            {
                EditorGUILayout.LabelField($"Installed {tool.version} ({tool.source})");
                if (!string.IsNullOrEmpty(tool.git?.hash))
                    EditorGUILayout.LabelField("Installed commit", tool.git.hash, EditorStyles.wordWrappedLabel);
                return Command.None;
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

            bool busy = processing || Approval.IsChecking;
            string hint = canInstall ? "Install UnityDevTool 눌러 설치" : busy ? "확인 중…" :
                ready && Approval.RequiresCode ? "6자리 활성화 코드를 입력하고 코드 확인을 누르세요." : "Recheck 버튼 클릭";
            if (reason != null && !busy)
                hint = reason + "\nRecheck 버튼 클릭";

            EditorGUILayout.HelpBox(hint, MessageType.Info);
            using (new EditorGUILayout.HorizontalScope())
            {
                using (new EditorGUI.DisabledScope(busy))
                    if (GUILayout.Button(RecheckButton, GUILayout.MinWidth(74))) return Command.Recheck;

                var button = GUI.skin.button;
                _statusStyle ??= new GUIStyle(EditorStyles.label)
                {
                    alignment = TextAnchor.MiddleCenter,
                    font = button.font,
                    fontSize = button.fontSize,
                    fontStyle = button.fontStyle,
                    normal = { textColor = button.normal.textColor },
                    margin = button.margin,
                    padding = button.padding,
                    contentOffset = button.contentOffset
                };
                GUILayout.Label(canInstall ? ">  All PASS  >" : busy ? ">  확인 중  >" : ">  대기  >",
                    _statusStyle, GUILayout.Width(Mathf.Clamp(width - 238f, 100f, 130f)),
                    GUILayout.Height(button.CalcHeight(RecheckButton, 0f)));

                using (new EditorGUI.DisabledScope(!canInstall))
                    if (GUILayout.Button("Install UnityDevTool", GUILayout.MinWidth(144))) return Command.Install;
            }
            return Command.None;
        }
    }
}
