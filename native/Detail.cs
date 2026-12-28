// 과제·일정 하나 · 예전 필기 하나
using System.Drawing.Imaging;
using System.Text.RegularExpressions;

namespace Seorap;

public sealed class DetailScreen : Page
{
    Ev ev; string occ; bool isNew, loading;
    static bool moreOpen;
    readonly GrowBox title = new() { OneParagraph = true, MaxLines = 5, Font = UI.FTitle, Hint = "제목", AccessibleName = "제목" };
    readonly GrowBox body = new() { MinLines = 3, MaxLines = 5000, Hint = "메모", AccessibleName = "메모" };
    readonly Tick done = new("끝냄");
    readonly Tap dateBtn, subjBtn, moreBtn;
    readonly Word left = new("", UI.FS, UI.Sub);
    readonly Rows files = new() { Empty = "여기에 끌어다 놓아도 돼요" }, links = new();
    readonly Stack more = new() { Visible = false };
    readonly Bar linkHead;

    // ── 더 보기 ──
    readonly Tap repeatBtn, untilBtn, remindBtn, kindBtn;
    readonly Tap[] wd = new Tap[7];
    readonly Stack source = new();
    readonly Reader srcText = new();

    public static Word Cap(string t) => new(t, UI.FSB, UI.Faint, 10);
    static Word Side(string t) => new(t, UI.F, UI.Faint, 10) { AutoSize = false, Size = new Size(UI.Px(64), UI.Px(32)) };

    public DetailScreen()
    {
        MaxW = 740; AllowDrop = true;
        Col.Add(new Bar().Add(new Tap("← 뒤로", () => UI.Main.Back()) { Quiet = true, LeftAlign = true }));
        Col.Add(Stack.Space(title, 8, 8, 10));

        dateBtn = new Tap("", PickDate);
        subjBtn = new Tap("", SubjectMenu);
        done.CheckedChanged += (s, e) => { if (loading || ev == null) return; Act.Done(ev, occ, done.Checked); };
        Col.Add(Stack.Space(new Bar { Gap = 6 }.Add(done, dateBtn, left, subjBtn), 0, 0, 8));

        Col.Add(Stack.Space(new Bar().Add(Cap("파일")).Right_(new Tap("붙이기", PickFiles), new Tap("폴더 열기", () => { if (ev != null) FileBox.Open(ev); })), 22));
        Col.Add(files);
        Col.Add(Stack.Space(body, 24, 0, 10));
        linkHead = new Bar().Add(Cap("링크"));
        Col.Add(Stack.Space(linkHead, 18), links);

        moreBtn = new Tap("더 보기", () => { moreOpen = !moreOpen; PaintMore(); }) { Quiet = true, LeftAlign = true };
        Col.Add(Stack.Space(new Bar().Add(moreBtn), 22), more);

        repeatBtn = new Tap("", RepeatMenu);
        for (int i = 0; i < 7; i++)
        {
            int w = i + 1;
            wd[i] = new Tap("월화수목금토일"[i].ToString(), () =>
            {
                var l = ev.Repeat.Weekdays ?? new();
                if (!l.Remove(w)) l.Add(w);
                ev.Repeat.Weekdays = l; Save(); Paint_();
            }) { Small = true };
        }
        untilBtn = new Tap("", () => UI.Menu(untilBtn, new Point(0, untilBtn.Height),
            ("날짜 고르기", () => { var d = UI.PickDate(untilBtn, ev.Repeat?.Until ?? ev.Date); if (d != null && ev.Repeat != null) { ev.Repeat.Until = d; Save(); Paint_(); } }),
            ("끝나는 날 없음", () => { if (ev.Repeat != null) { ev.Repeat.Until = null; Save(); Paint_(); } })));
        remindBtn = new Tap("", RemindMenu);
        kindBtn = new Tap("", () => UI.Menu(kindBtn, new Point(0, kindBtn.Height), Store.IsDeadline(ev) ? 0 : 1,
            ("과제", () => { ev.Kind = "deadline"; Save(); Paint_(); }), ("일정", () => { ev.Kind = "event"; Save(); Paint_(); })));
        more.Add(
            Stack.Space(source, 0, 12),
            new Bar().Add(Side("반복"), repeatBtn).Add(wd).Add(untilBtn),
            new Bar().Add(Side("알림"), remindBtn),
            new Bar().Add(Side("종류"), kindBtn),
            new Bar().Add(Side("링크"), new Tap("주소 붙이기", AddLink)),
            Stack.Space(new Bar().Add(new Tap("삭제", () => { if (ev != null && Act.Delete(ev, occ)) UI.Main.Back(); }) { Danger = true, LeftAlign = true }), 14));

        title.TextChanged += (s, e) => { if (loading) return; ev.Title = Regex.Replace(title.Text, @"[\r\n]+", " "); Save(); };
        title.KeyDown += (s, e) => { if (e.KeyCode is Keys.Enter or Keys.Down && title.LineCount == 1) { body.Focus(); e.SuppressKeyPress = true; } };
        // 제목을 고치는 동안에는 폴더 이름을 그대로 두고, 다 고치면 한 번에 바꾼다
        title.GotFocus += (s, e) => FileBox.Editing = ev;
        title.LostFocus += (s, e) => { FileBox.Editing = null; if (ev != null) FileBox.Tidy(); };
        body.TextChanged += (s, e) => { if (loading) return; ev.Body = body.Text.Replace("\r\n", "\n"); Save(); };
        body.KeyDown += OnBodyKey;
        body.Pasting = PasteImage;
        void Follow() { if (!body.IsHandleCreated || loading) return; var (y, h) = body.Caret(); Reveal(body, y, h); }
        body.Grew += () => { PerformLayout(); if (body.Focused) Follow(); };
        title.Grew += PerformLayout;
        body.KeyUp += (s, e) => Follow();

        DragEnter += (s, e) => e.Effect = !Rows.DraggingOut && e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None;
        DragDrop += (s, e) => { if (e.Data.GetData(DataFormats.FileDrop) is string[] p) BeginInvoke(() => { if (ev != null) Act.Attach(ev, p); }); };
    }

    public Ev Current => ev;
    public void Open(Ev e, string date, bool fresh)
    {
        ev = e; occ = date ?? e.Date; isNew = fresh;
        Paint_(true);
        Top_();
        BeginInvoke(() => { if (ev == null) return; if (fresh) title.Focus(); else ActiveControl_(); });
    }
    void ActiveControl_() => files.Focus();        // 열자마자 글자 칸에 커서가 들어가 있지 않게

    // 밖에서 바뀐 것(탐색기, 클로드, 카톡)을 보여 준다. 지금 쓰고 있는 글자 칸은 건드리지 않는다.
    public void Refresh_()
    {
        if (ev == null) return;
        if (!Store.Events.Contains(ev)) { ev = null; UI.Main.Back(); return; }
        Paint_();
    }
    void Save() { if (ev != null && Store.Events.Contains(ev)) Store.Updated(ev); }

    static string LeftText(int n) => n == 0 ? "오늘" : n == 1 ? "내일" : n > 0 ? n + "일 남음" : -n + "일 지남";
    void Paint_(bool force = false)
    {
        loading = true;
        bool rep = Recur.IsRepeating(ev), dl = Store.IsDeadline(ev);
        if (force || (!title.Focused && title.Text != ev.Title)) title.Text = ev.Title;
        var b = ev.Body.Replace("\r\n", "\n").Replace("\n", "\r\n");
        if (force || (!body.Focused && body.Text != b)) body.Text = b;
        if (!rep) occ = ev.Date;
        var d = D.Parse(occ);
        dateBtn.Text = (d.Year == D.Today.Year ? "" : d.Year + "년 ") + d.Month + "월 " + d.Day + "일 " + D.WdName(d) + "요일";
        int n = D.DaysLeft(occ);
        done.Visible = dl; done.Checked = Store.IsDone(ev, occ);
        left.Text = done.Checked ? "" : LeftText(n);
        left.ForeColor = dl && n < 0 ? UI.Red : dl && n <= 1 ? UI.Blue : UI.Sub;
        subjBtn.Text = ev.Folder.Length > 0 ? ev.Folder.Replace("/", " / ") : "과목";
        subjBtn.Quiet = ev.Folder.Length == 0;

        files.Set(FileBox.Shown(ev).OrderBy(a => FileBox.SubOf(ev, a), StringComparer.Ordinal).ThenBy(a => a.Name, StringComparer.Ordinal).Select(a => new Rows.Item
        {
            Text = a.Name, Sub = a.Missing ? "파일이 없어요" : FileBox.SubOf(ev, a), Bad = a.Missing, Path = Store.AttPath(a), RemoveText = "떼기",
            Open = () => Disk.Open(a), Remove = () => Detach(a),
            Menu = (c, p) => UI.Menu(c, p, ("열기", () => Disk.Open(a)), ("탐색기에서 보기", () => Disk.Reveal(a)), ("떼기", () => Detach(a))),
        }));
        var ll = Store.LinksOf(ev.Id);
        linkHead.Visible = links.Visible = ll.Count > 0;
        links.Set(ll.Select(l => new Rows.Item
        {
            Text = Store.LinkLabel(l), Sub = Regex.Replace(l.Url, @"^https?://(www\.)?", "").Truncate(60), Open = () => Disk.OpenUrl(l.Url),
            Remove = () => { Store.Db.Links.Remove(l); Store.Touch(); UI.Toast("링크를 뺐어요", "되돌리기", () => { Store.Db.Links.Add(l); Store.Touch(); }); },
        }));
        loading = false;
        PaintMore();
    }

    // ── 더 보기 ──
    void PaintMore()
    {
        bool rep = Recur.IsRepeating(ev), src = ev.Source is "classroom" or "kakao" && (ev.SourceText != null || ev.SourceLink != null || ev.SourceFiles?.Count > 0);
        // 접혀 있을 때도 안에 무엇이 들었는지 알게
        var inside = new List<string>();
        if (src) inside.Add(ev.Source == "kakao" ? "카톡 원문" : "클래스룸 안내문");
        if (rep) inside.Add(HomeScreen.RepeatName(ev.Repeat.Freq, ev.Repeat.Freq == "weekly" ? ev.Repeat.Weekdays : null, ev.Repeat.Until));
        moreBtn.Text = moreOpen ? "접기" : "더 보기" + (inside.Count > 0 ? "   " + string.Join(" · ", inside) : "");
        more.Visible = moreOpen;
        repeatBtn.Text = !rep ? "안 함" : ev.Repeat.Freq switch { "daily" => "매일", "weekly" => "매주", "monthly" => "매월", _ => "매년" };
        for (int i = 0; i < 7; i++) { wd[i].Visible = rep && ev.Repeat.Freq == "weekly"; wd[i].On = rep && ev.Repeat.Weekdays?.Contains(i + 1) == true; wd[i].Primary = wd[i].On; }
        untilBtn.Visible = rep;
        untilBtn.Text = ev.Repeat?.Until != null ? D.Short(ev.Repeat.Until) + "까지" : "끝나는 날 없음";
        remindBtn.Text = ev.ReminderAt != null ? D.Short(ev.ReminderAt[..10]) + " " + ev.ReminderAt[11..] : RemindName(ev.Reminder);
        kindBtn.Text = Store.IsDeadline(ev) ? "과제" : "일정";
        PaintSource(src);
        foreach (Control c in more.Controls) c.PerformLayout();
        PerformLayout();
    }
    static readonly (int v, string name)[] Reminds = { (0, "그날 아침 9시"), (1440, "하루 전 아침 9시"), (2880, "이틀 전 아침 9시"), (10080, "일주일 전 아침 9시") };
    public static string RemindName(int? v) => Reminds.FirstOrDefault(x => x.v == v).name ?? "안 함";
    public static (string, Action)[] RemindItems(Action<int?> set) => Reminds.Select(x => (x.name, (Action)(() => set(x.v)))).Prepend(("안 함", () => set(null))).ToArray();
    void RemindMenu() => UI.Menu(remindBtn, new Point(0, remindBtn.Height), RemindItems(v => { ev.Reminder = v; ev.ReminderAt = null; Save(); Paint_(); }).Append(("시각 정하기", () =>
    {
        var s = UI.Prompt("언제 알릴까요?", "12/28 21:00", ev.ReminderAt != null ? D.Parse(ev.ReminderAt[..10]).ToString("M/d") + " " + ev.ReminderAt[11..] : D.Parse(D.Add(ev.Date, -1)).ToString("M/d") + " 21:00");
        if (string.IsNullOrWhiteSpace(s)) return;
        var d = KoDate.Resolve(s, D.Today); var m = Regex.Match(s, @"(\d{1,2})\s*(?::|시)\s*(\d{2})?");
        if (d == null || !m.Success || int.Parse(m.Groups[1].Value) > 23) { UI.Toast("12/28 21:00 처럼 적어 주세요"); return; }
        int h = int.Parse(m.Groups[1].Value); if (Regex.IsMatch(s, "오후|저녁|밤") && h < 12) h += 12;
        ev.ReminderAt = D.Iso(d.Value) + " " + h.ToString("00") + ":" + (m.Groups[2].Success ? m.Groups[2].Value : "00"); ev.Reminder = null; Save(); Paint_();
    })).ToArray());
    void RepeatMenu()
    {
        void Set(string f) { ev.Repeat = f == null ? null : new Repeat { Freq = f, Weekdays = f == "weekly" ? new List<int> { D.Wd(D.Parse(ev.Date)) } : new(), Until = ev.Repeat?.Until }; Save(); Paint_(); }
        UI.Menu(repeatBtn, new Point(0, repeatBtn.Height), ("안 함", () => Set(null)), ("매일", () => Set("daily")), ("매주", () => Set("weekly")), ("매월", () => Set("monthly")), ("매년", () => Set("yearly")));
    }

    static readonly Dictionary<string, string> StateKo = new() { ["TURNED_IN"] = "제출함", ["RETURNED"] = "돌려받음", ["CREATED"] = "아직 안 냄", ["NEW"] = "아직 안 냄", ["RECLAIMED_BY_STUDENT"] = "제출 취소함" };
    string srcSig;
    void PaintSource(bool on)
    {
        source.Visible = on;
        if (!on || !moreOpen) return;
        var sig = ev.Id + ev.UpdatedAt;
        if (sig == srcSig) return;
        srcSig = sig;
        source.SuspendLayout();
        foreach (var c in source.Controls.Cast<Control>().ToList()) { source.Controls.Remove(c); if (c != srcText) c.Dispose(); }
        bool kakao = ev.Source == "kakao", notice = ev.SourceKind == "notice";
        var st = !kakao && !notice && ev.SourceState != null && StateKo.TryGetValue(ev.SourceState, out var k) ? k + (ev.SourceLate ? " (늦음)" : "") : null;
        var head = new Bar().Add(Cap(kakao ? "카톡" : notice ? "클래스룸 공지" : "클래스룸"));
        var sub = string.Join(" · ", new[] { ev.SourceCourse, st }.Where(s => !string.IsNullOrEmpty(s)));
        if (sub.Length > 0) head.Add(new Word(sub, UI.FS, UI.Sub, 8));
        if (!string.IsNullOrEmpty(ev.SourceLink)) { var link = ev.SourceLink; head.Right_(new Tap("클래스룸에서 열기", () => Disk.OpenUrl(link))); }
        source.Add(head);
        if (!string.IsNullOrEmpty(ev.SourcePhrase)) source.Add(Stack.Space(new Para(ev.SourcePhrase + (notice && !kakao ? " — AI 가 공지에서 읽은 날짜라 맞는지 봐 주세요." : ""), UI.FS, UI.Sub), 2, 4, 10));
        if (!string.IsNullOrWhiteSpace(ev.SourceText)) { srcText.Text = ev.SourceText.Replace("\r\n", "\n").Trim(); source.Add(Stack.Space(srcText, 4, 4, 10)); }
        void Files(string cap, List<SrcFile> l)
        {
            if (l == null || l.Count == 0) return;
            var r = new Rows();
            source.Add(new Bar().Add(Cap(cap)), r);
            r.Set(l.Select(f => new Rows.Item { Text = f.Title.Length > 0 ? f.Title : f.Url, Open = () => Disk.OpenUrl(f.Url) }));
        }
        Files("선생님이 붙인 자료", ev.SourceFiles);
        Files("내가 낸 파일", ev.SourceMine);
        source.ResumeLayout();
    }

    // ── 하는 일 ──
    void PickDate()
    {
        var d = UI.PickDate(dateBtn, occ);
        if (d == null || d == occ || ev == null) return;
        if (Recur.IsRepeating(ev)) { Act.MoveTo(ev, occ, d); UI.Main.Back(); return; }
        ev.Date = occ = d; Save(); Paint_();
    }
    void SubjectMenu()
    {
        void Set(string f) { ev.Folder = Store.CleanFolder(f); if (ev.Folder.Length > 0) Store.AddFolder(ev.Folder); Save(); FileBox.Tidy(); Paint_(); }
        var all = Store.AllFolders().Where(f => !Subjects.Hidden(f)).ToList();
        var items = all.Select(f => (f.Replace("/", " / "), (Action)(() => Set(f)))).ToList();
        items.Add(("-", null));
        if (ev.Folder.Length > 0) items.Add(("과목 없음", () => Set("")));
        items.Add(("새 과목", () => { var n = UI.Prompt("새 과목", "이름", ""); if (!string.IsNullOrWhiteSpace(n)) Set(n); }));
        UI.Menu(subjBtn, new Point(0, subjBtn.Height), all.IndexOf(ev.Folder), items.ToArray());
    }
    void OnBodyKey(object s, KeyEventArgs e)
    {
        // Ctrl+Enter: 그 줄을 할 일(- [ ])로 만들고, 다시 누르면 끝냄
        if (!e.Control || e.KeyCode != Keys.Enter) return;
        e.SuppressKeyPress = true;
        int li = body.GetLineFromCharIndex(body.SelectionStart), at = body.SelectionStart;
        // 접힌 줄이 아니라 진짜 줄 기준으로
        var text = body.Text; int a = text.LastIndexOf('\n', Math.Max(0, at - 1)) + 1, z = text.IndexOf('\r', at); if (at == 0) a = 0; if (z < 0) z = text.Length; if (z < a) z = a;
        var l = text[a..z]; var t = l.TrimStart(); var pad = l[..(l.Length - t.Length)];
        var n = t.StartsWith("- [ ]") ? pad + "- [x]" + t[5..] : t.StartsWith("- [x]") || t.StartsWith("- [X]") ? pad + "- [ ]" + t[5..] : pad + "- [ ] " + (t.StartsWith("- ") ? t[2..] : t);
        body.Select(a, z - a); body.SelectedText = n; body.SelectionStart = Math.Min(body.TextLength, at + n.Length - l.Length);
    }
    bool PasteImage()
    {
        if (ev == null || !Clipboard.ContainsImage() || Clipboard.ContainsText()) return false;
        using var img = Clipboard.GetImage();
        using var ms = new MemoryStream();
        img.Save(ms, ImageFormat.Png);
        var a = Disk.SaveBytes(ev.Id, "붙여넣은 그림 " + DateTime.Now.ToString("MM-dd HHmmss") + ".png", ms.ToArray());
        ev.NoDir = null;
        Store.MoveAtt(a, ev, ev.Folder);
        FileBox.Tidy();
        UI.Toast("그림을 파일로 붙였어요");
        return true;
    }
    void AddLink()
    {
        var clip = Clipboard.ContainsText() ? Clipboard.GetText().Trim() : "";
        var url = UI.Prompt("링크", "https://", clip.StartsWith("http") && !clip.Contains('\n') ? clip : "");
        if (string.IsNullOrWhiteSpace(url)) return;
        var l = Store.CreateLink(url.Trim(), "", ev.Folder, ev.Id);
        _ = Web.FillTitle(l);
    }
    void PickFiles()
    {
        using var d = new OpenFileDialog { Multiselect = true, Title = "붙일 파일 고르기" };
        if (d.ShowDialog(UI.Main) == DialogResult.OK && ev != null) Act.Attach(ev, d.FileNames);
    }
    void Detach(Att a)
    {
        var e = ev; var name = a.Name;
        var back = FileBox.Detach(a);
        if (back == null) return;
        FileBox.Tidy();
        UI.Toast(back.Length > 0 ? "뗐어요 — " + Path.GetFileName(Path.GetDirectoryName(back)) + " 폴더로 돌려놨어요" : "뗐어요 — " + name,
            back.Length > 0 ? "되돌리기" : null, () => { if (Store.Events.Contains(e) && File.Exists(back)) FileBox.Attach(e, new[] { back }); });
    }

    // 떠날 때 — 아무것도 안 적은 새 과제는 조용히 지운다
    public void Leaving()
    {
        if (ev == null) return;
        var e = ev; ev = null;
        FileBox.Editing = null;
        if (e.Title.Trim().Length == 0 && e.Body.Trim().Length == 0 && e.Attachments.Count == 0 && Store.LinksOf(e.Id).Count == 0) { if (Store.Events.Contains(e)) Store.Remove(e); }
        else if (isNew && e.Folder.Length == 0 && Store.IsDeadline(e) && Subjects.Guess(e.Title) is { Length: > 0 } f) { e.Folder = f; Store.Updated(e); }
        FileBox.Tidy();
    }
}

// 예전에 적어 둔 필기 — 검색에서 찾아 열 수 있다
public sealed class NoteScreen : Page
{
    Note note; bool loading;
    readonly GrowBox title = new() { OneParagraph = true, MaxLines = 5, Font = UI.FTitle, Hint = "제목" }, body = new() { MinLines = 12, MaxLines = 5000, Hint = "필기" };
    public NoteScreen()
    {
        MaxW = 740;
        Col.Add(new Bar().Add(new Tap("← 뒤로", () => UI.Main.Back()) { Quiet = true, LeftAlign = true }).Right_(new Tap("삭제", () =>
        {
            var n = note; note = null; Store.Remove(n); UI.Main.Back();
            UI.Toast("필기를 지웠어요", "되돌리기", () => { Store.Db.Notes.Insert(0, n); Store.Touch(); });
        }) { Danger = true }));
        Col.Add(Stack.Space(title, 8, 12, 10), Stack.Space(body, 0, 0, 10));
        title.TextChanged += (s, e) => { if (!loading) { note.Title = title.Text; Store.Updated(note); } };
        body.TextChanged += (s, e) => { if (!loading) { note.Body = body.Text.Replace("\r\n", "\n"); Store.Updated(note); } };
        title.Grew += PerformLayout; body.Grew += PerformLayout;
    }
    public void Open(Note n) { note = n; loading = true; title.Text = n.Title; body.Text = n.Body.Replace("\n", "\r\n"); loading = false; Top_(); }
    public void Leaving() { if (note != null && note.Title.Trim().Length == 0 && note.Body.Trim().Length == 0) Store.Remove(note); note = null; }
}
