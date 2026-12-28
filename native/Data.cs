// 자료 — data/events.json 하나에 과제·일정·필기·링크·첨부가 다 있다. 첨부 원본은 서랍 파일 폴더(FileBox)에 산다.
// Electron 판과 같은 파일을 그대로 읽고 쓴다. 이 판이 모르는 칸(클라우드 흔적 등)은
// [JsonExtensionData] 로 받아 두었다가 그대로 다시 적는다 — 지우지 않는다.
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;

namespace Seorap;

public sealed class Repeat
{
    public string Freq { get; set; }
    public List<int> Weekdays { get; set; }
    public string Until { get; set; }
    public int Interval { get; set; } = 1;
    [JsonExtensionData] public Dictionary<string, JsonElement> Extra { get; set; }
}

public sealed class Att
{
    public string Id { get; set; }
    public string Name { get; set; }
    public string Mode { get; set; }          // linked | managed
    public string Abs { get; set; }
    public string Rel { get; set; }
    public bool IsImage { get; set; }
    public bool Missing { get; set; }
    public string AddedAt { get; set; }
    public long? Size { get; set; }
    public double? MtimeMs { get; set; }
    public string Ino { get; set; }
    public string Hash { get; set; }
    public string Folder { get; set; }
    public bool Done { get; set; }
    public string UpdatedAt { get; set; }
    public string Orig { get; set; }          // 서랍 파일 폴더로 옮기기 전 원래 자리 (떼면 여기로 돌려놓는다)
    public bool? Copied { get; set; }         // 원본을 옮기지 않고 사본을 넣었다 (떼면 사본만 휴지통으로)
    [JsonExtensionData] public Dictionary<string, JsonElement> Extra { get; set; }
}

public sealed class Ev
{
    public string Id { get; set; }
    public string Title { get; set; }
    public string Date { get; set; }
    public bool AllDay { get; set; } = true;
    public string StartTime { get; set; }
    public string EndTime { get; set; }
    public string Location { get; set; }
    public string Body { get; set; }
    public string Color { get; set; }
    public Repeat Repeat { get; set; }
    public List<string> Exceptions { get; set; }
    public int? Reminder { get; set; }
    public string ReminderAt { get; set; }
    public List<Att> Attachments { get; set; }
    public string CreatedAt { get; set; }
    public string UpdatedAt { get; set; }
    public string Kind { get; set; }          // deadline | event
    public bool Done { get; set; }
    public List<string> DoneDates { get; set; }
    public string Folder { get; set; }
    public string FilesDir { get; set; }      // 서랍 파일 폴더 안에서 이 과제 파일이 사는 곳 (상대 경로)
    public string FilesBase { get; set; }     // 그 자리를 정할 때의 과목\\제목 — 이것이 달라질 때만 폴더를 옮긴다
    public string FilesDirId { get; set; }    // 폴더의 NTFS ID — 탐색기에서 이름을 바꾸거나 옮겨도 알아본다
    public bool? NoDir { get; set; }          // 사람이 탐색기에서 폴더를 지웠다 — 다시 필요해질 때까지 만들지 않는다
    public string Source { get; set; }        // classroom | kakao | claude
    public string SourceKey { get; set; }
    public string SourceDate { get; set; }
    public string SourceState { get; set; }
    // 클래스룸에서 온 것 — 앱이 매번 클래스룸에 맞춰 덮는 칸들. 메모(Body)는 사람 것이라 건드리지 않는다.
    public string SourceKind { get; set; }          // work | notice
    public string SourceCourse { get; set; }
    public string SourceTitle { get; set; }         // 마지막으로 받은 제목 — 사람이 제목을 바꿨는지 알려고
    public string SourceText { get; set; }          // 안내문 전문 (공지면 공지 글)
    public string SourceLink { get; set; }          // 클래스룸에서 열기
    public string SourcePhrase { get; set; }        // 공지에서 날짜를 말한 부분
    public bool SourceLate { get; set; }
    public List<SrcFile> SourceFiles { get; set; }  // 선생님이 붙인 자료
    public List<SrcFile> SourceMine { get; set; }   // 내가 낸 파일
    [JsonExtensionData] public Dictionary<string, JsonElement> Extra { get; set; }
}

public sealed class SrcFile
{
    public string Kind { get; set; }    // drive | youtube | link | form
    public string Title { get; set; }
    public string Url { get; set; }
}

public sealed class Note
{
    public string Id { get; set; }
    public string Title { get; set; }
    public string Body { get; set; }
    public bool Pinned { get; set; }
    public string Folder { get; set; }
    public string CreatedAt { get; set; }
    public string UpdatedAt { get; set; }
    [JsonExtensionData] public Dictionary<string, JsonElement> Extra { get; set; }
}

public sealed class Link
{
    public string Id { get; set; }
    public string Url { get; set; }
    public string Title { get; set; }
    public string Note { get; set; }
    public string Folder { get; set; }
    public string Owner { get; set; }
    public string CreatedAt { get; set; }
    public string UpdatedAt { get; set; }
    [JsonExtensionData] public Dictionary<string, JsonElement> Extra { get; set; }
}

public sealed class Db
{
    public int Version { get; set; } = 1;
    public List<Ev> Events { get; set; } = new();
    public List<string> Folders { get; set; } = new();
    public List<Note> Notes { get; set; } = new();
    public List<Link> Links { get; set; } = new();
    public List<Att> Files { get; set; } = new();
    [JsonExtensionData] public Dictionary<string, JsonElement> Extra { get; set; }
}

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    NumberHandling = JsonNumberHandling.AllowReadingFromString,
    ReadCommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true)]
[JsonSerializable(typeof(Db))]
internal partial class DbJson : JsonSerializerContext { }

// ─────────────────────────────── 날짜 ───────────────────────────────

public static class D
{
    public static DateOnly? Fake;        // 자체 시험에서 오늘을 정해 두고 본다
    public static DateOnly Today => Fake ?? DateOnly.FromDateTime(DateTime.Now);
    public static string TodayIso => Iso(Today);
    public static string Iso(DateOnly d) => d.ToString("yyyy-MM-dd");
    public static DateOnly Parse(string s)
    {
        if (s != null && s.Length == 10 && DateOnly.TryParseExact(s, "yyyy-MM-dd", out var d)) return d;
        return Today;
    }
    public static bool IsIso(string s) => s != null && s.Length == 10 && DateOnly.TryParseExact(s, "yyyy-MM-dd", out _);
    public static string Add(string iso, int n) => Iso(Parse(iso).AddDays(n));
    // 1 = 월 … 7 = 일
    public static int Wd(DateOnly d) => d.DayOfWeek == DayOfWeek.Sunday ? 7 : (int)d.DayOfWeek;
    public static readonly string[] WdKo = { "일", "월", "화", "수", "목", "금", "토" };   // DayOfWeek 순
    public static string WdName(DateOnly d) => WdKo[(int)d.DayOfWeek];
    public static int DaysLeft(string iso) => Parse(iso).DayNumber - Today.DayNumber;
    public static string Short(string iso) { var d = Parse(iso); return d.Month + "/" + d.Day + "(" + WdName(d) + ")"; }
    public static string DDay(int left) => left == 0 ? "D-DAY" : left < 0 ? "+" + (-left) + "일" : "D-" + left;
    public static string NowStamp() => DateTime.UtcNow.ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'");
}

public readonly record struct Occ(Ev Ev, string Date, bool IsRepeat)
{
    public string Key => Ev.Id + "@" + Date;
}

public static class Recur
{
    const int MaxSteps = 4000;
    public static bool IsRepeating(Ev e) => e.Repeat != null && !string.IsNullOrEmpty(e.Repeat.Freq) && e.Repeat.Freq != "none";

    public static void Occurrences(Ev ev, string from, string to, List<string> outList)
    {
        var ex = ev.Exceptions;
        bool Ex(string d) => ex != null && ex.Count > 0 && ex.Contains(d);
        if (!IsRepeating(ev))
        {
            if (string.CompareOrdinal(ev.Date, from) >= 0 && string.CompareOrdinal(ev.Date, to) <= 0 && !Ex(ev.Date)) outList.Add(ev.Date);
            return;
        }
        var r = ev.Repeat;
        string hardEnd = r.Until != null && string.CompareOrdinal(r.Until, to) < 0 ? r.Until : to;
        if (string.CompareOrdinal(hardEnd, ev.Date) < 0) return;
        var start = D.Parse(ev.Date); var f = D.Parse(from); var end = D.Parse(hardEnd);
        int steps = 0;
        switch (r.Freq)
        {
            case "daily":
            {
                int every = Math.Max(1, r.Interval);
                var cur = start;
                if (cur < f) cur = cur.AddDays((f.DayNumber - cur.DayNumber) / every * every);
                while (cur <= end && steps++ < MaxSteps)
                {
                    if (cur >= f) { var s = D.Iso(cur); if (!Ex(s)) outList.Add(s); }
                    cur = cur.AddDays(every);
                }
                return;
            }
            case "weekly":
            {
                var days = r.Weekdays != null && r.Weekdays.Count > 0 ? r.Weekdays : new List<int> { D.Wd(start) };
                var cur = start > f ? start : f;
                while (cur <= end && steps++ < MaxSteps)
                {
                    if (cur >= start && days.Contains(D.Wd(cur))) { var s = D.Iso(cur); if (!Ex(s)) outList.Add(s); }
                    cur = cur.AddDays(1);
                }
                return;
            }
            case "monthly":
            {
                for (int i = 0; steps++ < MaxSteps; i++)
                {
                    var m = new DateOnly(start.Year, start.Month, 1).AddMonths(i);
                    if (start.Day > DateTime.DaysInMonth(m.Year, m.Month)) { if (i > 400) break; continue; }
                    var cur = new DateOnly(m.Year, m.Month, start.Day);
                    if (cur > end) break;
                    if (cur >= f) { var s = D.Iso(cur); if (!Ex(s)) outList.Add(s); }
                }
                return;
            }
            case "yearly":
            {
                for (int y = start.Year; y <= end.Year && steps++ < MaxSteps; y++)
                {
                    if (start.Month == 2 && start.Day == 29 && !DateTime.IsLeapYear(y)) continue;
                    var cur = new DateOnly(y, start.Month, start.Day);
                    if (cur >= f && cur <= end && cur >= start) { var s = D.Iso(cur); if (!Ex(s)) outList.Add(s); }
                }
                return;
            }
        }
    }

    public static List<Occ> Expand(IEnumerable<Ev> events, string from, string to)
    {
        var list = new List<Occ>();
        var buf = new List<string>();
        foreach (var ev in events)
        {
            buf.Clear();
            Occurrences(ev, from, to, buf);
            bool rep = IsRepeating(ev);
            foreach (var d in buf) list.Add(new Occ(ev, d, rep));
        }
        list.Sort((a, b) => string.CompareOrdinal(a.Date, b.Date) is var c && c != 0 ? c
            : string.CompareOrdinal(a.Ev.Title ?? "", b.Ev.Title ?? ""));
        return list;
    }
}

// ─────────────────────────────── 저장소 ───────────────────────────────

public sealed class DlItem
{
    public Occ Occ; public bool Done; public int Left;
    public Ev Ev => Occ.Ev; public string Date => Occ.Date;
}

public static class Store
{
    public static string DataDir, EventsFile, SettingsFile, AttachDir, FilesRoot;
    public static bool Testing;   // --data 사본으로 켰을 때: 사본 밖의 원본은 옮기지 않고 복사만
    public static Db Db = new();
    public static JsonObject Settings = new();
    public static event Action Changed;

    static JsonSerializerOptions _opts;
    static DbJson _ctx;
    static System.Windows.Forms.Timer _saveTimer, _settingsTimer;
    static bool _dirty, _settingsDirty;

    public static List<Ev> Events => Db.Events;

    public static void Load(string dataDir)
    {
        DataDir = dataDir = Path.GetFullPath(dataDir).TrimEnd('\\');
        Directory.CreateDirectory(dataDir);
        EventsFile = Path.Combine(dataDir, "events.json");
        SettingsFile = Path.Combine(dataDir, "settings.json");
        AttachDir = Path.Combine(dataDir, "attachments");
        _opts = new JsonSerializerOptions(DbJson.Default.Options)
        {
            Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
            WriteIndented = true,
        };
        _ctx = new DbJson(_opts);

        if (File.Exists(EventsFile))
        {
            // 네이티브판을 처음 켤 때 한 번 원래 파일을 남겨 둔다.
            var bak = EventsFile + ".네이티브-첫실행-백업";
            if (!File.Exists(bak)) try { File.Copy(EventsFile, bak); } catch { }
            using var fs = File.OpenRead(EventsFile);
            Db = JsonSerializer.Deserialize(fs, _ctx.Db) ?? new Db();
        }
        Db.Events ??= new(); Db.Folders ??= new(); Db.Notes ??= new(); Db.Links ??= new(); Db.Files ??= new();
        foreach (var e in Db.Events) Normalize(e);
        foreach (var n in Db.Notes) { n.Title ??= ""; n.Body ??= ""; n.Folder = CleanFolder(n.Folder); }
        foreach (var l in Db.Links) NormLink(l);
        foreach (var f in Db.Files) { f.Folder = CleanFolder(f.Folder); f.Name ??= ""; }
        Db.Folders = Db.Folders.Select(CleanFolder).Where(s => s.Length > 0).Distinct().ToList();

        try { Settings = File.Exists(SettingsFile) ? (JsonNode.Parse(File.ReadAllText(SettingsFile)) as JsonObject ?? new()) : new(); }
        catch { Settings = new(); }
        if (Settings["ollamaUrl"] == null) Settings["ollamaUrl"] = "http://127.0.0.1:11434";
        // 시험할 때는 설정에 적힌 진짜 폴더를 절대 쓰지 않는다
        FilesRoot = Testing ? Path.Combine(dataDir, "서랍 파일") : S("filesRoot") ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "서랍 파일");
        FilesRoot = Path.GetFullPath(FilesRoot).TrimEnd('\\');
        if (Settings["watchFolders"] == null)
        {
            var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            Settings["watchFolders"] = new JsonArray(Path.Combine(home, "Desktop"), Path.Combine(home, "Documents"), Path.Combine(home, "Downloads"));
        }

        _saveTimer = new System.Windows.Forms.Timer { Interval = 250 };
        _saveTimer.Tick += (s, e) => { _saveTimer.Stop(); SaveNow(); };
        _settingsTimer = new System.Windows.Forms.Timer { Interval = 300 };
        _settingsTimer.Tick += (s, e) => { _settingsTimer.Stop(); SaveSettingsNow(); };
    }

    public static void Normalize(Ev e)
    {
        e.Title ??= "";
        if (!D.IsIso(e.Date)) e.Date = D.TodayIso;
        e.AllDay = true;
        e.Body ??= "";
        e.Folder = CleanFolder(e.Folder);
        if (e.Color == null || e.Color.Length != 7) e.Color = "#1a73e8";
        e.Exceptions ??= new();
        e.Attachments ??= new();
        e.Kind = e.Kind == "event" ? "event" : "deadline";
        e.DoneDates ??= new();
        foreach (var a in e.Attachments) { a.Folder = CleanFolder(a.Folder); a.Name ??= ""; }
        if (e.ReminderAt != null && e.ReminderAt.Length != 16) e.ReminderAt = null;
        if (e.ReminderAt != null) e.Reminder = null;
        if (Recur.IsRepeating(e))
        {
            var r = e.Repeat;
            if (r.Freq is not ("daily" or "weekly" or "monthly" or "yearly")) r.Freq = "weekly";
            r.Weekdays = (r.Weekdays ?? new()).Where(n => n >= 1 && n <= 7).Distinct().OrderBy(n => n).ToList();
            if (r.Freq == "weekly" && r.Weekdays.Count == 0) r.Weekdays.Add(D.Wd(D.Parse(e.Date)));
            if (!D.IsIso(r.Until)) r.Until = null;
            r.Interval = Math.Max(1, r.Interval);
        }
        else e.Repeat = null;
    }

    static void NormLink(Link l)
    {
        var url = (l.Url ?? "").Trim();
        if (url.Length > 0 && !System.Text.RegularExpressions.Regex.IsMatch(url, "^[a-zA-Z][a-zA-Z0-9+.-]*:")) url = "https://" + url;
        l.Url = url; l.Title ??= ""; l.Note ??= ""; l.Folder = CleanFolder(l.Folder); l.Owner ??= "";
        l.CreatedAt ??= D.NowStamp();
    }

    // 폴더 경로를 다듬는다. 이상한 글자를 빼고 여덟 단계까지.
    public static string CleanFolder(string p)
    {
        if (string.IsNullOrEmpty(p)) return "";
        var parts = p.Replace('\\', '/').Split('/')
            .Select(s => new string(s.Where(c => c >= 0x20 && "<>:\"|?*".IndexOf(c) < 0).ToArray()).TrimStart('.').Trim())
            .Where(s => s.Length > 0).Select(s => s.Length > 60 ? s[..60] : s).Take(8);
        return string.Join("/", parts);
    }
    public static string ParentOf(string p) => p.Contains('/') ? p[..p.LastIndexOf('/')] : "";
    public static string LeafOf(string p) => p.Contains('/') ? p[(p.LastIndexOf('/') + 1)..] : p;

    // ── 저장 ──
    public static void Touch() { _dirty = true; _saveTimer.Stop(); _saveTimer.Start(); Changed?.Invoke(); }
    public static void SaveNow()
    {
        if (!_dirty) return;
        _dirty = false;
        WriteAtomic(EventsFile, JsonSerializer.SerializeToUtf8Bytes(Db, _ctx.Db));
    }
    public static void SaveSettings() { _settingsDirty = true; _settingsTimer.Stop(); _settingsTimer.Start(); }
    public static void SaveSettingsNow()
    {
        if (!_settingsDirty) return;
        _settingsDirty = false;
        WriteAtomic(SettingsFile, System.Text.Encoding.UTF8.GetBytes(Settings.ToJsonString(_opts)));
    }
    static void WriteAtomic(string file, byte[] bytes)
    {
        var tmp = file + ".tmp";
        File.WriteAllBytes(tmp, bytes);
        File.Move(tmp, file, true);
    }

    // 지금 자료 전체 (자체 시험에서 앞뒤를 견줄 때 쓴다)
    public static byte[] Snapshot() => JsonSerializer.SerializeToUtf8Bytes(Db, _ctx.Db);
    // 자료는 그대로인데 화면만 다시 그려야 할 때
    public static void Ping() => Changed?.Invoke();

    // ── 설정 ──
    public static string S(string key, string def = null) => Settings[key] is JsonValue v && v.TryGetValue<string>(out var s) ? s : def;
    public static int? SInt(string key)
    {
        if (Settings[key] is JsonValue v)
        {
            if (v.TryGetValue<int>(out var i)) return i;
            if (v.TryGetValue<double>(out var d)) return (int)d;
            if (v.TryGetValue<string>(out var s) && int.TryParse(s, out var j)) return j;
        }
        return null;
    }
    public static bool SBool(string key) => Settings[key] is JsonValue v && v.TryGetValue<bool>(out var b) && b;
    public static List<string> WatchFolders =>
        (Settings["watchFolders"] as JsonArray)?.Select(n => n?.GetValue<string>()).Where(s => !string.IsNullOrEmpty(s) && Directory.Exists(s)).ToList() ?? new();

    // ── 마감 ──
    public static string NewId(string prefix) =>
        prefix + "_" + ToB36(DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()) + "_" + Guid.NewGuid().ToString("N")[..6];
    static string ToB36(long v) { const string c = "0123456789abcdefghijklmnopqrstuvwxyz"; var s = ""; do { s = c[(int)(v % 36)] + s; v /= 36; } while (v > 0); return s; }

    public static Ev Get(string id) => id == null ? null : Db.Events.Find(e => e.Id == id);

    public static Ev Create(Ev e)
    {
        e.Id ??= NewId("ev");
        e.CreatedAt ??= D.NowStamp();
        e.Reminder ??= Settings["defaultReminder"] == null ? 1440 : SInt("defaultReminder");
        Normalize(e);
        e.UpdatedAt = D.NowStamp();
        Db.Events.Add(e);
        Touch();
        return e;
    }
    public static void Updated(Ev e) { Normalize(e); e.UpdatedAt = D.NowStamp(); Touch(); }
    public static void Remove(Ev e)
    {
        Db.Events.Remove(e);
        Db.Links.RemoveAll(l => l.Owner == e.Id);
        FileBox.Forget(e);
        Touch();
    }

    // 과목(폴더) 이름을 바꾸거나 다른 과목과 합친다. 하위 과목도 따라간다. 파일 폴더는 FileBox.Tidy 가 옮긴다.
    public static int RenameFolder(string from, string to)
    {
        from = CleanFolder(from); to = CleanFolder(to);
        if (from.Length == 0 || from == to) return 0;
        int n = 0;
        string Map(string f) => f == from ? to : f != null && f.StartsWith(from + "/", StringComparison.Ordinal) ? (to.Length > 0 ? to + "/" : "") + f[(from.Length + 1)..] : f;
        foreach (var e in Db.Events)
        {
            var f = Map(e.Folder);
            if (f != e.Folder) { e.Folder = f; e.UpdatedAt = D.NowStamp(); n++; }
            foreach (var a in e.Attachments) a.Folder = Map(a.Folder);
        }
        foreach (var x in Db.Notes) x.Folder = Map(x.Folder);
        foreach (var x in Db.Links) x.Folder = Map(x.Folder);
        foreach (var x in Db.Files) x.Folder = Map(x.Folder);
        Db.Folders = Db.Folders.Select(Map).Where(f => !string.IsNullOrEmpty(f)).Distinct().OrderBy(f => f, StringComparer.Ordinal).ToList();
        if (Settings["courseFolders"] is JsonObject m)
            foreach (var k in m.Select(kv => kv.Key).ToList())
                if (m[k] is JsonValue v && v.TryGetValue<string>(out var cur) && Map(cur) != cur) { m[k] = Map(cur); SaveSettings(); }
        Touch();
        return n;
    }

    public static bool IsDeadline(Ev e) => e != null && e.Kind != "event";
    public static bool IsDone(Ev e, string date) => e != null && (Recur.IsRepeating(e) ? e.DoneDates.Contains(date ?? e.Date) : e.Done);
    public static void SetDone(Ev e, string date, bool v)
    {
        if (Recur.IsRepeating(e))
        {
            e.DoneDates.Remove(date);
            if (v) e.DoneDates.Add(date);
        }
        else e.Done = v;
        Updated(e);
    }

    public static List<DlItem> Deadlines() => Items(true);
    // 과제(deadline) 또는 일정(event) 목록. 일정은 지난 것을 빼고 보여 준다.
    public static List<DlItem> Items(bool deadlines)
    {
        var t = D.TodayIso;
        var occs = Recur.Expand(Db.Events.Where(e => IsDeadline(e) == deadlines), deadlines ? D.Add(t, -120) : t, D.Add(t, 120));
        var list = new List<DlItem>(occs.Count);
        foreach (var o in occs)
        {
            var it = new DlItem { Occ = o, Done = IsDone(o.Ev, o.Date), Left = D.DaysLeft(o.Date) };
            if (it.Done && it.Left < -14) continue;
            list.Add(it);
        }
        list.Sort((a, b) => a.Done != b.Done ? (a.Done ? 1 : -1)
            : string.CompareOrdinal(a.Date, b.Date) is var c && c != 0 ? c
            : string.CompareOrdinal(a.Ev.Title, b.Ev.Title));
        return list;
    }

    // 반복의 한 회차만 빼기 / 이 날부터 끝내기
    public static void ExcludeOne(Ev e, string date) { if (!e.Exceptions.Contains(date)) e.Exceptions.Add(date); Updated(e); }

    public static Ev DetachOne(Ev e, string occDate, string newDate)
    {
        ExcludeOne(e, occDate);
        var copy = Clone(e);
        copy.Id = NewId("ev"); copy.Date = newDate; copy.Repeat = null; copy.Exceptions = new(); copy.DoneDates = new();
        copy.CreatedAt = D.NowStamp();
        copy.Attachments = new();
        return Create(copy);
    }
    public static Ev SplitFrom(Ev e, string occDate, string newDate)
    {
        var prev = D.Add(occDate, -1);
        if (string.CompareOrdinal(prev, e.Date) < 0) { e.Date = newDate; Updated(e); return e; }
        var tail = Clone(e);
        tail.Id = NewId("ev");
        tail.Date = newDate;
        tail.Exceptions = e.Exceptions.Where(x => string.CompareOrdinal(x, occDate) >= 0).ToList();
        tail.Attachments = new();
        e.Repeat.Until = prev;
        e.Exceptions = e.Exceptions.Where(x => string.CompareOrdinal(x, occDate) < 0).ToList();
        Updated(e);
        return Create(tail);
    }

    public static Ev Clone(Ev e)
    {
        var db = new Db { Events = { e } };
        var bytes = JsonSerializer.SerializeToUtf8Bytes(db, _ctx.Db);
        return JsonSerializer.Deserialize(bytes, _ctx.Db).Events[0];
    }

    // ── 필기 · 링크 · 파일 ──
    public static Note GetNote(string id) => Db.Notes.Find(n => n.Id == id);
    public static Note CreateNote(string title, string folder)
    {
        var n = new Note { Id = NewId("nt"), Title = title ?? "", Body = "", Folder = CleanFolder(folder), CreatedAt = D.NowStamp(), UpdatedAt = D.NowStamp() };
        Db.Notes.Insert(0, n); Touch(); return n;
    }
    public static void Updated(Note n) { n.UpdatedAt = D.NowStamp(); Touch(); }
    public static void Remove(Note n) { Db.Notes.Remove(n); Db.Links.RemoveAll(l => l.Owner == n.Id); Touch(); }

    public static Link GetLink(string id) => Db.Links.Find(l => l.Id == id);
    public static Link CreateLink(string url, string title, string folder, string owner)
    {
        var l = new Link { Id = NewId("lk"), Url = url, Title = title ?? "", Folder = CleanFolder(folder), Owner = owner ?? "", CreatedAt = D.NowStamp(), UpdatedAt = D.NowStamp() };
        NormLink(l); Db.Links.Insert(0, l); Touch(); return l;
    }
    public static void Updated(Link l) { NormLink(l); l.UpdatedAt = D.NowStamp(); Touch(); }
    public static List<Link> LinksOf(string owner) => Db.Links.FindAll(l => l.Owner == owner);
    public static string LinkLabel(Link l)
    {
        if (!string.IsNullOrWhiteSpace(l.Title)) return l.Title;
        return Uri.TryCreate(l.Url, UriKind.Absolute, out var u) ? u.Host.Replace("www.", "") : l.Url;
    }

    public static IEnumerable<(Att att, Ev ev)> AllAttachments()
    {
        foreach (var e in Db.Events) foreach (var a in e.Attachments) yield return (a, e);
        foreach (var a in Db.Files) yield return (a, null);
    }
    public static (Att att, Ev ev) FindAtt(string id)
    {
        foreach (var p in AllAttachments()) if (p.att.Id == id) return p;
        return (null, null);
    }
    // 파일을 다른 마감에 붙이거나(ev) 어느 마감에도 안 매이게(null) 옮긴다.
    public static void MoveAtt(Att a, Ev to, string folder)
    {
        foreach (var e in Db.Events) e.Attachments.Remove(a);
        Db.Files.Remove(a);
        a.Folder = CleanFolder(folder);
        a.UpdatedAt = D.NowStamp();
        if (to != null) to.Attachments.Add(a); else Db.Files.Add(a);
        Touch();
    }
    public static void RemoveAtt(Att a)
    {
        foreach (var e in Db.Events) e.Attachments.Remove(a);
        Db.Files.Remove(a);
        Touch();
    }
    public static string AttPath(Att a)
    {
        if (a == null) return null;
        if (a.Mode == "linked") return a.Abs;
        return a.Rel != null ? Path.Combine(DataDir, a.Rel.Replace('/', '\\')) : null;
    }

    // 모든 폴더 — 목록에 적힌 것 + 무엇이든 들어 있는 것 + 그 윗단계
    public static SortedSet<string> AllFolders()
    {
        var set = new SortedSet<string>(StringComparer.Ordinal);
        void Add(string p)
        {
            if (string.IsNullOrEmpty(p)) return;
            int i = -1;
            while ((i = p.IndexOf('/', i + 1)) >= 0) set.Add(p[..i]);
            set.Add(p);
        }
        foreach (var f in Db.Folders) Add(f);
        foreach (var e in Db.Events) { Add(e.Folder); foreach (var a in e.Attachments) Add(a.Folder); }
        foreach (var n in Db.Notes) Add(n.Folder);
        foreach (var l in Db.Links) if (l.Owner == "") Add(l.Folder);
        foreach (var a in Db.Files) Add(a.Folder);
        return set;
    }
    public static void AddFolder(string p)
    {
        p = CleanFolder(p);
        if (p.Length > 0 && !Db.Folders.Contains(p)) { Db.Folders.Add(p); Db.Folders.Sort(StringComparer.Ordinal); Touch(); }
    }
}

// 되돌리기 — 손대기 전의 그 항목만 찍어 두었다가 그 항목만 돌려놓는다.
// (예전에는 자료 전체를 찍어 두고 통째로 돌려서, 그사이에 바꾼 다른 것까지 사라졌다)
public sealed class Keep
{
    readonly List<(string id, Ev copy, List<Link> links)> before = new();
    readonly List<string> made = new();
    readonly List<(string att, string ev)> attached = new();
    readonly List<(string path, string ev, bool copy)> detached = new();
    public string What = "";
    public bool Used { get; private set; }      // 이미 되돌렸다 (알림 띠와 채팅·클로드가 같은 것을 두 번 되돌리지 않게)

    public static Keep Of(params Ev[] evs)
    {
        var k = new Keep();
        foreach (var e in evs) k.Before(e);
        return k;
    }
    public Keep Before(Ev e)
    {
        if (e != null && !made.Contains(e.Id) && !before.Any(b => b.id == e.Id))
            before.Add((e.Id, Store.Clone(e), Store.LinksOf(e.Id).ToList()));
        return this;
    }
    public Keep Made(Ev e) { if (e != null) made.Add(e.Id); return this; }
    public Keep Attached(IEnumerable<Att> atts, Ev e) { foreach (var a in atts) attached.Add((a.Id, e.Id)); return this; }
    // 뗀 파일이 지금 놓인 자리(path)에서 다시 붙인다
    public Keep Detached(string path, Ev e, bool copy) { if (!string.IsNullOrEmpty(path) && e != null) detached.Add((path, e.Id, copy)); return this; }
    Action also;                                 // 과제 밖의 것(설정)을 되돌리는 일
    public Keep Also(Action back) { also += back; return this; }
    public bool Empty => also == null && before.Count == 0 && made.Count == 0 && attached.Count == 0 && detached.Count == 0;

    static readonly System.Reflection.PropertyInfo[] Props = typeof(Ev).GetProperties().Where(p => p.CanWrite).ToArray();
    // 파일과 폴더에 관한 칸은 디스크의 지금 모습이 맞으므로 되돌리지 않는다
    static readonly HashSet<string> Live = new() { nameof(Ev.Attachments), nameof(Ev.FilesDir), nameof(Ev.FilesBase), nameof(Ev.FilesDirId), nameof(Ev.NoDir) };

    public void Back()
    {
        if (Used) return;
        Used = true;
        also?.Invoke();
        // 붙인 파일은 원래 자리로 (그대로 두면 폴더에 남아 다시 붙는다)
        foreach (var (aid, _) in attached) { var (a, ev) = Store.FindAtt(aid); if (a != null && ev != null) FileBox.Detach(a); }
        foreach (var id in made)
        {
            var e = Store.Get(id);
            if (e == null) continue;
            foreach (var a in e.Attachments.ToList()) FileBox.Detach(a);
            Store.Remove(e);
        }
        foreach (var g in detached.Where(x => File.Exists(x.path)).GroupBy(x => (x.ev, x.copy))) if (Store.Get(g.Key.ev) is { } to) FileBox.Attach(to, g.Select(x => x.path), g.Key.copy);
        foreach (var (id, copy, links) in before)
        {
            var now = Store.Get(id);
            if (now != null)
            {
                foreach (var p in Props) if (!Live.Contains(p.Name)) p.SetValue(now, p.GetValue(copy));
                Store.Updated(now);
            }
            else
            {
                var back = Store.Clone(copy);
                if (back.FilesDir != null && (!Directory.Exists(FileBox.DirOf(back)) || Store.Events.Any(o => o.FilesDir == back.FilesDir))) back.FilesDir = back.FilesBase = back.FilesDirId = null;
                Store.Normalize(back);
                Store.Db.Events.Add(back);
                foreach (var l in links) if (!Store.Db.Links.Contains(l)) Store.Db.Links.Add(l);
                Store.Touch();
            }
        }
        FileBox.Tidy();
    }
}
