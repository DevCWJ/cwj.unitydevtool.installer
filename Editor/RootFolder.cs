using System;
using System.IO;
using UnityEditor;

namespace CWJ.UnityDevToolSetup
{
    /// <summary>
    /// EditorCache를 둘 SideAssets, SideAsset 폴더를 찾고 저장
    /// </summary>
    internal static class RootFolder
    {
        internal const string StandardPath = "Assets/SideAssets";
        private const string LegacyPath = "Assets/SideAsset";
        private const string SettingPath = "ProjectSettings/CWJ.UnityDevToolRoot.txt";

        internal static bool IsRoot(string path) =>
            !string.IsNullOrEmpty(path) && path.StartsWith("Assets/", StringComparison.Ordinal) &&
            (path.EndsWith("/SideAssets", StringComparison.Ordinal) || path.EndsWith("/SideAsset", StringComparison.Ordinal)) &&
            AssetDatabase.IsValidFolder(path);

        /// <summary>
        /// 저장된 Root를 먼저 찾고, 없으면 Assets 바로 아래에서 찾음
        /// </summary>
        /// <returns>Root 경로, 없으면 null</returns>
        internal static string Find()
        {
            if (File.Exists(SettingPath))
            {
                string path = AssetDatabase.GUIDToAssetPath(File.ReadAllText(SettingPath).Trim());
                if (IsRoot(path))
                {
                    return path;
                }
            }
            return FindDefault();
        }

        private static string FindDefault()
        {
            if (!AssetDatabase.IsValidFolder(StandardPath))
                return AssetDatabase.IsValidFolder(LegacyPath) ? LegacyPath : null;
            if (AssetDatabase.IsValidFolder(LegacyPath) && !HasContent(StandardPath) && HasContent(LegacyPath))
                return LegacyPath;
            return StandardPath;
        }

        private static bool HasContent(string folder)
        {
            foreach (string entry in Directory.EnumerateFileSystemEntries(folder))
                if (!entry.EndsWith(".meta", StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        internal static void Save(string path)
        {
            File.WriteAllText(SettingPath, AssetDatabase.AssetPathToGUID(path));
        }

        /// <summary>
        /// 프로젝트에 이미 있는 EditorCache 폴더를 찾음
        /// </summary>
        /// <returns>폴더 경로, 없으면 null</returns>
        internal static string FindExistingCache()
        {
            foreach (string guid in AssetDatabase.FindAssets("ScriptableObjectStore", new[] { "Assets" }))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                if (path.EndsWith("/ScriptableObjectStore.asset", StringComparison.Ordinal))
                    return path.Substring(0, path.LastIndexOf('/'));
            }
            return null;
        }
    }
}
