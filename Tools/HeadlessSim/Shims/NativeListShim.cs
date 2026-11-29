// Headless / compile-check shim of Unity.Collections.NativeList (package type).
using System;

namespace Unity.Collections
{
    public struct NativeList<T> : IDisposable where T : struct
    {
        sealed class Box { public T[] items; public int length; }
        Box m_Box;
        public NativeList(int initialCapacity, Allocator allocator)
        { m_Box = new Box { items = new T[Math.Max(1, initialCapacity)], length = 0 }; }
        public bool IsCreated => m_Box != null;
        public int Length
        {
            get => m_Box.length;
            set { EnsureCapacity(value); if (value > m_Box.length) Array.Clear(m_Box.items, m_Box.length, value - m_Box.length); m_Box.length = value; }
        }
        public int Capacity => m_Box.items.Length;
        public T this[int index]
        {
            get { if ((uint)index >= (uint)m_Box.length) throw new IndexOutOfRangeException(); return m_Box.items[index]; }
            set { if ((uint)index >= (uint)m_Box.length) throw new IndexOutOfRangeException(); m_Box.items[index] = value; }
        }
        void EnsureCapacity(int c) { if (c > m_Box.items.Length) Array.Resize(ref m_Box.items, Math.Max(c, m_Box.items.Length * 2)); }
        public void Add(in T item) { EnsureCapacity(m_Box.length + 1); m_Box.items[m_Box.length++] = item; }
        public void AddNoResize(T item) { if (m_Box.length >= m_Box.items.Length) throw new InvalidOperationException("NativeList capacity exceeded"); m_Box.items[m_Box.length++] = item; }
        public void RemoveAtSwapBack(int index) { m_Box.items[index] = m_Box.items[m_Box.length - 1]; m_Box.length--; }
        public void Clear() { m_Box.length = 0; }
        public void Dispose() { m_Box = null; }
    }
}
