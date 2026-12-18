using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.Build;
#if UNITY_6000_0_OR_NEWER
using UnityEditor.Build.Profile;
#endif

namespace CWJ.UnityDevToolSetup
{
    internal sealed class ApiLevelRow
    {
        internal string OwnerName, TargetName, BlockReason;
        internal bool IsInherited, IsBlocked;
        internal ApiCompatibilityLevel Current;
        internal bool IsMatch => !IsBlocked && (int)Current == (int)ApiLevelPlan.Expected;
#if UNITY_6000_0_OR_NEWER
        internal BuildProfile Profile;
        internal PlayerSettings Settings;
#endif
    }

    internal static class ApiLevelPlan
    {
        internal const ApiCompatibilityLevel Expected = ApiCompatibilityLevel.NET_Unity_4_8;
        internal const string DefaultOwner = "Default PlayerSettings";
        internal const string Scalar = "(default)";

        internal static bool IsPass(List<ApiLevelRow> rows) =>
            rows.Count > 0 && rows.All(row => row.IsMatch);

        internal static List<ApiLevelRow> Read()
        {
            var rows = new List<ApiLevelRow>();
            string owner = DefaultOwner;
            try
            {
                var extras = SetupCatalog.Read().extraTargets;
                var profileTargets = new List<string>();
#if UNITY_6000_0_OR_NEWER
                if (!ProfileAccess6000.Bind(out var reason))
                {
                    throw new InvalidOperationException(reason);
                }
                var profiles = ProfileAccess6000.Enumerate().ToList();
                var active = BuildProfile.GetActiveBuildProfile();
                if (active && !profiles.Contains(active))
                {
                    throw new InvalidOperationException("Active profile missing.");
                }
                var global = ProfileAccess6000.ReadGlobal();
                foreach (var profile in profiles)
                {
                    owner = AssetDatabase.GetAssetPath(profile);
                    try
                    {
                        var name = TargetPlan.From(ProfileAccess6000.Target(profile), ProfileAccess6000.Subtarget(profile)).TargetName;
                        profileTargets.Add(name);
                        var settings = ProfileAccess6000.ReadOverride(profile);
                        AddRows(rows, owner, profile, settings ? settings : global, new[] { name }, !settings);
                    }
                    catch (Exception ex)
                    {
                        Block(rows, owner, ex);
                    }
                }
#endif
                owner = DefaultOwner;
                var targets = TargetPlan.Resolve(profileTargets, extras);
#if UNITY_6000_0_OR_NEWER
                AddRows(rows, owner, null, global, targets, false);
#else
                foreach (var name in targets)
                {
                    rows.Add(new ApiLevelRow { OwnerName = owner, TargetName = name,
                        Current = PlayerSettings.GetApiCompatibilityLevel(TargetPlan.Named(name)) });
                }
#endif
            }
            catch (Exception ex)
            {
                Block(rows, owner, ex);
            }
            return rows.OrderBy(row => row.OwnerName != DefaultOwner).ToList();
        }

        private static void Block(List<ApiLevelRow> rows, string owner, Exception ex)
        {
            rows.Add(new ApiLevelRow { OwnerName = owner, IsBlocked = true, BlockReason = ex.GetBaseException().Message });
        }

#if UNITY_6000_0_OR_NEWER
        internal static Dictionary<string, SerializedProperty> Properties(SerializedObject obj)
        {
            var scalar = obj.FindProperty("apiCompatibilityLevel");
            var map = obj.FindProperty("apiCompatibilityLevelPerPlatform");
            if (!IsNumber(scalar) || map == null || !map.isArray)
            {
                throw new InvalidOperationException("Unexpected API level properties.");
            }
            var values = new Dictionary<string, SerializedProperty> { { Scalar, scalar } };
            for (int i = 0; i < map.arraySize; i++)
            {
                var entry = map.GetArrayElementAtIndex(i);
                var key = entry.FindPropertyRelative("first");
                var value = entry.FindPropertyRelative("second");
                if (key?.propertyType != SerializedPropertyType.String || !IsNumber(value))
                {
                    throw new InvalidOperationException("Unexpected API level map entry.");
                }
                //NamedBuildTarget에 없는 옛 플랫폼 키도 그대로 다룸
                values[key.stringValue] = value;
            }
            return values;
        }

        private static bool IsNumber(SerializedProperty value) =>
            value?.propertyType == SerializedPropertyType.Integer || value?.propertyType == SerializedPropertyType.Enum;

        private static void AddRows(List<ApiLevelRow> rows, string owner, BuildProfile profile,
            PlayerSettings settings, IEnumerable<string> targets, bool isInherited)
        {
            using var obj = new SerializedObject(settings);
            var values = Properties(obj);
            foreach (var name in isInherited ? targets : values.Keys.Union(targets))
            {
                var value = values.TryGetValue(name, out var entry) ? entry : values[Scalar];
                var row = new ApiLevelRow { OwnerName = owner, Profile = profile, Settings = settings,
                    TargetName = name, Current = (ApiCompatibilityLevel)value.intValue, IsInherited = isInherited };
                if (!row.IsMatch && !isInherited && (EditorUtility.IsDirty(settings) ||
                    (profile && (EditorUtility.IsDirty(profile) || !AssetDatabase.IsOpenForEdit(profile)))))
                {
                    row.IsBlocked = true;
                    row.BlockReason = "Unsaved or read-only settings.";
                }
                rows.Add(row);
            }
        }
#endif
    }
}
