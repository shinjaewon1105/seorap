// 채팅 — 모델은 "무엇을 할지" 계획(JSON)만 내고, 실제로 넣고 고치고 붙이는 일과 답 글은 앱이 한다.
// 작은 로컬 모델은 하지도 않고 "넣었습니다" 라고만 할 때가 있어서, 한 일은 언제나 앱이 적는다(Say.Kind == "did").
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace Seorap;

// 대화 한 줄
public sealed class Say
{
    public string Who { get; set; } = "app";      // me | app
    public string Text { get; set; } = "";
    public string Kind { get; set; } = "say";     // say 말 | did 실제로 한 일 | warn 안 된 것 | head 묶음 이름 | item 목록 한 줄 | pick 고르기 | cut 새 대화
    public string Ev { get; set; }                // 누르면 열리는 과제 (pick 이면 누르면 그것으로 고른다)
    public string File { get; set; }              // 누르면 열리는 파일
    public string At { get; set; }
    public Say() { }
    public Say(string text, string kind = "say", Ev ev = null) { Text = text; Kind = kind; Ev = ev?.Id; }
}

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
[JsonSerializable(typeof(List<Say>))]
[JsonSerializable(typeof(string))]
internal partial class SayJson : JsonSerializerContext { }

// 대화 기록 — data\채팅기록.json, 마지막 400줄
public static class ChatHistory
{
    static string FilePath => Path.Combine(Store.DataDir, "채팅기록.json");
    public static List<Say> All = new();
    public static void Load() { try { All = File.Exists(FilePath) ? JsonSerializer.Deserialize(File.ReadAllText(FilePath), SayJson.Default.ListSay) ?? new() : new(); } catch { All = new(); } }
    public static void Add(IEnumerable<Say> l)
    {
        foreach (var s in l) { s.At ??= DateTime.Now.ToString("yyyy-MM-dd HH:mm"); All.Add(s); }
        if (All.Count > 400) All.RemoveRange(0, All.Count - 400);
        Save();
    }
    public static void Clear() { All.Clear(); Save(); }
    static void Save()
    {
        try
        {
            var opt = new JsonSerializerOptions(SayJson.Default.Options) { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
            File.WriteAllText(FilePath + ".tmp", JsonSerializer.Serialize(All, new SayJson(opt).ListSay));
            File.Move(FilePath + ".tmp", FilePath, true);
        }
        catch (Exception e) { Classroom.Log("채팅 기록 저장 실패: " + e.Message); }
    }
}

public sealed class ChatTools
{
    // 번호로 고를 수 있는 파일 — 채팅 창에 끌어다 놓거나 고른 것, 찾아 놓은 것
    public readonly List<string> Pending = new();
    public event Action PendingChanged;
    public readonly Stack<Keep> Undo = new();
    public string LastUser;                    // 사용자의 마지막 말 — 날짜는 모델 계산보다 이 말을 믿는다
    readonly List<Ev> recent = new();          // 이 대화에서 방금 다룬 항목 ("그거", "방금 넣은 거")
    int datedActions;

    public void AddPending(IEnumerable<string> paths)
    {
        foreach (var p in paths) if (!Pending.Contains(p, StringComparer.OrdinalIgnoreCase)) Pending.Add(p);
        PendingChanged?.Invoke();
    }
    public void RemovePending(string p) { Pending.Remove(p); PendingChanged?.Invoke(); }
    public void Clear() { Pending.Clear(); recent.Clear(); asking = null; PendingChanged?.Invoke(); }
    Ev Last => recent.FirstOrDefault(e => Store.Events.Contains(e));
    public void Touched(Ev e) { recent.Remove(e); recent.Insert(0, e); if (recent.Count > 6) recent.RemoveAt(6); }
    public void Push(Keep k, string what) { if (k.Empty) return; k.What = what; Undo.Push(k); }

    public static string ShortId(Ev e) => e.Id.Length > 6 ? e.Id[^6..] : e.Id;
    Ev Find(string id)
    {
        id = (id ?? "").Trim().TrimStart('#', '[').TrimEnd(']').Trim();
        if (id.Length == 0) return null;
        if (id is "그거" or "방금" or "그것" or "last") return Last;
        return Store.Events.FirstOrDefault(e => e.Id == id || (id.Length >= 4 && e.Id.EndsWith(id, StringComparison.Ordinal)))
            ?? Store.Events.FirstOrDefault(e => string.Equals(e.Title.Trim(), id, StringComparison.OrdinalIgnoreCase))
            ?? (Store.Events.Count(e => e.Title.Contains(id, StringComparison.OrdinalIgnoreCase)) == 1 ? Store.Events.First(e => e.Title.Contains(id, StringComparison.OrdinalIgnoreCase)) : null);
    }

    static string ParseDate(string s)
    {
        s = (s ?? "").Trim();
        if (s.Length == 0) return null;
        if (D.IsIso(s)) return s;
        var r = KoDate.Resolve(s, D.Today) ?? KoDate.Token(s.Replace(" ", ""), null, out _);
        return r.HasValue ? D.Iso(r.Value) : null;
    }
    // 모델은 '다음주 화요일' 같은 말을 직접 계산하다 틀린다. 사용자의 말에 날짜가 하나 분명히 있으면 그것을 쓴다.
    string PickDate(string fromModel)
    {
        var mine = ParseDate(fromModel);
        // 한 말에 날짜 있는 일이 여럿이면 어느 날짜가 어느 일 것인지 모르니 모델을 따른다
        if (string.IsNullOrWhiteSpace(LastUser) || datedActions > 1) return mine;
        var said = KoDate.FindAll(LastUser, D.Today);
        if (said.Count == 1) return D.Iso(said[0].date);
        if (mine == null && said.Count == 0)
            foreach (var w in LastUser.Split(' ', StringSplitOptions.RemoveEmptyEntries))
            {
                var d = KoDate.Token(w.TrimEnd('에', '까', '지', '은', '는'), null, out _);
                if (d.HasValue) return D.Iso(d.Value);
            }
        return mine;
    }

    // 말에 적힌 시각을 제목에 남긴다 — 모델은 "토요일 3시에 치과" 에서 3시를 자주 흘린다
    string Timed(string title, string date, string fromModel)
    {
        foreach (var text in new[] { LastUser, fromModel })
            foreach (var h in KoDate.Scan(text, D.Today).Where(h => D.Iso(h.Date) == date))
            {
                KoDate.Cut(text, h, out var time, out var until);
                if (time.Length > 0) return Command.WithTime(title, time, until);
            }
        return title;
    }

    static string Line(Ev e, string date = null)
    {
        date ??= e.Date;
        var sb = new StringBuilder("[" + ShortId(e) + "] " + date + "(" + D.WdName(D.Parse(date)) + ") " + Act.Name(e));
        if (e.Folder.Length > 0) sb.Append(" · " + e.Folder);
        if (Recur.IsRepeating(e)) sb.Append(" · 반복");
        if (e.Attachments.Count > 0) sb.Append(" · 파일 " + e.Attachments.Count);
        return sb.ToString();
    }
    public static string Nice(Ev e, string date = null) => D.Short(date ?? e.Date) + " " + Act.Name(e) + (e.Folder.Length > 0 ? " · " + e.Folder : "");

    // ─────────────────────────── 모델에게 주는 글 ───────────────────────────

    public string SystemPrompt()
    {
        var today = D.Today;
        var sb = new StringBuilder();
        sb.AppendLine("너는 '서랍' 앱의 명령 해석기다. 사용자(고등학생)의 말을 읽고 앱이 할 일을 JSON 으로만 낸다.");
        sb.AppendLine("오늘은 " + D.Iso(today) + " " + D.WdName(today) + "요일이다.");
        sb.AppendLine();
        sb.AppendLine("""
            출력: {"actions":[…], "reply":"…"}
            action 의 type:
            - add: 새로 넣기. kind(과제|일정), title, date, subject(분명할 때만), memo
                 과제 = 기한 있는 할 일(수행평가·보고서·숙제·제출·시험·발표). 일정 = 약속·모임·행사·병원·여행.
                 date 는 사용자가 말한 표현 그대로 ('내일', '다음주 화요일', '12/15'). 직접 계산하지 않는다. title 에는 날짜를 넣지 않는다.
                 사용자가 날짜를 말하지 않았으면 add 하지 말고 reply 로 언제인지 묻는다.
            - update: 고치기. id 와 바꿀 것만 (title, date, subject, kind, memo, done). 끝냈다/제출했다 → done:true
            - delete: 지우기. id. 분명히 지우라고 했을 때만
            - attach: 과제에 파일 붙이기. id 와, files(아래 '붙일 수 있는 파일' 번호) 또는 query(파일 이름에 든 핵심 낱말. '파일'·'양식' 같은 말은 빼고)
            - open: 과제의 파일이나 폴더를 열어 달라고 할 때. id
            - list: 남은 과제나 일정이 무엇인지 물을 때. date 에 언제 것인지('이번 주', '내일', '12/26'. 말하지 않았으면 빈 글), subject 에 과목(말했을 때만). 목록은 앱이 쓴다
            - show: 과제 하나를 물을 때 — 언제까지인지, 무엇이 붙어 있는지, 내용이나 범위가 무엇인지. id. 답은 앱이 쓴다
            - briefing: 할 일을 전체로 정리해 달라고 할 때. 내용은 앱이 쓴다
            id 는 아래 목록의 대괄호 속 6글자. '그거', '방금 거' 는 '방금 다룬 항목' 의 첫 번째 id. 목록에 없으면 다른 것으로 바꿔치지 말고 actions 없이 reply 로 묻는다.
            한 말에 여러 일이 있으면 actions 를 여러 개 낸다.
            과제·일정·파일을 묻는 말은 reply 로 답하지 말고 list 나 show 를 낸다. 그 밖의 말은 actions 를 비우고 reply 에 '~해요' 말투로 짧게 답한다. reply 에 id 나 목록을 적지 않는다.
            할 일이 있으면 reply 는 빈 글로 둔다. '넣었어요' 같은 말을 쓰지 않는다.

            예)
            내일 영어 단어시험 → {"actions":[{"type":"add","kind":"과제","title":"영어 단어시험","date":"내일","subject":"영어"}],"reply":""}
            그거 모레로 바꿔 → {"actions":[{"type":"update","id":"(방금 다룬 항목의 id)","date":"모레"}],"reply":""}
            국어 보고서 다 했어 → {"actions":[{"type":"update","id":"(국어 보고서의 id)","done":true}],"reply":""}
            이 파일 적분 수행평가에 넣어줘 → {"actions":[{"type":"attach","id":"(적분 수행평가의 id)","files":["1"]}],"reply":""}
            카톡으로 받은 탐구주제보고서 찾아서 생기부 과제에 붙여줘 → {"actions":[{"type":"attach","id":"(생기부 과제의 id)","query":"탐구주제보고서"}],"reply":""}
            영어 단어시험 며칠이야? → {"actions":[{"type":"show","id":"(영어 단어시험의 id)"}],"reply":""}
            다음 주에 수학 할 거 있나 → {"actions":[{"type":"list","date":"다음 주","subject":"수학"}],"reply":""}
            """);
        sb.AppendLine("과목: " + string.Join(", ", Store.AllFolders().Where(f => !f.StartsWith("클래스룸") && !Subjects.Hidden(f)).Take(30)));
        sb.AppendLine();

        void Sec(string head, IEnumerable<string> lines, int max)
        {
            var l = lines.Take(max).ToList();
            if (l.Count == 0) return;
            sb.AppendLine("== " + head + " ==");
            foreach (var x in l) sb.AppendLine("- " + x);
            sb.AppendLine();
        }
        Sec("방금 다룬 항목 (최근 것이 위)", recent.Where(e => Store.Events.Contains(e)).Select(e => Line(e)), 6);
        var dl = Store.Items(true); var evs = Store.Items(false);
        Sec("과제 — 안 끝낸 것", dl.Where(d => !d.Done).Select(d => Line(d.Ev, d.Date) + " · " + D.DDay(d.Left)), 60);
        Sec("과제 — 최근에 끝낸 것", dl.Where(d => d.Done).OrderByDescending(d => d.Date, StringComparer.Ordinal).Select(d => Line(d.Ev, d.Date)), 15);
        Sec("일정 — 오늘부터", evs.Select(d => Line(d.Ev, d.Date)), 40);
        var shown = dl.Select(d => d.Ev).Concat(evs.Select(d => d.Ev)).ToHashSet();
        Sec("오래된 것", Store.Events.Where(e => !shown.Contains(e)).OrderByDescending(e => e.Date, StringComparer.Ordinal).Select(e => Line(e)), 30);
        Sec("붙일 수 있는 파일", Pending.Select((p, i) => (i + 1) + ". " + Path.GetFileName(p)), 20);
        return sb.ToString();
    }

    public static JsonObject Format() => (JsonObject)JsonNode.Parse("""
    {"type":"object","properties":{
      "actions":{"type":"array","items":{"type":"object","properties":{
        "type":{"type":"string","enum":["add","update","delete","attach","open","list","show","briefing"]},
        "kind":{"type":"string","enum":["과제","일정",""]},
        "id":{"type":"string"},"title":{"type":"string"},"date":{"type":"string"},"subject":{"type":"string"},"memo":{"type":"string"},
        "done":{"type":"boolean"},"query":{"type":"string"},
        "files":{"type":"array","items":{"type":"string"}}},
        "required":["type"]}},
      "reply":{"type":"string"}},
     "required":["actions","reply"]}
    """);

    // ─────────────────────────── 브리핑 (앱이 직접) ───────────────────────────

    public static List<Say> Briefing()
    {
        var today = D.Today;
        var weekEnd = today.AddDays(7 - D.Wd(today)); var nextEnd = weekEnd.AddDays(7);      // 일요일까지 — "이번 주 일요일" 을 읽는 것과 같게
        var all = Store.Items(true).Where(d => !d.Done).Concat(Store.Items(false)).OrderBy(d => d.Date, StringComparer.Ordinal).ToList();
        var res = new List<Say>();
        void Sec(string head, Func<DlItem, bool> pick, Func<DlItem, string> when)
        {
            var l = all.Where(pick).ToList();
            if (l.Count == 0) return;
            res.Add(new Say(head + " " + l.Count, "head"));
            foreach (var x in l.Take(12)) { var w = when(x); res.Add(new Say((w.Length > 0 ? w + "  " : "") + Act.Name(x.Ev) + (x.Ev.Folder.Length > 0 ? "  · " + x.Ev.Folder : "") + (Store.IsDeadline(x.Ev) ? "" : "  · 일정"), "item", x.Ev)); }
            if (l.Count > 12) res.Add(new Say("그 밖에 " + (l.Count - 12) + "개", "item"));
        }
        static string Md(DlItem x) => D.Short(x.Date);
        Sec("지났는데 안 끝낸 것", d => d.Left < 0 && Store.IsDeadline(d.Ev), x => -x.Left + "일 지남");
        Sec("오늘", d => d.Left == 0, x => "");
        Sec("내일", d => d.Left == 1, x => "");
        Sec("이번 주", d => d.Left > 1 && D.Parse(d.Date) <= weekEnd, Md);
        Sec("다음 주", d => d.Left > 1 && D.Parse(d.Date) > weekEnd && D.Parse(d.Date) <= nextEnd, Md);
        if (res.Count == 0) res.Add(new Say("다음 주까지 남은 과제와 일정이 없어요."));
        return res;
    }

    // ─────────────────────────── 모델 없이 바로 ───────────────────────────

    // 뜻이 분명한 말이면 바로 하고 답을 돌려준다. 조금이라도 애매하면 null — 그때 모델이 읽는다.
    public List<Say> Fast(string q)
    {
        LastUser = q;
        if (asking != null) { if (Chosen(q) is { } c) return c; asking = null; }
        if (Quick.IsBriefing(q)) return Briefing();
        if (Quick.IsUndo(q)) return UndoLast();
        if (Answer.Read(q, Last) is { } a) return a;
        if (Pending.Count > 0) return FastAttach(q);
        static JsonObject Update(string k, JsonNode v) => new() { ["type"] = "update", [k] = v };
        if (Quick.Finished(q) is { } done) return One(done, Update("done", true), true);
        if (Quick.Shift(q) is { } sh) return One(sh.name, Update("shift", sh.days));
        if (Quick.Moved(q) is { } mv) return One(mv.name, Update("date", mv.date));
        if (Quick.Erased(q) is { } er) return One(er, new() { ["type"] = "delete" });
        if (Quick.Opened(q) is { } op) return One(op, new() { ["type"] = "open" });
        if (Quick.Read(q) is { } n)
        {
            var (ev, made) = Act.Add(n);
            Touched(ev);
            if (!made) return new() { new Say("이미 있어요 — " + Nice(ev), "say", ev) };
            Push(new Keep().Made(ev), Act.Name(ev) + " 넣은 것");
            return new() { new Say((n.IsEvent ? "일정에 넣었어요 — " : "넣었어요 — ") + Nice(ev), "did", ev) };
        }
        return null;
    }
    // 파일을 놓고 하는 말 — 과제 이름이면 거기에, "금요일까지 물리 보고서" 면 새로 만들어서
    List<Say> FastAttach(string q)
    {
        var files = new JsonArray(Enumerable.Range(1, Pending.Count).Select(i => (JsonNode)i.ToString()).ToArray());
        if (Quick.Read(q) is { } n)
        {
            var (ev, made) = Act.Add(n);
            Touched(ev);
            var k = made ? new Keep().Made(ev) : new Keep();
            var said = made ? new Say((n.IsEvent ? "일정에 넣었어요 — " : "넣었어요 — ") + Nice(ev), "did", ev) : null;
            var got = FileBox.Attach(ev, Pending.ToList()); Pending.Clear(); PendingChanged?.Invoke();
            k.Attached(got, ev); Push(k, Act.Name(ev) + " 넣은 것");
            return new[] { said, got.Count > 0 ? new Say("붙였어요 — " + string.Join(", ", got.Take(4).Select(x => x.Name)) + (got.Count > 4 ? " 등 " + got.Count + "개" : "") + " → " + Act.Name(ev), "did", ev) : new Say("붙일 수 없는 파일이에요.", "warn", ev) }.Where(x => x != null).ToList();
        }
        return Quick.AttachTo(q) is { } name ? One(name, new() { ["type"] = "attach", ["files"] = files }) : null;
    }

    // ── 여러 개가 맞을 때 고르기 ──
    sealed class Question { public JsonObject Action; public List<Ev> Options; public string Said; }
    Question asking;
    List<Say> One(string name, JsonObject action, bool onlyTasks = false)
    {
        var l = Quick.IsThat(name) ? new List<Ev> { Last } : Names.Find(name).Select(d => d.Ev).ToList();
        l.RemoveAll(e => e == null || onlyTasks && !Store.IsDeadline(e));
        if (l.Count is 0 or > 9) return null;            // 이름이 안 맞거나 너무 넓은 말 — 모델이 읽는다
        if (l.Count > 1) return AskWhich(l, action);
        action["id"] = l[0].Id;
        return Do(action);
    }
    List<Say> Do(params JsonObject[] actions)
    {
        var t = Execute(new JsonObject { ["actions"] = new JsonArray(actions), ["reply"] = "" }, true);
        return t.IsCompleted ? t.GetAwaiter().GetResult() : null;     // 파일을 뒤져야 하는 일은 여기로 오지 않는다
    }
    List<Say> AskWhich(List<Ev> l, JsonObject action)
    {
        action.Remove("id");
        asking = new Question { Action = action, Options = l, Said = LastUser };
        string S(string k) => action[k] is JsonValue v && v.TryGetValue<string>(out var s) ? s : null;
        var what = S("type") switch
        {
            "delete" => "어느 것을 지울까요?",
            "attach" => "어느 과제에 붙일까요?",
            "open" => "어느 것을 열까요?",
            _ when action["done"] != null => "어느 것을 끝냈나요?",
            _ when action["shift"] is JsonValue v && v.TryGetValue<int>(out var n) => n < 0 ? "어느 것을 당길까요?" : "어느 것을 미룰까요?",
            _ when S("date") is { } d && D.IsIso(d) => "어느 것을 " + D.Short(d) + "로 옮길까요?",
            _ => "어느 것을 고칠까요?",
        };
        var res = new List<Say> { new(what + " 누르거나 번호를 적어 주세요.") };
        res.AddRange(l.Select((e, i) => new Say((i + 1) + ". " + Nice(e, Names.Near(e)), "pick", e)));
        return res;
    }
    public bool Waiting(string id) => asking != null && asking.Options.Any(e => e.Id == id);
    // 줄을 눌러서 고르기
    public List<Say> Choose(string id) => Waiting(id) ? Chose(asking.Options.Where(e => e.Id == id).ToList()) : null;
    List<Say> Chose(List<Ev> l)
    {
        var q = asking; asking = null; LastUser = q.Said;
        return Do(l.Where(e => Store.Events.Contains(e)).Select(e => { var a = (JsonObject)q.Action.DeepClone(); a["id"] = e.Id; return a; }).ToArray());
    }
    // 말로 고르기 — "2", "1번 3번", "첫 번째 거", "둘 다", "31일 거", 이름
    List<Say> Chosen(string q)
    {
        var t = q.Trim(); var o = asking.Options; const string end = @"\s*(?:거|것|걸|걸로|로|으로|요|이요|이야)?\s*[.!~]*$";
        if (Regex.IsMatch(t, @"^(?:아니|취소|됐어|그만|안\s*할래)")) { asking = null; return new() { new Say("그대로 둘게요.") }; }
        if (Regex.IsMatch(t, @"^(?:둘\s*다|셋\s*다|다|모두|전부|전부\s*다|모두\s*다)" + end)) return Chose(o);
        if (Regex.IsMatch(t, @"^\d{1,2}\s*(?:번|번째)?(?:\s*(?:,|이랑|랑|와|과|하고|\s)\s*\d{1,2}\s*(?:번|번째)?)*" + end))
        {
            var n = Regex.Matches(t, @"\d{1,2}").Select(m => int.Parse(m.Value)).Distinct().ToList();
            if (n.All(x => x >= 1 && x <= o.Count)) return Chose(n.Select(x => o[x - 1]).ToList());
        }
        var w = Regex.Match(t, @"^(첫|두|세|네|다섯)\s*(?:번째|째)" + end);
        if (w.Success && Array.IndexOf(new[] { "첫", "두", "세", "네", "다섯" }, w.Groups[1].Value) is var at && at < o.Count) return Chose(new() { o[at] });
        if (t.Length > 24 || Regex.IsMatch(t, "[?？]|줘|했어|냈어")) return null;
        var days = KoDate.FindAll(t, D.Today);
        if (days.Count == 1 && o.Where(e => e.Date == D.Iso(days[0].date)).ToList() is { Count: 1 } on) return Chose(on);
        if (Regex.Match(t, @"^(\d{1,2})\s*일" + end) is { Success: true } dm && o.Where(e => D.Parse(e.Date).Day == int.Parse(dm.Groups[1].Value)).ToList() is { Count: 1 } onDay) return Chose(onDay);
        var words = Names.Words(t).Where(x => x.Length >= 2).ToList();
        return days.Count == 0 && words.Count > 0 && o.Where(e => words.All(x => Names.Has(e, x))).ToList() is { Count: 1 } by ? Chose(by) : null;
    }

    public List<Say> UndoLast()
    {
        while (Undo.Count > 0 && Undo.Peek().Used) Undo.Pop();       // 알림 띠에서 이미 되돌린 것
        if (Undo.Count == 0) return new() { new Say("되돌릴 것이 없어요.") };
        var k = Undo.Pop();
        k.Back();
        return new() { new Say("되돌렸어요 — " + k.What, "did") };
    }

    // ─────────────────────────── 계획 실행 ───────────────────────────

    // 계획을 실제로 해 보고, 사용자에게 보일 글을 돌려준다. 화면 스레드에서 부른다 (파일 찾기만 다른 스레드).
    // sure 는 앱이 스스로 과제를 정한 것. 모델이 정한 것이면 사용자의 말에 맞는 것이 더 있는지 살펴보고, 있으면 묻는다.
    public async Task<List<Say>> Execute(JsonObject plan, bool sure = false)
    {
        var res = new List<Say>();
        void Out(string s, string kind = "say", Ev ev = null) => res.Add(new Say(s, kind, ev));
        var actions = (plan?["actions"] as JsonArray)?.OfType<JsonObject>().ToList() ?? new();
        datedActions = actions.Count(x => x["date"] is JsonValue v && v.TryGetValue<string>(out var s) && !string.IsNullOrWhiteSpace(s));
        var reply = plan?["reply"] is JsonValue rv && rv.TryGetValue<string>(out var rs) ? rs.Trim() : "";
        var keep = new Keep();
        var what = new List<string>();
        Func<List<Say>> question = null;
        if (!sure && !Regex.IsMatch(LastUser ?? "", @"그거|이거|저거|그건|이건|그것|이것|방금|아까|둘\s*다|셋\s*다|모두|전부|(?:^|\s)다\s*(?:지워|삭제|끝|했|미뤄|옮겨|바꿔)"))
            foreach (var a in actions.ToList())
            {
                string S(string k) => a[k] is JsonValue v && v.TryGetValue<string>(out var s) ? s.Trim() : null;
                if (S("type") is not ("update" or "delete" or "attach" or "open" or "show") || Find(S("id")) is not { } ev) continue;
                var rivals = Names.Rivals(LastUser, ev);
                if (rivals.Count is < 2 or > 9) continue;
                string Same(JsonObject x) { var c = (JsonObject)x.DeepClone(); c.Remove("id"); return c.ToJsonString(); }
                var key = Same(a);
                actions.RemoveAll(x => x == a || Same(x) == key && Find((x["id"] as JsonValue)?.ToString()) is { } o && rivals.Contains(o));
                var act = (JsonObject)a.DeepClone();
                if (S("type") == "show") question = () => new List<Say> { new("맞는 것이 " + rivals.Count + "개예요.", "head") }.Concat(rivals.Select(e => new Say(Nice(e, Names.Near(e)), "item", e))).ToList();
                else
                {
                    if (S("date") is { Length: > 0 }) { if (Quick.Shift(LastUser) is { } sh) { act.Remove("date"); act["shift"] = sh.days; } else if (PickDate(S("date")) is { } d) act["date"] = d; }
                    question = () => AskWhich(rivals, act);
                }
                break;                                   // 한 번에 하나만 묻는다
            }
        foreach (var a in actions)
        {
            string S(string k) => a[k] is JsonValue v && v.TryGetValue<string>(out var s) ? s.Trim() : null;
            try
            {
                switch (S("type") ?? "")
                {
                    case "add":
                    {
                        var title = Command.Clean(S("title") ?? "");
                        if (title.Length == 0) { Out("무엇을 넣을지 알려 주세요."); break; }
                        var date = PickDate(S("date"));
                        if (date == null) { Out("‘" + title + "’은 언제인가요?"); break; }
                        title = Timed(title, date, S("date"));
                        bool isEvent = Kind.IsEvent(title, false) ?? S("kind") == "일정";
                        var c = new Cmd { Title = title, Date = date, IsEvent = isEvent, Body = S("memo") ?? "", Folder = isEvent ? "" : Subjects.Map(S("subject"), title) };
                        if (c.Folder.Length == 0 && !isEvent && S("subject") is { Length: > 1 } sj && (LastUser ?? "").Contains(sj)) c.Folder = Store.CleanFolder(sj);     // 사용자가 직접 말한 새 과목
                        var (ev, made) = Act.Add(c);
                        Touched(ev);
                        if (!made) { Out("이미 있어요 — " + Nice(ev), "say", ev); break; }
                        keep.Made(ev); what.Add(title + " 넣은 것");
                        Out((isEvent ? "일정에 넣었어요 — " : "넣었어요 — ") + Nice(ev), "did", ev);
                        break;
                    }
                    case "update":
                    {
                        var ev = Find(S("id"));
                        if (ev == null) { Out("어느 것인지 못 찾았어요. 제목을 말해 주세요."); break; }
                        keep.Before(ev);
                        var did = new List<string>();
                        if (S("title") is { Length: > 0 } t && t != ev.Title.Trim()) { ev.Title = t; did.Add("제목을 ‘" + t + "’로 바꿨어요"); }
                        // 며칠 미루기는 지금 날짜에서 앱이 센다 — 모델이 준 날짜는 자주 틀린다. 이미 지난 것은 오늘부터.
                        int? shift = a["shift"] is JsonValue sv && sv.TryGetValue<int>(out var sn) ? sn : !sure && actions.Count == 1 ? Quick.Shift(LastUser)?.days : null;
                        if (shift != null || S("date") is { Length: > 0 })
                        {
                            var occ = Names.Near(ev);
                            var d = shift is int n ? D.Add(D.DaysLeft(occ) < 0 && n > 0 ? D.TodayIso : occ, n) : sure && D.IsIso(S("date")) ? S("date") : PickDate(S("date"));
                            if (d == null) { Out("날짜 ‘" + S("date") + "’을 못 알아들었어요.", "warn"); break; }
                            if (Recur.IsRepeating(ev) && d != occ)
                            {
                                var one = Store.DetachOne(ev, occ, d);       // 반복은 이번 것만 옮긴다
                                keep.Made(one); Touched(one); what.Add(Act.Name(ev) + " 옮긴 것");
                                Out("이번 것만 옮겼어요 — " + Nice(one), "did", one);
                                break;
                            }
                            if (d != ev.Date) { ev.Date = d; did.Add(D.Short(d) + "로 옮겼어요"); }
                        }
                        if (S("subject") is { Length: > 0 } sub) { var f = Subjects.Map(sub, sub); if (f.Length == 0) f = Store.CleanFolder(sub); if (f != ev.Folder) { ev.Folder = f; Store.AddFolder(f); did.Add("과목을 " + f + "로 바꿨어요"); } }
                        if (S("kind") is { Length: > 0 } k) { var kind = k == "일정" ? "event" : "deadline"; if (kind != ev.Kind && Regex.IsMatch(LastUser ?? "", "일정|과제")) { ev.Kind = kind; did.Add(kind == "event" ? "일정으로 바꿨어요" : "과제로 바꿨어요"); } }
                        if (S("memo") is { Length: > 0 } memo) { ev.Body = (ev.Body.TrimEnd() + "\n" + memo).Trim(); did.Add("메모에 적었어요"); }
                        bool finished = false;
                        if (a["done"] is JsonValue dv && dv.TryGetValue<bool>(out var done) && Store.IsDeadline(ev)
                            // '안 끝냈어/다시' 같은 말이 없으면 done:false 는 모델이 습관처럼 붙인 것으로 보고 무시
                            && (done || Regex.IsMatch(LastUser ?? "", "안 ?끝|아직|취소|다시|되돌")))
                        {
                            var occ = Recur.IsRepeating(ev) ? Names.Near(ev) : ev.Date;
                            if (Store.IsDone(ev, occ) != done) { Store.SetDone(ev, occ, done); finished = done; if (!done) did.Add("안 끝낸 것으로 돌렸어요"); }
                        }
                        Touched(ev);
                        if (did.Count == 0 && !finished) { Out("바뀐 것이 없어요 — " + Nice(ev), "say", ev); break; }
                        Store.Updated(ev);
                        what.Add(Act.Name(ev) + (finished ? " 끝낸 것" : " 고친 것"));
                        if (did.Count > 0) Out(string.Join(", ", did) + " — " + Act.Name(ev), "did", ev);
                        if (finished) Out("끝냈어요 — " + Nice(ev), "did", ev);
                        break;
                    }
                    case "delete":
                    {
                        var ev = Find(S("id"));
                        if (ev == null) { Out("어느 것을 지울지 못 찾았어요. 제목을 말해 주세요."); break; }
                        keep.Before(ev);
                        Store.Remove(ev);
                        recent.Remove(ev);
                        what.Add(Act.Name(ev) + " 지운 것");
                        Out("지웠어요 — " + Nice(ev) + (ev.Attachments.Count > 0 ? " (파일은 서랍 파일 폴더에 있어요)" : ""), "did");
                        break;
                    }
                    case "open":
                    {
                        var ev = Find(S("id"));
                        if (ev == null) { Out("어느 것인지 못 찾았어요. 제목을 말해 주세요."); break; }
                        Touched(ev);
                        var l = FileBox.Shown(ev).Where(x => !x.Missing).ToList();
                        if (l.Count == 1 && !Regex.IsMatch(LastUser ?? "", "폴더")) { if (!Store.Testing) Disk.Open(l[0]); Out("열었어요 — " + l[0].Name, "did", ev); }
                        else { if (!Store.Testing) FileBox.Open(ev); Out("폴더를 열었어요 — " + Act.Name(ev), "did", ev); }
                        break;
                    }
                    case "attach": await Attach(a, S, Out, keep, what); break;
                    case "briefing": res.AddRange(Briefing()); break;
                    case "list":
                    {
                        var subj = S("subject") ?? ""; var fs = Subjects.Called(subj);
                        if (fs.Count == 0) subj = "";
                        var said = LastUser ?? ""; bool tasks = Regex.IsMatch(said, "과제|숙제"), evs = !tasks && Regex.IsMatch(said, "일정|약속");
                        res.AddRange(Answer.Listed(Answer.Scope(S("date") ?? "") ?? Answer.Scope(said), subj.Length == 0 ? null : d => fs.Any(f => d.Ev.Folder == f || d.Ev.Folder.StartsWith(f + "/")), tasks, evs, subj.Length > 0 ? subj : null));
                        break;
                    }
                    case "show":
                    {
                        var ev = Find(S("id"));
                        if (ev == null) { Out("어느 것인지 못 찾았어요. 제목을 말해 주세요."); break; }
                        Touched(ev);
                        bool f = Regex.IsMatch(LastUser ?? "", "파일|첨부|붙"), m = Regex.IsMatch(LastUser ?? "", "메모|내용|범위|자세|설명"), w = Regex.IsMatch(LastUser ?? "", "언제|며칠|까지|얼마나");
                        res.AddRange(Answer.About(ev, f, m, !f && !m && !w));       // 물은 것만 답하고, 무엇을 물었는지 모르겠으면 다
                        break;
                    }
                }
            }
            catch (Exception e) { Out("하다가 막혔어요 — " + e.Message, "warn"); }
        }
        if (!keep.Empty) { FileBox.Tidy(); Push(keep, string.Join(", ", what)); }
        // 모델의 말은 할 일이 없을 때(질문)에만 쓴다 — 한 일은 앱이 위에 적었다
        if (question != null) res.AddRange(question());
        reply = Regex.Replace(reply, @"\s*\[[0-9a-z]{6}\]", "");       // 안에서만 쓰는 id 는 보이지 않게
        if (reply.Length > 0 && actions.Count == 0 && res.Count == 0) foreach (var l in reply.Split('\n')) if (l.Trim().Length > 0) Out(l.Trim());
        if (res.Count == 0) Out("무슨 말인지 못 알아들었어요. ‘금요일까지 화학 보고서’처럼 말해 주세요.");
        return res;
    }

    async Task Attach(JsonObject a, Func<string, string> S, Action<string, string, Ev> Out, Keep keep, List<string> what)
    {
        var ev = Find(S("id"));
        if (ev == null) { Out("파일을 붙일 과제를 못 찾았어요. 과제 제목을 말해 주세요.", "say", null); return; }
        Touched(ev);
        var paths = new List<string>();
        if (a["files"] is JsonArray arr)
            foreach (var x in arr)
            {
                var w = ((x as JsonValue)?.ToString() ?? "").Trim().Trim('"', '.', '번');
                if (int.TryParse(w, out var n) && n >= 1 && n <= Pending.Count) paths.Add(Pending[n - 1]);
            }
        var q = S("query") ?? "";
        // 번호를 댔는데 놓인 파일이 없으면 — 사용자가 말한 "○○ 파일" 의 ○○ 로 찾는다
        if (paths.Count == 0 && q.Length == 0 && Pending.Count == 0)
        {
            var m = Regex.Match(LastUser ?? "", @"^(.+?)\s*파일");
            if (m.Success) q = Regex.Replace(m.Groups[1].Value, @"(카톡|카카오톡|다운로드|바탕화면)(으로|에서)?\s*(받은|있는)?|이거|그|이|찾아서", " ").Trim();
        }
        if (paths.Count == 0 && q.Length > 0)
        {
            var found = await Task.Run(() => FindFiles(q));
            if (found.Count == 0 && FindIn(FileBox.Root, q) is { } inBox)
            {
                var owner = Store.Events.FirstOrDefault(e => e.Attachments.Any(x => string.Equals(Store.AttPath(x), inBox, StringComparison.OrdinalIgnoreCase)));
                Out("‘" + Path.GetFileName(inBox) + "’은 이미 " + (owner != null ? "‘" + Act.Name(owner) + "’에 붙어 있어요." : "서랍 파일 폴더에 있어요."), "say", owner);
                return;
            }
            if (found.Count == 0) { Out("이름에 ‘" + q + "’이 든 파일을 못 찾았어요. 여기에 끌어다 놓아 주세요.", "say", null); return; }
            if (found.Count > 1)
            {
                AddPending(found);
                Out("파일이 여러 개예요. 몇 번을 ‘" + Act.Name(ev) + "’에 붙일까요?", "say", null);
                foreach (var f in found) Out((Pending.IndexOf(f) + 1) + ". " + Path.GetFileName(f) + "  · " + File.GetLastWriteTime(f).ToString("M/d HH:mm") + " · " + Path.GetFileName(Path.GetDirectoryName(f)), "item", null);
                return;
            }
            paths.Add(found[0]);
        }
        if (paths.Count == 0 && Pending.Count > 0 && q.Length == 0) paths.AddRange(Pending);     // 번호를 안 줬으면 놓인 파일 전부
        if (paths.Count == 0) { Out("붙일 파일이 없어요. 여기에 끌어다 놓거나 파일 이름을 말해 주세요.", "say", null); return; }
        var added = FileBox.Attach(ev, paths);
        foreach (var p in paths) Pending.Remove(p);
        PendingChanged?.Invoke();
        if (added.Count == 0) { Out("이미 붙어 있거나 없어진 파일이에요.", "warn", ev); return; }
        keep.Attached(added, ev); what.Add(Act.Name(ev) + "에 붙인 파일");
        Out("붙였어요 — " + string.Join(", ", added.Take(4).Select(x => x.Name)) + (added.Count > 4 ? " 등 " + added.Count + "개" : "") + " → " + Act.Name(ev), "did", ev);
    }

    static string FindIn(string root, string q)
    {
        if (!Directory.Exists(root)) return null;
        var w = q.Replace(" ", "").Replace("_", "");
        return Disk.Walk(root, 20000).Select(x => x.full).Where(f => Path.GetFileName(f).Replace(" ", "").Replace("_", "").Contains(w, StringComparison.OrdinalIgnoreCase))
            .OrderByDescending(File.GetLastWriteTimeUtc).FirstOrDefault();
    }

    // 바탕화면 · 다운로드 · 카카오톡 받은 파일 · 문서 (+감시 폴더)에서 이름으로
    public static List<string> FindFiles(string q)
    {
        var words = q.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var roots = new List<string> { Path.Combine(home, "Downloads"), Path.Combine(home, "Desktop"), Path.Combine(home, "Documents") };
        roots.AddRange(Store.WatchFolders);
        // 낱말이 다 든 것을 먼저, 없으면 가장 많이 든 것 — 모델이 '양식' 같은 낱말을 덧붙여도 찾게
        static string Norm(string s) => s.Replace(" ", "").Replace("_", "").Replace("-", "");
        var nw = words.Select(Norm).Where(w => w.Length > 0).ToArray();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var hits = new List<(FileInfo fi, int score)>();
        foreach (var r in roots.Distinct(StringComparer.OrdinalIgnoreCase).Where(Directory.Exists))
            foreach (var (_, f) in Disk.Walk(r, 30000))
            {
                if (FileBox.Inside(f) || f.StartsWith(Store.DataDir, StringComparison.OrdinalIgnoreCase)) continue;
                var n = Norm(Path.GetFileName(f));
                int score = nw.Where(w => n.Contains(w, StringComparison.OrdinalIgnoreCase)).Sum(w => w.Length);   // 긴 낱말이 맞을수록 높게
                if (score == 0) continue;
                if (seen.Add(f)) try { hits.Add((new FileInfo(f), score)); } catch { }
            }
        if (hits.Count == 0) return new();
        int best = hits.Max(h => h.score);
        if (best * 2 < nw.Sum(w => w.Length)) return new();   // 글자로 절반도 안 맞으면 없는 것으로
        return hits.Where(h => h.score == best).OrderByDescending(h => h.fi.LastWriteTimeUtc).Take(8).Select(h => h.fi.FullName).ToList();
    }
}
