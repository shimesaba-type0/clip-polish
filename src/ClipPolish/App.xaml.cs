using System.IO;
using System.Windows;
using System.Windows.Threading;
using ClipPolish.Core;
using ClipPolish.Win32;

namespace ClipPolish;

public partial class App : Application
{
    private const string OpenSignal = @"Local\clip-polish-open";

    private Shell? _shell;
    private EventWaitHandle? _signal;
    private RegisteredWaitHandle? _wait;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        _signal = new EventWaitHandle(false, EventResetMode.AutoReset, OpenSignal, out var first);
        if (!first)
        {
            // もう動いているので、そちらのパネルを開いてもらう
            Native.AllowSetForegroundWindow(-1);
            _signal.Set();
            Shutdown();
            return;
        }

        var folder = Environment.GetEnvironmentVariable("CLIP_POLISH_DATA") is { Length: > 0 } f
            ? f
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "clip-polish");
        DispatcherUnhandledException += (_, x) =>
        {
            LogError(folder, x);
            _shell?.Say("うまく動かなかった所があります。続けて使えますが、同じことが起きたら教えてください。");
            x.Handled = _shell is not null;
        };

        try
        {
            _shell = new Shell(folder);
        }
        catch (Exception x) when (x is IOException or UnauthorizedAccessException)
        {
            // このまま始めると、読めなかったピンを空で上書きしてしまう
            MessageBox.Show($"保存先を読めないので始められません。\n{folder}", "clip polish");
            Shutdown();
            return;
        }

        _shell.Start(quiet: e.Args.Contains(Autostart.BackgroundArgument));
        _wait = ThreadPool.RegisterWaitForSingleObject(
            _signal,
            (_, _) => Dispatcher.BeginInvoke(() => _shell.OpenPanel()),
            null,
            Timeout.Infinite,
            executeOnlyOnce: false);
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _wait?.Unregister(null);
        _shell?.Dispose();
        _signal?.Dispose();
        base.OnExit(e);
    }

    /// <summary>どこで何が起きたかだけを残す。コピーした中身が混ざらないよう、エラーの文面は書かない。</summary>
    private static void LogError(string folder, DispatcherUnhandledExceptionEventArgs x)
    {
        try
        {
            Directory.CreateDirectory(folder);
            File.AppendAllText(Path.Combine(folder, "error.log"), $"{DateTime.Now:s} {x.Exception.GetType()}\n{x.Exception.StackTrace}\n\n");
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // 記録できなくても、本体は続ける
        }
    }
}
