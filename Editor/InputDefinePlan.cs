using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.Build.Profile;

namespace CWJ.UnityDevToolSetup
{
    internal sealed class InputDefineRow
    {
        internal string OwnerName, TargetName, BlockReason;
        internal bool HasSymbol, IsNeeded;
        internal PlayerSettings Settings;
        internal BuildProfile Profile;
    }

    internal static class InputDefinePlan
    {
        internal const string Symbol = "USE_NEWINPUTSYSTEM";

        internal static int ReadHandler()
        {
            if (!ProfileAccess6000.Bind(out var reason))
            {
                throw new InvalidOperationException(reason);
            }
            using var obj = new SerializedObject(ProfileAccess6000.ReadGlobal());
            var handler = obj.FindProperty("activeInputHandler");
            if ((handler?.propertyType != SerializedPropertyType.Integer && handler?.propertyType != SerializedPropertyType.Enum)
                || handler.intValue < 0 || handler.intValue > 2)
            {
                throw new InvalidOperationException("Unexpected activeInputHandler.");
            }
            return handler.intValue;
        }

        private static SerializedProperty FindValue(SerializedObject obj, string name, bool canInsert)
        {
            var map = obj.FindProperty("scriptingDefineSymbols");
            if (map == null || !map.isArray || map.propertyType != SerializedPropertyType.Generic)
            {
                throw new InvalidOperationException("Unexpected scriptingDefineSymbols.");
            }
            SerializedProperty result = null;
            for (int i = 0; i < map.arraySize; i++)
            {
                var entry = map.GetArrayElementAtIndex(i);
                var key = entry.FindPropertyRelative("first");
                var value = entry.FindPropertyRelative("second");
                if (key?.propertyType != SerializedPropertyType.String || value?.propertyType != SerializedPropertyType.String)
                {
                    throw new InvalidOperationException("Unexpected define entry.");
                }
                if (key.stringValue == name)
                {
                    if (result != null)
                    {
                        throw new InvalidOperationException("Duplicate define target.");
                    }
                    result = value;
                }
            }
            if (result == null && canInsert)
            {
                int index = map.arraySize;
                map.InsertArrayElementAtIndex(index);
                var entry = map.GetArrayElementAtIndex(index);
                var key = entry.FindPropertyRelative("first");
                result = entry.FindPropertyRelative("second");
                if (key?.propertyType != SerializedPropertyType.String || result?.propertyType != SerializedPropertyType.String)
                {
                    throw new InvalidOperationException("Unexpected define entry.");
                }
                key.stringValue = name;
                result.stringValue = "";
            }
            return result;
        }

        internal static List<InputDefineRow> Read() => Read(out _);

        internal static List<InputDefineRow> Read(out int handler)
        {
            handler = -1;
            var rows = new List<InputDefineRow>();
            string owner = ApiLevelPlan.DefaultOwner;
            try
            {
                handler = ReadHandler();
                var targets = new List<string>();
                var profiles = ProfileAccess6000.Enumerate().ToList();
                var active = BuildProfile.GetActiveBuildProfile();
                if (active && !profiles.Contains(active))
                {
                    throw new InvalidOperationException("Active profile missing.");
                }
                foreach (var profile in profiles)
                {
                    owner = AssetDatabase.GetAssetPath(profile);
                    var name = TargetPlan.From(ProfileAccess6000.Target(profile), ProfileAccess6000.Subtarget(profile)).TargetName;
                    targets.Add(name);
                    var settings = ProfileAccess6000.ReadOverride(profile);
                    if (settings)
                    {
                        rows.Add(Inspect(owner, profile, settings, name, handler));
                    }
                }
                owner = ApiLevelPlan.DefaultOwner;
                var global = ProfileAccess6000.ReadGlobal();
                foreach (var name in TargetPlan.Resolve(targets, SetupCatalog.Read().extraTargets))
                {
                    rows.Add(Inspect(owner, null, global, name, handler));
                }
            }
            catch (Exception ex)
            {
                rows.Add(new InputDefineRow { OwnerName = owner, BlockReason = ex.GetBaseException().Message });
            }
            return rows;
        }

        private static InputDefineRow Inspect(string owner, BuildProfile profile, PlayerSettings settings, string name, int handler)
        {
            var row = new InputDefineRow { OwnerName = owner, TargetName = name, Profile = profile, Settings = settings };
            try
            {
                using var obj = new SerializedObject(settings);
                var value = FindValue(obj, name, false);
                row.HasSymbol = value != null && value.stringValue.Split(';').Contains(Symbol, StringComparer.Ordinal);
                row.IsNeeded = handler == 1 && !row.HasSymbol;
                if (row.IsNeeded)
                {
                    //빈 map도 저장 전에 entry 모양을 확인함
                    FindValue(obj, name, true);
                    if (EditorUtility.IsDirty(settings) || (profile && (EditorUtility.IsDirty(profile) || !AssetDatabase.IsOpenForEdit(profile))))
                    {
                        row.BlockReason = "Unsaved or read-only settings.";
                    }
                }
            }
            catch (Exception ex)
            {
                row.BlockReason = ex.GetBaseException().Message;
            }
            return row;
        }

        internal static bool Apply(out string report)
        {
            var rows = Read();
            var blocked = rows.FirstOrDefault(r => r.BlockReason != null);
            if (blocked != null)
            {
                report = "Blocked: " + blocked.OwnerName + " / " + blocked.BlockReason;
                return false;
            }
            try
            {
                foreach (var group in rows.Where(r => r.IsNeeded).GroupBy(r => r.Settings))
                {
                    using var obj = new SerializedObject(group.Key);
                    foreach (var row in group)
                    {
                        var value = FindValue(obj, row.TargetName, true);
                        var current = value.stringValue;
                        if (!current.Split(';').Contains(Symbol, StringComparer.Ordinal))
                        {
                            var separator = current.Length == 0 || current.EndsWith(";", StringComparison.Ordinal) ? "" : ";";
                            value.stringValue = current + separator + Symbol;
                        }
                    }
                    obj.ApplyModifiedPropertiesWithoutUndo();
                    var profile = group.First().Profile;
                    if (profile)
                    {
                        ProfileAccess6000.Persist(profile);
                    }
                    else
                    {
                        EditorUtility.SetDirty(group.Key);
                        AssetDatabase.SaveAssets();
                    }
                }
                report = string.Join("\n", Read().Where(r => r.IsNeeded || r.BlockReason != null)
                    .Select(r => r.OwnerName + " / " + r.TargetName + ": " + (r.BlockReason ?? "Symbol missing.")));
                return report.Length == 0;
            }
            catch (Exception ex)
            {
                report = ex.GetBaseException().Message;
                return false;
            }
        }
    }
}
