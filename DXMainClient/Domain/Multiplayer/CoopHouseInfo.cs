using System.Collections.Generic;

namespace DTAClient.Domain.Multiplayer
{
    /// <summary>
    /// Holds information about enemy houses in a co-op map.
    /// </summary>
    public struct CoopHouseInfo
    {
        public CoopHouseInfo(int side, int color, int startingLocation)
        {
            Side = side;
            Color = color;
            SideRandoms = new List<int>();
            ColorRandoms = new List<int>();
            StartingLocation = startingLocation;
        }

        public CoopHouseInfo(List<int> sideRandoms, List<int> colorRandoms, int startingLocation)
        {
            Side = -1;
            Color = -1;
            SideRandoms = sideRandoms;
            ColorRandoms = colorRandoms;
            StartingLocation = startingLocation;
        }

        /// <summary>
        /// The fixed side index used by the legacy house definition.
        /// </summary>
        public int Side;

        /// <summary>
        /// The fixed color index used by the legacy house definition.
        /// </summary>
        public int Color;

        /// <summary>
        /// The side indices from which a side is randomly selected.
        /// </summary>
        public List<int> SideRandoms;

        /// <summary>
        /// The in-game color indices from which a color is randomly selected.
        /// </summary>
        public List<int> ColorRandoms;

        /// <summary>
        /// The starting location waypoint of the enemy house.
        /// </summary>
        public int StartingLocation;
    }
}
