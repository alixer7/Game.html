// std::stable_sort / std::list::sort replacement for the animation selection.
//
// Every comparator the humanoid sorts with has the form  comp(a, b) := key(a) < key(b)  (a strict weak ordering),
// so a stable sort has exactly one valid result: ascending by key, ties keep their previous order. This class
// computes each key once and runs a stable merge sort, which gives that same result as the C++ calls
// (List<T>.Sort is NOT stable and must not be used for this).
// Buffers are reused: no allocations once warmed up.

using System;
using System.Collections.Generic;

namespace GameplayFootball.Utils
{
    public sealed class StableKeySort
    {
        private int[] ids = new int[256];
        private double[] keys = new double[256];
        private int[] tmpIds = new int[256];
        private double[] tmpKeys = new double[256];

        /// <summary>Sorts <paramref name="dataSet"/> ascending by <paramref name="keyOf"/>, stable.</summary>
        public void Sort(List<int> dataSet, Func<int, double> keyOf)
        {
            int n = dataSet.Count;
            if (n < 2) return;
            if (ids.Length < n)
            {
                int size = Math.Max(n, ids.Length * 2);
                ids = new int[size]; keys = new double[size]; tmpIds = new int[size]; tmpKeys = new double[size];
            }
            for (int i = 0; i < n; i++)
            {
                ids[i] = dataSet[i];
                keys[i] = keyOf(ids[i]);
            }

            // bottom-up merge sort; on ties the left (earlier) element goes first -> stable
            int[] srcIds = ids, dstIds = tmpIds;
            double[] srcKeys = keys, dstKeys = tmpKeys;
            for (int width = 1; width < n; width *= 2)
            {
                for (int lo = 0; lo < n; lo += 2 * width)
                {
                    int mid = Math.Min(lo + width, n);
                    int hi = Math.Min(lo + 2 * width, n);
                    int l = lo, r = mid, o = lo;
                    while (l < mid && r < hi)
                    {
                        if (srcKeys[r] < srcKeys[l]) { dstIds[o] = srcIds[r]; dstKeys[o] = srcKeys[r]; r++; }
                        else { dstIds[o] = srcIds[l]; dstKeys[o] = srcKeys[l]; l++; }
                        o++;
                    }
                    while (l < mid) { dstIds[o] = srcIds[l]; dstKeys[o] = srcKeys[l]; l++; o++; }
                    while (r < hi) { dstIds[o] = srcIds[r]; dstKeys[o] = srcKeys[r]; r++; o++; }
                }
                int[] ti = srcIds; srcIds = dstIds; dstIds = ti;
                double[] tk = srcKeys; srcKeys = dstKeys; dstKeys = tk;
            }

            for (int i = 0; i < n; i++) dataSet[i] = srcIds[i];
        }
    }
}
