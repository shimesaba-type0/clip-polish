using System.Collections.Specialized;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Automation;
using System.Windows.Forms;

namespace ClipPolish.E2E;

/// <summary>
/// 本物の Windows の画面で、clip-polish.exe を人と同じように操作して確かめる。
/// 使い方: ClipPolish.E2E.exe (clip-polish.exe の場所) (スクショを置くフォルダー)
/// </summary>
internal static class Program
{
    private const int Ctrl = 0x11, Alt = 0x12, Shift = 0x10, Enter = 0x0D, Tab = 0x09, Esc = 0x1B;
    private const int Left = 0x25, Up = 0x26, Right = 0x27, Down = 0x28, Delete = 0x2E, Comma = 0xBC;

    private const int Back = 0x08, Space = 0x20, End = 0x23, Home = 0x24, Semicolon = 0xBA, Minus = 0xBD;

    private const string StayName = "ウィンドウを開いたままにする";
    private const string SecondTitle = "2つ目の貼り先";

    private static readonly List<string> Results = [];
    private static string _cameraLog = "";
    private static bool _failed;
    private static string _exe = "";
    private static string _out = "";
    private static string _data = "";
    private static Form _form = null!;
    private static TextBox _plain = null!;
    private static RichTextBox _rich = null!;
    private static Process? _app;

    [STAThread]
    private static int Main(string[] args)
    {
        if (args[0] == "--camera")
        {
            return RunCamera(args);
        }

        if (args[0] == "--target")
        {
            return RunTarget();
        }

        _exe = Path.GetFullPath(args[0]);
        _out = Path.GetFullPath(args[1]);
        Directory.CreateDirectory(_out);
        _data = Directory.CreateTempSubdirectory("clip-polish-e2e").FullName;
        Application.EnableVisualStyles();
        _plain = new TextBox { Multiline = true, Dock = DockStyle.Top, Height = 260, Font = new Font("Segoe UI", 12), Name = "plain" };
        _rich = new RichTextBox { Dock = DockStyle.Fill, Font = new Font("Segoe UI", 12), Name = "rich" };
        _form = new Form { Text = "貼り先の見本", StartPosition = FormStartPosition.Manual, Bounds = new Rectangle(20, 20, 900, 640), BackColor = Color.SteelBlue };
        _form.Controls.Add(_rich);
        _form.Controls.Add(_plain);
        _form.Shown += (_, _) => new Thread(RunAll) { IsBackground = true }.Start();
        Application.Run(_form);
        File.WriteAllLines(Path.Combine(_out, "results.txt"), Results);
        return _failed ? 1 : 0;
    }

    private static void RunAll()
    {
        try
        {
            var clock = Stopwatch.StartNew();
            if (Environment.GetEnvironmentVariable("TRY_FLAMESHOT") is { } real) // 一時的
            {
                TryFlameshot(real);
                return;
            }

            StartApp();
            Note($"起動して受け付けるまで {clock.ElapsedMilliseconds} ミリ秒");
            Text();
            RichText();
            ImageCrop();
            Transparency();
            FilesAndKinds();
            Exclusions();
            DeleteAndUndo();
            LongText();
            EditText();
            LineTools();
            JoinTool();
            Snippets();
            SmallEditor();
            SettingsScreen();
            PinsSurvive();
            SecondLaunch();
            LongUse();
            CaptureApps();
            CaptureButton();
            OldFlameshot();
            MoveWindow();
            ResizeWindow();
            StayOpen();
        }
        catch (Exception e)
        {
            Shot("99-error");
            Check($"最後まで進む: {e}\n{Read(Path.Combine(_data, "error.log"))}", false);
        }
        finally
        {
            _app?.Kill();
            _form.BeginInvoke(_form.Close);
        }
    }

    // ---- 場面 ----
    private static void Text()
    {
        Copy(() => Clipboard.SetText("支店のルーターが応答しません"));
        Copy(() => Clipboard.SetText("switch vlan 10 の設定"));
        Focus(_plain);
        SetCursorPos(120, 90);
        Open();
        GetWindowRect(Panel(), out var r);
        Check($"パネルの左上がポインタの右下に出る ({r.Left}, {r.Top})", r.Left is > 120 and < 160 && r.Top is > 90 and < 130);
        CheckRows("新しい順に並ぶ", "switch vlan 10 の設定", "支店のルーターが応答しません");
        Shot("01-list");
        Press(Enter);
        Check("Enter で元のアプリに貼れる", Wait(() => On(() => _plain.Text) == "switch vlan 10 の設定"), On(() => _plain.Text));
        Check("貼ったらパネルが閉じる", !Visible());

        On(() => _plain.Clear());
        Open();
        Press(Down);
        Press(Enter);
        Check("↓ で次を選んで貼れる", Wait(() => On(() => _plain.Text) == "支店のルーターが応答しません"), On(() => _plain.Text));

        On(() => _plain.Clear());
        Open();
        foreach (var c in "VLAN")
        {
            Press(c);
        }

        Check("打つと絞り込まれる", Wait(() => Rows().Count == 1), string.Join("|", Rows()));
        Shot("02-search");
        Press(Esc);
        Check("Esc で検索が消える", Wait(() => Rows().Count == 2) && Visible());
        Press(Esc);
        Check("もう一度 Esc で閉じる", Wait(() => !Visible()));
        Check("閉じると元のアプリに戻る", Wait(() => GetForegroundWindow() == On(() => _form.Handle)));

        Open();
        Chord(Ctrl, Alt, 'V');
        Check("開くキーをもう一度押すと閉じる", Wait(() => !Visible()));

        Open();
        SetCursorPos(600, 600);
        On(() => _form.Activate());
        Click(400, 500);
        Check("ほかの窓を押すと閉じる", Wait(() => !Visible()));
    }

    private static void RichText()
    {
        CopyRich();
        Focus(_rich);
        Open();
        Shot("03-rich");
        Press(Enter);
        Check("Enter なら書式も残る", Wait(() => On(() => _rich.Rtf)!.Contains(@"\b ")), On(() => _rich.Rtf)!);
        On(() => _rich.Clear());
        Open();
        Chord(Shift, Enter);
        Check("Shift+Enter なら文字だけになる", Wait(() => On(() => _rich.Text).Contains("BOLD")) && !On(() => _rich.Rtf)!.Contains(@"\b "), On(() => _rich.Rtf)!);
        On(() => _rich.Clear());
        Open();
        ActsFit("書式付きの行のボタン");
        var plain = Find("書式なしで貼る", ControlType.Button)!.Current.BoundingRectangle;
        Click((int)(plain.X + plain.Width / 2), (int)(plain.Y + plain.Height / 2));
        Check("「書式なし」を押すと文字だけになる", Wait(() => On(() => _rich.Text).Contains("BOLD")) && !On(() => _rich.Rtf)!.Contains(@"\b "), On(() => _rich.Rtf)!);
        On(() => _rich.Clear());
    }

    private static void CopyRich() => Copy(() =>
    {
        var d = new DataObject();
        d.SetData(DataFormats.Rtf, @"{\rtf1\ansi plain {\b BOLD} text}");
        d.SetData(DataFormats.UnicodeText, "plain BOLD text");
        Clipboard.SetDataObject(d, copy: true);
    });

    /// <summary>選んだ行のボタンが、どれもパネルからはみ出さず、重なってもいないことを確かめる。</summary>
    private static void ActsFit(string name)
    {
        GetWindowRect(Panel(), out var r);
        var acts = new[] { "貼る", "書式なしで貼る", "磨く", "ピン留め (Alt+P)", "消す" }
            .Select(n => Find(n, ControlType.Button)?.Current.BoundingRectangle ?? System.Windows.Rect.Empty).ToArray();
        var fit = acts.All(b => !b.IsEmpty && b.Width > 20 && b.Left >= r.Left && b.Right <= r.Right && b.Bottom <= r.Bottom);
        var apart = acts.All(a => acts.Count(b => a.Left < b.Right && b.Left < a.Right && a.Top < b.Bottom && b.Top < a.Bottom) == 1);
        Check($"{name}がパネルに収まる", fit && apart, string.Join(" / ", acts));
        Check($"{name}が、同じ大きさで1行に並ぶ", acts.All(b => Math.Abs(b.Top - acts[0].Top) < 1 && Math.Abs(b.Width - acts[0].Width) < 1 && Math.Abs(b.Height - acts[0].Height) < 1), string.Join(" / ", acts));
    }

    private static void ImageCrop()
    {
        Copy(() =>
        {
            using var b = Sample(1200, 760);
            Clipboard.SetImage(b);
        });
        Focus(_rich);
        Open();
        CheckRows("画像が履歴に入る", "画像", "plain BOLD text");
        Shot("04-image");
        Press(Tab);
        Thread.Sleep(500);
        Shot("05-crop");
        Down_(Shift);
        for (var i = 0; i < 200; i++) Tap(Left, 1);
        for (var i = 0; i < 100; i++) Tap(Up, 1);
        Up_(Shift);
        Thread.Sleep(200);
        Shot("06-crop-box");
        Press(Enter);
        Thread.Sleep(300);
        Chord(Ctrl, 'Z');
        Thread.Sleep(200);
        Chord(Ctrl, 'Y');
        Thread.Sleep(200);
        Shot("07-cropped");
        Chord(Ctrl, Enter);
        Check("切り抜いた画像が貼れる", Wait(() => On(() => _rich.Rtf)!.Contains(@"\pict")));
        Check("切り抜いた大きさになる", On(() =>
        {
            using var i = Clipboard.GetImage();
            return i?.Size;
        }) == new Size(1000, 660), On(() => Clipboard.GetImage()?.Size.ToString()) ?? "なし");
        Open();
        CheckRows("磨いた版が先頭に残り、元も残る", "画像(磨いた版)", "画像");
        Press(Esc);

        // マウスで右下の角を内側へ引く
        Open();
        Press(Down);
        Press(Tab);
        Thread.Sleep(500);
        Chord(Ctrl, 'Z');
        Thread.Sleep(200);
        var picture = Find("磨いている画像", ControlType.Image)!.Current.BoundingRectangle;
        Drag((int)picture.Right, (int)picture.Bottom, (int)(picture.Right - picture.Width / 4), (int)(picture.Bottom - picture.Height / 2));
        Shot("08-crop-drag");
        Chord(Ctrl, Enter);
        Wait(() => !Visible());
        Thread.Sleep(600);
        var dragged = On(() => Clipboard.GetImage()?.Size) ?? default;
        Check("マウスで角を引いて切り抜ける", dragged.Width is > 880 and < 920 && dragged.Height is > 370 and < 390, dragged.ToString());
        On(() => _rich.Clear());
    }

    private static void Transparency()
    {
        Copy(() =>
        {
            using var b = new Bitmap(64, 48, PixelFormat.Format32bppArgb);
            using (var g = Graphics.FromImage(b))
            {
                g.FillRectangle(Brushes.OrangeRed, 32, 0, 32, 48);
            }

            var png = new MemoryStream();
            b.Save(png, ImageFormat.Png);
            var d = new DataObject();
            d.SetData("PNG", false, png);
            Clipboard.SetDataObject(d, copy: true);
        });
        Focus(_plain);
        Open();
        Press(Tab);
        Thread.Sleep(400);
        Shot("09-transparent");
        Down_(Shift);
        Tap(Left, 1);
        Up_(Shift);
        Chord(Ctrl, Enter);
        Wait(() => !Visible());
        Thread.Sleep(500);
        var alpha = On(() =>
        {
            using var s = Clipboard.GetData("PNG") as MemoryStream;
            if (s is null)
            {
                return "PNG なし";
            }

            using var b = new Bitmap(s);
            return $"{b.Width}x{b.Height} 左上={b.GetPixel(0, 0).A} 右={b.GetPixel(40, 10).A}";
        });
        Check("透明な所を残したまま PNG で置く", alpha == "63x48 左上=0 右=255", alpha);
    }

    private static void FilesAndKinds()
    {
        Copy(() => Clipboard.SetFileDropList(new StringCollection { @"C:\Windows\win.ini", @"C:\Windows\System32" }));
        Copy(() => Clipboard.SetText("https://example.com/docs?page=2"));
        Focus(_plain);
        On(() => _plain.Clear());
        Open();
        Check("ファイルとリンクも入る", Rows() is ["https://example.com/docs?page=2", "win.ini、System32", ..], string.Join("|", Rows()));
        for (var i = 0; i < 3; i++) Press(Right);
        Check("→ で種類をリンクだけにする", Wait(() => Rows() is ["https://example.com/docs?page=2"]), string.Join("|", Rows()));
        Press(Right);
        Check("もう一度 → でファイルだけにする", Wait(() => Rows() is ["win.ini、System32"]), string.Join("|", Rows()));
        Shot("10-files");
        Press(Enter);
        Thread.Sleep(600);
        Check("ファイルはファイルとして置く", On(() => Clipboard.GetFileDropList().Cast<string>().ToArray()) is [@"C:\Windows\win.ini", @"C:\Windows\System32"]);
    }

    private static void Exclusions()
    {
        foreach (var (format, data) in new (string, byte[])[]
        {
            ("ExcludeClipboardContentFromMonitorProcessing", [1]),
            ("Clipboard Viewer Ignore", [1]),
            ("CanIncludeInClipboardHistory", [0, 0, 0, 0]),
        })
        {
            Copy(() =>
            {
                var d = new DataObject();
                d.SetData(DataFormats.UnicodeText, "secret " + format);
                d.SetData(format, false, new MemoryStream(data));
                Clipboard.SetDataObject(d, copy: true);
            });
        }

        Copy(() =>
        {
            var d = new DataObject();
            d.SetData(DataFormats.UnicodeText, "ok to keep");
            d.SetData("CanIncludeInClipboardHistory", false, new MemoryStream([1, 0, 0, 0]));
            Clipboard.SetDataObject(d, copy: true);
        });
        Open();
        var rows = Rows();
        Check("残すなという印のあるものは入らない", !rows.Any(r => r.StartsWith("secret")) && rows[0] == "ok to keep", string.Join("|", rows));
        Press(Esc);
        Wait(() => !Visible());
    }

    private static void DeleteAndUndo()
    {
        Open();
        var before = Rows();
        Press(Delete);
        Check("Delete で1件消える", Wait(() => Rows().Take(3).SequenceEqual(before.Skip(1).Take(3))), string.Join("|", Rows()));
        Shot("11-delete");
        Invoke("元に戻す");
        Check("通知から元に戻せる", Wait(() => Rows().SequenceEqual(before)), string.Join("|", Rows()));

        for (var i = 0; i < 8; i++)
        {
            Down_(Delete);
            Thread.Sleep(30);
        }

        Up_(Delete);
        Thread.Sleep(200);
        Check("Delete を押しっぱなしにしても1件しか消えない", Rows().Take(3).SequenceEqual(before.Skip(1).Take(3)), string.Join("|", Rows()));
        Press(Delete);
        Thread.Sleep(200);
        Invoke("元に戻す");
        Check("続けて消した分もまとめて元に戻せる", Wait(() => Rows().SequenceEqual(before)), string.Join("|", Rows()));
        Press(Esc);
        Wait(() => !Visible());
    }

    private static void LongText()
    {
        Copy(() => Clipboard.SetText("LOG " + new string('x', 10_000_000)));
        Thread.Sleep(1000);
        Focus(_plain);
        var clock = Stopwatch.StartNew();
        Open();
        Note($"20 MB の文字がある一覧が開くまで {clock.ElapsedMilliseconds} ミリ秒");
        Check("長いログも履歴に入る", Rows()[0].StartsWith("LOG xxx"));
        Press(Tab);
        Thread.Sleep(300);
        Shot("19-too-long-to-edit");
        Press(Esc);
        Wait(() => !Visible());

        Copy(() => Clipboard.SetText("HUGE " + new string('y', 40_000_000)));
        Thread.Sleep(1500);
        Shot("20-too-large");
        Copy(() => Clipboard.SetText("after huge"));
        Open();
        Check("大きすぎる文字は入れず、次のコピーは入る", Rows() is ["after huge", var second, ..] && second.StartsWith("LOG"), string.Join("|", Rows().Select(r => r[..Math.Min(20, r.Length)])));
        Note($"長いログの後のメモリ {Memory()} MB");
        Press(Down);
        Press(Delete);
        Press(Esc);
        Wait(() => !Visible());
    }

    private static void EditText()
    {
        Copy(() => Clipboard.SetText("first\r\nsecond"));
        Focus(_plain);
        On(() => _plain.Clear());
        Open();
        Press(Tab);
        Thread.Sleep(300);
        foreach (var c in "ABC")
        {
            Press(c);
        }

        Shot("12-text");
        Chord(Ctrl, Alt, 'V');
        Thread.Sleep(200);
        Check("編集中に開くキーを押しても消えない", Visible());
        Chord(Ctrl, Enter);
        Check("直した文字が貼れる", Wait(() => On(() => _plain.Text).ToLowerInvariant() == "first\r\nsecondabc"), On(() => _plain.Text));
    }

    /// <summary>各行の頭と末尾に足す。</summary>
    private static void LineTools()
    {
        const string source = "alpha\r\nbravo\r\n\r\ncharlie";
        Copy(() => Clipboard.SetText(source));
        Focus(_plain);
        On(() => _plain.Clear());
        Open();
        Press(Tab);
        Thread.Sleep(300);
        ToolsFit("文字を磨く画面");
        Check("何もしていなければ、元に戻すは押せない", Wait(() => !Enabled("元に戻す") && !Enabled("やり直す")));
        Chord(Alt, 'H');
        Press(Minus);
        Press(Space);
        Edited("行頭の欄に打つそばから、空の行のほかに付く", "- alpha\r\n- bravo\r\n\r\n- charlie");
        Press(Back);
        Press(Back);
        Edited("欄を空にすると元どおりになる", source);
        Press(Minus);
        Press(Space);
        Chord(Ctrl, 'Z');
        Edited("何文字打っても、1回で元に戻る", source);
        Check("戻すと欄も空になる", Value("行頭に足す文字").Length == 0, Value("行頭に足す文字"));
        Check("元に戻した後は、やり直すだけが押せる", Wait(() => !Enabled("元に戻す") && Enabled("やり直す")));
        Invoke("やり直す");
        Edited("やり直すと、また付く", "- alpha\r\n- bravo\r\n\r\n- charlie");
        Invoke("元に戻す");
        Edited("ボタンでも元に戻る", source);

        Check("番号の欄は、番号を書くまで出ない", Find("番号の始まり", ControlType.Edit) is null);
        Set("行頭に足す文字", "SW-%3n ");
        Edited("番号が付く", "SW-001 alpha\r\nSW-002 bravo\r\n\r\nSW-003 charlie");
        Set("番号の始まり", "98");
        Set("番号をいくつずつ増やすか", "2");
        Edited("途中の番号から、飛ばして数える", "SW-098 alpha\r\nSW-100 bravo\r\n\r\nSW-102 charlie");
        Shot("12-lines");
        ToolsFit("番号の欄が出ているとき");
        Toggle("カウントダウン");
        Edited("カウントダウンは、最後の行が1になる", "SW-003 alpha\r\nSW-002 bravo\r\n\r\nSW-001 charlie");
        Invoke("ひな形 番号");
        Invoke("ひな形 番号");
        Edited("ひな形をもう一度押すと外れる", source);

        // 1行目だけを選んで足す
        Find("貼る前の文字", ControlType.Edit)!.SetFocus();
        Chord(Ctrl, Home);
        Chord(Shift, Down);
        Chord(Alt, 'E');
        Press(Semicolon);
        Edited("選んだ行だけに付く", "alpha;\r\nbravo\r\n\r\ncharlie");
        Check("選んだ行に足していると書いてある", Find("選んだ1行に足しています", ControlType.Text) is not null, string.Join("|", Texts()));
        Chord(Ctrl, Enter);
        Check("足した文字が貼れる", Wait(() => On(() => _plain.Text) == "alpha;\r\nbravo\r\n\r\ncharlie"), On(() => _plain.Text));
    }

    /// <summary>文の途中で切れた改行をつなぐ。</summary>
    private static void JoinTool()
    {
        const string source = "本日の作業は予定どおりに進み、夕方までにすべて終わる見込みが出ま\r\nした。\r\n\r\n・ルーター\r\n・スイッチ";
        const string joined = "本日の作業は予定どおりに進み、夕方までにすべて終わる見込みが出ました。\r\n\r\n・ルーター\r\n・スイッチ";
        Copy(() => Clipboard.SetText(source));
        Open();
        Press(Tab);
        Thread.Sleep(300);
        Chord(Alt, 'J');
        Edited("文の途中の改行だけをつなぐ", joined);
        Shot("12-join");
        Chord(Ctrl, 'Z');
        Edited("つないだ改行を元に戻せる", source);
        Find("貼る前の文字", ControlType.Edit)!.SetFocus();
        Chord(Ctrl, End);
        Chord(Shift, Up);
        Chord(Alt, 'J');
        Edited("行を選ぶと、箇条書きでもつなぐ", source.Replace("・ルーター\r\n", "・ルーター"));
        Press(Esc);
        Press(Esc);
        Wait(() => !Visible());
    }

    /// <summary>変数の付いた定型文を作り、埋めて貼る。</summary>
    private static void Snippets()
    {
        Copy(() => Clipboard.SetText("本社の点検は 10時 から"));
        Focus(_plain);
        On(() => _plain.Clear());
        Open();
        Press(Tab);
        Thread.Sleep(300);
        Chord(Ctrl, Home);
        Down_(Shift);
        Press(Right);
        Press(Right);
        Up_(Shift);
        Chord(Alt, 'V');
        Chord(Alt, 'V');
        Edited("選んだ文字が、変数の初めの値になる。2回押しても重ならない", "{{変数1:本社}}の点検は 10時 から");
        var toast = Find("ここはもう変数です。名前を打ち直せます", ControlType.Text)?.Current.BoundingRectangle ?? System.Windows.Rect.Empty;
        var keep = Find("定型文に保存", ControlType.Button)!.Current.BoundingRectangle;
        Check("通知が、次に押すボタンに重ならない", !toast.IsEmpty && !toast.IntersectsWith(keep), $"{toast} / {keep}");
        Press('P');
        Press('L');
        Edited("続けて名前を打てる", "{{pl:本社}}の点検は 10時 から");
        Shot("12-variable");
        Chord(Ctrl, 'S');
        Thread.Sleep(200);
        Press(Esc);
        CheckRows("定型文がピンに増え、元の履歴も残る", "本社の点検は 10時 から", "本社の点検は 10時 から");
        Check("変数があると書いてある", Texts().Any(t => t.Contains("変数あり")), string.Join("|", Texts()));

        Chord(Alt, '1');
        Press(Enter);
        Check("貼る前に、変数を聞く", Wait(() => Find("pl", ControlType.Edit) is not null) && Value("pl") == "本社" && On(() => _plain.Text) == "");
        Thread.Sleep(200);
        Press('H');
        Press('Q');
        Check("埋めた文がその場で見える", Wait(() => Texts().Any(t => t.StartsWith("hqの点検は"))), string.Join("|", Texts()));
        Shot("12-fill");
        Press(Enter);
        Check("埋めて貼れる", Wait(() => On(() => _plain.Text) == "hqの点検は 10時 から"), On(() => _plain.Text));

        On(() => _plain.Clear());
        Open();
        Chord(Alt, '1');
        Press(Enter);
        Check("前に入れた値を覚えている", Wait(() => Find("pl", ControlType.Edit) is not null) && Value("pl") == "hq");
        Check("全部埋まっていれば、Enter で貼ると書いてある", Find("Enter で貼る", ControlType.Text) is not null, string.Join("|", Texts()));
        Press(End);
        Press('X');
        On(() => _form.Activate());
        Thread.Sleep(200);
        Chord(Ctrl, Alt, 'V');
        Thread.Sleep(400);
        Press('Y');
        Check("ほかの窓から戻っても、続きから打てる", Wait(() => Value("pl") == "hqxy"), Value("pl"));
        Press(Esc);
        Check("Esc で一覧に戻る", Wait(() => Rows().Count > 0) && Visible());
        Press(Esc);
        Wait(() => !Visible());

        Check("定型文の中身がそのまま書かれていない", File.ReadAllBytes(Path.Combine(_data, "pins.dat")) is var pins
            && pins.AsSpan().IndexOf(Encoding.UTF8.GetBytes("点検")) < 0 && pins.AsSpan().IndexOf(Encoding.Unicode.GetBytes("点検")) < 0);
        _app!.Kill();
        _app.WaitForExit();
        StartApp();
        Copy(() => Clipboard.SetText("hosts: {{ inventory }}"));
        Focus(_plain);
        Open();
        CheckRows("起動し直しても定型文は残る", "本社の点検は 10時 から", "hosts: {{ inventory }}");
        Press(Enter);
        Check("コピーしただけの {{ }} は、聞かずにそのまま貼る", Wait(() => On(() => _plain.Text) == "hosts: {{ inventory }}"), On(() => _plain.Text));

        // 上書きと、磨く画面から聞くとき
        On(() => _plain.Clear());
        Open();
        Chord(Alt, '1');
        Press(Tab);
        Thread.Sleep(300);
        Press('X');
        Chord(Ctrl, 'S');
        Check("変えたら上書きでき、上書きした後は押せない", Wait(() => !Enabled("上書き保存")));
        Chord(Ctrl, Enter);
        Check("磨く画面から貼るときも聞く", Wait(() => Find("pl", ControlType.Edit) is not null) && Value("pl") == "本社");
        Press(Esc);
        Edited("Esc で磨く画面に戻る", "{{pl:本社}}の点検は 10時 からx");
        Chord(Ctrl, Enter);
        Wait(() => Find("pl", ControlType.Edit) is not null);
        Thread.Sleep(200);
        Invoke("埋めずに貼る");
        Check("埋めずに、書いてあるとおりにも貼れる", Wait(() => On(() => _plain.Text) == "{{pl:本社}}の点検は 10時 からx"), On(() => _plain.Text));

        // 後のテストのために片づける
        On(() => _plain.Clear());
        Open();
        Check("上書きしても、ピンは増えない", Rows().Count(r => r.StartsWith("本社の点検")) == 1, string.Join("|", Rows()));
        Chord(Alt, '1');
        Press(Delete);
        Press(Esc);
        Wait(() => !Visible());
    }

    /// <summary>いちばん小さくしても使えること。磨いている間に元の項目が消えても、直した文字を失わないこと。</summary>
    private static void SmallEditor()
    {
        var log = string.Join("\r\n", Enumerable.Range(0, 5000).Select(i => $"{i:0000} the quick brown fox jumps over the lazy dog"));
        Copy(() => Clipboard.SetText(log));
        Focus(_plain);
        Open();
        Press(Tab);
        Thread.Sleep(800);
        var clock = Stopwatch.StartNew();
        Set("行頭に足す文字", "> ");
        var first = clock.ElapsedMilliseconds;
        Set("行頭に足す文字", ">> ");
        Check($"5000行でも、足すのに待たされない ({first}、{clock.ElapsedMilliseconds - first} ミリ秒)", clock.ElapsedMilliseconds < 4000 && Value("貼る前の文字").StartsWith(">> 0000"));
        Press(Esc);
        Press(Esc);
        Wait(() => !Visible());

        Copy(() => Clipboard.SetText("one\r\ntwo"));
        Open();
        Press(Tab);
        Thread.Sleep(300);
        Set("行頭に足す文字", "%n ");
        GetWindowRect(Panel(), out var r);
        Drag(r.Right - 3, r.Bottom - 3, r.Left + 200, r.Top + 200);
        Thread.Sleep(300);
        Shot("12-small");
        ToolsFit("いちばん小さくしたとき", 60);

        // 同じ文字をコピーし直すと、磨いている元の項目は新しいものに入れ替わる
        Copy(() => Clipboard.SetText("one\r\ntwo"));
        Chord(Ctrl, Alt, 'V');
        Thread.Sleep(400);
        Press(Esc);
        CheckRows("磨いている間に元が消えても、直した文字は残る", "1 one 2 two", "one two");
        Press(Esc);
        Wait(() => !Visible());
    }

    /// <summary>磨く画面の道具が、どれもパネルからはみ出さないことを確かめる。</summary>
    private static void ToolsFit(string name, int room = 200)
    {
        GetWindowRect(Panel(), out var r);
        var tools = new[] { "行頭に足す文字", "行末に足す文字", "ひな形 番号", "改行をつなぐ", "変数にする", "定型文に保存", "元に戻す", "やり直す" }
            .Select(n => Find(n, null)?.Current.BoundingRectangle ?? System.Windows.Rect.Empty).ToArray();
        Check($"{name}の道具がパネルに収まる", tools.All(b => !b.IsEmpty && b.Width > 20 && b.Left >= r.Left && b.Right <= r.Right && b.Bottom <= r.Bottom), string.Join(" / ", tools));
        var editor = Find("貼る前の文字", ControlType.Edit)!.Current.BoundingRectangle;
        Check($"{name}に、文を書く広さが残っている", editor.Height > room, editor.ToString());
    }

    private static void Edited(string name, string expected) =>
        Check(name, Wait(() => Value("貼る前の文字") == expected), Value("貼る前の文字"));

    private static string Value(string name) =>
        Find(name, ControlType.Edit) is { } e ? ((ValuePattern)e.GetCurrentPattern(ValuePattern.Pattern)).Current.Value : "(ない)";

    private static void Set(string name, string value) =>
        ((ValuePattern)Find(name, ControlType.Edit)!.GetCurrentPattern(ValuePattern.Pattern)).SetValue(value);

    private static bool Enabled(string button) => Find(button, ControlType.Button)?.Current.IsEnabled == true;

    private static void Toggle(string name) =>
        ((TogglePattern)Find(name, ControlType.Button)!.GetCurrentPattern(TogglePattern.Pattern)).Toggle();

    private static void SettingsScreen()
    {
        Open();
        Chord(Ctrl, Comma);
        Thread.Sleep(400);
        Shot("13-settings");
        SelectChoice("暗い");
        Thread.Sleep(300);
        Shot("14-settings-dark");
        SelectChoice("4時間");
        var json = File.ReadAllText(Path.Combine(_data, "settings.json"));
        Check("設定が保存される", json.Contains("\"Dark\"") && json.Contains("\"FourHours\""), json);

        // 開くキーを変えて、新しいキーで開く
        Find("パネルを開くキー", ControlType.Edit)!.SetFocus();
        Thread.Sleep(200);
        Chord(Ctrl, Shift, 'Y');
        Thread.Sleep(300);
        Shot("15-hotkey");
        Press(Esc);
        Thread.Sleep(200);
        Press(Esc);
        Wait(() => !Visible());
        Chord(Ctrl, Shift, 'Y');
        Check("開くキーを変えられる", Wait(Visible));
        Shot("16-list-dark");
        Press(Esc);
        Wait(() => !Visible());
        Chord(Ctrl, Alt, 'V');
        Thread.Sleep(400);
        Check("前のキーでは開かない", !Visible());
        _app!.Kill();
        _app.WaitForExit();
        File.WriteAllText(Path.Combine(_data, "settings.json"), "{}");
        StartApp();
    }

    private static void PinsSurvive()
    {
        Copy(() => Clipboard.SetText("pin-me-0001"));
        Copy(() => Clipboard.SetText("forget-me-0002"));
        Focus(_plain);
        Open();
        Press(Down);
        Chord(Alt, 'P');
        Check("Alt+P でピンが上に来る", Wait(() => Rows() is ["pin-me-0001", "forget-me-0002"]), string.Join("|", Rows()));
        Shot("17-pin");
        Press(Esc);
        Wait(() => !Visible());

        foreach (var f in Directory.EnumerateFiles(_data, "*", SearchOption.AllDirectories))
        {
            var bytes = File.ReadAllBytes(f);
            foreach (var secret in new[] { "pin-me-0001", "forget-me-0002" })
            {
                Check($"{Path.GetFileName(f)} に中身がそのまま書かれていない",
                    bytes.AsSpan().IndexOf(Encoding.UTF8.GetBytes(secret)) < 0 && bytes.AsSpan().IndexOf(Encoding.Unicode.GetBytes(secret)) < 0);
            }
        }

        _app!.Kill();
        _app.WaitForExit();
        StartApp();
        Focus(_plain);
        Open();
        CheckRows("起動し直すとピンだけが残る", "pin-me-0001");
        Check("起動し直すと履歴は消えている", Rows().Count == 1, string.Join("|", Rows()));
        Press(Esc);
        Wait(() => !Visible());
    }

    private static void SecondLaunch()
    {
        using var second = Launch();
        Check("2つ目は起動せず、動いているほうが開く", second.WaitForExit(15000) && Wait(Visible));
        Shot("18-second");
        Check("エラーの記録がない", !File.Exists(Path.Combine(_data, "error.log")), Read(Path.Combine(_data, "error.log")));
    }

    /// <summary>何日も動かし続けても、メモリが増え続けないこと。</summary>
    private static void LongUse()
    {
        Press(Esc);
        Wait(() => !Visible());
        using var a = Sample(1600, 900);
        using var b = Sample(1500, 850);
        var blank = 0;
        void Round(int times)
        {
            for (var i = 0; i < times; i++)
            {
                On(() => Clipboard.SetImage(i % 2 == 0 ? a : b));
                Thread.Sleep(150);
                Chord(Ctrl, Alt, 'V');
                Wait(Visible);
                if (i % 4 == 0)
                {
                    Thread.Sleep(150);
                    blank += Drawn() ? 0 : 1;
                }

                if (i % 5 == 0)
                {
                    Press(Tab);
                    Thread.Sleep(80);
                    Press(Esc);
                }

                Press(Esc);
                Wait(() => !Visible());
            }
        }

        Round(20);
        var first = Memory();
        Round(60);
        var last = Memory();
        Check($"開け閉めとコピーを80回くり返しても増え続けない ({first} MB → {last} MB)", last < first + 80);
        Check("何度開いても中身が描かれる", blank == 0, $"20回のうち {blank} 回が空");
    }

    private static long Memory()
    {
        _app!.Refresh();
        return _app.PrivateMemorySize64 / 1024 / 1024;
    }

    /// <summary>撮影のキーで呼ぶアプリを設定で変える。撮影アプリの代わりは、このテストの exe が務める。</summary>
    private static void CaptureApps()
    {
        var log = Path.Combine(_data, "camera log.txt");
        Focus(_plain);
        SetCursorPos(300, 60);
        Open();
        Chord(Ctrl, Comma);
        Thread.Sleep(400);
        SelectChoice("Flameshot");
        Check("Flameshot を選ぶと、見つからないことと場所を選ぶボタンが出る", Wait(() =>
            Find("flameshot.exe が見つかりません。場所を選んでください。", ControlType.Text) is not null && Find("flameshot.exe を選ぶ", ControlType.Button) is not null));
        SelectChoice("その他");
        Set("撮影に使う exe の場所", "\"" + QuietCamera() + "\"");
        Set("撮影に使う exe の引数", $"--camera \"{log}\" one \"two three\"");
        Find("撮影に使う exe の引数", ControlType.Edit)!.SetFocus();
        Thread.Sleep(200);
        Shot("27-capture-app");
        Press(Esc);
        Thread.Sleep(200);
        Press(Esc);
        Wait(() => !Visible());

        Chord(Ctrl, Alt, 'P');
        Check("その他に選んだアプリを、書いた引数で呼ぶ", Wait(() => Read(log) == "one|two three", 10000), Read(log));
        Open();
        Check("そのアプリで撮った画像が履歴に入る", Wait(() => Find("321 × 123", null) is not null || Texts().Any(t => t.Contains("321 × 123"))), string.Join("|", Texts()));
        Press(Esc);
        Wait(() => !Visible());

        _cameraLog = log;
    }

    private static void TryFlameshot(string exe) // 一時的
    {
        File.WriteAllText(Path.Combine(_data, "settings.json"), $$"""{ "CaptureWith": "Flameshot", "FlameshotPath": {{System.Text.Json.JsonSerializer.Serialize(exe)}} }""");
        StartApp();
        var step = 0;
        void Round(string arguments, string size, params int[] keys)
        {
            step++;
            Copy(() => Clipboard.SetText($"marker {step}"));
            Open();
            Chord(Ctrl, Comma);
            Thread.Sleep(400);
            Set("Flameshot の引数", arguments);
            Press(Esc);
            Thread.Sleep(200);
            Press(Esc);
            Wait(() => !Visible());
            Focus(_plain);
            Chord(Ctrl, Alt, 'P');
            Thread.Sleep(5000);
            Shot($"f{step}-1");
            var w = 200 + step * 50;
            Drag(300, 250, 300 + w, 450);
            Thread.Sleep(800);
            Shot($"f{step}-2");
            Chord(keys);
            Thread.Sleep(2500);
            Note($"REAL-CLIP {arguments}: 画像 {On(() => Clipboard.ContainsImage())} / 形式 {On(() => string.Join(",", Clipboard.GetDataObject()?.GetFormats() ?? []))} / 動いている flameshot {string.Join(",", Process.GetProcesses().Where(p => p.ProcessName.StartsWith("flameshot")).Select(p => $"{p.ProcessName}:{p.Id}"))}");
            Shot($"f{step}-3");
            Open();
            Note($"REAL {arguments} + {size}: 幅 {w} / {string.Join("|", Rows().Take(3))} / {string.Join("|", Texts().Take(8))}");
            Shot($"f{step}-4");
            Press(Esc);
            Wait(() => !Visible());
            for (var i = 0; i < 3; i++)
            {
                Press(Esc);
                Thread.Sleep(300);
            }
        }

        Round("gui", "Ctrl+C", Ctrl, 'C');
        Round("gui --clipboard", "Enter", Enter);
        Round("gui", "Ctrl+C (2回目)", Ctrl, 'C');
        Round("gui", "Enter", Enter);
        Round("gui", "Ctrl+S", Ctrl, 'S');
    }

    /// <summary>古くて呼べない Flameshot を選んだら、何も起きないまま終わらせずに知らせる。</summary>
    private static void OldFlameshot()
    {
        const string message = "この Flameshot (12.1) は古く、呼び出せません。13 以降に更新してください";
        var folder = Directory.CreateDirectory(Path.Combine(_data, "flameshot")).FullName;
        var exe = Path.Combine(folder, "flameshot.exe");
        var log = Path.Combine(folder, "called.txt");
        FakeFlameshot(exe, "12.1.0.0");
        bool Told() => Wait(() => Visible() && Find(message, ControlType.Text) is not null);
        void Away()
        {
            Press(Esc);
            Thread.Sleep(200);
            Press(Esc);
            Wait(() => !Visible());
        }

        Focus(_plain);
        SetCursorPos(300, 60);
        Open();
        Chord(Ctrl, Comma);
        Thread.Sleep(400);
        SelectChoice("Flameshot");
        Check("古い Flameshot を選ぶと、設定の欄で知らせる", Wait(() => Texts().Any(t => t.StartsWith(message + "。") && t.Contains(exe))), string.Join("|", Texts()));
        Shot("32-old-flameshot");
        Away();

        Chord(Ctrl, Alt, 'P');
        Check("古い Flameshot で撮ろうとすると、知らせる", Told(), string.Join("|", Texts()));
        Shot("33-old-flameshot-capture");
        Away();
        Chord(Ctrl, Alt, Shift, 'P');
        Check("待ってから撮るときは、待ち始める前に知らせる", Told() && Countdown() == default, string.Join("|", Texts()));
        Away();
        Open();
        Invoke("画面を撮る");
        Check("カメラのボタンでも知らせる", Told(), string.Join("|", Texts()));
        Check("古い Flameshot は呼ばない", !File.Exists(log), Read(log));

        SelectChoice("その他");
        var before = (Path: Value("撮影に使う exe の場所"), Arguments: Value("撮影に使う exe の引数"));
        Set("撮影に使う exe の場所", exe);
        Set("撮影に使う exe の引数", "gui");
        Check("「その他」で選んでも知らせる", Wait(() => Find(message + "。", ControlType.Text) is not null), string.Join("|", Texts()));
        Set("撮影に使う exe の引数", "");
        Check("引数なしなら動くので、知らせない", Wait(() => Find(message + "。", ControlType.Text) is null));

        FakeFlameshot(exe, "13.0.0.0");
        SelectChoice("Flameshot");
        Check("更新すれば、知らせが消える", Wait(() => Find(exe + " を使います。", ControlType.Text) is not null), string.Join("|", Texts()));
        Away();
        Chord(Ctrl, Alt, 'P');
        Check("新しい Flameshot は、いつものボタンを出す形で呼ぶ", Wait(() => Read(log) == "gui", 10000), Read(log));
        Open();
        Chord(Ctrl, Comma);
        Thread.Sleep(400);
        Check("はじめは「いつものボタンを出す」が選ばれている", Selected("いつものボタンを出す") && !Selected("確定したらコピー") && Value("Flameshot の引数") == "gui");
        SelectChoice("確定したらコピー");
        Check("呼び方を選ぶと、引数の欄に入る", Wait(() => Value("Flameshot の引数") == "gui --clipboard"), Value("Flameshot の引数"));
        Check("呼び方を変えると、説明も変わる", Wait(() => Texts().Any(t => t.StartsWith("Enter かチェックのボタンで、"))), string.Join("|", Texts()));
        Find("Flameshot の引数", ControlType.Edit)!.SetFocus();
        Thread.Sleep(200);
        Shot("34-flameshot-style");
        Away();
        File.Delete(log);
        Chord(Ctrl, Alt, 'P');
        Check("「確定したらコピー」では、クリップボードへ入れさせる", Wait(() => Read(log) == "gui --clipboard", 10000), Read(log));
        Open();
        Chord(Ctrl, Comma);
        Thread.Sleep(400);
        Set("Flameshot の引数", "gui --delay 100");
        Check("引数を書き換えると、どちらの呼び方も選ばれていない", Wait(() => !Selected("いつものボタンを出す") && !Selected("確定したらコピー")));
        Away();
        File.Delete(log);
        Chord(Ctrl, Alt, 'P');
        Check("Flameshot を、書き換えた引数で呼ぶ", Wait(() => Read(log) == "gui --delay 100", 10000), Read(log));
        Open();
        Chord(Ctrl, Comma);
        Thread.Sleep(400);
        Find("Flameshot の引数", ControlType.Edit)!.SetFocus();
        Set("Flameshot の引数", "");
        Check("引数を消している間は、欄を書き換えない", Wait(() => Selected("いつものボタンを出す")) && Value("Flameshot の引数") == "", Value("Flameshot の引数"));
        Find("いつものボタンを出す", ControlType.RadioButton)!.SetFocus();
        Check("引数を空にして離れると、gui に戻る", Wait(() => Value("Flameshot の引数") == "gui"), Value("Flameshot の引数"));
        Away();

        // 後のテストのために、元のアプリに戻す
        Open();
        Chord(Ctrl, Comma);
        Thread.Sleep(400);
        SelectChoice("その他");
        Set("撮影に使う exe の場所", before.Path);
        Set("撮影に使う exe の引数", before.Arguments);
        Away();
    }

    /// <summary>
    /// Flameshot の代わり。版だけを本物に似せ、呼ばれた引数を書き残す。引数がなければ、常駐するふりをしてしばらく動く。
    /// Windows に入っている C# コンパイラーで、その場で作る。
    /// </summary>
    private static void FakeFlameshot(string exe, string version)
    {
        var source = Path.ChangeExtension(exe, ".cs");
        File.WriteAllText(source, $$"""
            using System.Windows.Forms;
            [assembly: System.Reflection.AssemblyFileVersion("{{version}}")]
            static class Program
            {
                static void Main(string[] args)
                {
                    if (args.Length > 0)
                    {
                        System.IO.File.WriteAllText(System.IO.Path.Combine(Application.StartupPath, "called.txt"), string.Join(" ", args));
                        return;
                    }

                    var timer = new Timer { Interval = 4000 };
                    timer.Tick += delegate { Application.Exit(); };
                    timer.Start();
                    Application.Run();
                }
            }
            """);
        var compiler = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), @"Microsoft.NET\Framework64\v4.0.30319\csc.exe");
        using var p = Process.Start(new ProcessStartInfo(compiler, $"/nologo /target:winexe /out:\"{exe}\" /r:System.Windows.Forms.dll \"{source}\"") { UseShellExecute = false })!;
        p.WaitForExit();
        if (p.ExitCode != 0 || FileVersionInfo.GetVersionInfo(exe).FileVersion != version)
        {
            throw new InvalidOperationException("Flameshot の代わりを作れません");
        }
    }

    /// <summary>パネルのボタンと、待っている間の残り秒数。CaptureApps で選んだ代わりのアプリで確かめる。</summary>
    private static void CaptureButton()
    {
        var log = _cameraLog;
        string Delay() => ((ValuePattern)Find("撮るまで待つ秒数", ControlType.Edit)!.GetCurrentPattern(ValuePattern.Pattern)).Current.Value;
        IntPtr form = On(() => _form.Handle);
        bool Taken(int milliseconds = 10000) => Wait(() => Read(log) == "one|two three", milliseconds);
        void Forget()
        {
            Thread.Sleep(200);
            File.Delete(log);
        }

        Rectangle Of(IntPtr hwnd)
        {
            GetWindowRect(hwnd, out var r);
            return Rectangle.FromLTRB(r.Left, r.Top, r.Right, r.Bottom);
        }

        void ClickOn(string name)
        {
            var r = Find(name, ControlType.Button)!.Current.BoundingRectangle;
            Click((int)(r.X + r.Width / 2), (int)(r.Y + r.Height / 2));
        }

        // 使っているアプリに Esc が届いた回数
        var escapes = 0;
        On(() => _plain.KeyDown += (_, e) => escapes += e.KeyCode == Keys.Escape ? 1 : 0);
        Focus(_plain);
        SetCursorPos(300, 60);
        Thread.Sleep(300);
        using var before = Screenshot();
        Forget();

        // キーで待つ
        var clock = Stopwatch.StartNew();
        Chord(Ctrl, Alt, Shift, 'P');
        Check("待っている間は残り秒数が出る", Wait(() => Countdown() != default), "");
        var at = Of(Countdown());
        Thread.Sleep(200);
        using (var during = Screenshot())
        {
            Check("残り秒数が実際に描かれている", Difference(before, during, at) > 0.5, $"{at} / {Difference(before, during, at):0.000}");
        }

        Check("残り秒数が出ても、使っているアプリが前のまま", GetForegroundWindow() == form);
        Shot("30-countdown");
        Check("少し待ってから撮るキーも、同じアプリを呼ぶ", Taken() && clock.ElapsedMilliseconds >= 2900, $"{clock.ElapsedMilliseconds} ミリ秒 / {Read(log)}");
        Check("撮った画面に、残り秒数が写っていない", InPicture(before, at) < 0.01, $"{InPicture(before, at):0.000}");

        Check("撮り始める前に、Esc を手放している", Read(log + ".esc") == "True", Read(log + ".esc"));
        Press(Esc);
        Check("撮った後の Esc は、使っているアプリに届く", Wait(() => escapes == 1, 1000), $"{escapes}");

        // 途中でやめる
        Forget();
        Chord(Ctrl, Alt, Shift, 'P');
        Check("残り秒数に、Esc でやめられると書いてある", Wait(() => Countdown() is var c && c != default && AutomationElement.FromHandle(c)
            .FindFirst(TreeScope.Descendants, new PropertyCondition(AutomationElement.NameProperty, "Esc かクリックでやめる")) is not null));
        Press(Esc);
        Check("待っている間に Esc を押すと、ほかのアプリが前でもやめる", Wait(() => Countdown() == default, 600) && GetForegroundWindow() == form);
        Thread.Sleep(200);
        Check("やめるための Esc は、使っているアプリに届かない", escapes == 1, $"{escapes}");
        Press(Esc);
        Check("やめた後の Esc は、使っているアプリに届く", Wait(() => escapes == 2, 1000), $"{escapes}");
        Chord(Ctrl, Alt, Shift, 'P');
        var shown = Wait(() => Countdown() != default);
        Chord(Ctrl, Alt, 'P');
        Check("待っている間に撮影のキーを押すと、やめる", shown && Wait(() => Countdown() == default, 600));
        Chord(Ctrl, Alt, Shift, 'P');
        shown = Wait(() => Countdown() != default);
        Click(at.X + at.Width / 2, at.Y + at.Height / 2);
        Check("残り秒数をクリックすると、やめる", shown && Wait(() => Countdown() == default, 600));
        Check("残り秒数をクリックしても、使っているアプリが前のまま", GetForegroundWindow() == form);
        Thread.Sleep(3600);
        Check("やめた後は撮らない", !File.Exists(log), Read(log));

        // すぐ撮るボタン
        SetCursorPos(300, 60);
        Open();
        var panel = Of(Panel());
        Shot("31-capture-button");
        ClickOn("画面を撮る");
        Check("カメラのボタンで、すぐ撮れる", Taken() && Countdown() == default, Read(log));
        Check("カメラのボタンで撮ると、パネルは閉じて写らない", !Visible() && InPicture(before, panel) < 0.01, $"{InPicture(before, panel):0.000}");
        Check("カメラのボタンで撮ると、使っていたアプリに戻る", GetForegroundWindow() == form);
        Check("撮り終わっても、パネルは閉じたまま", !Wait(Visible, 700));
        Forget();

        // 待ってから撮るボタン。待つ間に、ほかのアプリでメニューを開いておく
        Open();
        ClickOn("待ってから撮る");
        string[] choices = [];
        Check("となりの矢印で、3秒・5秒・10秒を選べる", Wait(() => (choices = [.. MenuItems().Select(m => m.Current.Name)]).Length > 0)
            && choices.SequenceEqual(["3秒待って撮る", "5秒待って撮る", "10秒待って撮る"]), string.Join("|", choices));
        Thread.Sleep(200);
        Shot("32-wait-menu");
        var three = MenuItems().First().Current.BoundingRectangle;
        clock.Restart();
        Click((int)(three.X + three.Width / 2), (int)(three.Y + three.Height / 2));
        Check("秒数を選ぶと、パネルが閉じて残り秒数が出る", Wait(() => Countdown() != default && !Visible()));
        Check("秒数を選ぶと、使っていたアプリに戻る", Wait(() => GetForegroundWindow() == form));
        Press(0x5D); // メニューを開くキー
        Check("ほかのアプリのメニューを開ける", Wait(MenuOpen, 1500));
        Check("選んだ秒数だけ待って撮る", Taken() && clock.ElapsedMilliseconds is >= 2900 and < 8000, $"{clock.ElapsedMilliseconds} ミリ秒");
        Check("待つ間に開いたメニューが、開いたまま撮れる", Read(log + ".menu") == "True", Read(log + ".menu"));
        Press(Esc);
        Wait(() => !MenuOpen());
        Focus(_plain);
        Forget();

        // 開いたままのパネルから撮る
        SetCursorPos(300, 60);
        Open();
        Chord(Alt, 'K');
        Thread.Sleep(200);
        panel = Of(Panel());
        ClickOn("画面を撮る");
        Check("開いたまま: カメラのボタンで撮れて、パネルは写らない", Taken() && InPicture(before, panel) < 0.01, $"{InPicture(before, panel):0.000}");
        Check("開いたまま: 撮り終わると、元の場所にある", Wait(() => Visible() && GetWindowDisplayAffinity(Panel(), out var a) && a == 0) && Of(Panel()) == panel, $"{panel} → {Of(Panel())}");
        Chord(Ctrl, Alt, 'V');
        Wait(() => GetForegroundWindow() == Panel());
        Chord(Alt, 'K');
        Forget();

        // 待つ秒数の設定
        void SetDelay(string value)
        {
            Chord(Ctrl, Comma);
            Thread.Sleep(400);
            Find("撮るまで待つ秒数", ControlType.Edit)!.SetFocus();
            Set("撮るまで待つ秒数", value);
            Thread.Sleep(100);
        }

        void Leave()
        {
            Press(Esc);
            Thread.Sleep(200);
            Press(Esc);
            Wait(() => !Visible());
        }

        SetDelay("1");
        Shot("33-delay-setting");
        Leave();
        clock.Restart();
        Chord(Ctrl, Alt, Shift, 'P');
        Check("待つ秒数を設定で変えられる", Taken() && clock.ElapsedMilliseconds is >= 900 and < 2900, $"{clock.ElapsedMilliseconds} ミリ秒");
        Open();
        SetDelay("45");
        Leave();
        Open();
        Chord(Ctrl, Comma);
        Thread.Sleep(400);
        Check("大きすぎる秒数は30秒にする", Delay() == "30", Delay());
        Set("撮るまで待つ秒数", "3");

        // 呼べないとき
        Set("撮影に使う exe の場所", @"C:\ない\camera.exe");
        Press(Esc);
        Thread.Sleep(200);
        Press(Esc);
        Wait(() => !Visible());
        Chord(Ctrl, Alt, 'P');
        const string missing = "撮影に使うアプリの exe が見つかりません。選び直してください";
        Check("呼べないときは、選び直す所を開いて知らせる", Wait(() => Visible() && Find(missing, ControlType.Text) is not null && Find("撮影に使う exe の場所", ControlType.Edit) is { } box && !box.Current.IsOffscreen));
        Shot("28-capture-missing");
        SelectChoice("Snipping Tool");
        Thread.Sleep(200);
        Press(Esc);
        Thread.Sleep(200);
        Press(Esc);
        Check("設定から戻って閉じられる", Wait(() => !Visible()));
    }

    private static List<string> Texts() => [.. AutomationElement.FromHandle(Panel())
        .FindAll(TreeScope.Descendants, new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Text))
        .Cast<AutomationElement>().Select(e => e.Current.Name)];

    /// <summary>待っている間に出る、残り秒数の窓。なければ default。</summary>
    private static IntPtr Countdown()
    {
        IntPtr found = default;
        EnumWindows((hwnd, _) =>
        {
            var title = new System.Text.StringBuilder(64);
            _ = GetWindowText(hwnd, title, title.Capacity);
            if (IsWindowVisible(hwnd) && title.ToString().StartsWith("撮影まで", StringComparison.Ordinal))
            {
                found = hwnd;
            }

            return true;
        }, IntPtr.Zero);
        return found;
    }

    /// <summary>clip polish が開いているメニューの項目。</summary>
    private static List<AutomationElement> MenuItems() => [.. AutomationElement.RootElement.FindAll(TreeScope.Children, new PropertyCondition(AutomationElement.ProcessIdProperty, _app!.Id))
        .Cast<AutomationElement>()
        .SelectMany(w => w.FindAll(TreeScope.Descendants, new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.MenuItem)).Cast<AutomationElement>())];

    /// <summary>Windows 標準の右クリックメニューが、どこかで開いているか。</summary>
    private static bool MenuOpen() => FindWindow("#32768", null) is var m && m != IntPtr.Zero && IsWindowVisible(m);

    private static Bitmap Screenshot()
    {
        var area = Screen.PrimaryScreen!.Bounds;
        var b = new Bitmap(area.Width, area.Height);
        using var g = Graphics.FromImage(b);
        g.CopyFromScreen(area.Location, Point.Empty, area.Size);
        return b;
    }

    /// <summary>その範囲で、見た目の違う点の割合。</summary>
    private static double Difference(Bitmap a, Bitmap b, Rectangle area)
    {
        area.Intersect(new Rectangle(Point.Empty, a.Size));
        int all = 0, different = 0;
        for (var y = area.Top; y < area.Bottom; y += 2)
        {
            for (var x = area.Left; x < area.Right; x += 2)
            {
                Color p = a.GetPixel(x, y), q = b.GetPixel(x, y);
                all++;
                different += Math.Abs(p.R - q.R) + Math.Abs(p.G - q.G) + Math.Abs(p.B - q.B) > 24 ? 1 : 0;
            }
        }

        return (double)different / Math.Max(1, all);
    }

    /// <summary>撮影アプリの代わりが撮った画面と、何も出していないときの画面との違い。</summary>
    private static double InPicture(Bitmap before, Rectangle area)
    {
        if (!File.Exists(_cameraLog + ".png"))
        {
            return 1;
        }

        using var picture = new Bitmap(_cameraLog + ".png");
        return Difference(before, picture, area);
    }

    /// <summary>自分の exe の写しを、黒い窓を出さない形にする。黒い窓が出ると、開いているメニューが閉じてしまう。</summary>
    private static string QuietCamera()
    {
        var path = Path.Combine(Path.GetDirectoryName(Environment.ProcessPath!)!, "quiet-camera.exe");
        var bytes = File.ReadAllBytes(Environment.ProcessPath!);
        bytes[BitConverter.ToInt32(bytes, 0x3C) + 0x5C] = 2; // IMAGE_SUBSYSTEM_WINDOWS_GUI
        File.WriteAllBytes(path, bytes);
        return path;
    }

    /// <summary>撮影アプリの代わり。画面を撮って残し、画像をクリップボードに入れて、受け取った引数を書き残す。</summary>
    private static int RunCamera(string[] args)
    {
        File.WriteAllText(args[1] + ".menu", MenuOpen().ToString());

        // だれかが Esc を預かったままなら、登録できない
        File.WriteAllText(args[1] + ".esc", RegisterHotKey(IntPtr.Zero, 1, 0, Esc).ToString());
        using (var screen = Screenshot())
        {
            screen.Save(args[1] + ".png", ImageFormat.Png);
        }

        using var image = Sample(321, 123);
        Clipboard.SetDataObject(new DataObject(DataFormats.Bitmap, image), copy: true);

        // 書きかけを読まれないよう、書き終えてから名前を付ける
        File.WriteAllText(args[1] + ".part", string.Join("|", args.Skip(2)));
        File.Move(args[1] + ".part", args[1], overwrite: true);
        return 0;
    }

    /// <summary>何もない所と、空の検索欄をつかんで動かす。</summary>
    private static void MoveWindow()
    {
        Copy(() => Clipboard.SetText("move-me"));
        Focus(_plain);
        SetCursorPos(200, 150);
        Open();
        (int X, int Y) At()
        {
            GetWindowRect(Panel(), out var r);
            return (r.Left, r.Top);
        }

        // つかむ所は、パネルの左上からの距離で書く
        void Moves(string from, int x, int y, bool yes = true)
        {
            var a = At();
            Drag(a.X + x, a.Y + y, a.X + x + 60, a.Y + y + 30);
            var b = At();
            var (dx, dy) = (b.X - a.X, b.Y - a.Y);
            Check($"{from}をドラッグすると{(yes ? "動く" : "動かない")}", yes ? dx is > 45 and < 65 && dy is > 18 and < 35 : (dx, dy) == (0, 0), $"{dx}, {dy}");
            if (yes)
            {
                a = At();
                Drag(a.X + x, a.Y + y, a.X + x - 60, a.Y + y - 30);
            }
        }

        Moves("検索欄の上", 200, 24);
        Moves("虫めがね", 28, 44);
        Moves("空の検索欄", 200, 44);
        Moves("種類の右の空き", 390, 84);
        Moves("一覧の下の空き", 200, 570);
        Shot("24-moved");
        var row = Find("move-me", ControlType.ListItem)!.Current.BoundingRectangle;
        var here = At();
        Moves("行", (int)row.X - here.X + 200, (int)(row.Y + row.Height / 2) - here.Y, yes: false);

        Click(here.X + 200, here.Y + 44);
        Check("空の検索欄を押すだけでは動かない", At() == here, $"{here} → {At()}");
        foreach (var c in "MOVE")
        {
            Press(c);
        }

        Check("動かして押した後も、検索欄に打てる", Wait(() => Find("履歴を探す", ControlType.Edit) is { } box
            && ((ValuePattern)box.GetCurrentPattern(ValuePattern.Pattern)).Current.Value.Equals("move", StringComparison.OrdinalIgnoreCase)));
        Moves("文字の入った検索欄", 60, 44, yes: false);
        Moves("文字の入った検索欄の上", 200, 24);
        Press(Esc);
        Press(Esc);
        if (Visible())
        {
            Press(Esc);
        }

        Check("動かした後も Esc で閉じる", Wait(() => !Visible()));
    }

    /// <summary>端をドラッグして大きさを変える。</summary>
    private static void ResizeWindow()
    {
        CopyRich();
        Focus(_plain);
        SetCursorPos(200, 60);
        Open();
        (int X, int Y, int W, int H) Now()
        {
            GetWindowRect(Panel(), out var r);
            return (r.Left, r.Top, r.Right - r.Left, r.Bottom - r.Top);
        }

        bool Near(int a, int b) => Math.Abs(a - b) <= 6;
        var a = Now();
        Drag(a.X + a.W - 3, a.Y + a.H - 3, a.X + a.W + 87, a.Y + a.H + 47);
        var b = Now();
        Check("右下の角をドラッグすると大きくなる", Near(b.W, a.W + 90) && Near(b.H, a.H + 50) && (a.X, a.Y) == (b.X, b.Y), $"{a} → {b}");
        Shot("25-resized");
        foreach (var (button, hint) in new[]
        {
            ("貼る", "貼る (Enter)\nそのまま貼り付ける"),
            ("書式なしで貼る", "書式なしで貼る (Shift+Enter)\n色や太字を外し、文字だけ貼る"),
            ("磨く", "磨く (Tab)\n貼る前に手直しする"),
            ("ピン留め (Alt+P)", "ピン留め (Alt+P)\nいつも上に置き、電源を切っても残す"),
            ("消す", "消す (Delete)\n一覧から消す。すぐなら元に戻せる"),
        })
        {
            HintAfterOneSecond(button, button, Find(button, ControlType.Button)!.Current.BoundingRectangle, hint);
        }

        Press(Esc);
        Wait(() => !Visible());
        SetCursorPos(300, 60);
        Open();
        var c = Now();
        Check("開き直しても、変えた大きさのまま", (c.W, c.H) == (b.W, b.H), $"{b} → {c}");

        Press(Tab);
        Thread.Sleep(400);
        Press(Esc);
        Thread.Sleep(300);
        Check("磨く画面から戻っても、変えた大きさのまま", (Now().W, Now().H) == (b.W, b.H), $"{Now()}");

        c = Now();
        Drag(c.X + c.W - 3, c.Y + 300, c.X + 60, c.Y + 300);
        var d = Now();
        Check("小さくしすぎない", d.W is >= 340 and <= 380 && d.H == c.H, $"{d}");
        ActsFit("いちばん狭いときの、書式付きの行のボタン");
        var search = Find("履歴を探す", ControlType.Edit)!.Current.BoundingRectangle;
        var camera = Find("画面を撮る", ControlType.Button)!.Current.BoundingRectangle;
        var close = Find("閉じる", ControlType.Button)!.Current.BoundingRectangle;
        Check("いちばん狭いときも、検索欄と上のボタンが重ならずに並ぶ", search.Width >= 90 && search.Right <= camera.Left + 1 && close.Right <= d.X + d.W, $"{search} / {camera} / {close}");
        Shot("26-narrow");

        // 後のテストのために、元の大きさに戻す
        Drag(d.X + d.W - 3, d.Y + d.H - 3, d.X + a.W - 3, d.Y + a.H - 3);
        Check("元の大きさに戻せる", Near(Now().W, a.W) && Near(Now().H, a.H), $"{Now()}");
        Press(Esc);
        Check("大きさを変えた後も Esc で閉じる", Wait(() => !Visible()));
    }

    /// <summary>開いたままのパネルから、2つのアプリへ続けて貼る。</summary>
    private static void StayOpen()
    {
        using var other = Process.Start(new ProcessStartInfo(Environment.ProcessPath!, "--target") { UseShellExecute = false })!;
        try
        {
            IntPtr second = default;
            Wait(() => (second = FindWindow(null, SecondTitle)) != IntPtr.Zero && IsWindowVisible(second), 15000);
            string SecondText() => ((ValuePattern)AutomationElement.FromHandle(second)
                .FindFirst(TreeScope.Descendants, new PropertyCondition(AutomationElement.AutomationIdProperty, "second"))
                .GetCurrentPattern(ValuePattern.Pattern)).Current.Value;

            Copy(() => Clipboard.SetText("stay-one"));
            Focus(_plain);
            On(() => _plain.Clear());
            SetCursorPos(500, 200);
            Open();
            var pin = Find(StayName, ControlType.Button)!;
            var at = pin.Current.BoundingRectangle;
            var gear = Find("設定", ControlType.Button)!.Current.BoundingRectangle;
            Check("ピンが設定のすぐ左にある", Math.Abs(at.Right - gear.Left) < 3 && Math.Abs(at.Top - gear.Top) < 3, $"{at} / {gear}");
            bool Pinned() => ((TogglePattern)pin.GetCurrentPattern(TogglePattern.Pattern)).Current.ToggleState == ToggleState.On;

            var wait = Find("待ってから撮る", ControlType.Button)!.Current.BoundingRectangle;
            var camera = Find("画面を撮る", ControlType.Button)!.Current.BoundingRectangle;
            Check("カメラと矢印がピンのすぐ左に並ぶ", Math.Abs(wait.Right - at.Left) < 3 && Math.Abs(camera.Right - wait.Left) < 3, $"{camera} / {wait} / {at}");
            HintAfterOneSecond("カメラ", "画面を撮る", camera, "画面を撮る (Ctrl+Alt+P)");
            HintAfterOneSecond("矢印", "待ってから撮る", wait, "待ってから撮る");
            HintAfterOneSecond("ピン", StayName, at, "ウィンドウを開いたままにする (Alt+K)");
            Shot("20-hint");
            HintAfterOneSecond("ピンから移った設定", "設定", gear, "設定 (Ctrl+,)");
            Click((int)(at.X + at.Width / 2), (int)(at.Y + at.Height / 2));
            Check("ピンを押すと、開いたままになる", Wait(Pinned));
            Chord(Alt, 'K');
            Check("Alt+K でピンが外れる", Wait(() => !Pinned()));
            Chord(Alt, 'K');
            Check("Alt+K でピンが入る", Wait(Pinned));
            SetCursorPos(500, 200);
            Thread.Sleep(300);
            Shot("21-stay");
            HintAfterOneSecond("入れたピン", StayName, at, "開いたままをやめる (Alt+K)");
            SetCursorPos(500, 200);
            Check("開いたまま: 開いてすぐ中身が描かれている", Drawn());
            Press(Enter);
            Check("開いたまま: 1つ目のアプリに貼れる", Wait(() => On(() => _plain.Text) == "stay-one"), On(() => _plain.Text));
            Check("開いたまま: 貼っても閉じない", Visible());

            Check("開いたまま: 貼った先の窓の後ろに回る", Wait(() => !OnTop()));

            // どちらのアプリとも重ならない所に呼ぶ
            void Call(int x = 1040, int y = 260)
            {
                SetCursorPos(x, y);
                Chord(Ctrl, Alt, 'V');
                Wait(() => GetForegroundWindow() == Panel());
                Thread.Sleep(100);
            }

            Click(1150, 120);
            Check("開いたまま: ほかのアプリに移っても閉じない", GetForegroundWindow() == second && Visible());
            Call();
            GetWindowRect(Panel(), out var before);
            Check("開いたまま: 開くキーで、隠れていたパネルがポインタのそばの手前に出る", GetForegroundWindow() == Panel() && OnTop() && before.Left - 1040 is > 0 and < 40, $"({before.Left}, {before.Top})");
            Shot("22-called");
            Press(Enter);
            Check("開いたまま: 続けて2つ目のアプリに貼れる", Wait(() => SecondText() == "stay-one"), SecondText());
            Check("開いたまま: 貼った後は2つ目のアプリに戻る", Wait(() => GetForegroundWindow() == second));

            Copy(() => Clipboard.SetText("stay-two"));
            Check("開いたまま: 新しいコピーがその場で並ぶ", Wait(() => Rows() is ["pin-me-0001", "stay-two", ..]), string.Join("|", Rows().Take(3)));

            // パネルのボタンをマウスで押す
            var paste = Find("貼る", ControlType.Button)!.Current.BoundingRectangle;
            Click((int)(paste.X + paste.Width / 2), (int)(paste.Y + paste.Height / 2));
            Check("開いたまま: マウスで押しても、使っていたアプリに貼れる", Wait(() => SecondText() == "stay-onestay-two"), SecondText());

            Click(300, 32); // 1つ目のアプリの題名の帯
            Call();
            Press(Enter);
            Check("開いたまま: 1つ目に戻って貼れる", Wait(() => On(() => _plain.Text) == "stay-onestay-two"), On(() => _plain.Text));

            Call();
            Press(Tab);
            Thread.Sleep(300);
            Press('Z');
            Chord(Ctrl, Enter);
            Check("開いたまま: 磨いて貼ると一覧に戻る",
                Wait(() => On(() => _plain.Text).ToLowerInvariant() == "stay-onestay-twostay-twoz") && Wait(() => Rows() is [_, var top, ..] && top.ToLowerInvariant() == "stay-twoz"),
                On(() => _plain.Text) + " / " + string.Join("|", Rows().Take(3)));

            Call();
            Press(Esc);
            Check("開いたまま: Esc で元のアプリに戻り、パネルは残る", Wait(() => GetForegroundWindow() == On(() => _form.Handle)) && Visible());
            GetWindowRect(Panel(), out var after);
            Check("開いたまま: 貼っても Esc でも、場所と大きさが変わらない", (before.Left, before.Top, before.Right, before.Bottom) == (after.Left, after.Top, after.Right, after.Bottom), $"({before.Left}, {before.Top}) → ({after.Left}, {after.Top})");

            // 描いたものが消えても、パネルに移れば描き直される
            using (var g = Graphics.FromHwnd(Panel()))
            {
                g.FillRectangle(Brushes.Gray, 0, 0, before.Right - before.Left, before.Bottom - before.Top);
            }

            var erased = Wait(() => !Drawn());
            Call();
            Check("開いたまま: 中身が消えても描き直される", erased && Wait(Drawn), $"消せた: {erased}");
            Press(Esc);
            Wait(() => GetForegroundWindow() == On(() => _form.Handle));

            // 言葉で絞ったまま置いておいても、新しいコピーは隠れない
            Call();
            foreach (var c in "ONE")
            {
                Press(c);
            }

            CheckRows("開いたまま: 言葉で絞れる", "stay-one");
            Click(300, 32);
            Copy(() => Clipboard.SetText("stay-three"));
            Check("開いたまま: 絞ったまま離れても、新しいコピーが並ぶ", Wait(() => Rows() is ["pin-me-0001", "stay-three", ..]), string.Join("|", Rows().Take(3)));
            Check("開いたまま: 新しいコピーが並んでも、使っているアプリが前のまま", GetForegroundWindow() == On(() => _form.Handle));
            Check("開いたまま: 中身が描かれている", Drawn());

            // 使っているアプリに重なる所へ呼んで、貼ると後ろへ回り、また呼べる
            On(() => _plain.Clear());
            Click(300, 32);
            Call(420, 100);
            GetWindowRect(Panel(), out var over);
            Check("開いたまま: 使っているアプリの上にも呼べる", OnTop() && over.Left - 420 is > 0 and < 40, $"({over.Left}, {over.Top})");
            Press(Enter);
            Check("開いたまま: 呼んだときに使っていたアプリに貼れる", Wait(() => On(() => _plain.Text) == "stay-three"), On(() => _plain.Text));
            Check("開いたまま: そのアプリの後ろに回る", Wait(() => !OnTop()) && Visible());

            void Toggle(string when)
            {
                Click(300, 32);
                Call();
                Check($"{when}: パネルに移れる", GetForegroundWindow() == Panel());
                Chord(Alt, 'K');
                Thread.Sleep(200);
            }

            Toggle("開いたままをやめる前");
            Click(300, 32);
            Check("開いたままをやめると、ほかの窓に移ったとき閉じる", Wait(() => !Visible()));

            Toggle("もう一度開いたままにする前");
            Chord(Ctrl, Alt, 'P');
            Check("開いたまま: 撮影の間は画像に写らない", Wait(() => GetWindowDisplayAffinity(Panel(), out var a) && a == 0x11));
            Shot("23-stay-capture");
            Press(Esc);
            Thread.Sleep(500);
            Copy(() => Clipboard.SetText("stay-four"));
            Check("開いたまま: 撮り終えたら元に戻る", Wait(() => GetWindowDisplayAffinity(Panel(), out var a) && a == 0));
            Check("最後までエラーの記録がない", !File.Exists(Path.Combine(_data, "error.log")), Read(Path.Combine(_data, "error.log")));
        }
        finally
        {
            other.Kill();
        }
    }

    /// <summary>ボタンの上で止まり、ヒントがすぐには出ず、1秒ほどで出ることを確かめる。</summary>
    private static void HintAfterOneSecond(string name, string button, System.Windows.Rect at, string expected)
    {
        var (x, y) = ((int)(at.X + at.Width / 2), (int)(at.Y + at.Height / 2));
        SetCursorPos(x - 2, y);
        Thread.Sleep(30);
        SetCursorPos(x, y);
        var clock = Stopwatch.StartNew();
        Thread.Sleep(600);
        var early = HintWindows();
        var later = Wait(HintShown);
        var text = Find(button, ControlType.Button)!.Current.HelpText;
        Check($"{name}のヒントは、すぐには出ず1秒ほどで出る ({clock.ElapsedMilliseconds} ミリ秒)", early.Length == 0 && later && text == expected, $"0.6秒: {early} / その後: {HintWindows()} / {text}");
    }

    /// <summary>ヒントが出ているか。パネルとは別の、小さな窓として出る。</summary>
    private static bool HintShown() => HintWindows().Length > 0;

    private static string HintWindows()
    {
        var shown = "";
        EnumWindows((hwnd, _) =>
        {
            GetWindowThreadProcessId(hwnd, out var pid);
            GetWindowRect(hwnd, out var r);
            if (pid == _app!.Id && hwnd != Panel() && IsWindowVisible(hwnd) && r.Right - r.Left > 40 && r.Bottom - r.Top is > 10 and < 80)
            {
                shown += $"[{r.Left}, {r.Top}, {r.Right}, {r.Bottom}]";
            }

            return true;
        }, IntPtr.Zero);
        return shown;
    }

    /// <summary>別のプロセスとして動く、2つ目の貼り先。</summary>
    private static int RunTarget()
    {
        Application.EnableVisualStyles();
        var form = new Form { Text = SecondTitle, StartPosition = FormStartPosition.Manual, Bounds = new Rectangle(1000, 20, 500, 200) };
        form.Controls.Add(new TextBox { Name = "second", Multiline = true, Dock = DockStyle.Fill, Font = new Font("Segoe UI", 12) });
        Application.Run(form);
        return 0;
    }

    // ---- 道具 ----
    /// <summary>パネルの真ん中が、ほかの窓に隠れていないか。</summary>
    private static bool OnTop()
    {
        GetWindowRect(Panel(), out var r);
        return GetAncestor(WindowFromPoint(new Point((r.Left + r.Right) / 2, (r.Top + r.Bottom) / 2)), 2) == Panel();
    }

    /// <summary>一覧の所に、何か描かれているか。背景だけなら、色はほとんど1つしかない。</summary>
    private static bool Drawn()
    {
        GetWindowRect(Panel(), out var r);
        using var b = new Bitmap(r.Right - r.Left - 40, 300);
        using (var g = Graphics.FromImage(b))
        {
            g.CopyFromScreen(r.Left + 20, r.Top + 110, 0, 0, b.Size);
        }

        var colors = new HashSet<int>();
        for (var y = 0; y < b.Height; y += 2)
        {
            for (var x = 0; x < b.Width; x += 2)
            {
                colors.Add(b.GetPixel(x, y).ToArgb());
            }
        }

        return colors.Count > 12;
    }

    private static Process Launch()
    {
        var start = new ProcessStartInfo(_exe) { UseShellExecute = false };
        start.Environment["CLIP_POLISH_DATA"] = _data;

        // OldFlameshot が置く Flameshot の代わりを、PATH から見つけさせる
        start.Environment["PATH"] = Path.Combine(_data, "flameshot") + ";" + Environment.GetEnvironmentVariable("PATH");
        return Process.Start(start)!;
    }

    private static void StartApp()
    {
        _app = Launch();
        Focus(_plain);
        var clock = Stopwatch.StartNew();
        while (!Visible())
        {
            if (_app.HasExited || clock.ElapsedMilliseconds > 60000)
            {
                throw new InvalidOperationException("clip-polish.exe が開きません。" + Read(Path.Combine(_data, "error.log")));
            }

            Chord(Ctrl, Alt, 'V');
            Wait(Visible, 800);
        }

        Shot("00-empty");
        Press(Esc);
        Wait(() => !Visible());
    }

    private static string Read(string path) => File.Exists(path) ? File.ReadAllText(path) : "";

    private static void Open()
    {
        Chord(Ctrl, Alt, 'V');
        if (!Wait(Visible))
        {
            throw new InvalidOperationException("パネルが開きません");
        }

        Thread.Sleep(350);
    }

    private static void Copy(Action set)
    {
        On(set);
        Thread.Sleep(700);
    }

    private static void CheckRows(string name, params string[] first)
    {
        Check(name, Wait(() => Rows().Take(first.Length).SequenceEqual(first)), string.Join("|", Rows()));
    }

    private static List<string> Rows()
    {
        try
        {
            return [.. AutomationElement.FromHandle(Panel())
                .FindAll(TreeScope.Descendants, new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.ListItem))
                .Cast<AutomationElement>().Select(e => e.Current.Name)];
        }
        catch (ElementNotAvailableException)
        {
            return [];
        }
    }

    private static AutomationElement? Find(string name, ControlType? type)
    {
        Condition c = new PropertyCondition(AutomationElement.NameProperty, name);
        if (type is not null)
        {
            c = new AndCondition(c, new PropertyCondition(AutomationElement.ControlTypeProperty, type));
        }

        return AutomationElement.FromHandle(Panel()).FindFirst(TreeScope.Descendants, c);
    }

    private static void Invoke(string name)
    {
        if (Find(name, ControlType.Button) is { } b)
        {
            ((InvokePattern)b.GetCurrentPattern(InvokePattern.Pattern)).Invoke();
        }
        else
        {
            Check($"「{name}」がある", false);
        }
    }

    private static void SelectChoice(string name)
    {
        if (Find(name, ControlType.RadioButton) is { } b)
        {
            ((SelectionItemPattern)b.GetCurrentPattern(SelectionItemPattern.Pattern)).Select();
        }
        else
        {
            Check($"「{name}」がある", false);
        }
    }

    private static bool Selected(string name) =>
        Find(name, ControlType.RadioButton) is { } b && ((SelectionItemPattern)b.GetCurrentPattern(SelectionItemPattern.Pattern)).Current.IsSelected;

    private static IntPtr Panel() => FindWindow(null, "clip polish");

    private static bool Visible() => Panel() is var p && p != IntPtr.Zero && IsWindowVisible(p);

    private static bool Wait(Func<bool> done, int milliseconds = 4000)
    {
        var clock = Stopwatch.StartNew();
        while (!done())
        {
            if (clock.ElapsedMilliseconds > milliseconds)
            {
                return false;
            }

            Thread.Sleep(40);
        }

        return true;
    }

    private static T On<T>(Func<T> f) => _form.Invoke(f);

    private static void On(Action f) => _form.Invoke(f);

    private static void Focus(Control control)
    {
        On(() =>
        {
            _form.Activate();
            SetForegroundWindow(_form.Handle);
            control.Focus();
        });
        Thread.Sleep(150);
    }

    private static void Press(int key) => Tap(key, 60);

    private static void Tap(int key, int pause)
    {
        Down_(key);
        Up_(key);
        Thread.Sleep(pause);
    }

    private static void Chord(params int[] keys)
    {
        foreach (var k in keys)
        {
            Down_(k);
        }

        Thread.Sleep(30);
        foreach (var k in keys.Reverse())
        {
            Up_(k);
        }

        Thread.Sleep(80);
    }

    private static uint Extended(int key) => key is >= 0x21 and <= 0x2E ? 1u : 0u;

    private static void Down_(int key) => keybd_event((byte)key, (byte)MapVirtualKey((uint)key, 0), Extended(key), UIntPtr.Zero);

    private static void Up_(int key) => keybd_event((byte)key, (byte)MapVirtualKey((uint)key, 0), Extended(key) | 2, UIntPtr.Zero);

    private static void Click(int x, int y)
    {
        SetCursorPos(x, y);
        mouse_event(2, 0, 0, 0, UIntPtr.Zero);
        mouse_event(4, 0, 0, 0, UIntPtr.Zero);
        Thread.Sleep(150);
    }

    private static void Drag(int x1, int y1, int x2, int y2)
    {
        SetCursorPos(x1, y1);
        Thread.Sleep(80);
        mouse_event(2, 0, 0, 0, UIntPtr.Zero);
        for (var i = 1; i <= 10; i++)
        {
            SetCursorPos(x1 + (x2 - x1) * i / 10, y1 + (y2 - y1) * i / 10);
            Thread.Sleep(20);
        }

        mouse_event(4, 0, 0, 0, UIntPtr.Zero);
        Thread.Sleep(200);
    }

    private static Bitmap Sample(int width, int height)
    {
        var b = new Bitmap(width, height, PixelFormat.Format32bppRgb);
        using var g = Graphics.FromImage(b);
        g.Clear(Color.FromArgb(44, 138, 138));
        g.FillRectangle(Brushes.White, 80, 70, width - 300, height - 200);
        using var font = new Font("Segoe UI", 28);
        g.DrawString("clip polish", font, Brushes.Teal, 120, 110);
        g.FillEllipse(Brushes.Coral, width - 260, height - 240, 200, 200);
        return b;
    }

    private static void Shot(string name)
    {
        var area = Screen.PrimaryScreen!.Bounds;
        using var b = new Bitmap(area.Width, area.Height);
        using (var g = Graphics.FromImage(b))
        {
            g.CopyFromScreen(area.Location, Point.Empty, area.Size);
        }

        b.Save(Path.Combine(_out, name + ".png"), ImageFormat.Png);
    }

    private static void Check(string name, bool ok, string seen = "")
    {
        _failed |= !ok;
        Note($"{(ok ? "OK " : "NG ")} {name}{(ok || seen.Length == 0 ? "" : $"\n     実際: {seen}")}");
        if (!ok)
        {
            Shot($"ng-{Results.Count:00}");
        }
    }

    private static void Note(string line)
    {
        Results.Add(line);
        Console.WriteLine(line);
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr FindWindow(string? cls, string? title);

    [DllImport("user32.dll")]
    private static extern bool RegisterHotKey(IntPtr hwnd, int id, uint modifiers, uint vk);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetWindowText(IntPtr hwnd, System.Text.StringBuilder text, int size);

    private delegate bool EnumProc(IntPtr hwnd, IntPtr state);

    [DllImport("user32.dll")]
    private static extern bool EnumWindows(EnumProc each, IntPtr state);

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr hwnd, out int pid);

    [DllImport("user32.dll")]
    private static extern IntPtr WindowFromPoint(Point point);

    [DllImport("user32.dll")]
    private static extern IntPtr GetAncestor(IntPtr hwnd, uint kind);

    [DllImport("user32.dll")]
    private static extern bool GetWindowDisplayAffinity(IntPtr hwnd, out uint affinity);

    [DllImport("user32.dll")]
    private static extern bool IsWindowVisible(IntPtr hwnd);

    [DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll")]
    private static extern bool SetForegroundWindow(IntPtr hwnd);

    [DllImport("user32.dll")]
    private static extern bool SetCursorPos(int x, int y);

    [DllImport("user32.dll")]
    private static extern void keybd_event(byte vk, byte scan, uint flags, UIntPtr extra);

    [DllImport("user32.dll")]
    private static extern void mouse_event(uint flags, int x, int y, int data, UIntPtr extra);

    [DllImport("user32.dll")]
    private static extern uint MapVirtualKey(uint code, uint type);

    [DllImport("user32.dll")]
    private static extern bool GetWindowRect(IntPtr hwnd, out RECT rect);

    [StructLayout(LayoutKind.Sequential)]
    private struct RECT
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }
}
