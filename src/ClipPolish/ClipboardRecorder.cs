using System.Windows.Threading;
using ClipPolish.Core;
using ClipPolish.Win32;

namespace ClipPolish;

/// <summary>コピーを見張って履歴に足す。</summary>
internal sealed class ClipboardRecorder
{
    private const int QuickTries = 12;
    private const int Tries = 40;

    private readonly MessageWindow _window;
    private readonly History _history;
    private readonly Settings _settings;
    private readonly DispatcherTimer _timer = new();
    private SourceApp _source = new(null, "");
    private SourceApp _front = new(null, "");
    private int _tries;

    /// <summary>画像を開くのに時間がかかっても、コピーした順に足すための列。</summary>
    private Task _queue = Task.CompletedTask;

    /// <summary>履歴を消したら増やす。それより前に始めたコピーは足さない。</summary>
    private int _generation;

    public ClipboardRecorder(MessageWindow window, History history, Settings settings)
    {
        (_window, _history, _settings) = (window, history, settings);
        _window.ClipboardChanged += OnChanged;
        _timer.Tick += (_, _) => Read();
    }

    public bool Paused { get; set; }

    /// <summary>コピーを履歴に残せなかった。知らせる文が付く。</summary>
    public event Action<string>? Missed;

    /// <summary>読んでいる途中のコピーを、履歴に足さずに捨てる。</summary>
    public void Cancel()
    {
        _timer.Stop();
        _generation++;
    }

    private void OnChanged()
    {
        _timer.Stop();
        var owner = Native.GetClipboardOwner();
        if (Paused || owner == _window.Handle)
        {
            return;
        }

        _front = SourceApp.Of(Native.GetForegroundWindow());
        _source = SourceApp.Of(owner);
        _tries = 0;

        // 続けて何度も書き換えるアプリがあるので、少し待って落ち着いてから読む
        _timer.Interval = TimeSpan.FromMilliseconds(50);
        _timer.Start();
    }

    private async void Read()
    {
        var raw = Excluded(_source) || Excluded(_front)
            ? RawClip.Skip
            : ClipboardAccess.TryRead(_window.Handle, owner => Excluded(SourceApp.Of(owner)));
        if (raw is null)
        {
            _tries++;
            if (_tries >= Tries)
            {
                _timer.Stop();
                Missed?.Invoke("ほかのアプリがクリップボードを使っていて、コピーを履歴に残せませんでした。");
            }
            else if (_tries == QuickTries)
            {
                _timer.Interval = TimeSpan.FromMilliseconds(200);
            }

            return;
        }

        _timer.Stop();
        if (ReferenceEquals(raw, RawClip.TooLong))
        {
            Missed?.Invoke($"コピーした文字が大きすぎて({ClipboardAccess.MaxText / 1024 / 1024} MB 超)、履歴に残せませんでした。ふつうの Ctrl+V では貼れます。");
        }
        else if (!ReferenceEquals(raw, RawClip.Skip))
        {
            var from = _source.Name.Length > 0 ? _source : _front;
            await (_queue = AddInTurn(_queue, ToItem(raw, from, DateTimeOffset.Now), _generation));
        }
    }

    private bool Excluded(SourceApp app) => Exclusion.ByApp([app.Process], _settings.ExcludedApps);

    private async Task AddInTurn(Task before, Task<ClipItem?> work, int generation)
    {
        // 前のコピーで起きた失敗は、前のほうで知らせてある
        await before.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing | ConfigureAwaitOptions.ContinueOnCapturedContext);
        if (await work is { } item && generation == _generation && !Paused)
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
            return await Task.Run(() => ClipItem.FromText(raw.Text, from.Name, at, raw.Html, raw.Rtf));
        }

        if (!hasImage)
        {
            return null;
        }

        var title = from.TakesScreenshots ? "スクリーンショット" : "画像";
        return await Task.Run(() => Images.ToItem(new RawImage(raw.Png, raw.Dib), title, from.Name, at));
    }
}
