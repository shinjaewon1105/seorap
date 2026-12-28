// 켜져 있는 서랍에 밖에서 일을 시키는 통로 — 이 컴퓨터의 이 사용자만 쓸 수 있는 이름 붙은 파이프.
// 한 줄에 JSON 하나를 보내면 한 줄로 답한다. 클로드(MCP·스킬)와 탐색기의 보내기가 쓴다.
//   {"cmd":"add","title":"물리 보고서","date":"금요일","files":["C:\\…"]}  →  {"ok":true,"item":{…}}
// 고친 것은 앱 화면에 알림 띠로 뜨고 거기서 되돌릴 수 있다.
using System.IO.Pipes;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Seorap;

public static class Api
{
    public static string Id = "main";
    static string Name => "Seorap." + Id;
    static readonly JsonSerializerOptions Plain = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
    static readonly Stack<Keep> undo = new();

    public static void Start() => Task.Run(async () =>
    {
        while (true)
        {
            try
            {
                var s = new NamedPipeServerStream(Name, PipeDirection.InOut, NamedPipeServerStream.MaxAllowedServerInstances, PipeTransmissionMode.Byte, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
                await s.WaitForConnectionAsync();
                _ = Serve(s);
            }
            catch (Exception e) { Classroom.Log("통로 열기 실패: " + e.Message); await Task.Delay(3000); }
        }
    });
    static async Task Serve(NamedPipeServerStream s)
    {
        using (s)
            try
            {
                using var r = new StreamReader(s, new UTF8Encoding(false), false, 4096, true);
                while (await r.ReadLineAsync() is { } line)
                {
                    if (line.Trim().Length == 0) continue;
                    JsonObject res;
                    try { var req = JsonNode.Parse(line.TrimStart('\uFEFF')) as JsonObject ?? throw new ApiError("JSON 한 줄을 보내 주세요"); res = UI.Call(() => Do(req)); }
                    catch (ApiError e) { res = e.Json(); }
                    catch (Exception e) { res = new JsonObject { ["ok"] = false, ["error"] = e.Message }; }
                    await s.WriteAsync(Encoding.UTF8.GetBytes(res.ToJsonString(Plain) + "\n"));
                    await s.FlushAsync();
                }
            }
            catch (IOException) { }
            catch (Exception e) { Classroom.Log("통로 오류: " + e.Message); }
    }

    // 다른 서랍 프로세스에 한 줄 보내기 (보내기 메뉴로 켜졌을 때)
    public static bool Send(JsonObject req, int waitMs = 4000)
    {
        try
        {
            using var c = new NamedPipeClientStream(".", Name, PipeDirection.InOut, PipeOptions.CurrentUserOnly);
            c.Connect(waitMs);
            c.Write(Encoding.UTF8.GetBytes(req.ToJsonString(Plain) + "\n")); c.Flush();
            using var r = new StreamReader(c, new UTF8Encoding(false));
            return r.ReadLine() != null;
        }
        catch { return false; }
    }

    sealed class ApiError : Exception
    {
        readonly List<Ev> near;
        public ApiError(string m, IEnumerable<Ev> near = null) : base(m) => this.near = near?.Take(8).ToList();
        public JsonObject Json() { var o = new JsonObject { ["ok"] = false, ["error"] = Message }; if (near?.Count > 0) o["candidates"] = new JsonArray(near.Select(e => (JsonNode)Brief(e)).ToArray()); return o; }
    }

    // ── 보여 주기 ──
    static JsonObject Brief(Ev e, string date = null)
    {
        date ??= e.Date;
        var o = new JsonObject { ["id"] = e.Id, ["kind"] = Store.IsDeadline(e) ? "과제" : "일정", ["title"] = e.Title, ["date"] = date, ["weekday"] = D.WdName(D.Parse(date)), ["days_left"] = D.DaysLeft(date), ["subject"] = e.Folder };
        if (Store.IsDeadline(e)) o["done"] = Store.IsDone(e, date);
        if (Recur.IsRepeating(e)) o["repeat"] = HomeScreen.RepeatName(e.Repeat.Freq, e.Repeat.Freq == "weekly" ? e.Repeat.Weekdays : null, e.Repeat.Until);
        if (e.Attachments.Count > 0) o["files"] = e.Attachments.Count;
        return o;
    }
    static JsonObject Full(Ev e)
    {
        var o = Brief(e);
        o["memo"] = e.Body;
        o["folder"] = FileBox.DirOf(e);
        o["files"] = new JsonArray(FileBox.Shown(e).Select(a => { var f = new JsonObject { ["name"] = a.Name, ["path"] = Store.AttPath(a) }; if (a.Missing) f["missing"] = true; else if (!FileBox.Inside(Store.AttPath(a))) f["waiting_to_move"] = true; return (JsonNode)f; }).ToArray());
        var l = Store.LinksOf(e.Id);
        if (l.Count > 0) o["links"] = new JsonArray(l.Select(x => (JsonNode)new JsonObject { ["title"] = Store.LinkLabel(x), ["url"] = x.Url }).ToArray());
        if (!string.IsNullOrWhiteSpace(e.SourceText)) o["notice"] = e.SourceText;
        return o;
    }

    // ── 받은 값 읽기 ──
    static string S(JsonObject q, string k) => q[k] is JsonValue v ? v.TryGetValue<string>(out var s) ? s : v.ToString() : null;
    static bool? B(JsonObject q, string k) => q[k] is JsonValue v ? v.TryGetValue<bool>(out var b) ? b : v.TryGetValue<string>(out var s) ? s is "true" or "1" : null : null;
    static List<string> L(JsonObject q, string k) => q[k] is JsonArray a ? a.Select(x => (string)x).Where(x => !string.IsNullOrWhiteSpace(x)).ToList() : S(q, k) is { Length: > 0 } s ? new() { s } : new();
    static string Date(string s)
    {
        if (string.IsNullOrWhiteSpace(s)) return null;
        s = s.Trim();
        if (D.IsIso(s)) return s;
        var d = KoDate.Resolve(s, D.Today) ?? KoDate.Token(s.Replace(" ", ""), null, out _);
        return d.HasValue ? D.Iso(d.Value) : throw new ApiError("날짜를 못 읽었어요: " + s + " (2026-12-29 나 '다음 주 화요일' 처럼)");
    }
    static string Subject(string s, string title)
    {
        if (string.IsNullOrWhiteSpace(s)) return Subjects.Guess(title);
        s = Store.CleanFolder(s);
        return Store.AllFolders().FirstOrDefault(f => f == s || Store.LeafOf(f) == s) ?? (Subjects.Map(s, "") is { Length: > 0 } m ? m : s);
    }
    static Ev Find(JsonObject q)
    {
        var id = (S(q, "id") ?? S(q, "item") ?? S(q, "query") ?? "").Trim();
        if (id.Length == 0) throw new ApiError("어느 과제인지 id 나 제목을 주세요");
        var e = Store.Get(id) ?? (id.Length >= 5 ? Store.Events.FirstOrDefault(x => x.Id.EndsWith(id, StringComparison.Ordinal)) : null);
        if (e != null) return e;
        var same = Store.Events.Where(x => string.Equals(x.Title.Trim(), id, StringComparison.OrdinalIgnoreCase)).ToList();
        if (same.Count == 0) { var w = id.Split(' ', StringSplitOptions.RemoveEmptyEntries); same = Store.Events.Where(x => w.All(y => (x.Title + " " + x.Folder).Contains(y, StringComparison.OrdinalIgnoreCase))).ToList(); }
        if (same.Count > 1 && same.Where(x => Store.IsDeadline(x) ? !Store.IsDone(x, x.Date) : D.DaysLeft(x.Date) >= 0).ToList() is { Count: 1 } open) same = open;
        return same.Count == 1 ? same[0] : throw new ApiError(same.Count == 0 ? "‘" + id + "’에 맞는 과제나 일정이 없어요" : "‘" + id + "’에 맞는 것이 여러 개예요. id 로 골라 주세요", same.OrderByDescending(x => x.Date, StringComparer.Ordinal));
    }
    // 붙은 파일 하나 — id, 이름, 경로, 이름 일부
    static Att Att_(Ev e, string name)
    {
        var hit = e.Attachments.Where(a => a.Id == name || string.Equals(a.Name, name, StringComparison.OrdinalIgnoreCase) || string.Equals(Store.AttPath(a), name.Replace('/', '\\'), StringComparison.OrdinalIgnoreCase)).ToList();
        if (hit.Count == 0) hit = e.Attachments.Where(a => name.Length > 1 && a.Name.Contains(name, StringComparison.OrdinalIgnoreCase)).ToList();
        return hit.Count == 1 ? hit[0] : throw new ApiError((hit.Count == 0 ? "그런 파일이 안 붙어 있어요: " : "여러 개가 맞아요: ") + name + " — 붙은 파일: " + string.Join(", ", e.Attachments.Select(a => a.Name)));
    }
    static string Detach(Ev e, Att a, Keep k)
    {
        bool copy = a.Copied == true;
        var to = FileBox.Detach(a) ?? throw new ApiError("파일이 열려 있어서 못 뗐어요: " + a.Name);
        k.Detached(to, e, copy);
        return to;
    }
    static List<string> Files(JsonObject q)
    {
        var l = L(q, "files");
        var gone = l.Where(p => !File.Exists(p) && !Directory.Exists(p)).ToList();
        if (gone.Count > 0) throw new ApiError("파일이 없어요: " + string.Join(", ", gone));
        return l.Select(Path.GetFullPath).ToList();
    }

    static void Push(Keep k, string what) { if (k.Empty) return; k.What = what; undo.Push(k); while (undo.Count > 40) { var a = undo.ToArray(); undo.Clear(); foreach (var x in a.Take(30).Reverse()) undo.Push(x); } }
    static void Tell(string msg, Keep k) { if (Store.Testing && UI.Main == null) return; UI.Toast(msg, k.Empty ? null : "되돌리기", k.Back); }
    static JsonObject Ok(Ev e, string did) { var o = new JsonObject { ["ok"] = true }; if (did != null) o["did"] = did; if (e != null) o["item"] = Full(e); return o; }

    // ── 할 일 ──
    public static JsonObject Do(JsonObject q)
    {
        switch (S(q, "cmd") ?? "")
        {
            case "status":
                return new JsonObject { ["ok"] = true, ["app"] = "서랍", ["open"] = Store.Items(true).Count(d => !d.Done), ["events"] = Store.Items(false).Count, ["files_root"] = FileBox.Root, ["data_dir"] = Store.DataDir, ["today"] = D.TodayIso, ["found"] = Finds.Items.Count };
            case "list":
            {
                var words = (S(q, "query") ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries); bool all = B(q, "all") == true; var kind = S(q, "kind");
                bool Hit(Ev e) => words.All(w => (e.Title + " " + e.Folder + " " + e.Body).Contains(w, StringComparison.OrdinalIgnoreCase)) && (string.IsNullOrEmpty(kind) || (kind is "일정" or "event") != Store.IsDeadline(e));
                var l = all ? Store.Events.Where(Hit).OrderBy(e => e.Date, StringComparer.Ordinal).Select(e => Brief(e))
                    : Store.Items(true).Where(d => !d.Done).Concat(Store.Items(false)).Where(d => Hit(d.Ev)).OrderBy(d => d.Date, StringComparer.Ordinal).Select(d => Brief(d.Ev, d.Date));
                var arr = l.Take(300).ToList();
                return new JsonObject { ["ok"] = true, ["count"] = arr.Count, ["items"] = new JsonArray(arr.Select(x => (JsonNode)x).ToArray()) };
            }
            case "show": return Ok(Find(q), null);
            case "folders":
                return new JsonObject { ["ok"] = true, ["root"] = FileBox.Root, ["subjects"] = new JsonArray(Store.AllFolders().Select(f => (JsonNode)new JsonObject { ["name"] = f, ["items"] = Store.Events.Count(e => e.Folder == f) }).ToArray()) };
            case "add":
            {
                Cmd c;
                if (S(q, "text") is { Length: > 0 } text)
                {
                    c = Command.Parse(text);
                    if (!c.DateGiven && S(q, "date") == null) throw new ApiError("날짜가 없어요");
                    if (!c.FolderGiven && !c.IsEvent) c.Folder = Subjects.Guess(c.Title);
                }
                else c = new Cmd { Title = (S(q, "title") ?? "").Trim(), Body = "", Folder = "" };
                if (S(q, "title") is { Length: > 0 } t) c.Title = t.Trim();
                if (c.Title.Length == 0) throw new ApiError("제목이 없어요");
                if (Date(S(q, "date")) is { } d) { c.Date = d; c.DateGiven = true; }
                if (c.Date == null) throw new ApiError("날짜가 없어요");
                if (S(q, "kind") is { Length: > 0 } k) c.IsEvent = k is "일정" or "event";
                if (S(q, "subject") is { Length: > 0 } sj) c.Folder = Subject(sj, c.Title); else if (string.IsNullOrEmpty(c.Folder) && !c.IsEvent) c.Folder = Subjects.Guess(c.Title);
                if (S(q, "memo") is { Length: > 0 } memo) c.Body = memo;
                var files = Files(q);
                var (ev, made) = Act.Add(c);
                var keep = new Keep(); if (made) keep.Made(ev);
                var did = made ? "넣었어요" : "이미 있어요";
                if (files.Count > 0) { var added = FileBox.Attach(ev, files, B(q, "copy") == true); if (added.Count > 0) { keep.Attached(added, ev); did += ", 파일 " + added.Count + "개를 붙였어요"; } }
                Push(keep, Act.Name(ev) + " 넣은 것");
                if (!keep.Empty) Tell("클로드가 " + did + " — " + Act.Name(ev), keep);
                return Ok(ev, did);
            }
            case "update":
            {
                var e = Find(q); var keep = Keep.Of(e); var did = new List<string>();
                if (S(q, "title") is { Length: > 0 } t && t.Trim() != e.Title) { e.Title = t.Trim(); did.Add("제목"); }
                if (Date(S(q, "date")) is { } d && d != e.Date) { e.Date = d; did.Add("날짜"); }
                if (S(q, "subject") is { } sj) { var f = sj.Trim().Length == 0 ? "" : Subject(sj, e.Title); if (f != e.Folder) { e.Folder = f; if (f.Length > 0) Store.AddFolder(f); did.Add("과목"); } }
                if (S(q, "kind") is { Length: > 0 } k) { var kind = k is "일정" or "event" ? "event" : "deadline"; if (kind != e.Kind) { e.Kind = kind; did.Add("종류"); } }
                if (S(q, "memo") is { } memo && memo != e.Body) { e.Body = memo; did.Add("메모"); }
                if (S(q, "append") is { Length: > 0 } ap) { e.Body = (e.Body.TrimEnd() + "\n" + ap).Trim(); did.Add("메모"); }
                if (B(q, "done") is { } done && Store.IsDeadline(e)) { var occ = NextOcc(e); if (Store.IsDone(e, occ) != done) { Store.SetDone(e, occ, done); did.Add(done ? "끝냄" : "안 끝냄"); } }
                if (did.Count == 0) return Ok(e, "바뀐 것이 없어요");
                Store.Updated(e); FileBox.Tidy();
                Push(keep, Act.Name(e) + " 고친 것"); Tell("클로드가 고쳤어요 — " + Act.Name(e) + " (" + string.Join(", ", did) + ")", keep);
                return Ok(e, did.Count == 1 && did[0] == "끝냄" ? "끝낸 것으로 표시했어요" : did.Count == 1 && did[0] == "안 끝냄" ? "안 끝낸 것으로 되돌렸어요" : "고쳤어요 (" + string.Join(", ", did) + ")");
            }
            case "delete":
            {
                var e = Find(q); var keep = Keep.Of(e); var info = Full(e);
                Store.Remove(e); FileBox.Tidy();
                Push(keep, Act.Name(e) + " 지운 것"); Tell("클로드가 지웠어요 — " + Act.Name(e), keep);
                return new JsonObject { ["ok"] = true, ["did"] = "지웠어요" + (e.Attachments?.Count > 0 ? ". 파일은 서랍 파일 폴더에 남아 있어요" : ""), ["item"] = info };
            }
            case "attach":
            {
                var e = Find(q); var files = Files(q);
                if (files.Count == 0) throw new ApiError("붙일 파일이 없어요");
                var old = L(q, "remove").Select(n => Att_(e, n)).Distinct().ToList();      // 새 판으로 바꾸기 — 하나라도 못 찾으면 아무것도 안 바꾼다
                var keep = new Keep();
                foreach (var a in old) Detach(e, a, keep);
                var added = FileBox.Attach(e, files, B(q, "copy") == true);
                if (added.Count == 0 && old.Count == 0) return Ok(e, "이미 붙어 있어요");
                keep.Attached(added, e);
                Push(keep, Act.Name(e) + "에 붙인 파일"); Tell("클로드가 붙였어요 — " + string.Join(", ", added.Take(2).Select(a => a.Name)) + (added.Count > 2 ? " 등 " + added.Count + "개" : "") + " → " + Act.Name(e), keep);
                return Ok(e, (old.Count > 0 ? "예전 파일 " + old.Count + "개를 떼고 " : "") + "파일 " + added.Count + "개를 붙였어요");
            }
            case "detach":
            {
                var e = Find(q); var names = L(q, "file").Concat(L(q, "files")).ToList();
                if (names.Count == 0) throw new ApiError("뗄 파일 이름을 주세요. 붙은 파일: " + string.Join(", ", e.Attachments.Select(a => a.Name)));
                var hit = names.Select(n => Att_(e, n)).Distinct().ToList();
                var keep = new Keep(); var went = new JsonArray();
                foreach (var a in hit) { var to = Detach(e, a, keep); if (to.Length > 0) went.Add((JsonNode)JsonValue.Create(to)); }
                FileBox.Tidy();
                Push(keep, Act.Name(e) + "에서 뗀 파일"); Tell("클로드가 뗐어요 — " + string.Join(", ", hit.Take(2).Select(a => a.Name)) + (hit.Count > 2 ? " 등 " + hit.Count + "개" : ""), keep);
                var o = Ok(e, "뗐어요"); if (went.Count > 0) o["moved_to"] = went;
                return o;
            }
            case "link":
            {
                var e = Find(q); var url = S(q, "url");
                if (string.IsNullOrWhiteSpace(url)) throw new ApiError("주소가 없어요");
                if (Store.LinksOf(e.Id).Any(x => x.Url == url)) return Ok(e, "이미 있어요");
                Store.CreateLink(url, S(q, "title") ?? "", e.Folder, e.Id);
                return Ok(e, "링크를 달았어요");
            }
            // 과목 이름을 바꾸거나, 이미 있는 과목에 합친다. 과제 폴더도 함께 옮겨진다.
            case "subject":
            {
                string from = Store.CleanFolder(S(q, "from") ?? ""), to = Store.CleanFolder(S(q, "to") ?? ""); var all = Store.AllFolders();
                if (from.Length == 0 || to.Length == 0) throw new ApiError("from 과 to 에 과목 이름을 주세요");
                if (!all.Contains(from)) throw new ApiError("그런 과목이 없어요: " + from + " — 있는 과목: " + string.Join(", ", all));
                if (from == to) return new JsonObject { ["ok"] = true, ["did"] = "바뀐 것이 없어요" };
                var mine = Store.Events.Where(e => e.Folder == from || e.Folder.StartsWith(from + "/", StringComparison.Ordinal)).ToList();
                var keep = Keep.Of(mine.ToArray()); bool merge = all.Contains(to);
                // 클래스룸 수업 이름으로 된 과목이면, 앞으로 그 수업에서 오는 과제도 새 과목으로 오게 적어 둔다
                foreach (var course in mine.Select(e => e.SourceCourse).Where(c => !string.IsNullOrEmpty(c)).Distinct())
                    if (from.StartsWith("클래스룸/", StringComparison.Ordinal))
                    {
                        if (Store.Settings["courseFolders"] is not JsonObject map) Store.Settings["courseFolders"] = map = new JsonObject();
                        var was = map[course]?.DeepClone(); map[course] = to; Store.SaveSettings();
                        keep.Also(() => { if (Store.Settings["courseFolders"] is JsonObject m) { if (was == null) m.Remove(course); else m[course] = was; Store.SaveSettings(); } });
                    }
                Store.RenameFolder(from, to); FileBox.Tidy();
                var did = "‘" + from + "’을 ‘" + to + "’" + (merge ? "에 합쳤어요" : "로 바꿨어요") + " (" + mine.Count + "개)";
                Push(keep, from + " 과목을 " + to + "로 옮긴 것"); Tell("클로드가 " + did, keep);
                return new JsonObject { ["ok"] = true, ["did"] = did, ["items"] = new JsonArray(mine.Select(e => (JsonNode)Brief(e)).ToArray()) };
            }
            // 어느 과제의 것도 아닌 빈 폴더 — write 가 없으면 보여 주기만 한다. 파일이 하나라도 있으면 빈 폴더가 아니다.
            case "tidy":
            {
                var l = FileBox.EmptyOrphans(); bool write = B(q, "write") == true;
                if (write) FileBox.RemoveOrphans();
                return new JsonObject { ["ok"] = true, ["did"] = l.Count == 0 ? "치울 빈 폴더가 없어요" : "빈 폴더 " + l.Count + "개" + (write ? "를 치웠어요" : ""), ["folders"] = new JsonArray(l.Select(x => (JsonNode)JsonValue.Create(x)).ToArray()) };
            }
            case "undo":
            {
                while (undo.Count > 0 && undo.Peek().Used) undo.Pop();       // 화면의 되돌리기로 이미 되돌린 것
                if (undo.Count == 0) throw new ApiError("되돌릴 것이 없어요");
                var k = undo.Pop(); k.Back();
                return new JsonObject { ["ok"] = true, ["did"] = "되돌렸어요: " + k.What };
            }
            case "open": { var e = Find(q); UI.Main.ShowMain(); UI.Main.OpenDeadline(e, e.Date); return Ok(e, "열었어요"); }
            case "pick": { var l = L(q, "files"); UI.Post(() => UI.Main.BeginInvoke(() => Picker.Open(l.ToArray()))); return new JsonObject { ["ok"] = true }; }
            case "quit": UI.Main.BeginInvoke(UI.Main.Quit); return new JsonObject { ["ok"] = true };
            default: throw new ApiError("모르는 명령이에요: " + S(q, "cmd") + " (status, list, show, folders, add, update, delete, attach, detach, link, subject, tidy, undo, open)");
        }
    }
    static string NextOcc(Ev e) => Recur.IsRepeating(e) ? Store.Items(true).Where(x => x.Ev == e && !x.Done).Select(x => x.Date).FirstOrDefault() ?? e.Date : e.Date;
}
