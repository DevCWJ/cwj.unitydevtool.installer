using System;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEditor.PackageManager;
using UnityEditor.PackageManager.Requests;
using CWJ.InstallerApproval;

namespace CWJ.UnityDevToolSetup
{
    internal static class PackageQueue
    {
        private const string PendingKey = "CWJ.UnityDevToolSetup.PendingId";
        private static AddRequest _request;
        private static Action _onDone;
        internal static bool IsBusy { get; private set; }
        internal static string LastError { get; private set; }
        internal static string TargetId { get; private set; }

        internal static string Redact(string message) => Regex.Replace(message, @"://[^\s/]*@", "://");

        internal static void RestoreAfterReload()
        {
            var id = SessionState.GetString(PendingKey, "");
            if (IsBusy || id.Length == 0)
            {
                return;
            }
            TargetId = id;
            IsBusy = true;
            PackageInventory.Refresh(() =>
            {
                if (PackageInventory.IsReady && PackageInventory.Find(id) == null)
                {
                    LastError = "Install was interrupted. Press Install again.";
                    Approval.ClearInstalling();
                }
                SessionState.EraseString(PendingKey);
                IsBusy = false;
            });
        }

        internal static void Add(string id, string spec, Action onDone)
        {
            if (IsBusy)
            {
                return;
            }
            IsBusy = true;
            LastError = null;
            TargetId = id;
            _onDone = onDone;
            SessionState.SetString(PendingKey, id);
            try
            {
                if (id == PackageInventory.InputSystemId && InputDefinePlan.ReadHandler() == 0)
                {
                    Finish("Old 입력 설정에서는 Input System을 설치하지 않습니다.");
                    return;
                }
                _request = Client.Add(spec);
                EditorApplication.update += Poll;
            }
            catch (Exception ex)
            {
                Finish(ex.Message);
            }
        }

        private static void Poll()
        {
            if (_request.IsCompleted)
            {
                Finish(_request.Status == StatusCode.Success ? null : _request.Error?.message ?? "Install failed.");
            }
        }

        private static void Finish(string error)
        {
            EditorApplication.update -= Poll;
            _request = null;
            LastError = error == null ? null : Redact(error);
            if (error != null)
            {
                Approval.ClearInstalling();
            }
            SessionState.EraseString(PendingKey);
            PackageInventory.Refresh(() =>
            {
                IsBusy = false;
                var done = _onDone;
                _onDone = null;
                done?.Invoke();
            });
        }
    }
}
