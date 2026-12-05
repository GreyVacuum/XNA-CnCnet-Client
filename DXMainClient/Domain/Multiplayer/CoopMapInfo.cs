#nullable enable
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json.Serialization;

using ClientCore;

using Rampastring.Tools;

namespace DTAClient.Domain.Multiplayer
{
    public class CoopMapInfo
    {
        [JsonInclude]
        public List<CoopHouseInfo> EnemyHouses = new List<CoopHouseInfo>();

        [JsonInclude]
        public List<CoopHouseInfo> AllyHouses = new List<CoopHouseInfo>();

        [JsonInclude]
        public List<int> DisallowedPlayerSides = new List<int>();

        [JsonInclude]
        public List<int> DisallowedPlayerColors = new List<int>();

        public const int START_LOCATION_COUNT = 8;

        [JsonInclude]
        public List<int>[] DisallowedPlayerSidesByStart = new List<int>[START_LOCATION_COUNT];

        [JsonInclude]
        public List<int>[] DisallowedPlayerColorsByStart = new List<int>[START_LOCATION_COUNT];

        public CoopMapInfo() { }

        public void Initialize(IniSection section)
        {
            DisallowedPlayerSides = section.GetListValue("DisallowedPlayerSides", ',', int.Parse);
            DisallowedPlayerColors = section.GetListValue("DisallowedPlayerColors", ',', int.Parse);

            for (int i = 0; i < START_LOCATION_COUNT; i++)
            {
                var startSpecificSides = section.GetListValue($"DisallowedPlayerSides.Start{i}", ',', int.Parse);
                DisallowedPlayerSidesByStart[i] = DisallowedPlayerSides.Union(startSpecificSides).Distinct().ToList();

                var startSpecificColors = section.GetListValue($"DisallowedPlayerColors.Start{i}", ',', int.Parse);
                DisallowedPlayerColorsByStart[i] = DisallowedPlayerColors.Union(startSpecificColors).Distinct().ToList();
            }

            EnemyHouses = GetHouseInfoList(section, "EnemyHouse");
            AllyHouses = GetHouseInfoList(section, "AllyHouse");
        }

        private static List<CoopHouseInfo> GetHouseInfoList(IniSection section, string houseKeyPrefix)
        {
            var houses = new List<CoopHouseInfo>();
            bool allEnabled = section.GetBooleanValue($"Enable{houseKeyPrefix}Expands", false);

            for (int i = 0; i < START_LOCATION_COUNT; i++)
            {
                string enableKey = $"Enable{houseKeyPrefix}Expand{i}";
                bool enabled = section.KeyExists(enableKey)
                    ? section.GetBooleanValue(enableKey, false)
                    : allEnabled;

                string houseKey = $"{houseKeyPrefix}{i}";
                if (enabled)
                {
                    List<int> sideRandoms = ParseRandomList(section, houseKey + ".SideRandoms");
                    List<int> colorRandoms = ParseRandomList(section, houseKey + ".ColorRandoms");
                    string startingLocationValue = section.GetStringValue(houseKey + ".StartingLocation", string.Empty);

                    if (sideRandoms.Count == 0 || colorRandoms.Count == 0 ||
                        !int.TryParse(startingLocationValue, NumberStyles.Integer, CultureInfo.InvariantCulture, out int startingLocation))
                    {
                        Logger.Log($"Invalid expanded co-op house configuration for {houseKey}; expected non-empty SideRandoms, ColorRandoms, and an integer StartingLocation.");
                        continue;
                    }

                    houses.Add(new CoopHouseInfo(sideRandoms, colorRandoms, startingLocation));
                    continue;
                }

                string legacyHouseValue = section.GetStringValue(houseKey, string.Empty);
                if (string.IsNullOrWhiteSpace(legacyHouseValue))
                    continue;

                if (!TryParseLegacyHouseInfo(legacyHouseValue, out CoopHouseInfo legacyHouse))
                {
                    Logger.Log($"Invalid legacy co-op house configuration for {houseKey}; expected side,color,startingLocation.");
                    continue;
                }

                houses.Add(legacyHouse);
            }

            for (int i = START_LOCATION_COUNT; ; i++)
            {
                string houseKey = $"{houseKeyPrefix}{i}";
                string legacyHouseValue = section.GetStringValue(houseKey, string.Empty);
                if (string.IsNullOrWhiteSpace(legacyHouseValue))
                    break;

                if (!TryParseLegacyHouseInfo(legacyHouseValue, out CoopHouseInfo legacyHouse))
                {
                    Logger.Log($"Invalid legacy co-op house configuration for {houseKey}; expected side,color,startingLocation.");
                    continue;
                }

                houses.Add(legacyHouse);
            }

            return houses;
        }

        private static bool TryParseLegacyHouseInfo(string value, out CoopHouseInfo houseInfo)
        {
            string[] parts = value.Split(',', StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length != 3 ||
                !int.TryParse(parts[0].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int side) ||
                !int.TryParse(parts[1].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int color) ||
                !int.TryParse(parts[2].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int startingLocation))
            {
                houseInfo = default;
                return false;
            }

            houseInfo = new CoopHouseInfo(side, color, startingLocation);
            return true;
        }

        private static List<int> ParseRandomList(IniSection section, string key)
        {
            var values = new List<int>();
            string value = section.GetStringValue(key, string.Empty);

            foreach (string part in value.Split(',', StringSplitOptions.RemoveEmptyEntries))
            {
                if (int.TryParse(part.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int index) && index >= 0)
                    values.Add(index);
                else
                    Logger.Log($"Invalid non-negative integer in co-op house random list {key}: \"{part}\"");
            }

            return values;
        }

    }
}
