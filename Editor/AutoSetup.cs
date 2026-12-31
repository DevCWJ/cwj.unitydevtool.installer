using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using UnityEditor;
using CWJ.InstallerAppr;

namespace CWJ.UnityDevToolSetup
{
    /// <summary>
    /// 값은 창에 표시하는 번호이자 실행 순서
    /// 사람이 풀어야 하는 항목과 금방 끝나는 설정을 앞에, 오래 걸리는 설치를 뒤에 둠
    /// </summary>
    internal enum SetupStep
    {
        None = 0,
        Git = 1,
        ApiLevel = 2,
        Root = 3,
        Packages = 4,
        InputDefine = 5,
        TmpEssentials = 6,
        Tool = 7,
    }

    /// <summary>
    /// 남은 세팅과 설치를 순서대로 진행, 창이 닫혀 있어도 계속됨
    /// domain reload가 Task를 끊으므로 매번 프로젝트의 실제 상태에서 다음 단계를 다시 구함
    /// </summary>
    [InitializeOnLoad]
    internal static class AutoSetup
    {
        internal const int StepCount = 7;
        private const string RunningKey = "CWJ.UnityDevToolSetup.AutoSetup";
        private const string StepKey = RunningKey + ".Step";
        private const string AttemptKey = RunningKey + ".Attempted.";
        private const string GitKey = RunningKey + ".GitChecked";
        private const string RootKey = RunningKey + ".Root";
        private const string StartKey = RunningKey + ".StartTicks";
        private const string FailureKey = RunningKey + ".Failure";

        private const int PollMs = 200;
        private const double QuietSeconds = 1;
        private const double RequestTimeoutSeconds = 600;
        private const double ApprovalSettleSeconds = 2;

        private static bool _isLooping;
        private static bool _isApproving;

        internal static bool IsRunning => SessionState.GetBool(RunningKey, false);

        /// <summary>
        /// 화면 표시용, 다음에 할 단계는 FindNextStep으로 정함
        /// </summary>
        internal static SetupStep CurrentStep => (SetupStep)SessionState.GetInt(StepKey, 0);

        /// <summary>
        /// 마지막 실행이 멈춘 원인, 없으면 빈 문자열
        /// </summary>
        internal static string Failure => SessionState.GetString(FailureKey, "");

        internal static bool IsWaitingForCode => IsRunning && _isApproving &&
            !Approval.IsChecking && !Approval.CanInstall && Approval.RequiresCode;

        /// <summary>
        /// 자동 설치를 시작한 UTC 시각
        /// </summary>
        internal static long StartTicks
        {
            get
            {
                long.TryParse(SessionState.GetString(StartKey, ""), out long start);
                return start;
            }
        }

        /// <summary>
        /// 게이지에 표시할 단계 번호, 아직 정해지지 않았으면 1
        /// </summary>
        internal static int DisplayStep => Math.Max(1, (int)CurrentStep);

        /// <summary>
        /// 창에서 고른 Root, 고르지 않았으면 프로젝트에서 찾은 Root, 없으면 null
        /// </summary>
        internal static string RootPath
        {
            get
            {
                string path = SessionState.GetString(RootKey, "");
                return RootFolder.IsRoot(path) ? path : RootFolder.Find();
            }
        }

        static AutoSetup()
        {
            EditorApplication.delayCall += Resume;
        }

        internal static string GetTitle(SetupStep step) => step switch
        {
            SetupStep.Git => "1. Git",
            SetupStep.ApiLevel => "2. API Compatibility Level",
            SetupStep.Root => "3. Root",
            SetupStep.Packages => "4. Required Packages",
            SetupStep.InputDefine => "5. Input Define",
            SetupStep.TmpEssentials => "6. TMP Essential Resources",
            SetupStep.Tool => "7. UnityDevTool",
            _ => "",
        };

        /// <summary>
        /// Unity나 다른 작업이 끝나기를 기다려야 하는 이유
        /// </summary>
        /// <returns>기다릴 것이 없으면 null</returns>
        internal static string GetWaitReason()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
                return "Play 모드 종료 대기 중";
            if (EditorApplication.isCompiling)
                return "컴파일 중";
            if (PackageQueue.IsBusy)
                return "패키지 설치 중";
            if (ProjectPreparation.IsRunning)
                return "필수 패키지와 TMP 리소스 준비 중";
            if (EditorApplication.isUpdating)
                return "Import 중";
            return PackageInventory.IsRefreshing ? "패키지 목록 확인 중" : null;
        }

        /// <summary>
        /// 아직 끝나지 않은 첫 단계를 구함, PackageInventory.IsReady일 때만 정확함
        /// </summary>
        /// <param name="catalog">필수 패키지와 본체 정보</param>
        /// <param name="apiRows">ApiLevelPlan.Read 결과</param>
        /// <param name="inputRows">InputDefinePlan.Read 결과</param>
        /// <param name="hasCache">Root에 EditorCache가 준비됐는지 여부</param>
        /// <returns>모두 끝났으면 None</returns>
        internal static SetupStep FindNextStep(SetupCatalog catalog, List<ApiLevelRow> apiRows,
            List<InputDefineRow> inputRows, bool hasCache)
        {
            bool isToolInstalled = PackageInventory.Find(catalog.toolId) != null;
            bool hasAllPackages = catalog.required.All(package => PackageInventory.IsSatisfied(package, out _));

            if (!(isToolInstalled && hasAllPackages) && !SessionState.GetBool(GitKey, false))
                return SetupStep.Git;
            if (!ApiLevelPlan.IsPass(apiRows))
                return SetupStep.ApiLevel;
            //설치된 본체의 EditorCache는 본체가 관리함
            if (!isToolInstalled && !hasCache)
                return SetupStep.Root;
            if (!hasAllPackages)
                return SetupStep.Packages;
            if (inputRows.Any(row => row.IsNeeded || row.BlockReason != null))
                return SetupStep.InputDefine;
            if (isToolInstalled)
                return SetupStep.None;
            //TMP는 가져오지 못해도 설치를 막지 않으므로 한 번 시도했으면 건너뜀
            bool needsTmp = TmpEssentials.IsImporting || !TmpEssentials.IsReady;
            return needsTmp && !IsAttempted(SetupStep.TmpEssentials) ? SetupStep.TmpEssentials : SetupStep.Tool;
        }

        /// <summary>
        /// 이전 시도 기록을 지우고 남은 단계부터 시작
        /// </summary>
        /// <param name="rootPath">창에서 고른 Root, 없으면 null</param>
        internal static void Start(string rootPath)
        {
            if (IsRunning)
            {
                return;
            }
            for (int i = 1; i <= StepCount; i++)
            {
                SessionState.EraseBool(AttemptKey + i);
            }
            SessionState.EraseBool(GitKey);
            SessionState.EraseInt(StepKey);
            SessionState.EraseString(FailureKey);
            SessionState.SetString(RootKey, rootPath ?? "");
            SessionState.SetString(StartKey, DateTime.UtcNow.Ticks.ToString());
            SessionState.SetBool(RunningKey, true);
            SetupLog.Add("자동 설치 시작");
            PackageInventory.Refresh(null);
            Run();
        }

        internal static void Stop()
        {
            if (!IsRunning)
            {
                return;
            }
            SessionState.EraseBool(RunningKey);
            SetupLog.Add("중지함, 다음 단계로 넘어가지 않습니다.");
            if (PackageQueue.IsBusy)
            {
                SetupLog.Add("이미 보낸 패키지 요청은 취소할 수 없어 끝까지 진행됩니다.");
            }
        }

        private static void Resume()
        {
            if (IsRunning)
            {
                Run();
            }
        }

        private static async void Run()
        {
            WaitTips.Download();
            //Stop 직후 다시 시작하면 아직 끝나지 않은 루프가 이어서 진행함
            if (_isLooping)
            {
                return;
            }
            _isLooping = true;
            try
            {
                while (await WaitForIdle())
                {
                    if (PackageInventory.IsReady)
                    {
                        await RunNextStep();
                    }
                    else if (PackageInventory.ErrorMessage != null)
                    {
                        Fail("패키지 목록을 읽지 못했습니다. " + PackageInventory.ErrorMessage);
                    }
                    else
                    {
                        PackageInventory.Refresh(null);
                    }
                }
            }
            catch (Exception ex)
            {
                Fail(ex.GetBaseException().Message);
            }
            finally
            {
                _isLooping = false;
            }
        }

        /// <summary>
        /// 컴파일, import, 패키지 작업이 모두 끝나고 잠시 유지될 때까지 기다림
        /// 패키지 설치와 컴파일 시작 사이에는 아무 작업도 없는 것처럼 보이는 순간이 있음
        /// </summary>
        /// <returns>중지되었거나 요청 시간이 초과되면 false</returns>
        private static async Task<bool> WaitForIdle()
        {
            string lastReason = null;
            double busyTime = EditorApplication.timeSinceStartup;
            double requestStart = busyTime;
            while (IsRunning)
            {
                double now = EditorApplication.timeSinceStartup;
                string reason = GetWaitReason();
                if (reason != null)
                {
                    busyTime = now;
                    if (reason != lastReason)
                    {
                        SetupLog.Add(reason);
                        lastReason = reason;
                    }
                }
                else if (now - busyTime >= QuietSeconds)
                {
                    return true;
                }

                if (!PackageQueue.IsBusy)
                {
                    requestStart = now;
                }
                else if (now - requestStart > RequestTimeoutSeconds)
                {
                    Fail("패키지 요청이 10분 넘게 끝나지 않았습니다. 요청은 취소할 수 없어 Unity 안에서 계속됩니다.\n" +
                        "네트워크를 확인하고, 계속 끝나지 않으면 Unity Editor를 다시 실행하세요.");
                    return false;
                }
                await Task.Delay(PollMs);
            }
            return false;
        }

        private static async Task RunNextStep()
        {
            var catalog = PackageInventory.ReadCatalog();
            catalog.toolSpec = InstallerSource.ResolveToolSpec(catalog.toolSpec);
            if (!catalog.Validate(out string invalidReason))
            {
                Fail(invalidReason);
                return;
            }
            var apiRows = ApiLevelPlan.Read();
            string rootPath = RootPath;
            string cacheDirectory = rootPath == null ? null
                : EditorCacheSetup.GetDirectory(rootPath, RootFolder.FindExistingCache());

            var previous = CurrentStep;
            var step = FindNextStep(catalog, apiRows, InputDefinePlan.Read(), EditorCacheSetup.IsReady(cacheDirectory));
            bool isSkipped = previous == SetupStep.TmpEssentials && !TmpEssentials.IsReady;
            if (previous != SetupStep.None && !isSkipped && (step == SetupStep.None || step > previous))
            {
                SetupLog.Add(GetTitle(previous) + " 완료");
            }
            if (step == SetupStep.None)
            {
                SessionState.EraseBool(RunningKey);
                SetupLog.Add("설치 완료, 걸린 시간 " + WaitState.FormatElapsed(StartTicks));
                return;
            }

            SessionState.SetInt(StepKey, (int)step);
            if (IsAttempted(step))
            {
                FailIncomplete(step, catalog);
                return;
            }

            SetupLog.Add(GetTitle(step) + " 진행");
            switch (step)
            {
                case SetupStep.Git:
                    await CheckGit(catalog);
                    break;
                case SetupStep.ApiLevel:
                    MarkAttempted(step);
                    SetApiLevel(apiRows);
                    break;
                case SetupStep.Root:
                    MarkAttempted(step);
                    PrepareRoot(rootPath, cacheDirectory);
                    break;
                case SetupStep.Packages:
                    MarkAttempted(step);
                    var missing = catalog.required.Where(package => !PackageInventory.IsSatisfied(package, out _)).ToArray();
                    PackageQueue.Add(missing.Select(package => package.id).ToArray(),
                        missing.Select(package => package.spec).ToArray(), null);
                    break;
                case SetupStep.InputDefine:
                    MarkAttempted(step);
                    if (!InputDefinePlan.Apply(out string report))
                    {
                        FailSettings(report);
                    }
                    break;
                case SetupStep.TmpEssentials:
                    await ImportTmp();
                    break;
                case SetupStep.Tool:
                    await InstallTool(catalog, rootPath);
                    break;
            }
        }

        //실행한 단계가 domain reload 뒤에도 미완료일 때 같은 작업을 반복하지 않게 함
        private static void MarkAttempted(SetupStep step) => SessionState.SetBool(AttemptKey + (int)step, true);

        private static bool IsAttempted(SetupStep step) => SessionState.GetBool(AttemptKey + (int)step, false);

        private static async Task CheckGit(SetupCatalog catalog)
        {
            GitAccess.Check(catalog.toolSpec, null);
            while (IsRunning && GitAccess.IsChecking)
            {
                await Task.Delay(PollMs);
            }
            if (!IsRunning)
            {
                return;
            }
            if (!GitAccess.IsInstalled)
            {
                Fail(GitAccess.InstallHint);
            }
            else if (GitAccess.AccessError != null)
            {
                Fail(GitAccess.AccessError + "\n1. Git에 표시된 명령을 터미널에서 실행해 확인하세요.");
            }
            else
            {
                SessionState.SetBool(GitKey, true);
            }
        }

        private static void SetApiLevel(List<ApiLevelRow> rows)
        {
            var blocked = rows.FirstOrDefault(row => row.IsBlocked);
            if (blocked != null)
            {
                FailSettings(blocked.OwnerName + " / " + blocked.BlockReason);
            }
            else if (!ApiLevelWriter.Apply(rows, out string report))
            {
                FailSettings(report);
            }
        }

        private static void PrepareRoot(string rootPath, string cacheDirectory)
        {
            if (rootPath == null)
            {
                rootPath = RootFolder.StandardPath;
                Directory.CreateDirectory(rootPath);
                AssetDatabase.ImportAsset(rootPath);
                SetupLog.Add(rootPath + " 폴더 생성");
                cacheDirectory = EditorCacheSetup.GetDirectory(rootPath, RootFolder.FindExistingCache());
            }
            EditorCacheSetup.Ensure(cacheDirectory);
        }

        /// <summary>
        /// 실패하면 원인만 로그에 남기고 다음 단계로 넘어감
        /// domain reload로 끊기면 다시 요청하지 않고 결과만 기다림
        /// </summary>
        private static async Task ImportTmp()
        {
            string error = null;
            if (TmpEssentials.IsImporting || TmpEssentials.TryImport(out error))
            {
                //Stop을 눌러도 이미 요청한 Import는 끝까지 확인함
                while (GetWaitReason() != null || !TmpEssentials.TryFinish(out error))
                {
                    await Task.Delay(PollMs);
                }
            }
            MarkAttempted(SetupStep.TmpEssentials);
            if (error != null)
            {
                SetupLog.AddError(error);
                SetupLog.Add("TMP Essential Resources 없이 계속 진행합니다.");
            }
        }

        private static async Task InstallTool(SetupCatalog catalog, string rootPath)
        {
            if (EditorUtility.scriptCompilationFailed)
            {
                Fail("컴파일 오류가 있어 UnityDevTool을 설치하지 않았습니다. Console의 오류를 먼저 해결하세요.");
                return;
            }

            var productGuid = PlayerSettings.productGUID;
            _isApproving = true;
            try
            {
                SetupLog.Add("설치 권한 확인 중");
                Approval.RequestInstallerApproval();
                if (!await WaitForApproval(productGuid))
                {
                    return;
                }
            }
            finally
            {
                _isApproving = false;
            }

            if (!RequestToolInstall(catalog, rootPath, null, out string error))
            {
                Fail("Root 경로를 저장하지 못했습니다. " + error);
            }
        }

        /// <summary>
        /// 권한이 확인될 때까지 기다림, 활성화 코드가 필요하면 입력을 기다림
        /// </summary>
        /// <param name="productGuid">권한을 요청한 시점의 productGUID</param>
        /// <returns>설치할 수 있으면 true, 중지/실패하거나 처음부터 다시 확인해야 하면 false</returns>
        private static async Task<bool> WaitForApproval(Guid productGuid)
        {
            bool hasAskedCode = false;
            double lastActive = EditorApplication.timeSinceStartup;
            //기다리는 동안 컴파일이 시작되거나 productGUID가 바뀌면 루프로 돌아가 다시 요청함
            while (IsRunning && GetWaitReason() == null && productGuid == PlayerSettings.productGUID)
            {
                double now = EditorApplication.timeSinceStartup;
                if (Approval.IsChecking)
                {
                    lastActive = now;
                }
                else if (Approval.IsConfigured && Approval.CanInstall)
                {
                    return true;
                }
                else if (Approval.IsConfigured && Approval.RequiresCode)
                {
                    lastActive = now;
                    if (!hasAskedCode)
                    {
                        SetupLog.Add("활성화 코드 입력 대기 중");
                        hasAskedCode = true;
                    }
                }
                //요청 직후 IsChecking이 켜지기 전의 상태를 실패로 보지 않게 잠시 기다림
                else if (now - lastActive > ApprovalSettleSeconds)
                {
                    Fail(string.IsNullOrEmpty(Approval.Status) ? "설치 권한을 확인하지 못했습니다." : Approval.Status);
                    return false;
                }
                await Task.Delay(PollMs);
            }
            return false;
        }

        /// <summary>
        /// Root를 저장하고 본체 설치를 요청, 권한 확인이 끝난 뒤에만 호출할 것
        /// </summary>
        /// <param name="catalog">본체 id와 주소</param>
        /// <param name="rootPath">저장할 Root 경로</param>
        /// <param name="onDone">설치가 끝나면 호출, domain reload가 일어나면 호출되지 않음</param>
        /// <param name="error">Root를 저장하지 못한 원인</param>
        /// <returns>설치를 요청했으면 true</returns>
        internal static bool RequestToolInstall(SetupCatalog catalog, string rootPath, Action onDone, out string error)
        {
            try
            {
                RootFolder.Save(rootPath);
            }
            catch (Exception ex)
            {
                error = ex.Message;
                return false;
            }
            error = null;
            MarkAttempted(SetupStep.Tool);
            Approval.MarkInstalling();
            PackageQueue.Add(new[] { catalog.toolId }, new[] { catalog.toolSpec }, onDone);
            return true;
        }

        private static void FailIncomplete(SetupStep step, SetupCatalog catalog)
        {
            bool isPackageStep = step == SetupStep.Packages || step == SetupStep.Tool;
            if (isPackageStep && PackageQueue.LastError != null)
            {
                //원인은 PackageQueue가 이미 로그에 남김
                Halt(PackageQueue.LastError);
                return;
            }
            string detail = "";
            if (step == SetupStep.Packages)
            {
                foreach (var package in catalog.required)
                {
                    if (!PackageInventory.IsSatisfied(package, out string status))
                    {
                        detail += "\n" + package.displayName + " / " + status;
                    }
                }
            }
            Fail(GetTitle(step) + " 항목을 실행했지만 완료되지 않았습니다." + detail);
        }

        private static void FailSettings(string report)
        {
            Fail(report + "\nFile > Save Project로 저장하고 설정 파일이 읽기 전용인지 확인하세요.");
        }

        private static void Fail(string reason)
        {
            SetupLog.AddError(reason);
            Halt(reason);
        }

        private static void Halt(string reason)
        {
            SessionState.EraseBool(RunningKey);
            SessionState.SetString(FailureKey, reason);
            SetupLog.Add("자동 설치를 멈췄습니다.");
        }
    }
}
