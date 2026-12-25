namespace ClipPolish.Core;

/// <summary>履歴を残す長さ。</summary>
public enum KeepFor
{
    UntilPowerOff,
    TwoHours,
    FourHours,
    EightHours,
}

/// <summary>
/// 履歴の本体。メモリの中だけに持つ。ディスクに書くのはピンだけで、それは <see cref="PinFile"/> が受け持つ。
/// UI スレッドからだけ触る。
/// </summary>
public sealed class History(int maxItems = 500, long maxBytes = 300L * 1024 * 1024)
{
    /// <summary>ピンの合計の上限。ピンは自動では消えず、変えるたびに全部を保存し直すので、増えすぎないようにする。</summary>
    public const long MaxPinnedBytes = 100L * 1024 * 1024;

    private readonly List<ClipItem> _items = [];

    /// <summary>新しい順。ピンも混ざっている。</summary>
    public IReadOnlyList<ClipItem> Items => _items;

    public event Action? Changed;

    /// <summary>ピンの中身か並びが変わった。保存し直すきっかけに使う。</summary>
    public event Action? PinsChanged;

    /// <summary>
    /// 先頭に足す。同じ内容がすでにあれば、それを消して新しいほうを先頭に置く。
    /// ピンは別に残す。ピンに寄せてしまうと、コピーしたばかりのものが履歴の先頭に出ないため。
    /// </summary>
    public ClipItem Add(ClipItem item)
    {
        _items.RemoveAll(i => !i.Pinned && i.Hash == item.Hash);
        _items.Insert(0, item);
        Trim();
        Changed?.Invoke();
        if (item.Pinned)
        {
            PinsChanged?.Invoke();
        }

        return item;
    }

    /// <summary>ピン留めしても上限を超えないか。</summary>
    public bool CanPin(ClipItem item) => item.Pinned || Fits(item);

    /// <summary>このピンを加えるか、同じ Id のものと差し替えても、上限を超えないか。</summary>
    public bool Fits(ClipItem pin) => _items.Where(i => i.Pinned && i.Id != pin.Id).Sum(i => i.Bytes) + pin.Bytes <= MaxPinnedBytes;

    public void LoadPins(IEnumerable<ClipItem> pins)
    {
        _items.AddRange(pins);
        Changed?.Invoke();
    }

    /// <summary>
    /// ピンを付け外しする。外したものは今コピーしたのと同じ扱いで履歴の先頭に置く。
    /// 古い時刻のままだと、残す長さを過ぎたとみなされてすぐ消えてしまうため。
    /// </summary>
    public void SetPinned(ClipItem item, bool pinned, DateTimeOffset? now = null)
    {
        if (item.Pinned == pinned || !_items.Contains(item))
        {
            return;
        }

        item.Pinned = pinned;
        if (!pinned)
        {
            _items.RemoveAll(i => i == item || (!i.Pinned && i.Hash == item.Hash));
            item.At = now ?? DateTimeOffset.Now;
            _items.Insert(0, item);
            Trim();
        }

        Changed?.Invoke();
        PinsChanged?.Invoke();
    }

    /// <summary>ピンを1件増やす。履歴に同じ内容があっても、そちらは残す。</summary>
    public void AddPin(ClipItem item)
    {
        item.Pinned = true;
        _items.Insert(0, item);
        Changed?.Invoke();
        PinsChanged?.Invoke();
    }

    /// <summary>同じ Id のものを、並びとピンはそのままで差し替える。なければ何もしない。</summary>
    public bool Replace(ClipItem item)
    {
        var at = _items.FindIndex(i => i.Id == item.Id);
        if (at < 0)
        {
            return false;
        }

        item.Pinned = _items[at].Pinned;
        _items[at] = item;
        Changed?.Invoke();
        if (item.Pinned)
        {
            PinsChanged?.Invoke();
        }

        return true;
    }

    /// <summary>1件消す。戻り値を呼ぶと元の場所に戻る。</summary>
    public Action Remove(ClipItem item)
    {
        var at = _items.IndexOf(item);
        if (at < 0)
        {
            return () => { };
        }

        _items.RemoveAt(at);
        Changed?.Invoke();
        if (item.Pinned)
        {
            PinsChanged?.Invoke();
        }

        return () => Restore([(at, item)]);
    }

    /// <summary>ピン以外をすべて消す。戻り値の Undo を呼ぶと元に戻る。</summary>
    public (int Count, Action Undo) ClearUnpinned()
    {
        var gone = _items.Select((item, at) => (at, item)).Where(x => !x.item.Pinned).ToList();
        if (gone.Count == 0)
        {
            return (0, () => { });
        }

        _items.RemoveAll(i => !i.Pinned);
        Changed?.Invoke();
        return (gone.Count, () => Restore(gone));
    }

    /// <summary>残す長さを過ぎたものを消す。</summary>
    public int Expire(DateTimeOffset now, KeepFor keep)
    {
        if (LifeOf(keep) is not { } life)
        {
            return 0;
        }

        var n = _items.RemoveAll(i => !i.Pinned && now - i.At >= life);
        if (n > 0)
        {
            Changed?.Invoke();
        }

        return n;
    }

    public static TimeSpan? LifeOf(KeepFor keep) => keep switch
    {
        KeepFor.TwoHours => TimeSpan.FromHours(2),
        KeepFor.FourHours => TimeSpan.FromHours(4),
        KeepFor.EightHours => TimeSpan.FromHours(8),
        _ => null,
    };

    private void Restore(List<(int At, ClipItem Item)> gone)
    {
        var pins = false;
        foreach (var (at, item) in gone)
        {
            // 消した後にまた同じものをコピーしていたら、そちらを残す
            if (_items.Any(i => i.Id == item.Id || (!i.Pinned && !item.Pinned && i.Hash == item.Hash)))
            {
                continue;
            }

            // 消した後に増えた分だけ後ろへずらす
            var index = item.Pinned ? Math.Min(at, _items.Count) : _items.FindIndex(i => !i.Pinned && i.At <= item.At);
            _items.Insert(index < 0 ? _items.Count : index, item);
            pins |= item.Pinned;
        }

        Trim();
        Changed?.Invoke();
        if (pins)
        {
            PinsChanged?.Invoke();
        }
    }

    /// <summary>件数か大きさの上限を超えた分を、古いほうから消す。いちばん新しい1件は大きくても残す。</summary>
    private void Trim()
    {
        var count = 0;
        var bytes = 0L;
        _items.RemoveAll(i =>
        {
            if (i.Pinned)
            {
                return false;
            }

            count++;
            bytes += i.Bytes;
            return count > 1 && (count > maxItems || bytes > maxBytes);
        });
    }
}
