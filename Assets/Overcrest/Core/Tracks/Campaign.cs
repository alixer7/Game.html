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
        public static TrackInfo[] Tracks { get { return _tracks ?? (_tracks = new[] { MeadowLine(), QuarryCourt(), WaterGarden(), Promenade(), WhiteHollow(), Cascade(), LongShadow(), SteppingStones(), GrandTour(), CrestRoyal(), Kickoff(), ClayCourt(), Patchwork(), Wallflower(), ColdShoulder(), Undertow(), Needlework(), Zenith(), FirstLight(), RedRibbon(), NeonTide(), Whiteout(), Skyhook(), Crown() }); } }
        public static int Count { get { return Tracks.Length; } }

        /// <summary>The grounds are stadiums whose land is part of the track, the arena is one great hall, the tour visits six places in the open.</summary>
        public static readonly string[] Series = { "Open Grounds", "Crest Arena", "World Tour" };
        public static int SeriesOf(TrackInfo t) { return t.Grounds ? 0 : t.Theme >= Theme.ArenaFirst ? 1 : 2; }
    }
}
