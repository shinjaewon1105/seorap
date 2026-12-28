// 검색 · 과제 고르기(보내기) · 설정
using System.Text.Json.Nodes;

namespace Seorap;

// 고를 것들 — 제목, 그 아래 작은 글, 오른쪽 글. ↑↓ 로 옮기고 Enter 나 누르기로 고른다.
public sealed class Choices : Canvas
{
    public sealed record Item(string Text, string Sub, string Right, object Tag, bool Strong = false);
    public event Action<Item, bool> Chosen;            // 뒤의 것은 Alt 를 눌렀는지
    public Action<Item, Point> RightClick;
    public string Empty = "";
    public int RowH = 48;
    List<Item> items = new(); int sel = -1;
    public Choices() { AccessibleRole = AccessibleRole.List; }
    public int Count => items.Count;
    public void Set(List<Item> l) { items = l; sel = l.Count > 0 ? 0 : -1; ScrollY = 0; AccessibleName = string.Join(", ", l.Take(12).Select(x => x.Text)); Invalidate(); }
    public void Step(int n)
    {
        if (items.Count == 0) return;
        sel = Math.Clamp(sel + n, 0, items.Count - 1);
        int top = sel * S(RowH);
        if (top < ScrollY) ScrollTo(top); else if (top + S(RowH) > ScrollY + Height) ScrollTo(top + S(RowH) - Height);
        Invalidate();
    }
    public void Choose(bool alt) { if (sel >= 0 && sel < items.Count) Chosen?.Invoke(items[sel], alt); }
    int RowAt(Point p) { int i = (p.Y + ScrollY) / S(RowH); return i >= 0 && i < items.Count ? i : -1; }
    protected override void Draw(Graphics g)
    {
        g.Clear(UI.Bg);
        ContentHeight = items.Count * S(RowH);
        if (items.Count == 0) { UI.Text_(g, Empty, UI.F, UI.Faint, new Rectangle(S(12), 0, Width - S(24), S(44))); return; }
        for (int i = 0; i < items.Count; i++)
        {
            var r = new Rectangle(0, i * S(RowH) - ScrollY, Width - S(8), S(RowH));
            if (r.Bottom < 0 || r.Top > Height) continue;
            var it = items[i];
            if (i == sel) UI.Fill(g, UI.Hover, r, S(7));
            int rw = string.IsNullOrEmpty(it.Right) ? 0 : UI.Measure(it.Right, UI.FS).Width;
            if (rw > 0) UI.Text_(g, it.Right, UI.FS, UI.Sub, new Rectangle(r.Right - S(12) - rw, r.Y, rw, r.Height));
            int tw = r.Width - S(24) - (rw > 0 ? rw + S(14) : 0);
            bool two = !string.IsNullOrEmpty(it.Sub);
            UI.Text_(g, it.Text, UI.F, it.Strong ? UI.Blue : UI.Ink, new Rectangle(r.X + S(12), r.Y + (two ? S(4) : 0), tw, two ? S(22) : r.Height));
            if (two) UI.Text_(g, it.Sub, UI.FS, UI.Faint, new Rectangle(r.X + S(12), r.Y + S(25), tw, S(19)));
        }
    }
    protected override void OnMouseMove(MouseEventArgs e) { var was = Mouse; base.OnMouseMove(e); int i = RowAt(e.Location); if (i >= 0 && was != e.Location) sel = i; Cursor = i >= 0 ? Cursors.Hand : Cursors.Default; }
    protected override void OnMouseUp(MouseEventArgs e)
    {
        bool drag = Dragged; base.OnMouseUp(e);
        int i = RowAt(e.Location); if (drag || i < 0) return;
        sel = i;
        if (e.Button == MouseButtons.Right) RightClick?.Invoke(items[i], e.Location); else if (e.Button == MouseButtons.Left) Choose(ModifierKeys.HasFlag(Keys.Alt));
    }
    // 위 입력칸의 ↑↓ Enter 를 여기로 이어 준다
    public void Drive(Box b)
    {
        b.KeyDown += (s, e) =>
        {
            if (e.KeyCode is Keys.Down or Keys.Up) Step(e.KeyCode == Keys.Down ? 1 : -1);
            else if (e.KeyCode is Keys.PageDown or Keys.PageUp) Step(e.KeyCode == Keys.PageDown ? 6 : -6);
            else if (e.KeyCode == Keys.Enter) Choose(e.Alt);
            else return;
            e.Handled = e.SuppressKeyPress = true;
        };
    }
}

// 검색 — 과제·일정·파일·필기·링크. 파일을 고르면 그 파일이 딸린 과제가 열리고, Alt+Enter 는 파일을 바로 연다.
public sealed class SearchForm : Popup
{
    readonly Box q = new() { Font = new Font("Malgun Gothic", 12f), Hint = "찾기", AccessibleName = "찾기" };
    readonly Choices list = new() { Empty = "찾는 것이 없어요" };
    sealed record Hit(object Item, Ev Owner);
    int lineY;

    public SearchForm()
    {
        Text = "검색";
        ClientSize = new Size(UI.Px(640), UI.Px(62));
        q.SetBounds(UI.Px(22), UI.Px(18), ClientSize.Width - UI.Px(44), q.Height);
        lineY = UI.Px(58);
        Controls.Add(q); Controls.Add(list);
        list.Drive(q);
        list.Chosen += Go;
        list.RightClick = (it, p) =>
        {
            var h = (Hit)it.Tag;
            if (h.Item is Att a) UI.Menu(list, p, ("파일 열기", () => { Close(); Disk.Open(a); }), ("탐색기에서 보기", () => { Close(); Disk.Reveal(a); }));
        };
        q.TextChanged += (s, e) => Run();
        Run();
    }
    public void Open(MainForm m)
    {
        var p = m.PointToScreen(new Point((m.ClientSize.Width - Width) / 2, UI.Px(64)));
        Location = p;
        Show(m); q.Focus();
    }
    protected override void OnPaint(PaintEventArgs e) { base.OnPaint(e); if (Height > UI.Px(70)) { using var p = new Pen(UI.Line); e.Graphics.DrawLine(p, UI.Px(22), lineY, Width - UI.Px(22), lineY); } }

    void Run()
    {
        var words = q.Text.Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var hits = new List<(int rank, string date, Choices.Item it)>();
        if (words.Length > 0)
        {
            bool All(string s) => words.All(w => s.Contains(w, StringComparison.OrdinalIgnoreCase));
            foreach (var e in Store.Events)
            {
                var name = Act.Name(e);
                bool t = All(name), any = t || All(name + " " + e.Folder + " " + e.Body);
                if (!any) continue;
                bool dl = Store.IsDeadline(e), done = dl && Store.IsDone(e, e.Date); int left = D.DaysLeft(e.Date);
                hits.Add(((t ? 0 : 3) + (done || (!dl && left < 0) ? 1 : 0), e.Date, new(name, string.Join(" · ", new[] { dl ? null : "일정", e.Folder, done ? "끝냄" : null, t ? null : Snip(e.Body, words[0]) }.Where(s => !string.IsNullOrEmpty(s))), D.Short(e.Date), new Hit(e, null))));
            }
            foreach (var (a, ev) in Store.AllAttachments()) if (All(a.Name) || All(a.Name + " " + a.Folder + " " + ev?.Title) && words.Any(w => a.Name.Contains(w, StringComparison.OrdinalIgnoreCase)))
                hits.Add((2, ev?.Date ?? "", new(a.Name, ev != null ? Act.Name(ev) : a.Folder, "파일", new Hit(a, ev))));
            foreach (var e in Store.Events)
                foreach (var f in (e.SourceFiles ?? new()).Concat(e.SourceMine ?? new()))
                    if (All(f.Title)) hits.Add((4, e.Date, new(f.Title, Act.Name(e), "클래스룸 자료", new Hit(f, e))));
            foreach (var n in Store.Db.Notes) if (All(n.Title + " " + n.Body)) hits.Add((5, n.UpdatedAt ?? "", new(n.Title.Length > 0 ? n.Title : "(제목 없음)", n.Folder, "필기", new Hit(n, null))));
            foreach (var l in Store.Db.Links) if (All(l.Title + " " + l.Url)) hits.Add((5, l.UpdatedAt ?? "", new(Store.LinkLabel(l), l.Url, "링크", new Hit(l, Store.Get(l.Owner)))));
        }
        list.Set(hits.OrderBy(h => h.rank).ThenByDescending(h => h.date, StringComparer.Ordinal).Take(200).Select(h => h.it).ToList());
        int rows = words.Length == 0 ? 0 : Math.Clamp(list.Count, 1, 9);
        list.SetBounds(UI.Px(10), UI.Px(66), ClientSize.Width - UI.Px(18), rows * UI.Px(list.RowH));
        ClientSize = new Size(ClientSize.Width, rows == 0 ? UI.Px(62) : UI.Px(66) + list.Height + UI.Px(10));
        Invalidate();
    }
    static string Snip(string s, string w)
    {
        int i = (s ?? "").IndexOf(w, StringComparison.OrdinalIgnoreCase); if (i < 0) return "";
        int a = Math.Max(0, i - 20); return System.Text.RegularExpressions.Regex.Replace(s[a..Math.Min(s.Length, i + 60)], @"\s+", " ").Trim();
    }
    void Go(Choices.Item it, bool alt)
    {
        var h = (Hit)it.Tag;
        Close();
        switch (h.Item)
        {
            case Ev e: UI.Main.OpenDeadline(e, e.Date); break;
            case Note n: UI.Main.OpenNote(n); break;
            case Link l: if (h.Owner != null && !alt) UI.Main.OpenDeadline(h.Owner, h.Owner.Date); else Disk.OpenUrl(l.Url); break;
            case SrcFile f: if (alt) Disk.OpenUrl(f.Url); else UI.Main.OpenDeadline(h.Owner, h.Owner.Date); break;
            case Att a: if (alt) Disk.Open(a); else if (h.Owner != null) UI.Main.OpenDeadline(h.Owner, h.Owner.Date); else Disk.Reveal(a); break;
        }
    }
}

// 파일을 어느 과제에 붙일지 고르는 작은 창 — 탐색기의 '보내기', 빈 곳에 놓은 파일
public sealed class Picker : Form
{
    static Picker open;
    readonly List<string> paths = new();
    readonly Para names = new("", UI.FS, UI.Sub);
    readonly Box q = new() { Hint = "과제 찾기, 또는 새로 적기 (금요일까지 물리 보고서)", AccessibleName = "과제 찾기" };
    readonly Choices list = new() { RowH = 40 };

    public static void Open(string[] files)
    {
        var l = files.Where(p => File.Exists(p) || Directory.Exists(p)).ToList();
        if (l.Count == 0) { UI.Toast("붙일 파일이 없어요"); return; }
        if (open == null || open.IsDisposed) { open = new Picker(); open.Load_(l); open.Show(); }
        else open.Load_(l);
        open.Activate(); SetForegroundWindow(open.Handle); open.q.Focus();
    }
    [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr h);

    Picker()
    {
        Text = "어느 과제에 붙일까요?"; AccessibleName = Text; Icon = UI.Main?.Icon; ShowIcon = false; ShowInTaskbar = true; TopMost = true;
        FormBorderStyle = FormBorderStyle.FixedDialog; MaximizeBox = MinimizeBox = false; AutoScaleMode = AutoScaleMode.None; KeyPreview = true;
        BackColor = UI.Bg; ForeColor = UI.Ink; Font = UI.F; StartPosition = FormStartPosition.Manual;
        ClientSize = new Size(UI.Px(480), UI.Px(480));
        Controls.AddRange(new Control[] { names, q, list });
        list.Drive(q);
        list.Chosen += Choose;
        q.TextChanged += (s, e) => Run();
        KeyDown += (s, e) => { if (e.KeyCode == Keys.Escape) Close(); };
        HandleCreated += (s, e) => UI.WhiteCaption(Handle);
        var wa = Screen.FromPoint(Cursor.Position).WorkingArea;
        Location = new Point(wa.X + (wa.Width - Width) / 2, wa.Y + (wa.Height - Height) / 2);
    }
    void Load_(List<string> l)
    {
        paths.Clear(); paths.AddRange(l);
        names.Text = string.Join("\n", l.Take(3).Select(Path.GetFileName)) + (l.Count > 3 ? "\n그 밖에 " + (l.Count - 3) + "개" : "");
        int w = ClientSize.Width - UI.Px(44);
        names.SetBounds(UI.Px(22), UI.Px(12), w, names.FitHeight(w));
        q.SetBounds(UI.Px(22), names.Bottom + UI.Px(14), w, q.Height);
        list.SetBounds(UI.Px(10), q.Bottom + UI.Px(14), ClientSize.Width - UI.Px(18), ClientSize.Height - q.Bottom - UI.Px(24));
        q.Clear(); Run(); Invalidate();
    }
    protected override void OnPaint(PaintEventArgs e) { base.OnPaint(e); using var p = new Pen(UI.Line); e.Graphics.DrawLine(p, q.Left, q.Bottom + UI.Px(7), q.Right, q.Bottom + UI.Px(7)); }

    void Run()
    {
        var t = q.Text.Trim(); var words = t.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var l = new List<Choices.Item>();
        var open = Store.Items(true).Where(d => !d.Done).Select(d => (d.Ev, d.Date)).Concat(Store.Items(false).Select(d => (d.Ev, d.Date))).GroupBy(x => x.Ev).Select(g => g.First()).ToList();
        if (words.Length == 0)
        {
            var score = open.ToDictionary(x => x.Ev, x => paths.Max(p => Alike.Score(Path.GetFileName(p), x.Ev)));
            open = open.OrderByDescending(x => score[x.Ev] >= .5 ? score[x.Ev] : 0).ThenBy(x => D.DaysLeft(x.Date) < 0 ? 1 : 0).ThenBy(x => x.Date, StringComparer.Ordinal).ToList();
        }
        else
        {
            bool Hit(Ev e) => words.All(w => (e.Title + " " + e.Folder).Contains(w, StringComparison.OrdinalIgnoreCase));
            open = open.Where(x => Hit(x.Ev)).ToList();
            foreach (var e in Store.Events.Where(e => Hit(e) && open.All(o => o.Ev != e)).OrderByDescending(e => e.Date, StringComparer.Ordinal).Take(10)) open.Add((e, e.Date));
            // 적은 것이 새 과제로 읽히면 그것도 고를 수 있게 한다
            var c = Command.Parse(t);
            if (c.Title.Length > 1 && c.AssignQuery == null && open.All(o => o.Ev.Title != c.Title))
            {
                if (!c.FolderGiven && !c.IsEvent) c.Folder = Subjects.Guess(c.Title);
                var it = new Choices.Item("새로 넣고 붙이기 — " + c.Title, null, c.DateGiven ? D.Short(c.Date) : "날짜 고르기", c, true);
                if (c.DateGiven) l.Insert(0, it); else l.Add(it);
            }
        }
        l.InsertRange(l.Count > 0 && !((Cmd)l[0].Tag).DateGiven ? 0 : l.Count, open.Select(x => new Choices.Item(Act.Name(x.Ev), null, D.Short(x.Date) + (x.Ev.Folder.Length > 0 ? "  " + Store.LeafOf(x.Ev.Folder) : ""), x.Ev)));
        list.Empty = words.Length == 0 ? "아직 과제가 없어요" : "맞는 과제가 없어요";
        list.Set(l);
    }
    void Choose(Choices.Item it, bool alt)
    {
        var ev = it.Tag as Ev;
        if (it.Tag is Cmd c)
        {
            if (!c.DateGiven) { var d = UI.PickDate(q, D.TodayIso); if (d == null) return; c.Date = d; }
            ev = Act.Add(c).ev;
        }
        var l = paths.ToArray();
        Close();
        int n = Act.Attach(ev, l).Count;
        if (!UI.Main.Visible && n > 0) UI.Main.Balloon("붙였어요", (n == 1 ? Path.GetFileName(l[0]) : "파일 " + n + "개") + " → " + Act.Name(ev), () => UI.Main.OpenDeadline(ev, ev.Date));
    }
}

public sealed class SettingsScreen : Page
{
    readonly Para rooms = new("", UI.FS, UI.Faint), kakaoNow = new("", UI.FS, UI.Sub), classNow = new("", UI.FS, UI.Faint), aiNow = new("", UI.FS, UI.Faint);
    readonly Tap kakaoBtn, classBtn, remindBtn, modelBtn;
    readonly Tick newFiles = new("과제와 이름이 맞는 새 파일이 오면 물어보기"), sendTo = new("탐색기의 보내기 메뉴에 서랍 넣기"), auto = new("윈도우를 켜면 알림 영역에서 시작하기");
    readonly Rows folders = new() { Empty = "없음" };
    bool painting;

    void Section(string name, params Control[] cs) { Col.Add(Stack.Space(new Para(name, UI.FSB, UI.Faint), 26, 4, 10)); Col.Add(cs); }
    static Bar Row(string label, params Control[] right) => new Bar { H = 36 }.Add(new Word(label, null, null, 10)).Right_(right);
    static T Note<T>(T c) where T : Control => Stack.Space(c, 0, 6, 10);
    static Bar TickRow(Tick t) => new Bar { H = 36, Padding = new Padding(UI.Px(8), 0, 0, 0) }.Add(t);

    public SettingsScreen()
    {
        MaxW = 640;
        kakaoBtn = new Tap("카톡 확인", () => { if (Kakao.Busy) Kakao.Stop(); else _ = Kakao.Check(); });
        classBtn = new Tap("지금 가져오기", () => _ = Classroom.Run(true));
        remindBtn = new Tap("", () => UI.Menu(remindBtn, new Point(0, remindBtn.Height), DetailScreen.RemindItems(v => { Store.Settings["defaultReminder"] = v is int n ? n : ""; Store.SaveSettings(); Refresh_(); })));
        modelBtn = new Tap("", ModelMenu);
        Section("카톡",
            Row("중요한 채팅방", new Tap("고르기", () => { RoomPicker.Open(); Refresh_(); })), Note(rooms),
            Row("고른 방의 지난 글까지 읽기", kakaoBtn), Note(new Para("고른 방을 하나씩 열어 읽고 닫아요. 상대에게는 읽음으로 보여요.", UI.FS, UI.Faint)), Note(kakaoNow));
        Section("파일", TickRow(newFiles), Note(new Para("다운로드 폴더와 카카오톡 받은 파일 폴더를 봐요.", UI.FS, UI.Faint)), TickRow(sendTo),
            Row("서랍 파일", new Tap("열기", FileBox.OpenRoot)), Note(new Para(FileBox.Root + "\n과목 폴더 안에 과제마다 폴더가 있어요. 탐색기에서 넣고 빼고 이름을 바꿔도 그대로 따라가요.", UI.FS, UI.Faint)),
            Row("원본을 찾아볼 폴더", new Tap("추가", AddFolder)), folders);
        Section("알림", Row("새 과제의 알림", remindBtn));
        Section("AI", Row("모델", modelBtn), Note(aiNow));
        Section("클래스룸", Row("과제 가져오기", classBtn), Note(classNow));
        Section("서랍", TickRow(auto), Row("자료 폴더", new Tap("열기", () => System.Diagnostics.Process.Start("explorer.exe", "\"" + Store.DataDir + "\""))), Row("한 줄로 적는 법", new Tap("보기", HomeScreen.ShowHelp)));

        newFiles.CheckedChanged += (s, e) => { if (painting) return; Store.Settings["askNewFiles"] = newFiles.Checked; Store.SaveSettings(); NewFiles.Start(); };
        sendTo.CheckedChanged += (s, e) => { if (painting) return; Store.Settings["sendTo"] = sendTo.Checked; Store.SaveSettings(); if (!Store.Testing) SendTo.Ensure(); };
        auto.CheckedChanged += (s, e) => { if (!painting && !Store.Testing) AutoStart.Set(auto.Checked); };
        Classroom.StatusChanged += () => UI.Post(() => { if (Visible) Refresh_(); });
        Kakao.StatusChanged += () => UI.Post(() => { if (Visible) Refresh_(); });
    }

    public async void Refresh_()
    {
        painting = true;
        var r = Kakao.Rooms;
        rooms.Text = r.Count > 0 ? string.Join(", ", r) : "아직 고른 방이 없어요. 고르면 그 방에 온 과제와 안내를 과제 화면에 모아 둬요.";
        kakaoBtn.Enabled = r.Count > 0; kakaoBtn.Text = Kakao.Busy ? "멈추기" : "카톡 확인";
        kakaoNow.Text = Kakao.Status; kakaoNow.Visible = Kakao.Status.Length > 0;
        newFiles.Checked = NewFiles.On; sendTo.Checked = SendTo.On; auto.Checked = AutoStart.On;
        remindBtn.Text = DetailScreen.RemindName(Store.Settings["defaultReminder"] == null ? 1440 : Store.SInt("defaultReminder"));
        classNow.Text = Classroom.StatusLine(); classNow.ForeColor = Classroom.LastFailed ? UI.Red : UI.Faint; classBtn.Enabled = Classroom.On && !Classroom.Busy;
        folders.Set(Store.WatchFolders.Select(f => new Rows.Item { Text = f, Open = () => System.Diagnostics.Process.Start("explorer.exe", "\"" + f + "\""), Remove = () => { if (Store.Settings["watchFolders"] is JsonArray a && a.FirstOrDefault(n => (string)n == f) is { } hit) { a.Remove(hit); Store.SaveSettings(); Disk.StartWatch(); Refresh_(); } } }));
        modelBtn.Text = Store.S("chatModel") ?? Store.S("model") ?? "qwen3.5:9b";
        painting = false;
        PerformLayout();
        var ms = await Ai.Models();
        if (IsDisposed) return;
        aiNow.Text = ms == null ? "Ollama 가 꺼져 있어요. 채팅과 공지 읽기만 멈추고 나머지는 다 돼요." : ms.Count == 0 ? "깔린 모델이 없어요." : "";
        aiNow.ForeColor = ms == null ? UI.Red : UI.Faint; aiNow.Visible = aiNow.Text.Length > 0;
        PerformLayout();
    }
    async void ModelMenu()
    {
        var ms = await Ai.Models();
        if (ms == null || ms.Count == 0) { UI.Toast("Ollama 가 꺼져 있어요"); return; }
        UI.Menu(modelBtn, new Point(0, modelBtn.Height), ms.IndexOf(modelBtn.Text), ms.Select(m => (m, (Action)(() => { Store.Settings["chatModel"] = m; Store.Settings["extractModel"] = m; Store.SaveSettings(); Refresh_(); }))).ToArray());
    }
    void AddFolder()
    {
        using var d = new FolderBrowserDialog();
        if (d.ShowDialog(UI.Main) != DialogResult.OK) return;
        var arr = Store.Settings["watchFolders"] as JsonArray ?? new JsonArray();
        if (!arr.Any(n => (string)n == d.SelectedPath)) arr.Add(d.SelectedPath);
        Store.Settings["watchFolders"] = arr; Store.SaveSettings(); Disk.StartWatch(); Refresh_();
    }
}

// 카톡 방 고르기 — 지금 카톡 채팅 목록에 보이는 방에서 고르거나, 이름을 적어서 넣는다
public sealed class RoomPicker : Form
{
    readonly Box q = new() { Hint = "방 이름 적기", AccessibleName = "방 이름 적기" };
    readonly Page page = new() { MaxW = 2000 };
    readonly Tap more;
    readonly Word note = new("", UI.FS, UI.Faint, 6);
    readonly List<string> names = new(), picked;
    readonly CancellationTokenSource cts = new();
    Action back;                               // 숨어 있던 카톡을 꺼냈으면 닫을 때 돌려놓는다

    public static void Open() { using var f = new RoomPicker(); f.ShowDialog(UI.Main); }
    RoomPicker()
    {
        Text = "중요한 채팅방 고르기"; FormBorderStyle = FormBorderStyle.FixedDialog; MaximizeBox = MinimizeBox = false; ShowIcon = false; ShowInTaskbar = false; StartPosition = FormStartPosition.CenterParent;
        AutoScaleMode = AutoScaleMode.None; BackColor = UI.Bg; ForeColor = UI.Ink; Font = UI.F; KeyPreview = true; ClientSize = new Size(UI.Px(440), UI.Px(520));
        HandleCreated += (s, e) => UI.WhiteCaption(Handle);
        KeyDown += (s, e) => { if (e.KeyCode == Keys.Escape) Close(); };
        picked = Kakao.Rooms.ToList(); names.AddRange(picked);
        more = new Tap("목록 더 읽기", () => Read(true));
        var ok = new Tap("다 골랐어요", () => { Kakao.SetRooms(picked); DialogResult = DialogResult.OK; }) { Primary = true };
        var bar = new Bar().Add(more, note).Right_(ok);
        int w = ClientSize.Width - UI.Px(44);
        q.SetBounds(UI.Px(22), UI.Px(16), w, q.Height);
        page.Bounds = new Rectangle(0, UI.Px(54), ClientSize.Width, ClientSize.Height - UI.Px(54) - UI.Px(56));
        bar.SetBounds(UI.Px(12), ClientSize.Height - UI.Px(46), ClientSize.Width - UI.Px(24), UI.Px(34));
        page.Col.Padding = new Padding(0, UI.Px(4), 0, UI.Px(8));
        Controls.AddRange(new Control[] { q, page, bar });
        q.TextChanged += (s, e) => Fill();
        q.KeyDown += (s, e) => { if (e.KeyCode != Keys.Enter) return; e.SuppressKeyPress = true; var t = q.Text.Trim(); if (t.Length == 0) return; var hit = names.FirstOrDefault(n => n.Equals(t, StringComparison.OrdinalIgnoreCase)) ?? t; if (!names.Contains(hit)) names.Insert(0, hit); if (!picked.Contains(hit)) picked.Add(hit); q.Clear(); };
        FormClosed += (s, e) => { cts.Cancel(); if (back != null) Task.Run(back); };
        Shown += (s, e) => Read(false);
        Fill();
    }
    protected override void OnPaint(PaintEventArgs e) { base.OnPaint(e); using var p = new Pen(UI.Line); e.Graphics.DrawLine(p, q.Left, q.Bottom + UI.Px(8), q.Right, q.Bottom + UI.Px(8)); }
    async void Read(bool deeper)
    {
        more.Enabled = false; note.Text = "카톡 목록을 읽고 있어요"; note.Parent.PerformLayout();
        string err = null; List<string> l = new();
        try
        {
            if (back == null)
            {
                var b = await Kakao.Bring(cts.Token);
                if (IsDisposed || cts.IsCancellationRequested) { _ = Task.Run(b); return; }
                back = b; Activate();
            }
            l = await Kakao.RoomNames(deeper, cts.Token);
        } catch (OperationCanceledException) { return; } catch (Exception e) { err = e.Message; }
        if (IsDisposed) return;
        int had = names.Count;
        foreach (var n in l) if (!names.Contains(n)) names.Add(n);
        more.Enabled = true; note.Text = err ?? (deeper && names.Count == had ? "더 없어요" : ""); note.Parent.PerformLayout();
        Fill();
    }
    void Fill()
    {
        var t = q.Text.Trim();
        page.Col.SuspendLayout();
        foreach (var c in page.Col.Controls.Cast<Control>().ToList()) c.Dispose();
        var l = names.Where(n => t.Length == 0 || n.Contains(t, StringComparison.OrdinalIgnoreCase)).ToList();
        foreach (var n in l)
        {
            var tick = new Tick(n) { Checked = picked.Contains(n) };
            tick.CheckedChanged += (s, e) => { if (tick.Checked) { if (!picked.Contains(n)) picked.Add(n); } else picked.Remove(n); };
            page.Col.Add(new Bar { H = 36 }.Add(tick));
        }
        if (l.Count == 0) page.Col.Add(Stack.Space(new Para(t.Length > 0 ? "Enter 를 누르면 ‘" + t + "’ 방을 넣어요." : "카톡 채팅 목록을 읽지 못했어요. 카톡을 켜고 다시 열거나, 방 이름을 위에 적어 주세요.", UI.FS, UI.Faint), 8, 0, 4));
        page.Col.ResumeLayout(); page.PerformLayout();
    }
}
