using System;
using System.Collections.Generic;

namespace PlayerTvPC.Services.Common
{
    /// <summary>
    /// Caché LRU (Least Recently Used) genérica y segura para subprocesos (thread-safe).
    /// Mantiene el tamaño de la memoria acotado desalojando automáticamente los elementos
    /// menos utilizados recientemente según un umbral de capacidad máxima configurable.
    /// </summary>
    /// <typeparam name="TKey">Tipo de la clave de búsqueda</typeparam>
    /// <typeparam name="TValue">Tipo del valor almacenado en caché</typeparam>
    public class LruCache<TKey, TValue> where TKey : notnull
    {
        private readonly int _capacity;
        private readonly object _syncLock = new object();
        private readonly Dictionary<TKey, LinkedListNode<LruCacheItem>> _cacheMap;
        private readonly LinkedList<LruCacheItem> _lruList = new LinkedList<LruCacheItem>();

        private struct LruCacheItem
        {
            public TKey Key { get; }
            public TValue Value { get; set; }

            public LruCacheItem(TKey key, TValue value)
            {
                Key = key;
                Value = value;
            }
        }

        public LruCache(int capacity, IEqualityComparer<TKey>? comparer = null)
        {
            if (capacity <= 0)
                throw new ArgumentOutOfRangeException(nameof(capacity), "La capacidad de la caché LRU debe ser mayor a 0.");

            _capacity = capacity;
            _cacheMap = new Dictionary<TKey, LinkedListNode<LruCacheItem>>(comparer ?? EqualityComparer<TKey>.Default);
        }

        public int Capacity => _capacity;

        public int Count
        {
            get
            {
                lock (_syncLock)
                {
                    return _cacheMap.Count;
                }
            }
        }

        /// <summary>
        /// Intenta obtener el valor asociado a la clave. Si existe, lo mueve al inicio (más recientemente usado).
        /// </summary>
        public bool TryGet(TKey key, out TValue? value)
        {
            lock (_syncLock)
            {
                if (_cacheMap.TryGetValue(key, out var node))
                {
                    _lruList.Remove(node);
                    _lruList.AddFirst(node);
                    value = node.Value.Value;
                    return true;
                }

                value = default;
                return false;
            }
        }

        /// <summary>
        /// Inserta o actualiza un elemento. Si se supera la capacidad máxima, desaloja el elemento más antiguo (LRU).
        /// </summary>
        public void Set(TKey key, TValue value)
        {
            lock (_syncLock)
            {
                if (_cacheMap.TryGetValue(key, out var existingNode))
                {
                    _lruList.Remove(existingNode);
                    existingNode.Value = new LruCacheItem(key, value);
                    _lruList.AddFirst(existingNode);
                    return;
                }

                if (_cacheMap.Count >= _capacity)
                {
                    var oldest = _lruList.Last;
                    if (oldest != null)
                    {
                        _lruList.RemoveLast();
                        _cacheMap.Remove(oldest.Value.Key);
                    }
                }

                var newItem = new LruCacheItem(key, value);
                var newNode = new LinkedListNode<LruCacheItem>(newItem);
                _lruList.AddFirst(newNode);
                _cacheMap[key] = newNode;
            }
        }

        /// <summary>
        /// Obtiene o agrega atómicamente un elemento ejecutando la fábrica de valores si no está presente.
        /// </summary>
        public TValue GetOrAdd(TKey key, Func<TKey, TValue> valueFactory)
        {
            lock (_syncLock)
            {
                if (_cacheMap.TryGetValue(key, out var node))
                {
                    _lruList.Remove(node);
                    _lruList.AddFirst(node);
                    return node.Value.Value;
                }

                var computedValue = valueFactory(key);

                if (_cacheMap.Count >= _capacity)
                {
                    var oldest = _lruList.Last;
                    if (oldest != null)
                    {
                        _lruList.RemoveLast();
                        _cacheMap.Remove(oldest.Value.Key);
                    }
                }

                var newItem = new LruCacheItem(key, computedValue);
                var newNode = new LinkedListNode<LruCacheItem>(newItem);
                _lruList.AddFirst(newNode);
                _cacheMap[key] = newNode;

                return computedValue;
            }
        }

        /// <summary>
        /// Elimina un elemento específico de la caché.
        /// </summary>
        public bool Remove(TKey key)
        {
            lock (_syncLock)
            {
                if (_cacheMap.TryGetValue(key, out var node))
                {
                    _lruList.Remove(node);
                    _cacheMap.Remove(key);
                    return true;
                }

                return false;
            }
        }

        /// <summary>
        /// Limpia completamente la caché.
        /// </summary>
        public void Clear()
        {
            lock (_syncLock)
            {
                _cacheMap.Clear();
                _lruList.Clear();
            }
        }
    }
}
