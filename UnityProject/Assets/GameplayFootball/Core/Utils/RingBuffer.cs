// Allocation-free FIFO used where the original uses std::list / std::deque / boost::circular_buffer
// as a bounded history. Index 0 is the OLDEST element (front), Count - 1 the newest (back).

using System;

namespace GameplayFootball.Utils
{
    public sealed class RingBuffer<T>
    {
        T[] items;
        int head;  // index of front element
        int count;

        public RingBuffer(int capacity)
        {
            if (capacity < 1) throw new ArgumentOutOfRangeException(nameof(capacity));
            items = new T[capacity];
        }

        public int Count => count;
        public int Capacity => items.Length;

        public T this[int index]
        {
            get
            {
                if ((uint)index >= (uint)count) throw new ArgumentOutOfRangeException(nameof(index));
                return items[(head + index) % items.Length];
            }
            set
            {
                if ((uint)index >= (uint)count) throw new ArgumentOutOfRangeException(nameof(index));
                items[(head + index) % items.Length] = value;
            }
        }

        public T Front => this[0];
        public T Back => this[count - 1];

        /// <summary>Appends; when full, the front element is overwritten (boost::circular_buffer semantics).</summary>
        public void PushBack(T value)
        {
            if (count == items.Length)
            {
                items[head] = value;
                head = (head + 1) % items.Length;
            }
            else
            {
                items[(head + count) % items.Length] = value;
                count++;
            }
        }

        public void PopFront()
        {
            if (count == 0) throw new InvalidOperationException("empty");
            items[head] = default(T);
            head = (head + 1) % items.Length;
            count--;
        }

        public void Clear()
        {
            Array.Clear(items, 0, items.Length);
            head = 0;
            count = 0;
        }
    }
}
