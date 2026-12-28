using System;
using System.Threading.Tasks;

namespace Overcrest.Core
{
    /// <summary>Spreads independent rows of work over the processor cores. A row may only write what belongs to it.</summary>
    public static class Rows
    {
        /// <summary>Off on platforms without threads.</summary>
        public static bool Threads = true;

        private static volatile bool _stop;
        /// <summary>Set while nobody waits any more for the track that is being built. The build ends with an exception at its next row of work.</summary>
        public static bool Stop { get { return _stop; } set { _stop = value; } }
        /// <summary>A place where a build that nobody waits for may end.</summary>
        public static void Check() { if (_stop) throw new OperationCanceledException(); }

        public static void Run(int count, Action<int> row)
        {
            Check();
            if (Threads && count > 1 && Environment.ProcessorCount > 1) { Parallel.For(0, count, i => { Check(); row(i); }); return; }
            for (int i = 0; i < count; i++) { Check(); row(i); }
        }
    }
}
