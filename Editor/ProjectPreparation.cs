using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.PackageManager;
using UnityEditor.PackageManager.Requests;
using UnityEngine;

namespace CWJ.UnityDevToolSetup
{
    [InitializeOnLoad]
    internal static class ProjectPreparation
    {
        private const string StateKey = "CWJ.UnityDevToolSetup.Preparation";
        private const string AttemptKey = StateKey + ".Attempted";
        private const string Marker = "Library/CWJ.UnityDevToolSetup/AutomaticPreparation";

        private static AddAndRemoveRequest _request;
        private static bool _checking;
        private static int _generation;
        private static double _deadline;
        internal static bool IsRunning => SessionState.GetBool(StateKey, false);

        static ProjectPreparation()
        {
            EditorApplication.delayCall += Initialize;
        }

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
                File.WriteAllText(Marker, "Automatic preparation attempted. Use Auto Install in the UnityDevTool Installer window to retry.");
                Start();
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

        private static void Start()
        {
            SessionState.SetBool(StateKey, true);
            SetupLog.Add("필수 패키지와 TMP 리소스 준비 시작");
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

            if (TmpEssentials.IsImporting)
            {
                if (TmpEssentials.TryFinish(out string importError))
                    Finish(importError);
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
                    SetupLog.Add("패키지 설치 요청 : " + string.Join(", ", missing.Select(item => item.displayName)));
                    _request = Client.AddAndRemove(missing.Select(item => item.spec).ToArray(), Array.Empty<string>());
                    return;
                }

                foreach (var item in catalog.required)
                {
                    if (!PackageInventory.IsSatisfied(item, out string status))
                        Debug.LogWarning("[UnityDevTool Installer] Preserving " + item.displayName + ": " + status);
                }

                if (!InputDefinePlan.Apply(out var report))
                {
                    Finish(report);
                    return;
                }
                if (!TmpEssentials.TryImport(out string importError))
                    Finish(importError);
            }
            catch (Exception error)
            {
                Finish(error.GetBaseException().Message);
            }
        }

        private static void Finish(string error = null)
        {
            EditorApplication.update -= Tick;
            SessionState.EraseBool(StateKey);
            SessionState.EraseBool(AttemptKey);
            _request = null;
            _checking = false;
            _generation++;
            if (error == null)
                SetupLog.Add("필수 패키지와 TMP 리소스 준비 완료");
            else
                SetupLog.AddError(PackageQueue.Redact(error));
        }
    }
}
