using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.Build;

namespace CWJ.UnityDevToolSetup
{
    internal static class TargetPlan
    {
        internal static NamedBuildTarget Named(string name)
        {
            foreach (var field in typeof(NamedBuildTarget).GetFields(System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static))
            {
                if (field.GetValue(null) is NamedBuildTarget target && target.TargetName == name && !string.IsNullOrEmpty(name))
                {
                    return target;
                }
            }
            throw new ArgumentException("Unknown target: " + name);
        }

        internal static NamedBuildTarget From(BuildTarget target, StandaloneBuildSubtarget subtarget)
        {
            var group = BuildPipeline.GetBuildTargetGroup(target);
            if (group == BuildTargetGroup.Unknown)
            {
                throw new ArgumentException("Unknown build target.");
            }
            if (group != BuildTargetGroup.Standalone)
            {
                return NamedBuildTarget.FromBuildTargetGroup(group);
            }
            if (subtarget == StandaloneBuildSubtarget.Server)
            {
                return NamedBuildTarget.Server;
            }
            if (subtarget == StandaloneBuildSubtarget.Player)
            {
                return NamedBuildTarget.Standalone;
            }
            throw new ArgumentException("Ambiguous standalone subtarget.");
        }

        internal static SortedSet<string> Resolve(IEnumerable<string> profiles, IEnumerable<string> extras)
        {
            var targets = new SortedSet<string>(profiles, StringComparer.Ordinal)
            {
                NamedBuildTarget.Standalone.TargetName,
                From(EditorUserBuildSettings.activeBuildTarget, EditorUserBuildSettings.standaloneBuildSubtarget).TargetName
            };
            foreach (var name in extras)
            {
                if (string.IsNullOrEmpty(name))
                {
                    throw new ArgumentException("Empty target name.");
                }
                targets.Add(Named(name).TargetName);
            }
            return targets;
        }
    }
}
