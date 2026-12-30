using System;
using System.Linq;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEditor.PackageManager;
using UnityEditor.PackageManager.Requests;
using CWJ.InstallerAppr;

namespace CWJ.UnityDevToolSetup
{
    [InitializeOnLoad]
    internal static class PackageQueue
    {
        //요청한 패키지 id를 ;로 이어 저장, 비어 있지 않으면 진행 중
        private const string PendingKey = "CWJ.UnityDevToolSetup.PendingId";
        private static AddAndRemoveRequest _request;
        private static Action _onDone;
        internal static bool IsBusy => SessionState.GetString(PendingKey, "").Length > 0;
        internal static string LastError { get; private set; }
        private static string[] _targetIds = Array.Empty<string>();

        static PackageQueue()
        {
            EditorApplication.delayCall += RestoreAfterReload;
        }

        /// <summary>
        /// 마지막 요청에 포함된 패키지인지 확인, LastError를 어디에 표시할지 정할 때 사용
        /// </summary>
        /// <param name="id">패키지 id</param>
        internal static bool HasTarget(string id) => _targetIds.Contains(id);

        internal static string Redact(string message) => Regex.Replace(message, @"://[^\s/]*@", "://");

        //domain reload가 request를 지우므로 설치 여부는 패키지 목록으로 판단
        private static void RestoreAfterReload()
        {
            if (!IsBusy)
            {
                return;
            }
            _targetIds = SessionState.GetString(PendingKey, "").Split(';');
            PackageInventory.Refresh(() =>
            {
                if (!PackageInventory.IsReady)
                {
                    LastError = PackageInventory.ErrorMessage;
                }
                else
                {
                    var missing = _targetIds.Where(id => PackageInventory.Find(id) == null).ToArray();
                    if (missing.Length > 0)
                    {
                        LastError = "패키지 설치가 중단되었습니다. 다시 시도하세요. " + string.Join(", ", missing);
                        Approval.ClearInstalling();
                    }
                }
                Complete();
            });
        }

        /// <summary>
        /// 여러 패키지를 요청 한 번으로 설치, resolve와 domain reload도 한 번만 일어남
        /// </summary>
        /// <param name="ids">설치할 패키지 id</param>
        /// <param name="specs">ids와 같은 순서의 버전이나 git 주소</param>
        /// <param name="onDone">끝나면 호출, domain reload가 일어나면 호출되지 않음</param>
        internal static void Add(string[] ids, string[] specs, Action onDone)
        {
            if (IsBusy)
            {
                return;
            }
            LastError = null;
            _targetIds = ids;
            _onDone = onDone;
            string names = string.Join(", ", ids);
            SessionState.SetString(PendingKey, string.Join(";", ids));
            SetupLog.Add("패키지 설치 요청 : " + names);
            try
            {
                if (ids.Contains(PackageInventory.InputSystemId) && InputDefinePlan.ReadHandler() == 0)
                {
                    Finish("Old 입력 설정에서는 Input System을 설치하지 않습니다.");
                    return;
                }
                _request = Client.AddAndRemove(specs, Array.Empty<string>());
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
            PackageInventory.Refresh(Complete);
        }

        private static void Complete()
        {
            SessionState.EraseString(PendingKey);
            if (LastError == null)
            {
                SetupLog.Add("패키지 설치 완료 : " + string.Join(", ", _targetIds));
            }
            else
            {
                SetupLog.AddError(LastError);
            }
            var done = _onDone;
            _onDone = null;
            done?.Invoke();
        }
    }
}
