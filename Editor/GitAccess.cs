using System;
using System.Diagnostics;
using System.Threading.Tasks;
using UnityEditor;

namespace CWJ.UnityDevToolSetup
{
    /// <summary>
    /// Package Manager가 쓰는 PATH의 git으로 설치 여부와 본체 저장소 읽기 권한을 확인함
    /// GUI 도구에만 로그인된 PC는 여기서 실패함
    /// </summary>
    internal static class GitAccess
    {
        private const int TimeoutMs = 20000;
        private const int TimedOut = -1;

        private static Task<Result> _task;
        private static Action _onDone;

        internal static bool IsChecking => _task != null;
        internal static bool HasResult { get; private set; }
        internal static string Version { get; private set; }
        internal static string AccessError { get; private set; }
        internal static string Url { get; private set; }
        internal static bool IsInstalled => Version != null;

        internal const string InstallHint = "git을 찾지 못했습니다.\nGit을 설치한 뒤 Unity Editor와 Unity Hub를 다시 실행하세요.";

        /// <summary>
        /// 로그인 창 없이 확인할 때 쓰는 명령, 사용자가 터미널에서 실행하면 로그인 창이 뜸
        /// </summary>
        internal static string LoginCommand => "git ls-remote " + Url + " HEAD";

        private struct Result
        {
            public string version;
            public string accessError;
        }

        /// <summary>
        /// git 설치와 spec 저장소의 읽기 권한을 백그라운드에서 확인함
        /// </summary>
        /// <param name="spec">Package Manager에 넘기는 git 주소</param>
        /// <param name="onDone">확인이 끝나면 main thread에서 호출됨, 이미 확인 중이면 그 결과로 호출됨</param>
        internal static void Check(string spec, Action onDone)
        {
            if (string.IsNullOrEmpty(spec))
            {
                return;
            }
            _onDone += onDone;
            if (IsChecking)
            {
                return;
            }
            int end = spec.IndexOfAny(new[] { '?', '#' });
            string url = end < 0 ? spec : spec.Substring(0, end);
            Url = url;
            _task = Task.Run(() => Read(url));
            EditorApplication.update += Poll;
        }

        private static void Poll()
        {
            if (!_task.IsCompleted)
            {
                return;
            }
            EditorApplication.update -= Poll;
            var result = _task.IsFaulted
                ? new Result { accessError = _task.Exception.GetBaseException().Message }
                : _task.Result;
            _task = null;
            Version = result.version;
            AccessError = result.accessError;
            HasResult = true;
            var done = _onDone;
            _onDone = null;
            done?.Invoke();
        }

        private static Result Read(string url)
        {
            var result = new Result();
            try
            {
                if (Run("--version", out string version, out _) != 0)
                {
                    return result;
                }
                result.version = version.Replace("git version", "").Trim();
            }
            catch (System.ComponentModel.Win32Exception)
            {
                //PATH에 git이 없음
                return result;
            }

            int code = Run("ls-remote \"" + url + "\" HEAD", out _, out string error);
            if (code != 0)
            {
                result.accessError = Describe(code, error);
            }
            return result;
        }

        private static string Describe(int code, string error)
        {
            if (code == TimedOut)
            {
                return "응답이 없습니다. 네트워크 연결을 확인하세요.";
            }
            if (error.IndexOf("SSL certificate", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return "서버 인증서를 확인하지 못했습니다. git의 인증서 설정이 필요합니다.";
            }
            if (error.IndexOf("Could not resolve host", StringComparison.OrdinalIgnoreCase) >= 0 ||
                error.IndexOf("Failed to connect", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return "저장소 서버에 연결하지 못했습니다. 네트워크 연결을 확인하세요.";
            }
            return "이 PC의 git에 저장소 읽기 권한이 없습니다.";
        }

        private static int Run(string arguments, out string output, out string error)
        {
            var info = new ProcessStartInfo("git", arguments)
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardInput = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
            };
            //확인 도중 로그인 창이나 입력 대기가 생기지 않게 함
            info.EnvironmentVariables["GIT_TERMINAL_PROMPT"] = "0";
            info.EnvironmentVariables["GCM_INTERACTIVE"] = "never";

            using var git = Process.Start(info);
            git.StandardInput.Close();
            var stdout = git.StandardOutput.ReadToEndAsync();
            var stderr = git.StandardError.ReadToEndAsync();
            if (!git.WaitForExit(TimeoutMs))
            {
                try
                {
                    git.Kill();
                }
                catch (InvalidOperationException)
                {
                    //Kill 직전에 끝난 경우
                }
                output = error = "";
                return TimedOut;
            }
            output = stdout.Result;
            error = stderr.Result;
            return git.ExitCode;
        }
    }
}
