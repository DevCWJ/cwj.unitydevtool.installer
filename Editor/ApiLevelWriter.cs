using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.Build.Profile;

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
                        ApplyDefault();
                    }
                    else
                    {
                        ApplyOverride(owner.First());
                    }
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

        private static void ApplyDefault()
        {
            var settings = ProfileAccess6000.ReadGlobal();
            Write(settings);
            EditorUtility.SetDirty(settings);
            AssetDatabase.SaveAssets();
        }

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
    }
}
