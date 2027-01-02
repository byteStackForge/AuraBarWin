namespace AuraBarWin.Core.Clipboard;

public sealed class ClipboardStackManager
{
    private readonly List<ClipboardItem> _items = [];

    public bool IsActive { get; private set; }
    public bool ReverseOrder { get; set; }
    public bool IsLocked { get; set; }
    public IReadOnlyList<ClipboardItem> Items => _items;

    public event Action? Changed;

    public void SetActive(bool active)
    {
        if (IsActive == active)
        {
            return;
        }

        IsActive = active;
        Changed?.Invoke();
    }

    public void ToggleActive() => SetActive(!IsActive);

    public void Enqueue(ClipboardItem item)
    {
        if (_items.Count > 0 && string.Equals(_items[^1].ContentHash, item.ContentHash, StringComparison.Ordinal))
        {
            return;
        }

        _items.Add(item);
        Changed?.Invoke();
    }

    public ClipboardItem? TakeNext()
    {
        if (_items.Count == 0)
        {
            return null;
        }

        var index = ReverseOrder ? _items.Count - 1 : 0;
        var next = _items[index];
        if (!IsLocked)
        {
            _items.RemoveAt(index);
            Changed?.Invoke();
        }

        return next;
    }

    public void RemoveAt(int index)
    {
        if (index < 0 || index >= _items.Count)
        {
            return;
        }

        _items.RemoveAt(index);
        Changed?.Invoke();
    }

    public void Clear()
    {
        if (_items.Count == 0)
        {
            return;
        }

        _items.Clear();
        Changed?.Invoke();
    }

    public void ToggleReverse()
    {
        ReverseOrder = !ReverseOrder;
        Changed?.Invoke();
    }

    public void ToggleLock()
    {
        IsLocked = !IsLocked;
        Changed?.Invoke();
    }
}
