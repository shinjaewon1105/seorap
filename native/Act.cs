// 과제에 하는 일들 — 어느 화면에서 하든 같은 방식으로 하고, 할 때마다 되돌리기를 띄운다.
// 그리고 카톡·새 파일에서 찾은 것을 넣기 전까지 담아 두는 곳(Finds).
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace Seorap;

public static class Act
{
    public static string Name(Ev e) => e.Title.Trim().Length > 0 ? e.Title.Trim() : "(제목 없음)";
    static string Short(string s) => s.Length > 26 ? s[..25].TrimEnd() + "…" : s;

    // ── 넣기 ──
    static string Key(string s) => Regex.Replace(s ?? "", @"[\s\p{P}\p{S}]+", "").ToLowerInvariant();
    // 같은 날 같은 이름(띄어쓰기·기호는 무시)이면 같은 것으로 본다
    public static Ev Same(string title, string date) => Store.Events.FirstOrDefault(e => e.Date == date && Key(e.Title) == Key(title) && Key(title).Length > 0);

    public static (Ev ev, bool made) Add(Cmd c, string source = null)
    {
        if (Same(c.Title, c.Date) is { } have) return (have, false);
        var ev = new Ev { Title = c.Title, Date = c.Date, Folder = c.Folder, Body = c.Body, Kind = c.IsEvent ? "event" : "deadline", Source = source };
        if (c.Freq != null) ev.Repeat = new Repeat { Freq = c.Freq, Weekdays = c.Weekdays, Until = c.Until };
        if (c.Folder.Length > 0) Store.AddFolder(c.Folder);
        Store.Create(ev);
        FileBox.Tidy();
        return (ev, true);
    }
    public static void AddToast(Ev ev, bool made)
    {
        if (made) UI.Toast(D.Short(ev.Date) + "에 넣었어요 — " + Short(Name(ev)), "열기", () => UI.Main.OpenDeadline(ev, ev.Date));
        else UI.Toast("이미 있어요 — " + Short(Name(ev)), "열기", () => UI.Main.OpenDeadline(ev, ev.Date));
    }

    // ── 고치기 ──
    public static void Done(Ev ev, string date, bool v)
    {
        var k = Keep.Of(ev);
        Store.SetDone(ev, date, v);
        FileBox.Tidy();
        if (v) UI.Toast("끝냈어요 — " + Short(Name(ev)), "되돌리기", k.Back);
    }
    // 하루 미루기 — 이미 지난 것은 내일로
    public static void Later(Ev ev, string date)
    {
        var to = D.Add(D.DaysLeft(date) < 0 ? D.TodayIso : date, 1);
        MoveTo(ev, date, to);
    }
    public static void MoveTo(Ev ev, string date, string to)
    {
        var k = Keep.Of(ev);
        if (Recur.IsRepeating(ev))
        {
            var c = UI.Ask("반복", "반복하는 것이에요. 어디까지 옮길까요?", ("이것만", 1, true), ("이후 모두", 2, false), ("취소", 0, false));
            if (c == 0) return;
            var made = c == 1 ? Store.DetachOne(ev, date, to) : Store.SplitFrom(ev, date, to);
            if (made != ev) k.Made(made);
        }
        else { ev.Date = to; Store.Updated(ev); }
        FileBox.Tidy();
        UI.Toast(D.Short(to) + "로 옮겼어요 — " + Short(Name(ev)), "되돌리기", k.Back);
    }
    public static bool Delete(Ev ev, string date)
    {
        var k = Keep.Of(ev);
        bool files = ev.Attachments.Count > 0;
        if (Recur.IsRepeating(ev))
        {
            var c = UI.Ask("삭제", "반복하는 것이에요. 어디까지 지울까요?", ("이것만", 1, true), ("전부", 2, false), ("취소", 0, false));
            if (c == 0) return false;
            if (c == 1) { Store.ExcludeOne(ev, date); UI.Toast("이번 것만 지웠어요", "되돌리기", k.Back); return true; }
        }
        Store.Remove(ev);
        FileBox.Tidy();
        UI.Toast("지웠어요 — " + Short(Name(ev)) + (files ? " (파일은 서랍 파일 폴더에 있어요)" : ""), "되돌리기", k.Back);
        return true;
    }
    // 지났는데 안 끝낸 것 전부. 반복은 지난 회차만 뺀다.
    public static void DeleteOverdue(List<DlItem> over)
    {
        if (over.Count == 0) return;
        var k = new Keep();
        foreach (var x in over)
        {
            if (!Store.Events.Contains(x.Ev)) continue;
            k.Before(x.Ev);
            if (x.Occ.IsRepeat) Store.ExcludeOne(x.Ev, x.Date); else Store.Remove(x.Ev);
        }
        FileBox.Tidy();
        UI.Toast("지난 것 " + over.Count + "개를 지웠어요", "되돌리기", k.Back);
    }

    // ── 파일 ──
    public static List<Att> Attach(Ev ev, IEnumerable<string> paths, bool copy = false)
    {
        var had = ev.Attachments.ToHashSet();
        var added = FileBox.Attach(ev, paths, copy);
        if (added.Count == 0) { UI.Toast("이미 붙어 있거나 붙일 수 없는 파일이에요"); return added; }
        var k = new Keep().Attached(added, ev);
        UI.Toast((added.Count == 1 ? Short(added[0].Name) : "파일 " + added.Count + "개") + " 붙였어요 — " + Short(Name(ev)), "되돌리기", k.Back);
        return added;
    }

    // ── 오른쪽 클릭 ──
    public static void Menu(Control at, Point p, Ev ev, string date)
    {
        bool dl = Store.IsDeadline(ev), done = Store.IsDone(ev, date);
        UI.Menu(at, p,
            (dl ? done ? "안 끝냄" : "끝냄" : null, () => Done(ev, date, !done)),
            ("하루 미루기", () => Later(ev, date)),
            ("폴더 열기", () => FileBox.Open(ev)),
            ("삭제", () => Delete(ev, date)));
    }
}

// ─────────────────────────── 찾은 것 ───────────────────────────

public sealed class Found
{
    public string Id { get; set; }
    public string From { get; set; }       // 카톡 | 파일 | 채팅
    public string Title { get; set; }
    public string Date { get; set; }       // 날짜를 못 읽었으면 null — 누르면 고르게 한다
    public bool IsEvent { get; set; }
    public string Folder { get; set; }
    public string Where { get; set; }      // 방 이름
    public string Text { get; set; }       // 어디서 읽었는지 보여 줄 원문
    public string At { get; set; }
    public string File { get; set; }       // 새 파일이면 그 경로
    public string EvId { get; set; }       //         붙일 과제
}

public sealed class FoundFile
{
    public List<Found> Items { get; set; } = new();
    public Dictionary<string, string> Seen { get; set; } = new();     // 이미 본 글·파일의 지문 → 본 날
}

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull, WriteIndented = true)]
[JsonSerializable(typeof(FoundFile))]
internal partial class FoundJson : JsonSerializerContext { }

public static class Finds
{
    static FoundFile data = new();
    static string FilePath => Path.Combine(Store.DataDir, "찾은것.json");
    public static event Action Changed;
    public static List<Found> Items => data.Items;

    public static void Load()
    {
        try { data = File.Exists(FilePath) ? JsonSerializer.Deserialize(File.ReadAllText(FilePath), FoundJson.Default.FoundFile) ?? new() : new(); }
        catch { data = new(); }
        data.Items ??= new(); data.Seen ??= new();
        // 두 달 지난 지문은 버린다
        var old = D.Iso(D.Today.AddDays(-60));
        foreach (var k in data.Seen.Where(x => string.CompareOrdinal(x.Value, old) < 0).Select(x => x.Key).ToList()) data.Seen.Remove(k);
        Clean();
    }
    static void Save()
    {
        try
        {
            var opt = new JsonSerializerOptions(FoundJson.Default.Options) { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
            var tmp = FilePath + ".tmp";
            File.WriteAllText(tmp, JsonSerializer.Serialize(data, new FoundJson(opt).FoundFile));
            File.Move(tmp, FilePath, true);
        }
        catch (Exception e) { Classroom.Log("찾은 것 저장 실패: " + e.Message); }
    }

    public static string Print(string s) => Convert.ToHexString(System.Security.Cryptography.SHA1.HashData(System.Text.Encoding.UTF8.GetBytes(s)))[..20];
    public static bool Seen(string key) => data.Seen.ContainsKey(Print(key));
    // 처음 보는 것이면 표시하고 true
    public static void Forget(string key) { if (data.Seen.Remove(Print(key))) dirty = true; }
    public static bool FirstTime(string key) { var h = Print(key); if (data.Seen.ContainsKey(h)) return false; data.Seen[h] = D.TodayIso; dirty = true; return true; }
    static bool dirty;
    public static void Flush() { if (dirty) { dirty = false; Save(); } }

    // 이미 지난 것, 이미 과제로 있는 것, 없어진 파일은 뺀다
    static bool Stale(Found f) =>
        f.From == "파일" ? f.File == null || !File.Exists(f.File) || Store.Get(f.EvId) == null
        : f.Date != null && (D.DaysLeft(f.Date) < 0 || Act.Same(f.Title, f.Date) != null);
    static bool Clean() => data.Items.RemoveAll(Stale) > 0;
    public static void Refresh() { if (Clean()) { Save(); Changed?.Invoke(); } }

    public static bool Add(Found f)
    {
        f.Id ??= Store.NewId("fd"); f.At ??= D.NowStamp(); f.Folder ??= "";
        if (Stale(f)) return false;
        if (data.Items.Any(x => x.From == f.From && x.File == f.File && x.Date == f.Date && Regex.Replace(x.Title ?? "", @"\s+", "") == Regex.Replace(f.Title ?? "", @"\s+", ""))) return false;
        data.Items.Add(f);
        Save(); Changed?.Invoke();
        return true;
    }
    public static void DropAll(IEnumerable<Found> l) { foreach (var f in l.ToList()) data.Items.Remove(f); Save(); Changed?.Invoke(); }
    // 화면에서 버릴 때 — 한 번 버린 글은 다시 찾지 않으니 되돌릴 수 있게 한다
    public static void Drop(List<Found> l)
    {
        l = l.ToList(); DropAll(l);
        UI.Toast(l.Count == 1 && l[0].From != "파일" ? "지웠어요 — " + l[0].Title.Truncate(24) : l.Count == 1 ? "안 붙일게요" : l.Count + "개 지웠어요", "되돌리기", () => Back(l));
    }
    public static void Back(IEnumerable<Found> l) { foreach (var f in l) if (!data.Items.Contains(f) && !Stale(f)) data.Items.Add(f); Save(); Changed?.Invoke(); }

    // 과제로 넣는다 (파일이면 그 과제에 붙인다)
    public static Ev Take(Found f, string date = null, bool quiet = false)
    {
        data.Items.Remove(f);
        Ev ev; 
        if (f.From == "파일")
        {
            ev = Store.Get(f.EvId);
            if (ev != null && File.Exists(f.File)) Act.Attach(ev, new[] { f.File });
        }
        else
        {
            var c = new Cmd { Title = f.Title, Date = date ?? f.Date ?? D.TodayIso, DateGiven = true, IsEvent = f.IsEvent, Folder = f.Folder ?? "" };
            (ev, bool made) = Act.Add(c, f.From == "카톡" ? "kakao" : null);
            if (made && !string.IsNullOrWhiteSpace(f.Text)) { ev.SourceText = f.Text.Trim(); ev.SourceCourse = f.Where; ev.SourceKind = "notice"; Store.Updated(ev); }
            if (!quiet) Act.AddToast(ev, made);
        }
        Save(); Changed?.Invoke();
        return ev;
    }
}

// 찾은 것 목록 — 누르면 들어가고, 오른쪽 끝의 × 를 누르면 버린다
public sealed class FoundList : Canvas, IFit
{
    public string Head = "찾은 과제";
    public int MaxRows = 5;
    public Func<Found, string, Ev> Take; public Action<Found> Drop; public Action<List<Found>> TakeAll, DropAll;
    List<Found> items = new();
    readonly List<(Rectangle r, Rectangle x, Found f)> rows = new();
    Rectangle all, none;

    public FoundList() { BackColor = UI.Panel; AccessibleRole = AccessibleRole.List; }
    public void Set(List<Found> l)
    {
        items = l.OrderBy(f => f.Date ?? "9999").ToList();
        AccessibleName = Head + " " + items.Count;
        Visible = items.Count > 0;
        ScrollY = 0;
        Invalidate(); Parent?.PerformLayout();
    }
    public int Count => items.Count;
    const int RowH = 50, HeadH = 38;

    // 줄 위에 머물면 어디서 읽은 글인지 원문을 그대로 보여 준다
    readonly ToolTip tip = new() { InitialDelay = 500, ReshowDelay = 200, AutoPopDelay = 25000 };
    Found over;
    public static string Whole(Found f)
    {
        if (f == null) return "";
        if (f.From == "파일") return f.File ?? "";
        if (string.IsNullOrWhiteSpace(f.Text)) return "";
        var sb = new System.Text.StringBuilder();
        if (!string.IsNullOrWhiteSpace(f.Where)) sb.Append(f.Where).Append('\n');
        foreach (var line in f.Text.Trim().Truncate(700).Split('\n'))
        {
            int n = 0;
            foreach (var w in line.Trim().Split(' ').Select(x => x.Truncate(60)))
            {
                if (n > 0 && n + w.Length > 44) { sb.Append('\n'); n = 0; }
                if (n > 0) { sb.Append(' '); n++; }
                sb.Append(w); n += w.Length;
            }
            sb.Append('\n');
        }
        return sb.ToString().TrimEnd();
    }
    void Over(Found f) { if (f == over) return; over = f; tip.SetToolTip(this, Whole(f)); }
    protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); Over(null); }
    protected override void Dispose(bool disposing) { if (disposing) tip.Dispose(); base.Dispose(disposing); }
    public int FitHeight(int w) => items.Count == 0 ? 0 : S(HeadH) + Math.Min(MaxRows, items.Count) * S(RowH) + S(8);

    protected override void Draw(Graphics g)
    {
        g.Clear(Parent?.BackColor ?? UI.Bg);
        UI.Fill(g, UI.Panel, new Rectangle(0, 0, Width, Height), S(10));
        rows.Clear();
        int y = S(HeadH) - ScrollY, pad = S(16);
        g.SetClip(new Rectangle(0, S(HeadH), Width, Height - S(HeadH) - S(4)));
        foreach (var f in items)
        {
            var r = new Rectangle(S(6), y, Width - S(12), S(RowH));
            y += S(RowH);
            if (r.Bottom < S(HeadH) || r.Top > Height) continue;
            bool hover = r.Contains(Mouse) && Mouse.Y > S(HeadH);
            if (hover) UI.Fill(g, UI.Line, r, S(8));
            var x = new Rectangle(r.Right - S(36), r.Y + (r.Height - S(32)) / 2, S(32), S(32));
            rows.Add((r, x, f));
            string when = f.From == "파일" ? "붙이기" : f.Date == null ? "날짜 고르기" : D.Short(f.Date);
            int ww = UI.Measure(when, UI.F).Width;
            UI.Text_(g, when, UI.F, f.From == "파일" || f.Date == null || hover ? UI.Blue : UI.Sub, new Rectangle(x.X - ww - S(8), r.Y, ww, r.Height));
            UI.Text_(g, "×", UI.FT, hover && x.Contains(Mouse) ? UI.Red : UI.Faint, x, TextFormatFlags.HorizontalCenter);
            int tx = r.X + S(10), tw = x.X - ww - S(20) - tx;
            UI.Text_(g, f.From == "파일" ? Path.GetFileName(f.File) : f.Title, UI.F, UI.Ink, new Rectangle(tx, r.Y + S(5), tw, S(22)));
            string sub = f.From == "파일" ? "→ " + (Store.Get(f.EvId) is { } e ? Act.Name(e) : "")
                : string.Join(" · ", new[] { f.IsEvent ? "일정" : null, f.Folder, f.Where?.Length > 12 ? f.Where[..11].TrimEnd() + "…" : f.Where, Regex.Replace(f.Text ?? "", @"\s+", " ").Truncate(160) }.Where(s => !string.IsNullOrWhiteSpace(s)));
            UI.Text_(g, sub, UI.FS, UI.Faint, new Rectangle(tx, r.Y + S(26), tw, S(20)));
        }
        g.ResetClip();
        ContentHeight = S(HeadH) + items.Count * S(RowH) + S(8);
        UI.Text_(g, Head + " " + items.Count, UI.FSB, UI.Sub, new Rectangle(pad, S(4), Width / 2, S(HeadH) - S(4)));
        int rx = Width - S(10);
        Rectangle Link(string t, Color c)
        {
            int w = UI.Measure(t, UI.FS).Width + S(14);
            var r = new Rectangle(rx - w, S(8), w, S(26)); rx -= w;
            if (r.Contains(Mouse)) UI.Fill(g, UI.Line, r, S(5));
            UI.Text_(g, t, UI.FS, c, r, TextFormatFlags.HorizontalCenter);
            return r;
        }
        none = Link("모두 지우기", UI.Faint);
        all = items.Count(f => f.Date != null || f.From == "파일") > 1 ? Link("모두 넣기", UI.Blue) : Rectangle.Empty;
    }
    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        var f = e.Y > S(HeadH) ? rows.FirstOrDefault(x => x.r.Contains(e.Location)).f : null;
        Cursor = f != null || all.Contains(e.Location) || none.Contains(e.Location) ? Cursors.Hand : Cursors.Default;
        Over(f);
    }
    protected override void OnMouseUp(MouseEventArgs e)
    {
        bool drag = Dragged; base.OnMouseUp(e);
        if (drag || e.Button != MouseButtons.Left) return;
        if (all.Contains(e.Location)) { TakeAll?.Invoke(items.Where(f => f.Date != null || f.From == "파일").ToList()); return; }
        if (none.Contains(e.Location)) { DropAll?.Invoke(items.ToList()); return; }
        if (e.Y <= S(HeadH)) return;
        foreach (var (r, x, f) in rows)
        {
            if (!r.Contains(e.Location)) continue;
            if (x.Contains(e.Location)) { Drop?.Invoke(f); return; }
            string date = null;
            if (f.From != "파일" && f.Date == null && (date = UI.PickDate(this, D.TodayIso, new Point(Math.Max(0, r.Right - S(300)), r.Bottom))) == null) return;
            Take?.Invoke(f, date);
            return;
        }
    }
}
