using System;
using System.Threading.Tasks;

namespace Overcrest.Core
{
    /// <summary>Spreads independent rows of work over the processor cores. A row may only write what belongs to it.</summary>
    public static class Rows
    {
        /// <summary>Off on platforms without threads.</summary>
        public static bool Threads = true;

        public static void Run(int count, Action<int> row)
        {
            if (Threads && count > 1 && Environment.ProcessorCount > 1) { Parallel.For(0, count, row); return; }
            for (int i = 0; i < count; i++) row(i);
        }
    }
}
