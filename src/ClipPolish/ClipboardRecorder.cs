using System.Windows.Threading;
using ClipPolish.Core;
using ClipPolish.Win32;

namespace ClipPolish;

/// <summary>コピーを見張って履歴に足す。</summary>
internal sealed class ClipboardRecorder
{
    private const int Tries = 12;

    private readonly MessageWindow _window;
    private readonly History _history;
    private readonly Settings _settings;
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMilliseconds(50) };
    private SourceApp _source = new(null, "");
    private SourceApp _front = new(null, "");
    private int _tries;

    /// <summary>読んでいる間に次のコピーが来たら、古いほうの結果を後から足さないための番号。</summary>
    private int _turn;

    public ClipboardRecorder(MessageWindow window, History history, Settings settings)
    {
        (_window, _history, _settings) = (window, history, settings);
        _window.ClipboardChanged += OnChanged;
        _timer.Tick += (_, _) => Read();
    }

    public bool Paused { get; set; }

    private void OnChanged()
    {
        _timer.Stop();
        _turn++;
        var owner = Native.GetClipboardOwner();
        if (Paused || owner == _window.Handle)
        {
            return;
        }

        _front = SourceApp.Of(Native.GetForegroundWindow());
        _source = SourceApp.Of(owner);
        _tries = 0;

        // 続けて何度も書き換えるアプリがあるので、少し待って落ち着いてから読む
        _timer.Start();
    }

    private async void Read()
    {
        var raw = Exclusion.ByApp([_source.Process, _front.Process], _settings.ExcludedApps) ? RawClip.Skip : ClipboardAccess.TryRead(_window.Handle);
        if (raw is null)
        {
            if (++_tries >= Tries)
            {
                _timer.Stop();
            }

            return;
        }

        _timer.Stop();
        if (raw.Excluded)
        {
            return;
        }

        var turn = _turn;
        var at = DateTimeOffset.Now;
        var from = _source.Name.Length > 0 ? _source : _front;
        var item = await ToItem(raw, from, at);
        if (item is not null && turn == _turn && !Paused)
        {
            _history.Add(item);
        }
    }

    private static async Task<ClipItem?> ToItem(RawClip raw, SourceApp from, DateTimeOffset at)
    {
        var hasImage = raw.Png is not null || raw.Dib is not null;
        if (raw.Files.Count > 0 && !hasImage)
        {
            return ClipItem.FromFiles(raw.Files, from.Name, at);
        }

        // 表計算などは文字と一緒に絵も置く。文字があれば文字として扱う
        if (!string.IsNullOrWhiteSpace(raw.Text) && raw.Files.Count == 0)
        {
            return ClipItem.FromText(raw.Text, from.Name, at, raw.Html, raw.Rtf);
        }

        if (!hasImage)
        {
            return null;
        }

        var title = from.TakesScreenshots ? "スクリーンショット" : "画像";
        return await Task.Run(() => Images.ToItem(new RawImage(raw.Png, raw.Dib), title, from.Name, at));
    }
}
