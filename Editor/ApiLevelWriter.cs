using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
#if UNITY_6000_0_OR_NEWER
using UnityEditor.Build.Profile;
#endif

namespace CWJ.UnityDevToolSetup
{
    internal static class ApiLevelWriter
    {
        internal static bool Apply(List<ApiLevelRow> rows, out string report)
        {
            var messages = new List<string>();
            if (rows.Any(row => row.IsBlocked))
            {
                report = "Blocked. Recheck settings.";
                return false;
            }
            rows = ApiLevelPlan.Read();
            var blocked = rows.Where(row => row.IsBlocked).ToArray();
            if (blocked.Length > 0)
            {
                report = string.Join("\n", blocked.Select(row => row.OwnerName + ": " + row.BlockReason));
                return false;
            }
            var owners = rows.Where(row => !row.IsInherited && !row.IsMatch).GroupBy(row => row.OwnerName).ToList();
            for (int i = 0; i < owners.Count; i++)
            {
                var owner = owners[i];
                try
                {
                    if (owner.Key == ApiLevelPlan.DefaultOwner)
                    {
                        ApplyDefault(owner, rows);
                    }
#if UNITY_6000_0_OR_NEWER
                    else
                    {
                        ApplyOverride(owner.First());
                    }
#endif
                    messages.Add("Applied: " + owner.Key);
                }
                catch (Exception ex)
                {
                    messages.Add("Incomplete: " + owner.Key + ": " + ex.GetBaseException().Message);
                    messages.AddRange(owners.Skip(i + 1).Select(group => "Skipped: " + group.Key));
                    break;
                }
            }
            var after = ApiLevelPlan.Read();
            messages.AddRange(after.Where(row => !row.IsMatch).Select(row =>
                row.OwnerName + " / " + row.TargetName + ": " + (row.BlockReason ?? row.Current.ToString())));
            report = string.Join("\n", messages);
            return ApiLevelPlan.IsPass(after) && messages.All(line => !line.StartsWith("Incomplete:"));
        }

        private static void ApplyDefault(IEnumerable<ApiLevelRow> changes, List<ApiLevelRow> rows)
        {
#if UNITY_6000_0_OR_NEWER
            var settings = ProfileAccess6000.ReadGlobal();
            if (!BuildProfile.GetActiveBuildProfile() && !rows.Any(row => row.Profile && !row.IsInherited))
            {
                //없는 키는 scalar로 상속되므로 public setter에 넘기지 않음
                using var obj = new SerializedObject(settings);
                var keys = ApiLevelPlan.Properties(obj);
                foreach (var row in changes)
                {
                    if (row.TargetName != ApiLevelPlan.Scalar && keys.ContainsKey(row.TargetName))
                    {
                        PlayerSettings.SetApiCompatibilityLevel(TargetPlan.Named(row.TargetName), ApiLevelPlan.Expected);
                    }
                }
            }
            if (Write(settings))
            {
                EditorUtility.SetDirty(settings);
            }
#else
            foreach (var row in changes)
            {
                PlayerSettings.SetApiCompatibilityLevel(TargetPlan.Named(row.TargetName), ApiLevelPlan.Expected);
            }
#endif
            AssetDatabase.SaveAssets();
        }

#if UNITY_6000_0_OR_NEWER
        private static void ApplyOverride(ApiLevelRow row)
        {
            var settings = ProfileAccess6000.ReadOverride(row.Profile);
            if (!settings || settings != row.Settings)
            {
                throw new InvalidOperationException("Override changed.");
            }
            if (Write(settings))
            {
                ProfileAccess6000.Persist(row.Profile);
            }
        }

        private static bool Write(PlayerSettings settings)
        {
            using var obj = new SerializedObject(settings);
            foreach (var value in ApiLevelPlan.Properties(obj).Values)
            {
                if (value.intValue != (int)ApiLevelPlan.Expected)
                {
                    value.intValue = (int)ApiLevelPlan.Expected;
                }
            }
            return obj.ApplyModifiedPropertiesWithoutUndo();
        }
#endif
    }
}
