using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEditor.PackageManager;
using UnityEditor.PackageManager.Requests;

namespace CWJ.UnityDevToolSetup
{
    internal static class PackageInventory
    {
        private static ListRequest _request;
        private static PackageCollection _packages;
        private static Action _onDone;
        internal static string ErrorMessage { get; private set; }
        internal static bool IsReady => _packages != null;

        internal static SetupCatalog ReadCatalog()
        {
            var catalog = SetupCatalog.Read();
            var required = catalog.required?.ToList();
            if (required != null)
            {
                AddRequiredPackages(required);
                if (InputDefinePlan.ReadHandler() == 0)
                    required.RemoveAll(item => item?.id == InputSystemId);
                catalog.required = required.ToArray();
            }
            return catalog;
        }

        internal const string InputSystemId = "com.unity.inputsystem";

        private static void AddRequiredPackages(List<SetupCatalog.Package> required)
        {
            //SetupCatalog.json 외에 프로젝트 조건에 따른 필수 패키지를 추가함
        }

        internal static void CancelCallback(Action callback) => _onDone -= callback;

        internal static void Refresh(Action onDone)
        {
            _onDone += onDone;
            if (_request != null)
            {
                return;
            }
            _packages = null;
            ErrorMessage = null;
            try
            {
                _request = Client.List(true, true);
                EditorApplication.update += Poll;
            }
            catch (Exception ex)
            {
                ErrorMessage = PackageQueue.Redact(ex.Message);
                Finish();
            }
        }

        private static void Poll()
        {
            if (!_request.IsCompleted)
            {
                return;
            }
            if (_request.Status == StatusCode.Success)
            {
                _packages = _request.Result;
            }
            else
            {
                ErrorMessage = PackageQueue.Redact(_request.Error?.message ?? "Package list failed.");
            }
            Finish();
        }

        private static void Finish()
        {
            EditorApplication.update -= Poll;
            _request = null;
            var done = _onDone;
            _onDone = null;
            done?.Invoke();
        }

        internal static UnityEditor.PackageManager.PackageInfo Find(string id) => _packages?.FirstOrDefault(p => p.name == id);

        private static bool TryVersion(string raw, out Version version)
        {
            string prefix = Regex.Match(raw ?? "", @"^\d+(?:\.\d+){0,3}").Value;
            if (!prefix.Contains("."))
            {
                prefix += ".0";
            }
            return Version.TryParse(prefix, out version);
        }

        internal static bool IsSatisfied(SetupCatalog.Package item, out string status) =>
            IsSatisfied(item, out status, out _);

        internal static bool IsSatisfied(SetupCatalog.Package item, out string status, out bool hide)
        {
            hide = false;
            var package = Find(item.id);
            if (package == null)
            {
                status = IsReady ? "Not installed" : ErrorMessage ?? "Checking...";
                return false;
            }
            if (TryVersion(package.version, out var current) && TryVersion(item.minVersion, out var minimum) && current < minimum)
            {
                status = $"Installed {package.version} < {item.minVersion}";
                return false;
            }
            hide = package.source == PackageSource.BuiltIn;
            status = hide ? null : $"Installed {package.version} ({package.source})";
            return true;
        }
    }
}
