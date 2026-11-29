using System.Collections.Generic;
using UnityEngine;

namespace Attrition.Presentation
{
    /// <summary>
    /// Pre-warmed GameObject pool (no Instantiate/Destroy during battle). Objects are deactivated, re-parented under the
    /// pool root and reused; the simulation identity of whatever they represent lives elsewhere (soldier id, drop slot).
    /// </summary>
    public sealed class GameObjectPool
    {
        readonly GameObject _prefab;
        readonly Transform _root;
        readonly Stack<GameObject> _free = new Stack<GameObject>();
        readonly int _max;
        int _created;

        public int Active => _created - _free.Count;
        public int Created => _created;

        public GameObjectPool(GameObject prefab, Transform root, int prewarm, int max)
        {
            _prefab = prefab;
            _root = root;
            _max = Mathf.Max(max, prewarm);
            for (int i = 0; i < prewarm; i++) _free.Push(Create());
        }

        GameObject Create()
        {
            var go = Object.Instantiate(_prefab, _root);
            go.SetActive(false);
            _created++;
            return go;
        }

        /// <summary>Returns an inactive instance, or null when the hard budget is reached (caller degrades gracefully).</summary>
        public GameObject Get()
        {
            GameObject go;
            if (_free.Count > 0) go = _free.Pop();
            else if (_created < _max) go = Create();
            else return null;
            return go;
        }

        public void Release(GameObject go)
        {
            if (go == null) return;
            go.SetActive(false);
            if (go.transform.parent != _root) go.transform.SetParent(_root, false);
            _free.Push(go);
        }
    }

    /// <summary>Fixed-capacity ring of reusable components (decals, one-shot particles): the oldest is recycled first.</summary>
    public sealed class RingPool<T> where T : Component
    {
        readonly T[] _items;
        int _next;

        public RingPool(T prefab, Transform root, int capacity)
        {
            _items = new T[capacity];
            for (int i = 0; i < capacity; i++)
            {
                _items[i] = Object.Instantiate(prefab, root);
                _items[i].gameObject.SetActive(false);
            }
        }

        public int Capacity => _items.Length;

        public T Next()
        {
            var item = _items[_next];
            _next = (_next + 1) % _items.Length;
            return item;
        }

        public T this[int i] => _items[i];
    }
}
