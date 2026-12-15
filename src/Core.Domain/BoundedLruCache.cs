namespace Core.Domain;

// Cota ponderada e descarte LRU. A estimativa de peso é fornecida pelo consumidor.
public sealed class BoundedLruCache<T> where T : class
{
    sealed record Entry(string Key, T Value, long Weight);
    readonly object _gate = new();
    readonly LinkedList<Entry> _order = new();
    readonly Dictionary<string, LinkedListNode<Entry>> _items = new(StringComparer.Ordinal);
    long _budget, _used;
    public BoundedLruCache(long budget) => _budget = Validate(budget);
    static long Validate(long value) => value >= 0 ? value : throw new ArgumentOutOfRangeException(nameof(value));
    public long Used { get { lock (_gate) return _used; } }
    public int Count { get { lock (_gate) return _items.Count; } }
    public bool TryGet(string key, out T? value)
    {
        lock (_gate)
        {
            if (!_items.TryGetValue(key, out var node)) { value = null; return false; }
            _order.Remove(node);
            _order.AddFirst(node);
            value = node.Value.Value;
            return true;
        }
    }
    public void Put(string key, T value, long weight)
    {
        if (weight <= 0) throw new ArgumentOutOfRangeException(nameof(weight));
        lock (_gate)
        {
            if (_items.TryGetValue(key, out var old)) Remove(old);
            if (weight > _budget) return;
            while (_used > _budget - weight && _order.Last is { } tail) Remove(tail);
            var node = _order.AddFirst(new Entry(key, value, weight));
            _items.Add(key, node);
            _used += weight;
        }
    }
    public void Resize(long budget)
    {
        lock (_gate)
        {
            _budget = Validate(budget);
            while (_used > _budget && _order.Last is { } tail) Remove(tail);
        }
    }
    public void Clear()
    {
        lock (_gate) { _items.Clear(); _order.Clear(); _used = 0; }
    }
    void Remove(LinkedListNode<Entry> node)
    {
        _used -= node.Value.Weight;
        _items.Remove(node.Value.Key);
        _order.Remove(node);
    }
}
