// 클래스룸 → 마감. 학교 계정의 Apps Script 웹 앱(gas/클래스룸)이 넘겨준 과제를 들인다.
// - 기한이 있는 과제: 클래스룸 날짜를 그대로 믿는다.
// - 기한이 없는데 안내문에 날짜가 적힌 과제: 안내문을 규칙(KoDate)으로 읽어 그 날짜로 들인다. AI 를 안 쓴다.
// - 그래도 날짜를 못 찾은 과제: "기한 없는 과제" 로 남겨 두고, 명령어 입력줄의 @ 로 골라 날짜를 붙인다.
// - 공지 글 속 날짜만 로컬 모델이 뽑는다(클래스룸/확인 필요).
using System.Net.Http;
using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace Seorap;

public sealed class NoDue { public string Key, Title, Course, Link, Text; }

public static class Classroom
{
    const string Root = "클래스룸", Check = "클래스룸/확인 필요";
    static readonly string[] DoneStates = { "TURNED_IN", "RETURNED" };
    static readonly Regex HintDate = new(@"(\d{1,2}\s*월\s*\d{1,2}\s*일|\d{1,2}\s*\/\s*\d{1,2}|\d{1,2}\.\s?\d{1,2}\.?\s*\(\s*[월화수목금토일]\s*\)|[월화수목금토일]요일|내일|모레|다음\s*주|이번\s*주|오늘)");
    static readonly Regex HintTask = new(@"(까지|마감|제출|시험|평가|수행|준비물|발표|가지고\s*오|가져오|챙겨)");

    public static bool On => Config() != null;
    public static bool Busy { get; private set; }
    public static event Action StatusChanged;
    public static List<NoDue> NoDueList = new();

    static JsonObject Config()
    {
        try
        {
            var f = Path.Combine(Store.DataDir, "classroom.json");
            if (!File.Exists(f)) return null;
            var c = JsonNode.Parse(File.ReadAllText(f)) as JsonObject;
            return c?["url"] != null && c?["secret"] != null ? c : null;
        }
        catch { return null; }
    }

    static JsonObject State()
    {
        if (Store.Settings["classroom"] is not JsonObject s) { s = new JsonObject(); Store.Settings["classroom"] = s; }
        if (s["imported"] is not JsonArray) s["imported"] = new JsonArray();
        if (s["seen"] is not JsonObject) s["seen"] = new JsonObject();
        return s;
    }

    public static void LoadNoDue()
    {
        NoDueList.Clear();
        if (State()["noDue"] is JsonArray a)
            foreach (var n in a)
                NoDueList.Add(new NoDue { Key = (string)n?["key"], Title = (string)n?["title"], Course = (string)n?["course"], Link = (string)n?["link"], Text = (string)n?["text"] });
        var imported = Imported();
        NoDueList.RemoveAll(x => x.Key == null || imported.Contains(x.Key));
    }

    static HashSet<string> Imported() => (State()["imported"] as JsonArray).Select(n => (string)n).Where(s => s != null).ToHashSet();
    static void MarkImported(string key)
    {
        var arr = (JsonArray)State()["imported"];
        if (!arr.Any(n => (string)n == key)) arr.Add(key);
    }

    public static string StatusLine()
    {
        if (!On) return "연결 안 됨 — data/classroom.json 에 웹 앱 주소와 비밀값을 넣으면 켜집니다.";
        if (Busy) return "가져오는 중…";
        if (State()["last"] is not JsonObject l) return "아직 한 번도 가져오지 않았습니다.";
        var at = DateTime.TryParse((string)l["at"], out var t) ? t.ToLocalTime().ToString("M/d HH:mm") : "?";
        var parts = new List<string> { "마지막 " + at };
        if (l["fetched"] != null)
            parts.Add("새 마감 " + (int?)l["made"] + " · 안내문 날짜 " + ((int?)l["guessed"] ?? 0) + " · 날짜 바뀜 " + (int?)l["moved"]
                + " · 제출 " + (int?)l["done"] + " · 공지에서 " + (int?)l["picked"] + " · 기한 없음 " + NoDueList.Count);
        if (l["noteSkip"] != null) parts.Add("공지 건너뜀: " + (string)l["noteSkip"]);
        var err = (string)l["error"];
        parts.Add(string.IsNullOrEmpty(err) ? "오류 없음" : "오류: " + err);
        return string.Join(" · ", parts);
    }
    public static bool LastFailed => State()["last"] is JsonObject l && !string.IsNullOrEmpty((string)l["error"]);

    // ── 가져오기 ──
    public static async Task Run(bool manual)
    {
        if (Busy || !On) return;
        Busy = true; StatusChanged?.Invoke();
        var last = new JsonObject { ["at"] = D.NowStamp(), ["made"] = 0, ["guessed"] = 0, ["moved"] = 0, ["done"] = 0, ["picked"] = 0, ["error"] = "" };
        try
        {
            var r = await FetchRetry();
            if (r == null || (bool?)r["ok"] != true)
            {
                last["error"] = (string)r?["error"] ?? "응답이 비었습니다";
                Log("클래스룸 가져오기 실패: " + last["error"]);
                if (manual) UI.Toast("클래스룸: " + last["error"]);
                return;
            }
            var work = r["work"] as JsonArray ?? new JsonArray();
            last["fetched"] = work.Count;
            if (r["errors"] is JsonArray errs && errs.Count > 0) last["error"] = string.Join(" / ", errs.Select(x => (string)x)).Truncate(300);
            ApplyWork(work, last);
            State()["last"] = last.DeepClone();
            Store.SaveSettings();

            await ApplyNotes(r["notes"] as JsonArray ?? new JsonArray(), last);
            int n = (int)last["made"] + (int)last["picked"];
            if (n > 0) UI.Toast("클래스룸에서 마감 " + n + "개를 들여왔습니다.");
            else if (manual) UI.Toast("클래스룸: 새로 들일 것이 없습니다.");
        }
        catch (Exception e)
        {
            last["error"] = e.Message;
            Log("클래스룸 오류: " + e.Message);
        }
        finally
        {
            State()["last"] = last;
            Store.SaveSettings();
            Busy = false; StatusChanged?.Invoke();
        }
    }

    // 잠에서 막 깬 노트북은 인터넷이 아직 없다 — 연결 자체가 안 될 때만 두 번 더 해 본다.
    static async Task<JsonNode> FetchRetry()
    {
        JsonNode r = null;
        foreach (var wait in new[] { 0, 20000, 60000 })
        {
            if (wait > 0) await Task.Delay(wait);
            bool net;
            (r, net) = await FetchOnce();
            if (!net) break;
        }
        return r;
    }
    static async Task<(JsonNode, bool net)> FetchOnce()
    {
        var cfg = Config();
        try
        {
            using var cts = new CancellationTokenSource(150000);
            var body = new JsonObject { ["secret"] = (string)cfg["secret"] }.ToJsonString();
            using var res = await Ai.Http.PostAsync((string)cfg["url"], new StringContent(body, Encoding.UTF8, "application/json"), cts.Token);
            var text = await res.Content.ReadAsStringAsync(cts.Token);
            try { return (JsonNode.Parse(text), false); }
            catch
            {
                bool login = Regex.IsMatch(text, @"accounts\.google\.com|ServiceLogin");
                return (new JsonObject { ["ok"] = false, ["error"] = login ? "웹 앱이 로그인을 요구합니다 (액세스를 \"모든 사용자\" 로)" : "JSON 이 아닌 응답 (HTTP " + (int)res.StatusCode + ")" }, false);
            }
        }
        catch (TaskCanceledException) { return (new JsonObject { ["ok"] = false, ["error"] = "응답 없음" }, false); }
        catch (Exception e) { return (new JsonObject { ["ok"] = false, ["error"] = e.Message }, true); }
    }

    // 수업 이름 → 서랍 폴더(과목). settings.courseFolders 에 적어 둔 대로. 없으면 예전처럼 클래스룸/수업이름.
    // 공지에서 뽑은 것(확인 필요)은 과목을 알면 그 과목 폴더로, 모르면 클래스룸/확인 필요.
    static string CourseFolder(string course, bool fromNotice)
    {
        if (Store.Settings["courseFolders"] is JsonObject m)
        {
            if (m[course] is JsonValue v && v.TryGetValue<string>(out var f) && f.Length > 0) return Store.CleanFolder(f);
            foreach (var kv in m)
                if (kv.Key.Length > 0 && (course.Contains(kv.Key) || kv.Key.Contains(course)) && kv.Value is JsonValue v2 && v2.TryGetValue<string>(out var f2)) return Store.CleanFolder(f2);
        }
        return fromNotice ? Check : Root + "/" + course.Replace('/', '-').Replace('\\', '-');
    }

    static Dictionary<string, Ev> ByKey() => Store.Events.Where(e => e.Source == "classroom" && e.SourceKey != null).GroupBy(e => e.SourceKey).ToDictionary(g => g.Key, g => g.First());

    internal static void ApplyWork(JsonArray list, JsonObject last)
    {
        var today = D.TodayIso;
        var have = ByKey();
        var imported = Imported();
        var noDue = new List<NoDue>();
        foreach (var w in list)
        {
            string id = (string)w["id"], courseId = (string)w["courseId"], course = (string)w["course"] ?? "", title = (string)w["title"] ?? "";
            string due = (string)w["due"], state = (string)w["state"] ?? "", text = (string)w["text"] ?? "", link = (string)w["link"] ?? "";
            var key = "w:" + courseId + "/" + id;
            string date = due != null && due.Length >= 10 ? due[..10] : null;
            bool guessed = false;
            if (date == null)
            {
                date = DateFromText(text, (string)w["created"] ?? (string)w["updated"]);
                guessed = date != null;
            }
            var src = new Src
            {
                Course = course, Title = title, Text = text, Link = link, Late = (bool?)w["late"] ?? false,
                Files = Files(w["materials"]), Mine = Files(w["files"]),
                Note = guessed ? "클래스룸에 기한이 없어 안내문에 적힌 날짜로 넣었습니다." : null,
            };

            if (have.TryGetValue(key, out var ev))
            {
                Refresh(ev, date, state, src, last);
                MarkImported(key);
                continue;
            }
            if (imported.Contains(key)) continue;                     // 서랍에서 지운 것 — 되살리지 않는다
            if (date == null)
            {
                if (!DoneStates.Contains(state)) noDue.Add(new NoDue { Key = key, Title = title, Course = course, Link = link, Text = text });
                continue;
            }
            if (string.CompareOrdinal(date, today) < 0) continue;     // 이미 지난 과제는 처음부터 안 들인다
            var folder = CourseFolder(course, false);
            Store.AddFolder(folder);
            var made = new Ev
            {
                Title = title.Length > 0 ? title : "(제목 없는 과제)", Date = date, Folder = folder,
                Body = "", Done = DoneStates.Contains(state),
                Source = "classroom", SourceKey = key, SourceDate = date, SourceState = state,
            };
            src.ApplyTo(made);
            Store.Create(made);
            MarkImported(key);
            last["made"] = (int)last["made"] + 1;
            if (guessed) last["guessed"] = (int)last["guessed"] + 1;
        }
        NoDueList = noDue;
        var arr = new JsonArray();
        foreach (var x in noDue) arr.Add(new JsonObject { ["key"] = x.Key, ["title"] = x.Title, ["course"] = x.Course, ["link"] = x.Link, ["text"] = x.Text });
        State()["noDue"] = arr;
    }

    // 과제 안내문에서 마감 날짜 찾기. "까지·마감·제출" 바로 앞의 날짜를 먼저, 날짜가 하나뿐이면 그것.
    public static string DateFromText(string text, string updated)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        var bas = DateTime.TryParse(updated, out var u) ? DateOnly.FromDateTime(u.ToLocalTime()) : D.Today;
        // 올라온 날보다 앞이거나 다섯 달 넘게 뒤면 잘못 읽은 것(해가 넘어간 것)으로 본다
        var found = KoDate.FindAll(text, bas).Where(x => x.date >= bas.AddDays(-1) && x.date <= bas.AddDays(150)).ToList();
        if (found.Count == 0) return null;
        foreach (var (d, bit) in found)
        {
            int at = text.IndexOf(bit, StringComparison.Ordinal);
            if (at < 0) continue;
            var after = text.Substring(at + bit.Length, Math.Min(12, text.Length - at - bit.Length));
            if (Regex.IsMatch(after, "까지|마감|제출|due", RegexOptions.IgnoreCase)) return D.Iso(d);
        }
        return found.Count == 1 ? D.Iso(found[0].date) : null;
    }

    // 사람이 손댄 것은 덮지 않는다: 날짜는 ev.date == sourceDate 일 때만, 끝냄은 제출 상태가 바뀐 순간에만.
    static void Refresh(Ev ev, string date, string state, Src src, JsonObject last)
    {
        bool ch = src.ApplyTo(ev);
        if (date != null && date != ev.SourceDate)
        {
            if (ev.Date == ev.SourceDate) { ev.Date = date; last["moved"] = (int)last["moved"] + 1; }
            ev.SourceDate = date; ch = true;
        }
        if (state != (ev.SourceState ?? ""))
        {
            bool was = DoneStates.Contains(ev.SourceState), now = DoneStates.Contains(state);
            ev.SourceState = state; ch = true;
            if (was != now) { ev.Done = now; if (now) last["done"] = (int)last["done"] + 1; }
        }
        if (ch) Store.Updated(ev);
    }

    // 클래스룸 쪽 정보 한 묶음. 마감에 옮겨 적을 때 바뀐 게 있는지 돌려준다.
    // 안내문·자료·내가 낸 파일·링크는 언제나 클래스룸을 따른다(메모 칸과 따로라 사람 것을 덮지 않는다).
    // 제목은 사람이 바꾸지 않았을 때만(지금 제목 == 마지막으로 받은 제목) 따라간다.
    sealed class Src
    {
        public string Kind = "work", Course, Title, Text, Link, Note, Phrase;
        public bool Late;
        public List<SrcFile> Files, Mine;     // null = 이번 응답에 없음(예전 웹 앱) → 그대로 둔다

        public bool ApplyTo(Ev ev)
        {
            bool ch = false;
            void Set(Func<string> get, Action<string> set, string v) { if (v != null && get() != v) { set(v); ch = true; } }
            Set(() => ev.SourceKind, x => ev.SourceKind = x, Kind);
            Set(() => ev.SourceCourse, x => ev.SourceCourse = x, Course);
            Set(() => ev.SourceLink, x => ev.SourceLink = x, string.IsNullOrEmpty(Link) ? null : Link);
            // 예전 웹 앱은 안내문을 400자 한 줄로 잘라 보냈다 — 더 긴 것을 받으면 바꾼다
            if (!string.IsNullOrEmpty(Text)) Set(() => ev.SourceText, x => ev.SourceText = x, Text);
            Set(() => ev.SourcePhrase, x => ev.SourcePhrase = x, Note ?? Phrase);
            if (ev.SourceLate != Late && Files != null) { ev.SourceLate = Late; ch = true; }
            if (Files != null && Sig(ev.SourceFiles) != Sig(Files)) { ev.SourceFiles = Files; ch = true; }
            if (Mine != null && Sig(ev.SourceMine) != Sig(Mine)) { ev.SourceMine = Mine; ch = true; }
            if (!string.IsNullOrEmpty(Title))
            {
                if (ev.SourceTitle != null && ev.Title == ev.SourceTitle && ev.Title != Title) { ev.Title = Title; ch = true; }
                Set(() => ev.SourceTitle, x => ev.SourceTitle = x, Title);
            }
            return ch;
        }
        static string Sig(List<SrcFile> l) => l == null ? "" : string.Join("\n", l.Select(f => f.Kind + "|" + f.Title + "|" + f.Url));
    }

    static List<SrcFile> Files(JsonNode arr) => arr is JsonArray a
        ? a.Select(m => new SrcFile { Kind = (string)m?["kind"] ?? "link", Title = (string)m?["title"] ?? "", Url = (string)m?["url"] ?? "" }).Where(f => f.Url.Length > 0).ToList()
        : null;

    /* 예전에는 클래스룸 정보를 메모(Body)에 글로 적었다 — "[클래스룸에서 열기](주소) > 한 줄 안내문",
       공지는 "**확인 필요** … - 수업: … - 공지에 적힌 말: …". 이제 따로 칸에 두고 마감 화면의
       "클래스룸" 칸에 보여 준다. 메모에서 그 부분만 걷어 내고, 사람이 덧붙인 줄은 남긴다. */
    public static void Migrate()
    {
        foreach (var ev in Store.Events.Where(e => e.Source == "classroom").ToList())
        {
            var body = (ev.Body ?? "").Replace("\r\n", "\n");
            if (body.Length == 0) continue;
            var lines = body.Split('\n').ToList();
            bool ch = false;
            if (body.StartsWith("확인 필요 — 공지 글에서"))
            {
                // 네이티브판이 잠깐 쓰던 꼴: 확인 필요 … / 수업: / 공지에 적힌 말: / 공지 열기: / (빈 줄) / 공지 글
                ev.SourceKind = "notice";
                var rest = new List<string>();
                bool afterBlank = false;
                foreach (var l in lines.Skip(1))
                {
                    if (l.StartsWith("수업: ")) ev.SourceCourse = l[4..].Trim();
                    else if (l.StartsWith("공지에 적힌 말: ")) ev.SourcePhrase = l.Trim();
                    else if (l.StartsWith("공지 열기: ")) ev.SourceLink = l[6..].Trim();
                    else if (l.Trim().Length == 0) afterBlank = rest.Count == 0 ? true : afterBlank;
                    else if (afterBlank) rest.Add(l);
                }
                ev.SourceText ??= string.Join("\n", rest).Trim();
                lines.Clear();
                ch = true;
            }
            else if (body.StartsWith("**확인 필요**"))
            {
                var link = Regex.Match(body, @"\]\((https?://[^)\s]+)\)");
                var course = Regex.Match(body, @"(?m)^- 수업: (.+)$");
                var phrase = Regex.Match(body, "(?m)^- 공지에 적힌 말: \"(.*)\"\\s*$");
                var quote = lines.FirstOrDefault(l => l.StartsWith("> "));
                ev.SourceKind = "notice";
                if (link.Success) ev.SourceLink = link.Groups[1].Value;
                if (course.Success) ev.SourceCourse = course.Groups[1].Value.Trim();
                if (phrase.Success) ev.SourcePhrase = "공지에 적힌 말: \"" + phrase.Groups[1].Value.Trim() + "\"";
                if (quote != null) ev.SourceText ??= quote[2..].Trim();
                // 공지 머리 줄들(확인 필요 · - 수업 · - 공지에 적힌 말 · - 공지 열기 · > 인용)만 뺀다
                lines = lines.Where(l => !(l.StartsWith("**확인 필요**") || l.StartsWith("- 수업: ") || l.StartsWith("- 공지에 적힌 말: ")
                    || l.StartsWith("- [클래스룸에서 공지 열기]") || l.StartsWith("> "))).ToList();
                ch = true;
            }
            else if (lines[0].StartsWith("[클래스룸에서 열기](") || lines[0].StartsWith("클래스룸에서 열기: "))
            {
                var m = Regex.Match(lines[0], @"(https?://[^)\s]+)");
                if (m.Success) ev.SourceLink ??= m.Groups[1].Value;
                ev.SourceKind ??= "work";
                lines.RemoveAt(0);
                if (lines.Count > 0 && lines[0].StartsWith("※ ")) { ev.SourcePhrase ??= lines[0][2..].Trim(); lines.RemoveAt(0); }
                while (lines.Count > 0 && lines[0].Trim().Length == 0) lines.RemoveAt(0);
                if (lines.Count > 0 && lines[0].StartsWith("> ")) { ev.SourceText ??= lines[0][2..].Trim(); lines.RemoveAt(0); }
                else if (body.StartsWith("클래스룸에서 열기: ")) { ev.SourceText ??= string.Join("\n", lines).Trim(); lines.Clear(); }
                ch = true;
            }
            if (!ch) continue;
            ev.Body = string.Join("\n", lines).Trim();
            Store.Updated(ev);
        }
    }

    // 명령어 입력줄의 @ 로 고른 기한 없는 과제를 마감으로 들인다.
    public static Ev Adopt(NoDue x, string date, string titleOverride, string folderOverride)
    {
        var folder = folderOverride?.Length > 0 ? folderOverride : CourseFolder(x.Course ?? "", false);
        Store.AddFolder(folder);
        var ev = Store.Create(new Ev
        {
            Title = titleOverride?.Length > 0 ? titleOverride : x.Title, Date = date, Folder = folder,
            Body = "", Source = "classroom", SourceKey = x.Key, SourceDate = date, SourceState = "",
            SourceKind = "work", SourceCourse = x.Course, SourceTitle = x.Title, SourceText = x.Text, SourceLink = string.IsNullOrEmpty(x.Link) ? null : x.Link,
        });
        MarkImported(x.Key);
        NoDueList.Remove(x);
        if (State()["noDue"] is JsonArray a) { var hit = a.FirstOrDefault(n => (string)n?["key"] == x.Key); if (hit != null) a.Remove(hit); }
        Store.SaveSettings();
        return ev;
    }

    // ── 공지 ──
    static async Task ApplyNotes(JsonArray notes, JsonObject last)
    {
        var seen = (JsonObject)State()["seen"];
        var fresh = notes.Where(n => (string)seen[(string)n["id"]] != (string)n["updated"]).ToList();
        var live = notes.Select(n => (string)n["id"]).ToHashSet();
        foreach (var k in seen.Select(p => p.Key).ToList()) if (!live.Contains(k)) seen.Remove(k);
        if (fresh.Count == 0) return;
        var models = await Ai.Models();
        if (models == null || models.Count == 0) { last["noteSkip"] = models == null ? "Ollama 꺼짐" : "모델 없음"; return; }
        var today = D.TodayIso;
        foreach (var n in fresh)
        {
            string nid = (string)n["id"], upd = (string)n["updated"], text = (string)n["text"] ?? "", course = (string)n["course"] ?? "";
            if (!(HintDate.IsMatch(text) && HintTask.IsMatch(text))) { seen[nid] = upd; continue; }
            var posted = DateTime.TryParse((string)n["posted"] ?? upd, out var p) ? DateOnly.FromDateTime(p.ToLocalTime()) : D.Today;
            List<JsonObject> items;
            try { items = await Ai.Extract(text, posted); }
            catch (Exception e) { last["error"] = "공지 읽기: " + e.Message; continue; }
            seen[nid] = upd;
            var have = ByKey();
            var imported = Imported();
            foreach (var it in items.Take(5))
            {
                var date = CheckDate(it, posted, text);
                if (date == null || string.CompareOrdinal(date, today) < 0) continue;
                var key = "a:" + (string)n["courseId"] + "/" + nid + "@" + date;
                if (imported.Contains(key) || have.ContainsKey(key)) continue;
                var nf = CourseFolder(course, true);
                Store.AddFolder(nf);
                var made = new Ev
                {
                    Title = "[" + ShortCourse(course) + "] " + ((string)it["title"] ?? "공지의 날짜").Trim().Truncate(80),
                    Date = date, Folder = nf, Source = "classroom", SourceKey = key, SourceDate = date, Body = "",
                };
                new Src
                {
                    Kind = "notice", Course = course, Text = text.Trim(), Link = (string)n["link"],
                    Phrase = "공지에 적힌 말: \"" + ((string)it["phrase"] ?? "").Trim() + "\"", Files = Files(n["materials"]),
                }.ApplyTo(made);
                Store.Create(made);
                MarkImported(key);
                last["picked"] = (int)last["picked"] + 1;
            }
            Store.SaveSettings();
        }
    }

    /* 모델 날짜를 그대로 믿지 않는다. 날짜 조각을 공지가 올라온 날 기준으로 다시 읽는다.
       phrase 에 날짜 조각이 있으면 모델 날짜가 그중 하나일 때만 그대로, 아니면 마지막 조각.
       phrase 에 없고 공지 전체에 날짜가 하나뿐이면 그것. 공지보다 앞이거나 넉 달 넘게 뒤면 버린다. */
    static string CheckDate(JsonObject it, DateOnly bas, string text)
    {
        var viaModel = D.IsIso((string)it["date"]) ? (string)it["date"] : null;
        var found = KoDate.FindAll((string)it["phrase"] ?? "", bas).Select(x => D.Iso(x.date)).ToList();
        var whole = KoDate.FindAll(text, bas).Select(x => D.Iso(x.date)).ToList();
        var d = viaModel;
        if (found.Count > 0) { if (!found.Contains(viaModel)) d = found[^1]; }
        else if (whole.Count == 1) d = whole[0];
        if (d == null) return null;
        var dd = D.Parse(d);
        if (dd < bas || dd > bas.AddDays(120)) return null;
        return d;
    }

    static string ShortCourse(string c)
    {
        var s = Regex.Replace(c, @"\d{4}\s*(학년도)?\.?", "");
        s = Regex.Replace(s, @"\[[^\]]*\]|\([^)]*\)", "");
        s = Regex.Replace(s, @"\d+기_?|_", " ");
        s = Regex.Replace(s, @"\s+", " ").Trim();
        return (s.Length > 0 ? s : c).Truncate(16);
    }

    public static void Log(string line)
    {
        try { File.AppendAllText(Path.Combine(Store.DataDir, "기록.txt"), DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "  " + line + Environment.NewLine); } catch { }
    }
}

public static class StrExt
{
    public static string Truncate(this string s, int n) => s == null ? "" : s.Length <= n ? s : s[..n];
}
