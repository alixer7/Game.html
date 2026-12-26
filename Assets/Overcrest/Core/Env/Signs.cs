namespace Overcrest.Core
{
    /// <summary>Rectangles of the sign atlas (Textures/Signs, drawn by Tools/Assets/signs.cjs).</summary>
    public struct Signs
    {
        public float U0, V0, U1, V1;
        private Signs(double x, double y, double w, double h) { U0 = (float)(x / 2048); U1 = (float)((x + w) / 2048); V1 = (float)(1 - y / 1024); V0 = (float)(1 - (y + h) / 1024); }

        public static readonly Signs Name = new Signs(2, 2, 1020, 124), Finish = new Signs(1026, 2, 1020, 124), Checkpoint = new Signs(2, 130, 1020, 124), Motto = new Signs(1026, 130, 1020, 124);
        public static readonly Signs Chevron = Tile(0), Hairpin = Tile(1), Hundred = Tile(2), Fifty = Tile(3), Jump = Tile(4), GapAhead = Tile(5), LoopAhead = Tile(6), EngineOff = Tile(7);
        /// <summary>The two arrows of the checkpoint sign.</summary>
        public static readonly Signs Onward = new Signs(78, 134, 152, 116);
        private static Signs Tile(int i) { return new Signs(i * 256 + 2, 258, 252, 252); }
        public const int Banners = 8;
        public static Signs Banner(int i) { i &= 7; return new Signs((i & 3) * 512 + 1, 513 + (i >> 2) * 128, 510, 126); }
        /// <summary>One row of spectators, 33 m wide, starting anywhere.</summary>
        public static Signs Crowd(int row, double from, double metres) { double w = metres / 33.0 * 2048, x = from * (2048 - w); return new Signs(x, 772 + (row & 3) * 58, w, 62); }
        public Signs Mirrored { get { var s = this; s.U0 = U1; s.U1 = U0; return s; } }
    }
}
