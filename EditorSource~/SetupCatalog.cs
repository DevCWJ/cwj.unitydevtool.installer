using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEditor;

namespace CWJ.UnityDevToolSetup
{
    [Serializable]
    internal sealed class SetupCatalog
    {
        [Serializable]
        internal sealed class Channel
        {
            public string name, toolSpec;
        }

        [Serializable]
        internal sealed class Package
        {
            public string id, displayName, source, spec, minVersion;
        }

        public int schemaVersion;
        public string channel, toolId;
        public Channel[] channels;
        public Package[] required;
        public string[] extraTargets;

        internal Channel Selected => channels?.FirstOrDefault(x => x != null && x.name == channel);

        internal static SetupCatalog Read()
        {
            const string guid = "1d3d675b33604e64bd24d87681ea6cce";
            string path = AssetDatabase.GUIDToAssetPath(guid);
            var asset = string.IsNullOrEmpty(path) ? null : AssetDatabase.LoadAssetAtPath<TextAsset>(path);
            if (!asset)
                throw new FileNotFoundException("SetupCatalog.json을 찾을 수 없습니다. Import 완료 후 Recheck를 눌러 주세요.");
            return JsonUtility.FromJson<SetupCatalog>(asset.text)
                ?? throw new InvalidDataException("SetupCatalog.json이 비어 있습니다.");
        }

        internal bool Validate(out string reason)
        {
            reason = "Unsupported catalog schema.";
            if (schemaVersion != 1)
            {
                return false;
            }
            reason = "Invalid channel or tool URL.";
            if (string.IsNullOrWhiteSpace(channel) || !IsGitSpec(Selected?.toolSpec))
            {
                return false;
            }
            reason = "Missing package ID or catalog array.";
            if (string.IsNullOrWhiteSpace(toolId) || required == null || extraTargets == null)
            {
                return false;
            }
            var ids = new HashSet<string> { toolId };
            foreach (var package in required)
            {
                reason = "Empty or duplicate package ID.";
                if (string.IsNullOrWhiteSpace(package?.id) || !ids.Add(package.id))
                {
                    return false;
                }
                reason = "Invalid package source or specification: " + package.id;
                if (package.source == "git" ? !IsGitSpec(package.spec) :
                    package.source != "registry" || (package.spec != package.id && package.spec != package.id + "@" + package.minVersion))
                {
                    return false;
                }
            }
            reason = null;
            return true;
        }

        /// <summary>
        /// https, ssh://git@host/path, git@host:path 형태를 받음
        /// ref가 없거나 URL에 비밀번호가 들어 있으면 거부함
        /// </summary>
        private static bool IsGitSpec(string spec)
        {
            if (string.IsNullOrWhiteSpace(spec) || spec.Contains("<"))
            {
                return false;
            }
            int hash = spec.LastIndexOf('#');
            if (hash <= 0 || hash == spec.Length - 1)
            {
                return false;
            }
            string url = spec.Substring(0, hash);
            if (Uri.TryCreate(url, UriKind.Absolute, out var uri) && uri.Host.Length > 0)
            {
                return !uri.UserInfo.Contains(":");
            }
            int at = url.IndexOf('@');
            int colon = url.IndexOf(':');
            return at > 0 && colon > at + 1 && colon < url.Length - 1 && !url.Contains(" ");
        }
    }
}
