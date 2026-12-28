// 창 하나 — 위에 글자 메뉴 한 줄, 그 아래 화면, 잠깐 뜨는 알림 띠. X 를 누르면 알림 영역으로 내려간다(알림 때문).
using System.Runtime.InteropServices;

namespace Seorap;

public sealed class MainForm : Form
{
    public readonly HomeScreen Home = new(true), Plan = new(false);
    readonly ChatScreen chat = new();
    readonly DetailScreen detail = new();
    readonly NoteScreen note = new();
    readonly SettingsScreen settings = new();
    readonly Panel host = new() { BackColor = UI.Bg };
    readonly Bar top = new();
    readonly (string v, Tap tap)[] tabs;
    readonly ToastBar toast = new();
    readonly NotifyIcon tray;
    readonly List<(string v, object arg, string date)> stack = new();
    readonly HashSet<string> notified = new();
    bool quitting, refreshQueued, maxed;
    Action onBalloon;

    public MainForm()
    {
        UI.Main = this;
        Text = "서랍";
        Font = UI.F; BackColor = UI.Bg; ForeColor = UI.Ink;
        AutoScaleMode = AutoScaleMode.None;
        MinimumSize = new Size(UI.Px(520), UI.Px(420));
        Icon = LoadIcon();
        KeyPreview = true;
        DoubleBuffered = true;
        RestoreBounds_();

        tabs = new[]
        {
            ("home", new Tap("과제", () => Go("home"))), ("plan", new Tap("일정", () => Go("plan"))), ("chat", new Tap("채팅", () => Go("chat"))), ("settings", new Tap("설정", () => Go("settings"))),
        };
        top.Add(tabs[0].tap, tabs[1].tap, tabs[2].tap);
        top.Right_(new Tap("폴더", FileBox.OpenRoot), new Tap("검색", Search), tabs[3].tap);
        foreach (var c in new Control[] { Home, Plan, chat, detail, note, settings }) { c.Dock = DockStyle.Fill; c.Visible = false; host.Controls.Add(c); }
        Controls.AddRange(new Control[] { toast, top, host });

        tray = new NotifyIcon { Icon = Icon, Text = "서랍", Visible = true };
        var tm = UI.NewMenu();
        tm.Items.Add("열기", null, (s, e) => ShowMain());
        tm.Items.Add("완전히 종료", null, (s, e) => { quitting = true; Close(); });
        tray.ContextMenuStrip = tm;
        tray.MouseClick += (s, e) => { if (e.Button == MouseButtons.Left) ShowMain(); };
        tray.BalloonTipClicked += (s, e) => { var f = onBalloon; onBalloon = null; f?.Invoke(); };

        toast.Lift = () => chat.Visible ? chat.Foot : 0;
        Store.Changed += QueueRefresh;
        Finds.Changed += QueueRefresh;
        Go("home");
    }
    protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); UI.WhiteCaption(Handle); }

    // 창이 만들어진 뒤에 도는 일들 (숨어서 켜졌어도 돈다)
    public async void StartWork()
    {
        void Every(int ms, Action a) { var t = new System.Windows.Forms.Timer { Interval = ms }; t.Tick += (s, e) => a(); t.Start(); }
        Every(30000, ReminderTick);
        Api.Start();
        await Task.Delay(1500);
        FileBox.PinOnce();
        Disk.StartWatch();
        Disk.Verify();
        Every(120000, Disk.Verify);
        Classroom.LoadNoDue();
        NewFiles.Start();
        if (!Store.Testing) SendTo.Ensure();
        Kakao.Start();
        // 날이 바뀌면 "오늘·내일" 도 바뀐다
        var day = D.Today;
        Every(60000, () => { if (D.Today != day) { day = D.Today; Home.Cal.Day0 = Plan.Cal.Day0 = day; Finds.Refresh(); QueueRefresh(); } });
        if (!Classroom.On) return;
        await Task.Delay(6000);
        _ = Classroom.Run(false);
        Every(3 * 3600 * 1000, () => _ = Classroom.Run(false));
    }

    static Icon LoadIcon()
    {
        using var s = typeof(MainForm).Assembly.GetManifestResourceStream("icon.ico");
        return s != null ? new Icon(s) : SystemIcons.Application;
    }

    protected override void OnLayout(LayoutEventArgs e)
    {
        base.OnLayout(e);
        if (host == null || ClientSize.Width < 100) return;
        int pad = UI.Px(26), h = UI.Px(54);
        top.SetBounds(pad, UI.Px(12), ClientSize.Width - pad * 2, UI.Px(34));
        host.SetBounds(0, h, ClientSize.Width, Math.Max(0, ClientSize.Height - h));
        toast.Place();
    }

    // ── 화면 옮기기 ──
    string Cur => stack.Count > 0 ? stack[^1].v : "";

    void Show_(string v)
    {
        Control show = v switch { "plan" => Plan, "chat" => chat, "detail" => detail, "note" => note, "settings" => settings, _ => Home };
        foreach (var (name, tap) in tabs) tap.On = name == v;
        if (v == "home") Home.Refresh_();
        if (v == "plan") Plan.Refresh_();
        if (v == "settings") settings.Refresh_();
        show.Visible = true; show.BringToFront();
        foreach (Control c in host.Controls) if (c != show) c.Visible = false;
        PlaceToast();
        if (v == "chat") chat.FocusInput();
        if (v == "home") Home.FocusCommand();
        if (v == "plan") Plan.FocusCommand();
    }
    void LeaveNow() { if (Cur == "detail") detail.Leaving(); if (Cur == "note") note.Leaving(); }

    public void Go(string v)
    {
        LeaveNow();
        stack.RemoveAll(x => x.v is "detail" or "note" or "settings" || x.v == v);
        stack.Add((v, null, null));
        Show_(v);
    }
    public HomeScreen ScreenFor(Ev ev) => Store.IsDeadline(ev) ? Home : Plan;
    public void OpenDeadline(Ev ev, string date, bool fresh = false)
    {
        if (ev == null || !Store.Events.Contains(ev)) return;
        if (!Visible) ShowMain();
        LeaveNow();
        if (Cur == "detail") stack.RemoveAt(stack.Count - 1);
        stack.Add(("detail", ev, date));
        detail.Open(ev, date, fresh);
        Show_("detail");
    }
    public void OpenNote(Note n)
    {
        LeaveNow();
        if (Cur == "note") stack.RemoveAt(stack.Count - 1);
        stack.Add(("note", n, null));
        note.Open(n);
        Show_("note");
    }
    public void Back()
    {
        LeaveNow();
        if (stack.Count > 0) stack.RemoveAt(stack.Count - 1);
        while (stack.Count > 0 && (stack[^1] is ("detail", Ev e, _) && !Store.Events.Contains(e) || stack[^1] is ("note", Note n, _) && !Store.Db.Notes.Contains(n))) stack.RemoveAt(stack.Count - 1);
        if (stack.Count == 0) { Go("home"); return; }
        var p = stack[^1];
        if (p.arg is Ev ev) detail.Open(ev, p.date, false);
        if (p.arg is Note nn) note.Open(nn);
        Show_(p.v);
    }
    void Search() { var f = new SearchForm(); f.Open(this); }
    // 첫 화면에 붙여 넣은 긴 글이나 그림을 채팅이 읽게
    public void ToChat(string text, bool image) { Go("chat"); chat.Give(text, image); }

    // 자료가 바뀌면 지금 보이는 화면만 한 번 다시 그린다 (여러 번 바뀌어도 한 번)
    void QueueRefresh()
    {
        if (refreshQueued || !IsHandleCreated) return;
        refreshQueued = true;
        BeginInvoke(() =>
        {
            refreshQueued = false;
            if (!Visible) return;
            if (Cur == "home") Home.Refresh_();
            else if (Cur == "plan") Plan.Refresh_();
            else if (Cur == "detail") detail.Refresh_();
        });
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        bool did = true;
        if (e.Control && !e.Shift && !e.Alt) switch (e.KeyCode)
        {
            case Keys.F: Search(); break;
            case Keys.Oemcomma: Go("settings"); break;
            case Keys.D1: Go("home"); break;
            case Keys.D2: Go("plan"); break;
            case Keys.D3: Go("chat"); break;
            case Keys.N or Keys.L: if (Cur == "plan") Plan.FocusCommand(); else { if (Cur != "home") Go("home"); Home.FocusCommand(); } break;
            case Keys.Z when Focused_() is not TextBoxBase || (Focused_() is Box { TextLength: 0 }): did = toast.Act(); break;
            default: did = false; break;
        }
        else if (e.Alt && e.KeyCode == Keys.Left) Back();
        else if (e.KeyCode == Keys.Escape && Cur is "detail" or "note" or "settings") Back();
        else if (e.KeyCode == Keys.F1) HomeScreen.ShowHelp();
        else did = false;
        if (did) e.Handled = e.SuppressKeyPress = true;
    }
    Control Focused_() { Control c = this; while (c is ContainerControl { ActiveControl: { } a }) c = a; return c; }

    public void ShowToast(string msg, string action, Action fn) => toast.Pop(msg, action, fn);
    public void PlaceToast() { if (toast.Visible) toast.Place(); }

    // ── 알림 (그날 9시를 기준으로 몇 분 전, 또는 정해 둔 시각) ──
    void ReminderTick()
    {
        var now = DateTime.Now;
        foreach (var ev in Store.Events)
        {
            if (ev.ReminderAt == null || !DateTime.TryParse(ev.ReminderAt, out var at)) continue;
            if (now < at || (now - at).TotalSeconds > 90 || (Store.IsDeadline(ev) && Store.IsDone(ev, ev.Date))) continue;
            if (notified.Add(ev.Id + "@at:" + ev.ReminderAt)) Notify(ev, ev.Date);
        }
        var today = D.TodayIso;
        foreach (var o in Recur.Expand(Store.Events, D.Add(today, -1), D.Add(today, 8)))
        {
            if (o.Ev.Reminder is not int mins || o.Ev.ReminderAt != null) continue;
            var d = D.Parse(o.Date);
            var fire = new DateTime(d.Year, d.Month, d.Day, 9, 0, 0).AddMinutes(-mins);
            if (now < fire || (now - fire).TotalSeconds > 90) continue;
            if (Store.IsDeadline(o.Ev) && Store.IsDone(o.Ev, o.Date)) continue;
            if (notified.Add(o.Key)) Notify(o.Ev, o.Date);
        }
        if (notified.Count > 500) notified.Clear();
    }
    void Notify(Ev ev, string date)
    {
        var left = D.DaysLeft(date);
        Balloon(Act.Name(ev), D.Short(date) + (left == 0 ? " 오늘" : left == 1 ? " 내일" : left > 0 ? " " + left + "일 남음" : ""), () => OpenDeadline(ev, date));
    }
    public void Balloon(string title, string text, Action click)
    {
        onBalloon = () => { ShowMain(); click?.Invoke(); };
        tray.ShowBalloonTip(10000, title, string.IsNullOrEmpty(text) ? " " : text, ToolTipIcon.None);
    }

    // ── 창 ──
    [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr h);
    public void ShowMain()
    {
        Show();
        if (WindowState == FormWindowState.Minimized) WindowState = maxed ? FormWindowState.Maximized : FormWindowState.Normal;
        Activate(); SetForegroundWindow(Handle);
        QueueRefresh();
    }
    protected override void OnResize(EventArgs e) { base.OnResize(e); if (WindowState != FormWindowState.Minimized) maxed = WindowState == FormWindowState.Maximized; }

    [DllImport("psapi.dll")] static extern bool EmptyWorkingSet(IntPtr h);
    void HideToTray()
    {
        if (Cur == "detail") Back();          // 닫을 때 쓰던 것을 마무리한다
        Hide();
        // 숨어 있는 동안에는 메모리를 돌려준다
        GC.Collect(2, GCCollectionMode.Aggressive, true, true);
        GC.WaitForPendingFinalizers();
        try { EmptyWorkingSet(System.Diagnostics.Process.GetCurrentProcess().Handle); } catch { }
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        SaveBounds();
        if (!quitting && e.CloseReason == CloseReason.UserClosing) { e.Cancel = true; HideToTray(); return; }
        LeaveNow();
        Store.SaveNow();
        Store.SaveSettingsNow();
        Finds.Flush();
        tray.Visible = false;
        base.OnFormClosing(e);
    }
    public void Quit() { quitting = true; Close(); }

    void SaveBounds()
    {
        var b = WindowState == FormWindowState.Normal ? Bounds : RestoreBounds;
        if (b.Width < 100) return;
        Store.Settings["nativeBounds"] = b.X + "," + b.Y + "," + b.Width + "," + b.Height + (maxed ? ",max" : "");
        Store.SaveSettingsNow();
    }
    void RestoreBounds_()
    {
        var wa = Screen.PrimaryScreen.WorkingArea;
        StartPosition = FormStartPosition.CenterScreen;
        Size = new Size(Math.Min(UI.Px(1180), wa.Width), Math.Min(UI.Px(780), wa.Height));
        var p = (Store.S("nativeBounds") ?? "").Split(',');
        if (p.Length < 4 || !int.TryParse(p[0], out var x) || !int.TryParse(p[1], out var y) || !int.TryParse(p[2], out var w) || !int.TryParse(p[3], out var h)) return;
        var r = new Rectangle(x, y, w, h);
        var sc = Screen.AllScreens.FirstOrDefault(s => s.WorkingArea.IntersectsWith(r));
        if (sc == null) return;
        StartPosition = FormStartPosition.Manual;
        Bounds = r;
        if (p.Length > 4 && p[4] == "max") { maxed = true; WindowState = FormWindowState.Maximized; }
    }
}
