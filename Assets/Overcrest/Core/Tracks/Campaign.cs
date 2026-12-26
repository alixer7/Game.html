using System;

namespace Overcrest.Core
{
    /// <summary>
    /// The tracks, in the order they are raced. Each one lives in its own file with the reasoning behind every section.
    /// Angles are degrees (right positive), distances metres, speeds km/h.
    /// </summary>
    public static partial class Campaign
    {
        private static TrackInfo[] _tracks;
        public static TrackInfo[] Tracks { get { return _tracks ?? (_tracks = new[] { Kickoff(), ClayCourt(), Patchwork(), Wallflower(), ColdShoulder(), Undertow(), Needlework(), Zenith(), FirstLight(), RedRibbon(), NeonTide(), Whiteout(), Skyhook(), Crown() }); } }
        public static int Count { get { return Tracks.Length; } }
    }
}
