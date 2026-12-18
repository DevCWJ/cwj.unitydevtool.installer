#if UNITY_6000_0_OR_NEWER
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEditor.Build.Profile;

namespace CWJ.UnityDevToolSetup
{
    internal static class ProfileAccess6000
    {
        private static readonly Dictionary<string, MethodInfo> _methods = new Dictionary<string, MethodInfo>();
        private static bool _isBound;
        private static string _error;

        internal static bool Bind(out string reason)
        {
            if (!_isBound)
            {
                _isBound = true;
                try
                {
                    Add("get_buildTarget", typeof(BuildTarget));
                    Add("get_subtarget", typeof(StandaloneBuildSubtarget));
                    Add("get_playerSettings", typeof(PlayerSettings));
                    Add("HasSerializedPlayerSettings", typeof(bool));
                    Add("LoadPlayerSettings", typeof(void));
                    Add("SerializePlayerSettings", typeof(void));
                    Add("GetGlobalPlayerSettings", typeof(PlayerSettings), true);
                }
                catch (Exception ex)
                {
                    _error = ex.Message;
                }
            }
            reason = _error;
            return reason == null;
        }

        private static void Add(string name, Type result, bool isStatic = false)
        {
            var flags = BindingFlags.NonPublic | (isStatic ? BindingFlags.Static : BindingFlags.Instance);
            var method = typeof(BuildProfile).GetMethod(name, flags, null, Type.EmptyTypes, null);
            if (method == null || method.ReturnType != result)
            {
                throw new MissingMethodException(typeof(BuildProfile).FullName, name);
            }
            _methods.Add(name, method);
        }

        internal static IEnumerable<BuildProfile> Enumerate()
        {
            foreach (var guid in AssetDatabase.FindAssets("t:BuildProfile").Distinct())
            {
                var path = AssetDatabase.GUIDToAssetPath(guid);
                var profile = AssetDatabase.LoadAssetAtPath<BuildProfile>(path);
                if (!profile)
                {
                    throw new InvalidOperationException("Cannot load " + path);
                }
                yield return profile;
            }
        }

        internal static BuildTarget Target(BuildProfile profile) =>
            (BuildTarget)_methods["get_buildTarget"].Invoke(profile, null);

        internal static StandaloneBuildSubtarget Subtarget(BuildProfile profile) =>
            (StandaloneBuildSubtarget)_methods["get_subtarget"].Invoke(profile, null);

        internal static PlayerSettings ReadGlobal()
        {
            var settings = (PlayerSettings)_methods["GetGlobalPlayerSettings"].Invoke(null, null);
            if (!settings)
            {
                throw new InvalidOperationException("Global PlayerSettings unavailable.");
            }
            return settings;
        }

        internal static PlayerSettings ReadOverride(BuildProfile profile)
        {
            if (!(bool)_methods["HasSerializedPlayerSettings"].Invoke(profile, null))
            {
                return null;
            }
            var getter = _methods["get_playerSettings"];
            var settings = (PlayerSettings)getter.Invoke(profile, null);
            if (!settings)
            {
                _methods["LoadPlayerSettings"].Invoke(profile, null);
                settings = (PlayerSettings)getter.Invoke(profile, null);
            }
            if (!settings || settings == ReadGlobal())
            {
                throw new InvalidOperationException("Cannot identify override PlayerSettings.");
            }
            return settings;
        }

        internal static void Persist(BuildProfile profile)
        {
            _methods["SerializePlayerSettings"].Invoke(profile, null);
            EditorUtility.SetDirty(profile);
            AssetDatabase.SaveAssetIfDirty(profile);
        }
    }
}
#endif
