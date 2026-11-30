// Value-semantics replacement for std::map<int, T> (ordered by key, unique keys).
// Array-backed: ordered iteration by index, binary-search lookup, and `ref` access so struct values
// can be modified in place exactly like through a C++ map iterator.

using System;

namespace GameplayFootball.Utils
{
    public sealed class SortedIntMap<T>
    {
        int[] keys;
        T[] values;
        int count;

        public SortedIntMap(int capacity = 4)
        {
            keys = new int[Math.Max(1, capacity)];
            values = new T[Math.Max(1, capacity)];
        }

        public int Count => count;

        public int KeyAt(int index)
        {
            if ((uint)index >= (uint)count) throw new ArgumentOutOfRangeException(nameof(index));
            return keys[index];
        }

        public ref T ValueAt(int index)
        {
            if ((uint)index >= (uint)count) throw new ArgumentOutOfRangeException(nameof(index));
            return ref values[index];
        }

        /// <summary>Index of key, or -1 (std::map::find == end()).</summary>
        public int IndexOf(int key)
        {
            int i = Array.BinarySearch(keys, 0, count, key);
            return i >= 0 ? i : -1;
        }

        public bool ContainsKey(int key) { return IndexOf(key) >= 0; }

        /// <summary>std::map::insert: does nothing if the key exists. Returns true if inserted.</summary>
        public bool Insert(int key, T value)
        {
            int i = Array.BinarySearch(keys, 0, count, key);
            if (i >= 0) return false;
            i = ~i;
            if (count == keys.Length)
            {
                Array.Resize(ref keys, keys.Length * 2);
                Array.Resize(ref values, values.Length * 2);
            }
            if (i < count)
            {
                Array.Copy(keys, i, keys, i + 1, count - i);
                Array.Copy(values, i, values, i + 1, count - i);
            }
            keys[i] = key;
            values[i] = value;
            count++;
            return true;
        }

        public bool Remove(int key)
        {
            int i = IndexOf(key);
            if (i < 0) return false;
            RemoveAt(i);
            return true;
        }

        public void RemoveAt(int i)
        {
            count--;
            if (i < count)
            {
                Array.Copy(keys, i + 1, keys, i, count - i);
                Array.Copy(values, i + 1, values, i, count - i);
            }
            values[count] = default(T);
        }

        public void Clear()
        {
            Array.Clear(values, 0, count);
            count = 0;
        }

        /// <summary>Copy (C++ map copy constructor / assignment). Values are copied by value.</summary>
        public SortedIntMap<T> Clone()
        {
            var c = new SortedIntMap<T>(Math.Max(4, count));
            Array.Copy(keys, c.keys, count);
            Array.Copy(values, c.values, count);
            c.count = count;
            return c;
        }
    }
}
