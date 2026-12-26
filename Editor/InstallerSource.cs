using System;
using System.Text.RegularExpressions;
using PackageInfo = UnityEditor.PackageManager.PackageInfo;

namespace CWJ.UnityDevToolSetup
{
    /// <summary>
    /// Installer를 받은 서버와 같은 서버에서 본체를 받도록 주소를 정함
    /// 같은 서버의 같은 그룹에 cwj.unitydevtool 저장소가 있어야 함
    /// </summary>
    internal static class InstallerSource
    {
        private const string InstallerRepository = "cwj.unitydevtool.installer";
        private const string ToolRepository = "cwj.unitydevtool.git";

        /// <summary>
        /// Git 주소로 설치하지 않았으면 catalogSpec을 그대로 사용
        /// </summary>
        /// <param name="catalogSpec">SetupCatalog.json의 본체 주소</param>
        /// <returns>Package Manager에 넘길 본체 주소</returns>
        internal static string ResolveToolSpec(string catalogSpec)
        {
            return ResolveToolSpec(InstalledUrl(), catalogSpec);
        }

        internal static string ResolveToolSpec(string installedUrl, string catalogSpec)
        {
            if (installedUrl == null)
            {
                return catalogSpec;
            }
            var match = Regex.Match(installedUrl, @"\A(.*[/:])" + Regex.Escape(InstallerRepository) + @"(?:\.git)?/?\z",
                RegexOptions.IgnoreCase);
            return match.Success ? match.Groups[1].Value + ToolRepository : catalogSpec;
        }

        /// <summary>
        /// 브라우저에서 열 저장소 주소, 알 수 없으면 null
        /// </summary>
        internal static string WebUrl()
        {
            return WebUrl(InstalledUrl());
        }

        internal static string WebUrl(string installedUrl)
        {
            if (installedUrl == null)
            {
                return null;
            }
            string url = Regex.Replace(installedUrl, @"\Agit@([\w.-]+):", "ssh://git@$1/");
            if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || string.IsNullOrEmpty(uri.Host))
            {
                return null;
            }
            bool isWeb = uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps;
            string path = Regex.Replace(uri.AbsolutePath.TrimEnd('/'), @"\.git\z", "");
            //ssh 포트는 웹 주소와 달라 쓰지 않음
            return new UriBuilder(isWeb ? uri.Scheme : Uri.UriSchemeHttps, uri.Host, isWeb && !uri.IsDefaultPort ? uri.Port : -1, path)
                .Uri.AbsoluteUri;
        }

        private static string InstalledUrl()
        {
            var info = PackageInfo.FindForAssembly(typeof(InstallerSource).Assembly);
            string prefix = info?.name + "@";
            if (info == null || info.source != UnityEditor.PackageManager.PackageSource.Git ||
                !info.packageId.StartsWith(prefix, StringComparison.Ordinal))
            {
                return null;
            }
            string url = info.packageId.Substring(prefix.Length).Split('?', '#')[0];
            return url.StartsWith("git+", StringComparison.OrdinalIgnoreCase) ? url.Substring(4) : url;
        }
    }
}
