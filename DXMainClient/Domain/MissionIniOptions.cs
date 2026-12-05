#nullable enable

using System;
using System.Collections.Generic;

using ClientCore;

using Rampastring.Tools;

namespace DTAClient.Domain
{
    internal enum MissionIniOptionDirection
    {
        Spawn,
        Map
    }

    internal sealed class MissionIniOption
    {
        public MissionIniOptionDirection Direction { get; }
        public string TargetSection { get; }
        public List<KeyValuePair<string, string>> KeyValues { get; } = new();

        public MissionIniOption(MissionIniOptionDirection direction, string targetSection)
        {
            Direction = direction;
            TargetSection = targetSection;
        }
    }

    internal static class MissionIniOptionsParser
    {
        public static List<MissionIniOption> Parse(IniFile sourceIni, string missionIniOptions, string sourceDescription)
        {
            var options = new List<MissionIniOption>();
            if (string.IsNullOrWhiteSpace(missionIniOptions))
                return options;

            foreach (string mapping in missionIniOptions.Split(','))
            {
                string[] parts = mapping.Split(':');
                if (parts.Length != 3)
                {
                    Logger.Log($"Invalid MissionIniOptions mapping format \"{mapping}\" in {sourceDescription}");
                    continue;
                }

                string directionName = parts[0].Trim();
                MissionIniOptionDirection direction;
                if (directionName.Equals("Spawn", StringComparison.OrdinalIgnoreCase))
                    direction = MissionIniOptionDirection.Spawn;
                else if (directionName.Equals("Map", StringComparison.OrdinalIgnoreCase))
                    direction = MissionIniOptionDirection.Map;
                else
                {
                    Logger.Log($"Invalid MissionIniOptions direction \"{directionName}\" in {sourceDescription}");
                    continue;
                }

                string sourceSectionName = parts[1].Trim();
                string targetSectionName = parts[2].Trim();
                if (string.IsNullOrEmpty(sourceSectionName) || string.IsNullOrEmpty(targetSectionName))
                {
                    Logger.Log($"Invalid MissionIniOptions section names in {sourceDescription}");
                    continue;
                }

                IniSection? sourceSection = sourceIni.GetSection(sourceSectionName);
                if (sourceSection == null)
                {
                    Logger.Log($"MissionIniOptions source section \"{sourceSectionName}\" not found in {sourceDescription}");
                    continue;
                }

                var option = new MissionIniOption(direction, targetSectionName);
                foreach (KeyValuePair<string, string> keyValue in sourceSection.Keys)
                    option.KeyValues.Add(keyValue);

                options.Add(option);
            }

            return options;
        }

        public static void Apply(IniFile targetIni, IEnumerable<MissionIniOption> options, MissionIniOptionDirection direction)
        {
            foreach (MissionIniOption option in options)
            {
                if (option.Direction != direction)
                    continue;

                foreach (KeyValuePair<string, string> keyValue in option.KeyValues)
                    targetIni.SetStringValue(option.TargetSection, keyValue.Key, keyValue.Value);
            }
        }
    }
}
