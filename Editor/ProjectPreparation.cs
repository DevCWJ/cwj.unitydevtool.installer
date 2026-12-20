using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.PackageManager;
using UnityEditor.PackageManager.Requests;
using UnityEngine;
using PackageInfo = UnityEditor.PackageManager.PackageInfo;

namespace CWJ.UnityDevToolSetup
{
    [InitializeOnLoad]
    internal static class ProjectPreparation
    {
        private const string MenuPath = "CWJ/Package/Prepare UnityDevTool Dependencies";
        private const string StateKey = "CWJ.UnityDevToolSetup.Preparation";
        private const string ApiKey = StateKey + ".SetApi";
        private const string RestartKey = StateKey + ".Restart";
        private const string AttemptKey = StateKey + ".Attempted";
        private const string ImportKey = StateKey + ".ImportDeadline";
        private const string Marker = "Library/CWJ.UnityDevToolSetup/AutomaticPreparation";
        private const string TmpSettingsGuid = "3f5b5dff67a942289a9defa416b206f3";
        private const string TmpFontGuid = "8f586378b4e144a9851e7b34d9b748ee";

        private static AddAndRemoveRequest _request;
        private static bool _checking;
        private static int _generation;
        private static double _deadline;
        internal static bool IsRunning => SessionState.GetBool(StateKey, false);

        static ProjectPreparation()
        {
            EditorApplication.delayCall += Initialize;
        }

        [MenuItem(MenuPath, priority = 52)]
        internal static void PrepareDependencies()
        {
            if (CanPrepareDependencies())
                Start(false);
        }

        [MenuItem(MenuPath, true)]
        private static bool CanPrepareDependencies() =>
            !IsRunning && !PackageQueue.IsBusy && !EditorApplication.isPlayingOrWillChangePlaymode;

        private static void Initialize()
        {
            if (IsRunning)
            {
                EditorApplication.update += Tick;
                return;
            }

            try
            {
                if (File.Exists(Marker) || !IsBlankProject())
                    return;

                Directory.CreateDirectory(Path.GetDirectoryName(Marker));
                File.WriteAllText(Marker, "Automatic preparation attempted. Use the CWJ/Package menu to retry.");
                Start(true);
            }
            catch (Exception error)
            {
                Finish(error.GetBaseException().Message);
            }
        }

        private static bool IsBlankProject()
        {
            string sampleScene = Path.Combine(Application.dataPath, "Scenes", "SampleScene.unity");
            return Directory.EnumerateFiles(Application.dataPath, "*", SearchOption.AllDirectories)
                .All(path => path.EndsWith(".meta", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(Path.GetFullPath(path), Path.GetFullPath(sampleScene), StringComparison.OrdinalIgnoreCase));
        }

        private static void Start(bool setApi)
        {
            SessionState.SetBool(StateKey, true);
            SessionState.SetBool(ApiKey, setApi);
            EditorApplication.update += Tick;
        }

        private static void Tick()
        {
            if (_request != null)
            {
                if (_request.IsCompleted)
                {
                    var request = _request;
                    _request = null;
                    if (request.Status != StatusCode.Success)
                        Finish(request.Error?.message ?? "Package installation failed.");
                }
                else if (EditorApplication.timeSinceStartup > _deadline)
                {
                    Finish("Package installation timed out.");
                }
                return;
            }

            if (_checking)
            {
                if (EditorApplication.timeSinceStartup > _deadline)
                    Finish("Package inventory timed out.");
                return;
            }

            if (PackageQueue.IsBusy || EditorApplication.isUpdating || EditorApplication.isCompiling ||
                EditorApplication.isPlayingOrWillChangePlaymode)
                return;

            if (long.TryParse(SessionState.GetString(ImportKey, ""), out long importDeadline))
            {
                if (HasTmpEssentials())
                    Finish();
                else if (DateTime.UtcNow.Ticks > importDeadline)
                    Finish("TextMesh Pro Essential Resources import did not produce the expected assets.");
                return;
            }

            _checking = true;
            _deadline = EditorApplication.timeSinceStartup + 180;
            int generation = ++_generation;
            PackageInventory.Refresh(() =>
            {
                if (generation == _generation)
                    CheckDependencies();
            });
        }

        private static void CheckDependencies()
        {
            _checking = false;
            try
            {
                if (!PackageInventory.IsReady)
                {
                    Finish(PackageInventory.ErrorMessage ?? "Could not read installed packages.");
                    return;
                }

                var catalog = PackageInventory.ReadCatalog();
                if (!catalog.Validate(out string reason))
                {
                    Finish(reason);
                    return;
                }

                if (SessionState.GetBool(ApiKey, false))
                    ConfigureInput();

                var missing = catalog.required.Where(item => PackageInventory.Find(item.id) == null).ToArray();
                if (missing.Length > 0)
                {
                    if (SessionState.GetBool(AttemptKey, false))
                    {
                        Finish("Package installation did not complete: " + string.Join(", ", missing.Select(item => item.id)));
                        return;
                    }

                    //패키지 설치 중 domain reload가 일어나도 같은 요청을 반복하지 않음
                    SessionState.SetBool(AttemptKey, true);
                    _deadline = EditorApplication.timeSinceStartup + 180;
                    _request = Client.AddAndRemove(missing.Select(item => item.spec).ToArray(), Array.Empty<string>());
                    return;
                }

                foreach (var item in catalog.required)
                {
                    if (!PackageInventory.IsSatisfied(item, out string status))
                        Debug.LogWarning("[UnityDevTool Installer] Preserving " + item.displayName + ": " + status);
                }

                if (SessionState.GetBool(ApiKey, false))
                {
                    var rows = ApiLevelPlan.Read();
                    if (!ApiLevelPlan.IsPass(rows) && !ApiLevelWriter.Apply(rows, out string report))
                    {
                        Finish("Could not set .NET Framework. " + report);
                        return;
                    }
                    if (!InputDefinePlan.Apply(out string inputReport))
                    {
                        Finish("Could not apply input defines. " + inputReport);
                        return;
                    }
                    SessionState.EraseBool(ApiKey);
                }

                ImportTmpEssentials();
            }
            catch (Exception error)
            {
                Finish(error.GetBaseException().Message);
            }
        }

        private static void ConfigureInput()
        {
            if (InputDefinePlan.ReadHandler() != 0)
                return;

            var settings = ProfileAccess6000.ReadGlobal();
            if (EditorUtility.IsDirty(settings))
                throw new InvalidOperationException("PlayerSettings contains unsaved changes.");

            using var serialized = new SerializedObject(settings);
            var handler = serialized.FindProperty("activeInputHandler");
            handler.intValue = 2;
            serialized.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(settings);
            AssetDatabase.SaveAssets();
            SessionState.SetBool(RestartKey, true);
        }

        private static void ImportTmpEssentials()
        {
            if (HasTmpEssentials())
            {
                Finish();
                return;
            }

            if (Directory.Exists("Assets/TextMesh Pro") || HasAsset(TmpSettingsGuid) || HasAsset(TmpFontGuid))
            {
                Finish("An incomplete TextMesh Pro Essentials import already exists. Review it before importing.");
                return;
            }

            var ugui = PackageInfo.FindForAssetPath("Packages/com.unity.ugui/package.json");
            string archive = ugui == null ? null : Path.Combine(
                ugui.resolvedPath, "Package Resources", "TMP Essential Resources.unitypackage");
            if (archive == null || !File.Exists(archive))
            {
                Finish("TMP Essential Resources archive was not found in uGUI.");
                return;
            }

            //Import에서 domain reload가 일어나도 같은 리소스를 다시 가져오지 않음
            SessionState.SetString(ImportKey, DateTime.UtcNow.AddSeconds(60).Ticks.ToString());
            AssetDatabase.ImportPackage(archive, false);
        }

        private static bool HasTmpEssentials() => HasAsset(TmpSettingsGuid) && HasAsset(TmpFontGuid);

        private static bool HasAsset(string guid) => !string.IsNullOrEmpty(AssetDatabase.GUIDToAssetPath(guid));

        private static void Finish(string error = null)
        {
            EditorApplication.update -= Tick;
            SessionState.EraseBool(StateKey);
            SessionState.EraseBool(ApiKey);
            SessionState.EraseBool(AttemptKey);
            SessionState.EraseString(ImportKey);
            _request = null;
            _checking = false;
            _generation++;
            if (SessionState.GetBool(RestartKey, false))
            {
                SessionState.EraseBool(RestartKey);
                Debug.Log("[UnityDevTool Installer] Restart Unity to activate Both input backends.");
            }
            if (error == null)
                Debug.Log("[UnityDevTool Installer] Dependency preparation complete.");
            else
                Debug.LogError("[UnityDevTool Installer] " + PackageQueue.Redact(error));
        }
    }
}
