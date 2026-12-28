// 서랍 네이티브판 시작점 — 하나만 뜨게, 자료 폴더 찾기, 보내기로 받은 파일 넘기기.
//   서랍.exe                       보통
//   서랍.exe --hidden              알림 영역에서 시작 (윈도우를 켤 때)
//   서랍.exe --attach 파일 …       어느 과제에 붙일지 묻는 창 (탐색기의 보내기)
//   서랍.exe --quit                켜져 있는 서랍을 저장하고 끄게 한다 (설치 파일이 새 판을 넣기 전에)
//   서랍.exe --uninstall           윈도우를 켤 때 시작과 보내기 메뉴를 걷는다 (제거할 때)
//   서랍.exe --data <사본> …       시험용. 사본 밖의 원본은 옮기지 않고 복사만 한다
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text.Json.Nodes;

namespace Seorap;

static class Program
{
    [DllImport("user32.dll")] static extern bool AllowSetForegroundWindow(int pid);

    [STAThread]
    static void Main(string[] args)
    {
        if (args.Contains("--uninstall")) { if (AutoStart.On) AutoStart.Set(false); SendTo.Remove(); return; }
        string data = null;
        for (int i = 0; i < args.Length - 1; i++) if (args[i] == "--data") data = Path.GetFullPath(args[i + 1]);
        bool testing = data != null, tests = args.Contains("--selftest") || args.Contains("--chattest");
        var files = tests ? Array.Empty<string>() : args.Where((a, i) => !a.StartsWith("--") && (i == 0 || args[i - 1] != "--data") && (File.Exists(a) || Directory.Exists(a))).Select(Path.GetFullPath).ToArray();
        bool attach = files.Length > 0, hidden = args.Contains("--hidden") || attach;

        // 하나만 — 두 번째로 켜면 이미 떠 있는 것을 앞으로 부르거나 파일을 넘긴다.
        var id = Convert.ToHexString(System.Security.Cryptography.SHA1.HashData(System.Text.Encoding.UTF8.GetBytes((data ?? "main").ToLowerInvariant())))[..12];
        Api.Id = testing ? id : "main";
        using var mutex = new Mutex(true, @"Local\Seorap.Native." + id, out bool first);
        using var wake = new EventWaitHandle(false, EventResetMode.AutoReset, @"Local\Seorap.Native." + id + ".show");
        if (args.Contains("--quit")) { if (!first) Api.Send(new JsonObject { ["cmd"] = "quit" }); return; }
        if (!first)
        {
            AllowSetForegroundWindow(-1);
            if (attach) Api.Send(new JsonObject { ["cmd"] = "pick", ["files"] = new JsonArray(files.Select(f => (JsonNode)JsonValue.Create(f)).ToArray()) });
            else if (!args.Contains("--hidden")) wake.Set();
            return;
        }

        Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        UI.Init();

        data ??= FindData();
        if (!testing && !CheckElectron()) return;
        Store.Testing = testing;
        try { Store.Load(data); }
        catch (Exception e)
        {
            MessageBox.Show("자료를 읽지 못했어요.\n" + data + "\n\n" + e.Message, "서랍", MessageBoxButtons.OK, MessageBoxIcon.Error);
            return;
        }
        Classroom.Migrate();          // 메모에 글로 적혀 있던 클래스룸 정보를 클래스룸 칸으로
        Finds.Load();
        if (args.Contains("--selftest")) { SelfTest.Run(args.SkipWhile(a => a != "--selftest").Skip(1).ToArray()); return; }
        if (args.Contains("--chattest")) { SelfTest.Chat(args.SkipWhile(a => a != "--chattest").Skip(1).ToArray()); return; }

        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
        Application.ThreadException += (s, e) => { Classroom.Log("오류: " + e.Exception); UI.Toast("오류가 났어요 — " + e.Exception.Message); };
        var form = new MainForm();
        var loop = new ApplicationContext();
        form.FormClosed += (s, e) => loop.ExitThread();
        if (hidden) _ = form.Handle; else form.Show();
        form.StartWork();
        if (attach) form.BeginInvoke(() => Picker.Open(files));
        var t = new Thread(() => { while (true) { wake.WaitOne(); UI.Post(form.ShowMain); } }) { IsBackground = true };
        t.Start();
        Application.Run(loop);
    }

    // 실행 파일 위쪽으로 올라가며 data\events.json 이 있는 서랍 폴더를 찾는다.
    static string FindData()
    {
        var dir = AppContext.BaseDirectory;
        for (int i = 0; i < 7 && dir != null; i++)
        {
            var d = Path.Combine(dir, "data");
            if (File.Exists(Path.Combine(d, "events.json"))) return d;
            dir = Path.GetDirectoryName(dir.TrimEnd('\\'));
        }
        var desk = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Desktop), "서랍", "data");
        if (File.Exists(Path.Combine(desk, "events.json"))) return desk;
        return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "서랍", "data");
    }

    // 예전 Electron 판이 켜져 있으면 둘이 같은 파일을 번갈아 덮는다. 끄고 시작한다.
    static bool CheckElectron()
    {
        var old = Process.GetProcessesByName("서랍").Where(p =>
        {
            try { return p.Id != Environment.ProcessId && (p.MainModule?.FileName ?? "").Contains("electron", StringComparison.OrdinalIgnoreCase); } catch { return false; }
        }).ToList();
        if (old.Count == 0) return true;
        var r = MessageBox.Show("예전 서랍(Electron 판)이 켜져 있어요.\n둘이 함께 켜져 있으면 서로 자료를 덮어쓸 수 있어서, 예전 것을 끄고 시작할게요.",
            "서랍", MessageBoxButtons.OKCancel, MessageBoxIcon.Information);
        if (r != DialogResult.OK) return false;
        foreach (var p in old) try { p.Kill(true); p.WaitForExit(3000); } catch { }
        return true;
    }
}
