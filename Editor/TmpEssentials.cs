using System;
using System.IO;
using UnityEditor;
using PackageInfo = UnityEditor.PackageManager.PackageInfo;

namespace CWJ.UnityDevToolSetup
{
    /// <summary>
    /// uGUI에 들어 있는 TMP Essential Resources를 Assets로 가져옴
    /// TryImport가 true면 TryFinish가 true가 될 때까지 반복해서 호출할 것
    /// </summary>
    internal static class TmpEssentials
    {
        internal const string MenuPath = "Window > TextMeshPro > Import TMP Essential Resources";
        private const string FolderPath = "Assets/TextMesh Pro";
        private const string SettingsGuid = "3f5b5dff67a942289a9defa416b206f3";
        private const string FontGuid = "8f586378b4e144a9851e7b34d9b748ee";
        private const double TimeoutSeconds = 60;
        //Import에서 domain reload가 일어나도 같은 리소스를 다시 가져오지 않도록 SessionState에 저장
        private const string DeadlineKey = "CWJ.UnityDevToolSetup.TmpEssentials.ImportDeadline";

        internal static bool IsReady => HasAsset(SettingsGuid) && HasAsset(FontGuid);

        /// <summary>
        /// 일부만 있는지 여부, 사용자가 고친 파일일 수 있어 덮어쓰지 않음
        /// </summary>
        internal static bool IsPartial => !IsReady &&
            (Directory.Exists(FolderPath) || HasAsset(SettingsGuid) || HasAsset(FontGuid));

        /// <summary>
        /// Import를 요청하고 TryFinish로 결과를 확인하기 전인지 여부
        /// </summary>
        internal static bool IsImporting => SessionState.GetString(DeadlineKey, "").Length > 0;

        /// <summary>
        /// 없을 때만 Import를 요청
        /// </summary>
        /// <param name = "error">가져올 수 없는 원인, 이미 있으면 null</param>
        /// <returns>Import를 요청했으면 true</returns>
        internal static bool TryImport(out string error)
        {
            error = null;
            if (IsReady)
            {
                return false;
            }
            if (IsPartial)
            {
                error = "TMP Essential Resources가 일부만 있어 가져오지 않았습니다. " + FolderPath + " 폴더를 확인하세요.";
                return false;
            }

            try
            {
                var ugui = PackageInfo.FindForAssetPath("Packages/com.unity.ugui/package.json");
                string archive = ugui == null ? null : Path.Combine(
                    ugui.resolvedPath, "Package Resources", "TMP Essential Resources.unitypackage");
                if (archive == null || !File.Exists(archive))
                {
                    error = "uGUI 패키지에서 TMP Essential Resources.unitypackage를 찾지 못했습니다.";
                    return false;
                }

                SessionState.SetString(DeadlineKey, DateTime.UtcNow.AddSeconds(TimeoutSeconds).Ticks.ToString());
                SetupLog.Add("TMP Essential Resources Import");
                AssetDatabase.ImportPackage(archive, false);
                return true;
            }
            catch (Exception ex)
            {
                SessionState.EraseString(DeadlineKey);
                error = "TMP Essential Resources를 가져오지 못했습니다. " + ex.GetBaseException().Message;
                return false;
            }
        }

        /// <summary>
        /// 요청한 Import의 결과를 확인, 컴파일과 import가 끝난 상태에서 호출할 것
        /// </summary>
        /// <param name = "error">실패한 원인, 성공했거나 아직 끝나지 않았으면 null</param>
        /// <returns>성공하거나 실패해서 끝났으면 true</returns>
        internal static bool TryFinish(out string error)
        {
            error = null;
            if (!IsReady)
            {
                long.TryParse(SessionState.GetString(DeadlineKey, ""), out long deadline);
                if (DateTime.UtcNow.Ticks <= deadline)
                {
                    return false;
                }
                error = "TMP Essential Resources를 Import했지만 필요한 파일이 없습니다.";
            }
            SessionState.EraseString(DeadlineKey);
            return true;
        }

        private static bool HasAsset(string guid) => !string.IsNullOrEmpty(AssetDatabase.GUIDToAssetPath(guid));
    }
}
