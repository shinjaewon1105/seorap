// 과제 화면 · 일정 화면 — 한 줄 입력, 왼쪽에 목록, 오른쪽에 달력(기본 2주). 둘은 같은 화면을 나눠 쓴다.
namespace Seorap;

public sealed class HomeScreen : Panel
{
    public readonly bool Deadlines;   // true = 과제, false = 일정
    public readonly TaskList List = new();
    public readonly CalendarView Cal = new();
    readonly Box cmd = new() { Font = new Font("Malgun Gothic", 12f) };
    readonly Word preview = new("", UI.FS, UI.Faint) { AutoSize = false };
    readonly ListBox suggest = new() { Visible = false, IntegralHeight = false, BorderStyle = BorderStyle.FixedSingle, DrawMode = DrawMode.OwnerDrawFixed };
    readonly FoundList found = new() { Visible = false };
    readonly Bar calBar = new() { H = 34 };
    readonly Word period = new("", UI.FT, UI.Ink, 8);
    readonly Tap viewBtn, kakao;      // kakao = "카톡 확인", 중요한 방을 골라 둔 때만 보인다
    int lineY; bool laying;

    public HomeScreen(bool deadlines)
    {
        Deadlines = deadlines;
        DoubleBuffered = true; BackColor = UI.Bg;
        Cal.Deadlines = List.Deadlines = deadlines;
        cmd.Hint = deadlines ? "할 일 적기" : "일정 적기";
        cmd.AccessibleName = cmd.Hint;
        cmd.TextChanged += (s, e) => RefreshPreview();
        cmd.KeyDown += OnCmdKey;
        cmd.GotFocus += (s, e) => { RefreshPreview(); Invalidate(); };
        cmd.LostFocus += (s, e) => { Invalidate(); if (IsHandleCreated) BeginInvoke(() => { if (!suggest.Focused) suggest.Visible = false; RefreshPreview(); }); };
        // 여러 줄이나 그림을 붙이면 채팅이 읽어서 과제를 찾는다
        cmd.Pasting = () =>
        {
            if (Clipboard.ContainsImage() && !Clipboard.ContainsText()) { UI.Main.ToChat(null, true); return true; }
            var t = Clipboard.ContainsText() ? Clipboard.GetText().Trim() : "";
            if (!t.Contains('\n')) return false;
            UI.Main.ToChat(t, false); return true;
        };
        suggest.ItemHeight = UI.Px(44);
        suggest.DrawItem += DrawSuggest;
        suggest.MouseClick += (s, e) => PickSuggest();

        viewBtn = new Tap("", () => { Cal.Month = !Cal.Month; Store.Settings[Deadlines ? "calView" : "planCalView"] = Cal.Month ? "month" : "2w"; Store.SaveSettings(); Cal.Invalidate(); Head(); }) { Quiet = true };
        calBar.Add(period, new Tap("‹", () => Step(-1)) { AccessibleName = "이전", Big = true }, new Tap("›", () => Step(1)) { AccessibleName = "다음", Big = true }, new Tap("오늘", () => { Cal.Day0 = D.Today; Cal.Invalidate(); Head(); }) { Quiet = true });
        calBar.Right_(viewBtn);

        kakao = new Tap("카톡 확인", () => { if (Kakao.Busy) Kakao.Stop(); else _ = Kakao.Check(); }) { Quiet = true, Small = true, Visible = false };
        if (deadlines) { Controls.Add(kakao); Kakao.StatusChanged += () => { if (!IsDisposed) KakaoNow(); }; }

        found.Take = (f, d) => Finds.Take(f, d);
        found.Drop = f => Finds.Drop(new() { f });
        found.TakeAll = l => { var made = l.Select(f => Finds.Take(f, null, true)).Where(e => e != null).ToList(); UI.Toast(made.Count + "개 넣었어요"); };
        found.DropAll = Finds.Drop;
        List.ToggleDone += () => { List.ShowDone = !List.ShowDone; Store.Settings["showDone2"] = List.ShowDone; Store.SaveSettings(); Refresh_(); };

        Controls.AddRange(new Control[] { suggest, cmd, preview, found, List, calBar, Cal });
        Cal.Month = Store.S(deadlines ? "calView" : "planCalView") == "month";
        List.ShowDone = Store.SBool("showDone2");
        AllowDrop = true;
        DragEnter += (s, e) => e.Effect = e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None;
        DragDrop += (s, e) => { if (e.Data.GetData(DataFormats.FileDrop) is string[] p) BeginInvoke(() => Picker.Open(p)); };
        Head();
    }

    protected override void OnLayout(LayoutEventArgs e)
    {
        if (laying || ClientSize.Width < 100) return;
        laying = true;
        int pad = UI.Px(36), w = ClientSize.Width - pad * 2, y = UI.Px(12);
        cmd.SetBounds(pad, y + UI.Px(6), w, cmd.Height);
        lineY = cmd.Bottom + UI.Px(8);
        int kw = Deadlines && Kakao.Rooms.Count > 0 ? kakao.GetPreferredSize(Size.Empty).Width : 0;
        kakao.Visible = kw > 0;
        if (kw > 0) kakao.SetBounds(pad + w - kw + UI.Px(7), lineY + UI.Px(2), kw, UI.Px(28));
        preview.SetBounds(pad, lineY + UI.Px(4), Math.Max(UI.Px(80), w - kw - UI.Px(6)), UI.Px(24));
        y = preview.Bottom + UI.Px(6);
        bool wide = w >= UI.Px(820);
        int lw = wide ? Math.Clamp(w * 43 / 100, UI.Px(380), UI.Px(600)) : w, top = y;
        if (found.Count > 0) { found.SetBounds(pad, y, lw, found.FitHeight(lw)); y = found.Bottom + UI.Px(14); }      // 목록 위에만 — 달력은 밀리지 않는다
        List.SetBounds(pad - UI.Px(10), y, lw + UI.Px(20), ClientSize.Height - y);
        calBar.Visible = Cal.Visible = wide;
        if (wide)
        {
            int cx = pad + lw + UI.Px(44), cw = pad + w - cx;
            calBar.SetBounds(cx, top, cw, UI.Px(34));
            Cal.SetBounds(cx, calBar.Bottom + UI.Px(6), cw, ClientSize.Height - calBar.Bottom - UI.Px(18));
        }
        laying = false;
        Invalidate();
    }
    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        using var p = new Pen(cmd.Focused ? UI.C("#b9c0c9") : UI.Line, Math.Max(1, UI.Px(1)));
        e.Graphics.DrawLine(p, cmd.Left, lineY, cmd.Right, lineY);
    }

    void Step(int dir)
    {
        Cal.Day0 = Cal.Month ? new DateOnly(Cal.Day0.Year, Cal.Day0.Month, 1).AddMonths(dir) : Cal.Day0.AddDays(7 * dir);
        Cal.Invalidate(); Head();
    }
    void Head()
    {
        viewBtn.Text = Cal.Month ? "2주" : "한 달";
        var s = Cal.GridStart; var e = s.AddDays(13);
        period.Text = Cal.Month || s.Month == e.Month ? (Cal.Month ? Cal.Day0 : s).Year == D.Today.Year ? (Cal.Month ? Cal.Day0 : s).Month + "월" : (Cal.Month ? Cal.Day0 : s).Year + "년 " + (Cal.Month ? Cal.Day0 : s).Month + "월"
            : s.Month + "월 – " + e.Month + "월";
        calBar.PerformLayout();
    }

    public void Refresh_()
    {
        List.SetItems(Store.Items(Deadlines));
        if (Deadlines) { found.Head = Finds.Items.All(f => f.From == "파일") ? "붙일까요?" : Finds.Items.All(f => f.From == "카톡") ? "카톡에서 찾음" : "찾은 것"; found.Set(Finds.Items.ToList()); }
        Cal.Invalidate(); Head();
        PerformLayout();
    }
    public void FocusCommand() { cmd.Focus(); cmd.SelectAll(); }
    // 읽는 동안은 어느 방을 보는지 입력줄 아래에 보이고, 버튼은 '멈추기' 가 된다
    bool reading;
    void KakaoNow()
    {
        kakao.Text = Kakao.Busy ? "멈추기" : "카톡 확인";
        if (Kakao.Busy || reading) { reading = Kakao.Busy; if (cmd.Text.Length == 0) RefreshPreview(); }
        PerformLayout();
    }

    // ── 한 줄 입력 ──
    Cmd parsed;
    List<NoDue> matches = new();

    void RefreshPreview()
    {
        var t = cmd.Text;
        if (t.Trim().Length == 0)
        {
            preview.ForeColor = UI.Faint; suggest.Visible = false; parsed = null;
            preview.Text = Deadlines && Kakao.Busy ? Kakao.Status : !cmd.Focused ? "" : Deadlines ? "금요일까지 물리 보고서   ·   뒤에 > 를 쓰면 메모   ·   F1 더 알아보기" : "토요일 3시 치과   ·   F1 더 알아보기";
            return;
        }
        parsed = Command.Parse(t);
        if (!Deadlines) parsed.IsEvent = true;
        if (parsed.AssignQuery != null)
        {
            var q = parsed.AssignQuery.Trim();
            matches = Classroom.NoDueList.Where(x => q.Length == 0 || (x.Title + " " + x.Course).Contains(q, StringComparison.OrdinalIgnoreCase)).Take(8).ToList();
            ShowSuggest();
        }
        else suggest.Visible = false;
        if (!parsed.FolderGiven && !parsed.IsEvent) parsed.Folder = Subjects.Guess(parsed.Title);

        var d = D.Parse(parsed.Date);
        var parts = new List<string> { d.Month + "월 " + d.Day + "일 " + D.WdName(d) + (parsed.DateGiven ? "" : " (날짜가 없어서 오늘)") };
        if (parsed.AssignQuery != null) parts.Add(matches.Count > 0 ? "클래스룸의 기한 없는 과제 " + matches.Count + "개 — ↑↓ 로 골라요" : "클래스룸에 기한 없는 과제가 없어요");
        else if (parsed.Title.Length > 0) parts.Add(parsed.Title);
        if (parsed.Folder.Length > 0) parts.Add(parsed.Folder);
        if (parsed.IsEvent && Deadlines) parts.Add("일정으로");
        if (parsed.Freq != null) parts.Add(RepeatName(parsed.Freq, parsed.Weekdays, parsed.Until));
        if (parsed.Body.Length > 0) parts.Add("메모 " + parsed.Body.Truncate(40));
        preview.Text = string.Join("   ·   ", parts);
        preview.ForeColor = parsed.DateGiven ? UI.Blue : UI.Sub;
    }
    public static string RepeatName(string freq, List<int> wd, string until) =>
        (freq switch { "daily" => "매일", "monthly" => "매월", "yearly" => "매년", _ => "매주" + (wd?.Count > 0 ? " " + string.Concat(wd.Select(w => "월화수목금토일"[w - 1])) : "") }) + (until != null ? " " + D.Short(until) + "까지" : "");

    void ShowSuggest()
    {
        suggest.BeginUpdate(); suggest.Items.Clear();
        foreach (var m in matches) suggest.Items.Add(m);
        suggest.EndUpdate();
        if (matches.Count == 0) { suggest.Visible = false; return; }
        suggest.SetBounds(cmd.Left, preview.Bottom + UI.Px(2), Math.Min(UI.Px(640), cmd.Width), Math.Min(8, matches.Count) * suggest.ItemHeight + 4);
        if (suggest.SelectedIndex < 0) suggest.SelectedIndex = 0;
        suggest.Visible = true; suggest.BringToFront();
    }
    void DrawSuggest(object s, DrawItemEventArgs e)
    {
        if (e.Index < 0) return;
        var x = (NoDue)suggest.Items[e.Index];
        using (var b = new SolidBrush((e.State & DrawItemState.Selected) != 0 ? UI.Hover : UI.Bg)) e.Graphics.FillRectangle(b, e.Bounds);
        var r = e.Bounds; r.Inflate(-UI.Px(10), 0);
        UI.Text_(e.Graphics, x.Title, UI.F, UI.Ink, new Rectangle(r.X, r.Y + UI.Px(3), r.Width, UI.Px(20)));
        UI.Text_(e.Graphics, x.Course + (string.IsNullOrEmpty(x.Text) ? "" : " · " + x.Text.Replace('\n', ' ')), UI.FS, UI.Faint, new Rectangle(r.X, r.Y + UI.Px(22), r.Width, UI.Px(18)));
    }
    void PickSuggest()
    {
        if (suggest.SelectedItem is not NoDue x || parsed == null) return;
        var at = cmd.Text.IndexOf('@');
        var c = Command.Parse(at >= 0 ? cmd.Text[..at] : cmd.Text);
        var ev = Classroom.Adopt(x, c.Date, c.Title, c.Folder);
        if (c.Body.Length > 0) { ev.Body = c.Body; Store.Updated(ev); }
        cmd.Clear(); suggest.Visible = false;
        Cal.Show(D.Parse(ev.Date));
        FileBox.Tidy();
        Act.AddToast(ev, true);
    }

    void OnCmdKey(object s, KeyEventArgs e)
    {
        if (suggest.Visible && e.KeyCode is Keys.Down or Keys.Up)
        {
            if (!suggest.Visible) return;
            suggest.SelectedIndex = Math.Clamp(suggest.SelectedIndex + (e.KeyCode == Keys.Down ? 1 : -1), 0, suggest.Items.Count - 1);
            e.Handled = e.SuppressKeyPress = true;
            return;
        }
        if (e.KeyCode == Keys.Down && !suggest.Visible) { List.Focus(); e.Handled = e.SuppressKeyPress = true; return; }
        if (e.KeyCode == Keys.Escape) { cmd.Clear(); suggest.Visible = false; e.Handled = e.SuppressKeyPress = true; return; }
        if (e.KeyCode != Keys.Enter) return;
        e.Handled = e.SuppressKeyPress = true;
        if (parsed == null) return;
        if (parsed.AssignQuery != null) { PickSuggest(); return; }
        if (parsed.Title.Length == 0) { UI.Toast("무엇을 할지도 적어 주세요"); return; }
        var (ev, made) = Act.Add(parsed);
        cmd.Clear();
        UI.Main.ScreenFor(ev).Cal.Show(D.Parse(ev.Date));
        Act.AddToast(ev, made);
    }

    public static void ShowHelp() => UI.Ask("한 줄로 적기", string.Join("\n",
        "평소 말투로 적으면 돼요. 날짜는 어디에 있어도 알아들어요.",
        "",
        "금요일까지 물리 보고서",
        "12/29 정보 과제 제출",
        "다음 주 화요일 영어 단어시험",
        "3일 뒤 발표",
        "",
        "과목은 제목을 보고 짐작해요. 직접 정하려면 #물리",
        "과제가 아니라 일정이면 끝에 !",
        "메모는 > 뒤에     금 영단어 > 하루 30개",
        "반복은 ~매일 ~매주 ~매주월수 ~매월, 끝나는 날은 ~1/30",
        "클래스룸의 기한 없는 과제는 @     12/29 @적분",
        "",
        "Ctrl+N 적기 · Ctrl+F 검색 · Ctrl+1 2 3 화면 옮기기"), ("닫기", 0, true));
}

// ─────────────────────────────── 목록 ───────────────────────────────

public sealed class TaskList : Canvas
{
    public bool ShowDone, Deadlines = true;
    public event Action ToggleDone;
    List<DlItem> all = new();
    readonly List<(Rectangle r, DlItem it)> rows = new();
    Rectangle clear, doneLink;
    string sel, drop;

    public TaskList()
    {
        AllowDrop = true; AccessibleRole = AccessibleRole.List;
        DragOver += (s, e) =>
        {
            var p = PointToClient(new Point(e.X, e.Y));
            var hit = e.Data.GetDataPresent(DataFormats.FileDrop) ? rows.FirstOrDefault(x => x.r.Contains(p)).it : null;
            e.Effect = e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None;
            if (p.Y < S(24)) ScrollTo(ScrollY - S(10)); else if (p.Y > Height - S(24)) ScrollTo(ScrollY + S(10));
            if (drop != hit?.Occ.Key) { drop = hit?.Occ.Key; Invalidate(); }
        };
        DragLeave += (s, e) => { drop = null; Invalidate(); };
        DragDrop += (s, e) =>
        {
            var hit = all.FirstOrDefault(x => x.Occ.Key == drop); drop = null; Invalidate();
            if (e.Data.GetData(DataFormats.FileDrop) is not string[] p) return;
            BeginInvoke(() => { if (hit != null) Act.Attach(hit.Ev, p); else Picker.Open(p); });
        };
    }
    public void SetItems(List<DlItem> items) { all = items; Invalidate(); }

    static string Group(DlItem o)
    {
        if (o.Done) return "끝낸 것";
        if (o.Left < 0) return "지남";
        if (o.Left == 0) return "오늘";
        if (o.Left == 1) return "내일";
        int toSun = 7 - D.Wd(D.Today);       // "이번 주 일요일" 이라고 적은 것이 이번 주에 보이게
        return o.Left <= toSun ? "이번 주" : o.Left <= toSun + 7 ? "다음 주" : "나중에";
    }
    static string When(DlItem o)
    {
        var d = D.Parse(o.Date);
        if (o.Done) return d.Month + "/" + d.Day;
        return Group(o) switch { "지남" => -o.Left + "일 지남", "오늘" or "내일" => "", "이번 주" => D.WdName(d), _ => d.Month + "/" + d.Day + " " + D.WdName(d) };
    }

    protected override void Draw(Graphics g)
    {
        g.Clear(UI.Bg);
        rows.Clear(); clear = doneLink = Rectangle.Empty;
        int y = -ScrollY, w = Width - S(10), rowH = S(40), headH = S(34);
        int doneN = all.Count(x => x.Done);
        string grp = null;
        // 오른쪽 두 칸(언제·과목)의 너비는 이번에 보이는 글에 맞춘다
        var shown = all.Where(x => !x.Done || ShowDone).ToList();
        int whenW = shown.Count == 0 ? 0 : shown.Max(o => UI.Measure(When(o), UI.FS).Width), subW = Math.Min(S(96), shown.Count == 0 ? 0 : shown.Max(o => UI.Measure(Store.LeafOf(o.Ev.Folder), UI.FS).Width));
        if (shown.Count(x => !x.Done) == 0)
        {
            UI.Text_(g, Deadlines ? "남은 과제가 없어요" : "다가오는 일정이 없어요", UI.F, UI.Faint, new Rectangle(S(10), y + S(4), w, S(40)));
            y += S(56);
        }
        void DoneLink()
        {
            if (doneN == 0 || !Deadlines) return;
            y += S(10);
            var t = ShowDone ? "끝낸 것 숨기기" : "끝낸 것 " + doneN + "개";
            doneLink = new Rectangle(S(4), y, UI.Measure(t, UI.FS).Width + S(14), S(28));
            if (doneLink.Contains(Mouse)) UI.Fill(g, UI.Hover, doneLink, S(6));
            UI.Text_(g, t, UI.FS, UI.Faint, new Rectangle(doneLink.X + S(6), doneLink.Y, doneLink.Width, doneLink.Height));
            y += S(32);
        }
        bool linked = false;
        foreach (var o in shown)
        {
            if (o.Done && !linked) { linked = true; DoneLink(); grp = "끝낸 것"; }
            var gname = Group(o);
            if (gname != grp)
            {
                if (grp != null) y += S(8);
                grp = gname;
                UI.Text_(g, gname, UI.FSB, gname == "지남" ? UI.Red : gname == "오늘" ? UI.Blue : UI.Faint, new Rectangle(S(10), y, w, headH));
                if (gname == "지남" && shown.Count(x => x.Left < 0 && !x.Done) > 1)
                {
                    const string t = "모두 지우기";
                    int tw = UI.Measure(t, UI.FS).Width + S(14);
                    clear = new Rectangle(w - tw, y + S(4), tw, S(26));
                    bool hv = clear.Contains(Mouse);
                    if (hv) UI.Fill(g, UI.Hover, clear, S(5));
                    UI.Text_(g, t, UI.FS, hv ? UI.Red : UI.Faint, clear, TextFormatFlags.HorizontalCenter);
                }
                y += headH;
            }
            var r = new Rectangle(0, y, w, rowH);
            if (r.Bottom > 0 && r.Top < Height) DrawRow(g, o, r, whenW, subW);
            rows.Add((r, o));
            y += rowH;
        }
        if (!linked) DoneLink();
        ContentHeight = y + ScrollY + S(24);
    }

    Rectangle CircleOf(Rectangle r) => new(r.X + S(10), r.Y + (r.Height - S(18)) / 2, S(18), S(18));
    void DrawRow(Graphics g, DlItem o, Rectangle r, int whenW, int subW)
    {
        bool isDrop = drop == o.Occ.Key, hover = r.Contains(Mouse) || (Focused && sel == o.Occ.Key);
        if (isDrop) UI.Fill(g, UI.BlueSoft, r, S(8)); else if (hover) UI.Fill(g, UI.Hover, r, S(8));
        int x = r.X + S(10);
        if (Deadlines) { var c = CircleOf(r); var z = c; z.Inflate(S(8), S(8)); UI.Circle(g, c, o.Done, z.Contains(Mouse)); x = c.Right + S(12); }
        int right = r.Right - S(10);
        if (isDrop) { UI.Text_(g, "여기에 붙이기", UI.FSB, UI.Blue, new Rectangle(right - S(110), r.Y, S(110), r.Height), TextFormatFlags.Right); right -= S(120); }
        else
        {
            if (subW > 0) { UI.Text_(g, Store.LeafOf(o.Ev.Folder), UI.FS, UI.Faint, new Rectangle(right - subW, r.Y, subW, r.Height)); right -= subW + S(12); }
            if (whenW > 0 && When(o).Length > 0) { UI.Text_(g, When(o), UI.FS, !o.Done && o.Left < 0 ? UI.Red : o.Done ? UI.Faint : UI.Sub, new Rectangle(right - whenW, r.Y, whenW, r.Height), TextFormatFlags.Right); right -= whenW + S(14); }
        }
        string extra = "";
        var (td, tt) = Tasks(o.Ev.Body);
        if (o.Occ.IsRepeat) extra += o.Ev.Repeat.Freq switch { "daily" => "매일", "monthly" => "매월", "yearly" => "매년", _ => "매주" };
        if (tt > 0) extra += (extra.Length > 0 ? "  " : "") + td + "/" + tt;
        int ew = extra.Length > 0 ? UI.Measure(extra, UI.FS).Width + S(10) : 0;
        var title = Act.Name(o.Ev);
        int tw = Math.Min(UI.Measure(title, UI.F).Width, Math.Max(S(40), right - x - ew));
        UI.Text_(g, title, UI.F, o.Done ? UI.Faint : UI.Ink, new Rectangle(x, r.Y, tw, r.Height));
        if (ew > 0) UI.Text_(g, extra, UI.FS, UI.Faint, new Rectangle(x + tw + S(10), r.Y + S(1), ew, r.Height));
    }

    // 메모 속 "- [ ]" 할 일의 끝낸 수 / 전체
    public static (int done, int total) Tasks(string body)
    {
        int d = 0, t = 0;
        if (string.IsNullOrEmpty(body) || !body.Contains('[')) return (0, 0);
        bool fence = false;
        foreach (var raw in body.Split('\n'))
        {
            var l = raw.TrimStart();
            if (l.StartsWith("```")) { fence = !fence; continue; }
            if (fence) continue;
            if (l.StartsWith("- [ ]") || l.StartsWith("* [ ]")) t++;
            else if (l.StartsWith("- [x]") || l.StartsWith("- [X]") || l.StartsWith("* [x]")) { t++; d++; }
        }
        return (d, t);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        Cursor = rows.Any(x => x.r.Contains(e.Location)) || clear.Contains(e.Location) || doneLink.Contains(e.Location) ? Cursors.Hand : Cursors.Default;
    }
    protected override void OnMouseUp(MouseEventArgs e)
    {
        bool drag = Dragged; base.OnMouseUp(e);
        if (drag) return;
        if (e.Button == MouseButtons.Left && clear.Contains(e.Location)) { Act.DeleteOverdue(all.Where(x => !x.Done && x.Left < 0).ToList()); return; }
        if (e.Button == MouseButtons.Left && doneLink.Contains(e.Location)) { ToggleDone?.Invoke(); return; }
        foreach (var (r, it) in rows)
        {
            if (!r.Contains(e.Location)) continue;
            sel = it.Occ.Key;
            if (e.Button == MouseButtons.Right) { Act.Menu(this, e.Location, it.Ev, it.Date); return; }
            if (e.Button != MouseButtons.Left) return;
            var c = CircleOf(r); c.Inflate(S(10), S(12));
            if (Deadlines && c.Contains(e.Location)) Act.Done(it.Ev, it.Date, !it.Done); else UI.Main.OpenDeadline(it.Ev, it.Date);
            return;
        }
    }
    protected override bool IsInputKey(Keys k) => k is Keys.Up or Keys.Down or Keys.Enter || base.IsInputKey(k);
    protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
    protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }
    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (rows.Count == 0) return;
        int i = rows.FindIndex(x => x.it.Occ.Key == sel);
        if (e.KeyCode is Keys.Down or Keys.Up)
        {
            i = i < 0 ? 0 : Math.Clamp(i + (e.KeyCode == Keys.Down ? 1 : -1), 0, rows.Count - 1);
            sel = rows[i].it.Occ.Key;
            var r = rows[i].r;
            if (r.Top < 0) ScrollTo(ScrollY + r.Top - S(40)); else if (r.Bottom > Height) ScrollTo(ScrollY + r.Bottom - Height + S(20));
            Invalidate(); e.Handled = true; return;
        }
        if (i < 0) return;
        var it = rows[i].it;
        if (e.KeyCode == Keys.Enter) { UI.Main.OpenDeadline(it.Ev, it.Date); e.Handled = true; }
        else if (e.KeyCode == Keys.Space && Deadlines) { Act.Done(it.Ev, it.Date, !it.Done); e.Handled = true; }
        else if (e.KeyCode == Keys.Delete) { Act.Delete(it.Ev, it.Date); e.Handled = true; }
        else if (e.KeyCode == Keys.Apps) { Act.Menu(this, new Point(S(60), rows[i].r.Bottom), it.Ev, it.Date); e.Handled = true; }
    }
}

// ─────────────────────────────── 달력 ───────────────────────────────

public sealed class CalendarView : Canvas
{
    public bool Month, Deadlines = true;
    public DateOnly Day0 { get; set; } = D.Today;
    readonly List<(Rectangle r, Occ o)> chips = new();
    readonly List<(Rectangle r, DateOnly d)> cells = new(), mores = new();
    Occ? dragging; Point dragFrom; bool dragMoved;
    DateOnly? dropDay; string dropChip;

    public CalendarView()
    {
        AllowDrop = true;
        DragOver += (s, e) =>
        {
            var p = PointToClient(new Point(e.X, e.Y));
            var hit = chips.FirstOrDefault(x => x.r.Contains(p));
            bool ok = e.Data.GetDataPresent(DataFormats.FileDrop) && !hit.r.IsEmpty;
            e.Effect = ok ? DragDropEffects.Copy : DragDropEffects.None;
            var k = ok ? hit.o.Key : null;
            if (k != dropChip) { dropChip = k; Invalidate(); }
        };
        DragLeave += (s, e) => { dropChip = null; Invalidate(); };
        DragDrop += (s, e) =>
        {
            var hit = chips.FirstOrDefault(x => x.o.Key == dropChip); dropChip = null; Invalidate();
            if (!hit.r.IsEmpty && e.Data.GetData(DataFormats.FileDrop) is string[] p) BeginInvoke(() => Act.Attach(hit.o.Ev, p));
        };
    }

    // 그 날이 지금 판에 안 보일 때만 옮긴다
    public void Show(DateOnly d)
    {
        var s = GridStart;
        if (d < s || d > s.AddDays(Rows * 7 - 1) || (Month && d.Month != Day0.Month)) Day0 = d;
        Invalidate();
    }
    public static DateOnly WeekStart(DateOnly d) => d.AddDays(-(int)d.DayOfWeek);
    public DateOnly GridStart => Month ? WeekStart(new DateOnly(Day0.Year, Day0.Month, 1)) : WeekStart(Day0);
    int Rows => !Month ? 2 : (new DateOnly(Day0.Year, Day0.Month, DateTime.DaysInMonth(Day0.Year, Day0.Month)).DayNumber - GridStart.DayNumber) / 7 + 1;

    protected override void Draw(Graphics g)
    {
        g.Clear(UI.Bg);
        chips.Clear(); cells.Clear(); mores.Clear();
        int headH = S(26), w = Width, rowsN = Rows;
        var start = GridStart; var end = start.AddDays(rowsN * 7 - 1); var today = D.Today;
        var byDay = Recur.Expand(Store.Events.Where(x => Store.IsDeadline(x) == Deadlines), D.Iso(start), D.Iso(end)).GroupBy(o => o.Date).ToDictionary(x => x.Key, x => x.ToList());
        int X(int c) => c * w / 7;
        for (int c = 0; c < 7; c++) UI.Text_(g, D.WdKo[c], UI.FS, c == 0 ? UI.Red : UI.Faint, new Rectangle(X(c) + S(8), 0, S(40), headH));
        int rowH = Math.Min((Height - headH - 1) / rowsN, Month ? S(150) : S(230));
        using var line = new Pen(UI.Line);
        int gap = S(1), lh = UI.LineH(UI.FS);
        for (int r = 0; r < rowsN; r++)
        {
            g.DrawLine(line, 0, headH + r * rowH, w, headH + r * rowH);
            for (int c = 0; c < 7; c++)
            {
                var day = start.AddDays(r * 7 + c);
                var rect = new Rectangle(X(c), headH + r * rowH, X(c + 1) - X(c), rowH);
                cells.Add((rect, day));
                bool outside = Month && day.Month != Day0.Month;
                if (dropDay == day) UI.Fill(g, UI.BlueSoft, new Rectangle(rect.X + S(1), rect.Y + S(2), rect.Width - S(2), rect.Height - S(4)), S(8));
                var label = day.Day == 1 ? day.Month + "/1" : day.Day.ToString();
                var num = new Rectangle(rect.X + S(4), rect.Y + S(6), Math.Max(S(24), UI.Measure(label, UI.FS).Width + S(8)), S(24));
                if (day == today) { UI.Fill(g, UI.Blue, num, S(12)); UI.Text_(g, label, UI.FSB, Color.White, num, TextFormatFlags.HorizontalCenter); }
                else UI.Text_(g, label, UI.FS, outside || day < today ? UI.Faint : c == 0 ? UI.Red : UI.Ink, new Rectangle(rect.X + S(8), num.Y, num.Width, num.Height));

                if (!byDay.TryGetValue(D.Iso(day), out var list)) continue;
                int y = rect.Y + S(34), bottom = rect.Bottom - S(4), iw = rect.Width - S(6), chipH = lh + S(4);
                // 자리가 넉넉하면 긴 제목은 접어서 끝까지 보여 준다
                var need = list.Select(o => Math.Min(Month ? 1 : 3, Math.Max(1, (UI.WrapHeight(Label_(o), UI.FS, iw - S(8)) + lh / 2) / lh))).ToList();
                while (need.Sum(n => n * lh + S(4) + gap) > bottom - y && need.Any(n => n > 1)) need[need.LastIndexOf(need.Max())]--;
                int room = (bottom - y + gap) / (chipH + gap), show = list.Count > room && need.All(n => n == 1) ? Math.Max(0, room - 1) : list.Count;
                for (int i = 0; i < show; i++)
                {
                    var cr = new Rectangle(rect.X + S(3), y, iw, need[i] * lh + S(4));
                    DrawChip(g, list[i], cr, need[i] > 1, outside);
                    chips.Add((cr, list[i]));
                    y += cr.Height + gap;
                }
                if (show < list.Count)
                {
                    var mr = new Rectangle(rect.X + S(3), y, iw, chipH);
                    if (mr.Contains(Mouse)) UI.Fill(g, UI.Hover, mr, S(5));
                    UI.Text_(g, "+" + (list.Count - show), UI.FS, UI.Faint, new Rectangle(mr.X + S(5), mr.Y, mr.Width, mr.Height));
                    mores.Add((mr, day));
                }
            }
        }
        ContentHeight = Height;
    }
    static string Label_(Occ o) => Act.Name(o.Ev);
    void DrawChip(Graphics g, Occ o, Rectangle r, bool wrap, bool outside)
    {
        bool dl = Store.IsDeadline(o.Ev), done = dl && Store.IsDone(o.Ev, o.Date);
        if (dropChip == o.Key) UI.Fill(g, UI.BlueSoft, r, S(5));
        else if (r.Contains(Mouse) && dragging == null) UI.Fill(g, UI.Hover, r, S(5));
        var c = done ? UI.Faint : dl && D.DaysLeft(o.Date) < 0 ? UI.Red : outside ? UI.Faint : UI.Ink;
        var tr = new Rectangle(r.X + S(5), r.Y + (wrap ? S(2) : 0), r.Width - S(8), r.Height - (wrap ? S(2) : 0));
        var f = done ? strike ??= new Font(UI.FS, FontStyle.Strikeout) : UI.FS;
        if (wrap) UI.Wrap_(g, Label_(o), f, c, tr); else UI.Text_(g, Label_(o), f, c, tr);
    }
    static Font strike;

    protected override void OnMouseWheel(MouseEventArgs e) { }
    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button != MouseButtons.Left) return;
        foreach (var (r, o) in chips) if (r.Contains(e.Location)) { dragging = o; dragFrom = e.Location; dragMoved = false; Capture = true; return; }
        foreach (var (r, d) in mores) if (r.Contains(e.Location)) { DayMenu(d, e.Location); return; }
    }
    protected override void OnMouseMove(MouseEventArgs e)
    {
        if (dragging != null && e.Button == MouseButtons.Left)
        {
            if (!dragMoved && Math.Abs(e.X - dragFrom.X) + Math.Abs(e.Y - dragFrom.Y) > S(6)) { dragMoved = true; Cursor = Cursors.SizeAll; }
            if (dragMoved) { var c = cells.FirstOrDefault(x => x.r.Contains(e.Location)); dropDay = c.r.IsEmpty ? null : c.d; }
        }
        else Cursor = chips.Any(x => x.r.Contains(e.Location)) || mores.Any(x => x.r.Contains(e.Location)) ? Cursors.Hand : Cursors.Default;
        base.OnMouseMove(e);
    }
    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if (e.Button == MouseButtons.Right) { foreach (var (r, x) in chips) if (r.Contains(e.Location)) { Act.Menu(this, e.Location, x.Ev, x.Date); return; } return; }
        if (dragging is not Occ o) return;
        dragging = null; Capture = false; Cursor = Cursors.Default;
        var target = dropDay; dropDay = null;
        if (!dragMoved) { UI.Main.OpenDeadline(o.Ev, o.Date); return; }
        if (target == null || D.Iso(target.Value) == o.Date) { Invalidate(); return; }
        Act.MoveTo(o.Ev, o.Date, D.Iso(target.Value));
    }
    protected override void OnMouseDoubleClick(MouseEventArgs e)
    {
        base.OnMouseDoubleClick(e);
        if (chips.Any(x => x.r.Contains(e.Location))) return;
        var c = cells.FirstOrDefault(x => x.r.Contains(e.Location));
        if (!c.r.IsEmpty) NewAt(c.d);
    }
    void NewAt(DateOnly d) => UI.Main.OpenDeadline(Store.Create(new Ev { Date = D.Iso(d), Kind = Deadlines ? "deadline" : "event" }), D.Iso(d), true);
    void DayMenu(DateOnly d, Point at)
    {
        var l = Recur.Expand(Store.Events.Where(x => Store.IsDeadline(x) == Deadlines), D.Iso(d), D.Iso(d)).Select(o => (Act.Name(o.Ev), (Action)(() => UI.Main.OpenDeadline(o.Ev, o.Date)))).ToList();
        l.Add(("-", null)); l.Add(("이 날에 새로 적기", () => NewAt(d)));
        UI.Menu(this, at, l.ToArray());
    }
}
