using System;
using System.IO;
using UnityEditor;

namespace CWJ.UnityDevToolSetup
{
    internal static class EditorCacheSetup
    {
        private const string CacheSuffix = "/CWJ/UnityDevTool/_EditorCache";

        //UnityDevTool 본체의 캐시 SO 스크립트 GUID
        private static readonly (string name, string guid)[] Assets =
        {
            ("ScriptableObjectStore", "912af6cf14b50a74287f8c8144a54f06"),
            ("CWJEditorHelper_ScriptableObject", "ff2eb4a3418323342aedfc110331a447"),
            ("ProjectGUIDCache_ScriptableObject", "e3e6b829a1d1f4841b416f367c9553b5"),
            ("FolderInfoCache_ScriptableObject", "29324ab64075e9646910e9bef72ac745"),
            ("CustomDefine_ScriptableObject", "8181c2a47b18aec4f9522d038965541c"),
            ("DebugSetting_ScriptableObject", "deb6ff5d9ac9f7a4d91277ab1409cf83"),
        };

        internal static string GetDirectory(string rootPath, string existingCache)
        {
            return string.IsNullOrEmpty(existingCache) ? rootPath + CacheSuffix : existingCache;
        }

        internal static bool IsReady(string directory)
        {
            if (string.IsNullOrEmpty(directory))
                return false;

            foreach (var (name, _) in Assets)
                if (!File.Exists(directory + "/" + name + ".asset"))
                    return false;

            return true;
        }

        internal static void Ensure(string directory)
        {
            var folders = directory.Split('/');
            string parent = folders[0];
            for (int i = 1; i < folders.Length; i++)
            {
                string path = parent + "/" + folders[i];
                if (!AssetDatabase.IsValidFolder(path))
                    AssetDatabase.CreateFolder(parent, folders[i]);

                parent = path;
            }

            bool hasWrittenAsset = false;
            foreach (var (name, guid) in Assets)
            {
                string path = directory + "/" + name + ".asset";
                if (File.Exists(path))
                    continue;

                string yaml = "%YAML 1.1\n" +
                    "%TAG !u! tag:unity3d.com,2011:\n" +
                    "--- !u!114 &11400000\n" +
                    "MonoBehaviour:\n" +
                    "  m_ObjectHideFlags: 0\n" +
                    "  m_CorrespondingSourceObject: {fileID: 0}\n" +
                    "  m_PrefabInstance: {fileID: 0}\n" +
                    "  m_PrefabAsset: {fileID: 0}\n" +
                    "  m_GameObject: {fileID: 0}\n" +
                    "  m_Enabled: 1\n" +
                    "  m_EditorHideFlags: 0\n" +
                    "  m_Script: {fileID: 11500000, guid: " + guid + ", type: 3}\n" +
                    "  m_Name: " + name + "\n" +
                    "  m_EditorClassIdentifier: \n";
                File.WriteAllText(path, yaml, new System.Text.UTF8Encoding(false));
                hasWrittenAsset = true;
            }

            if (hasWrittenAsset)
                AssetDatabase.Refresh();
        }
    }
}
