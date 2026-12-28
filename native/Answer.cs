// 모델 없이 답하기 — 남은 목록, 언제까지인지, 무엇이 붙어 있는지는 앱이 정확히 안다.
// 작은 모델은 이런 물음에 날짜나 파일 수를 틀리게 말할 때가 있어서, 알아들을 수 있는 말이면 앱이 바로 답한다.
using System.Text.RegularExpressions;

namespace Seorap;

// 말 속의 이름으로 과제 찾기
public static class Names
{
    static readonly Regex Josa = new(@"(?:에서|에게|한테|까지|부터|이랑|으로|하고|은|는|이|가|을|를|에|도|만|의|랑|과|와|로)$");
    static readonly HashSet<string> Common = new() { "과제", "숙제", "일정", "제출", "마감" };

    public static string Key(string s) => Regex.Replace(s ?? "", @"[\s\p{P}\p{S}]+", "").ToLowerInvariant();
    public static string Bare(string w) { var b = Josa.Replace(w ?? "", ""); return b.Length >= 2 ? b : w ?? ""; }

    // 날짜를 뺀 낱말들
    public static List<string> Words(string said)
    {
        var t = said ?? "";
        foreach (var h in KoDate.Scan(t, D.Today).OrderByDescending(h => h.At)) t = t[..h.At] + " " + t[h.End..];
        return Regex.Split(t, @"[^\p{L}\p{N}]+").Where(w => w.Length > 0).Distinct().ToList();
    }
    public static bool Has(Ev e, string w)
    {
        string t = Key(e.Title), f = Key(e.Folder), a = Key(w), b = Key(Bare(w));
        return a.Length > 0 && (t.Contains(a) || f.Contains(a) || t.Contains(b) || f.Contains(b));
    }

    // 안 끝낸 과제와 앞으로의 일정. 반복은 오늘과 가장 가까운 회차 하나만.
    public static List<DlItem> Open() => Store.Items(true).Where(d => !d.Done).Concat(Store.Items(false)).GroupBy(d => d.Ev)
        .Select(g => g.OrderBy(d => Math.Abs(d.Left)).ThenByDescending(d => d.Left).First()).OrderBy(d => d.Date, StringComparer.Ordinal).ToList();
    public static string Near(Ev e) => Open().FirstOrDefault(d => d.Ev == e)?.Date ?? e.Date;

    // 똑같은 이름 → 이름의 한 부분 → 낱말이 모두 든 것 순서로
    public static List<DlItem> Find(string name)
    {
        // 끝의 조사는 있는 채로 먼저 견준다 — '에세이' 의 '이' 는 조사가 아니다
        var forms = new[] { Key(name), Key(Bare(name?.Trim())) }.Where(n => n.Length >= 2).Distinct().ToList();
        var open = Open();
        foreach (var same in new[] { true, false })
            foreach (var n in forms)
                if (open.Where(d => same ? Key(d.Ev.Title) == n : Key(d.Ev.Title).Contains(n)).ToList() is { Count: > 0 } hit) return hit;
        var words = Words(name).Where(w => w.Length >= 2 && !Common.Contains(Bare(w))).ToList();
        return words.Count == 0 ? new() : open.Where(d => words.All(w => Has(d.Ev, w))).ToList();
    }

    // 한 말에 똑같이 잘 맞는 것들 — 말한 낱말이 이름에 얼마나 들었는지로 견준다. 모르는 낱말(동사 따위)은 아무 데도 없으니 저절로 빠진다.
    public static List<Ev> Rivals(string said, Ev ev)
    {
        var open = Open().Select(d => d.Ev).ToList();
        if (!open.Contains(ev)) return new();
        var words = Words(said).Where(w => w.Length >= 2 && !Common.Contains(Bare(w))).ToList();
        int Score(Ev e) => words.Where(w => Has(e, w)).Sum(w => Key(Bare(w)).Length);
        int mine = Score(ev);
        if (mine == 0) return new();                       // 이름이 아니라 뜻으로 고른 것
        var same = open.Where(e => Score(e) >= mine).ToList();
        if (same.Count < 2) return new();
        var dates = KoDate.FindAll(said, D.Today).Select(x => D.Iso(x.date)).ToHashSet();
        var on = same.Where(e => dates.Contains(e.Date)).ToList();      // "31일 소감문" 처럼 날짜로 집어 말한 것
        return on.Count == 1 && on[0] == ev ? new() : same;
    }
}

public static class Answer
{
    static readonly Regex Asks = new(@"[?？]|뭐|무엇|언제|며칠|얼마나|몇\s*(?:개|일)|알려|보여|남았|남은|목록");
    static readonly Regex Orders = new(@"바꿔|바꾸|변경|수정|고쳐|옮겨|옮기|미뤄|미루|미룰|늦춰|당겨|당기|연기|지워|지우|삭제|취소|빼\s*줘|끝냈|끝났|끝내|다\s*했|완료|제출했|붙여|넣어|넣을|추가|되돌|열어|말고|왜|어떻게|어디|찾아|요약|읽어");
    static readonly Regex That = new(@"^(?:그거|이거|저거|그건|이건|그게|이게|방금|아까)$");
    static readonly Regex Files = new(@"^(?:파일|첨부|첨부파일|붙어|붙은|붙어있어|붙어있는|붙어있니|붙어있지)(?:은|는|이|가|을|를|도)?$"), Memo = new(@"^(?:메모|내용|범위|자세히|상세|상세히)(?:은|는|이|가|을|를|도)?$");
    // 이름이 아닌 말 — 이것들을 빼고 남은 낱말이 과제 이름이나 과목이다
    static readonly Regex Filler = new(@"^(?:할|일|거|것|건|게|걸|할일|할거|할것|해야|해야할|해야될|해야돼|하는|해|돼|되|하지|되지|있|있어|있지|있나|있니|있는|있는지|있을까|있었|남|남은|남았|남았어|남았지|남았나|남았니|남아|남아있어|남아있는|뭐|뭐가|뭐야|뭐지|뭐임|뭐있|뭐있어|뭐있지|뭐있나|뭐남았어|뭐남았지|뭐뭐|무엇|무슨|어떤|언제|언제야|언제지|언제까지|언제까지야|언제까지지|언제였|며칠|며칠이|며칠까지|며칠남았어|몇|몇일|몇개|몇개야|개|얼마나|기한|마감|마감일|날짜|알려|알려줘|알려줄래|알려주|보여|보여줘|보여줄래|줘|줄래|주세요|말해|말해줘|정리|정리해|정리해줘|목록|리스트|전부|모두|다|좀|중|중에|중에서|지금|현재|요즘|앞으로|나|내|내가|제출|제출할|제출해야|내야|내야할|내야돼|낼|까지|까지야|까지지|이번|다음|주|달|주말|이번주|다음주|담주|금주|차주|이번달|다음달|담달|이달|과제|숙제|일정|약속|행사)(?:은|는|이|가|을|를|에|엔|도|만|까지|요|야|지|죠|나|니|이야|이지|예요|이에요|인지|더라|었지|었어|어)*$");

    // 언제 것을 묻는지 — 오늘에서 며칠 떨어진 날부터 며칠까지
    public static (string label, int from, int to)? Scope(string t)
    {
        int wd = D.Wd(D.Today);           // 월 1 … 일 7. "이번 주 일요일" 을 읽는 것과 같은 주
        Match m;
        if ((m = Regex.Match(t, @"(이번|다음|담)?\s*주\s*말(?:에|까지|은|엔)?(?![가-힣])")).Success) { bool next = m.Groups[1].Value is "다음" or "담"; int sat = 6 - wd + (next ? 7 : 0); return (next ? "다음 주말" : "이번 주말", Math.Max(0, sat), sat + 1); }
        var days = KoDate.FindAll(t, D.Today);
        if (days.Count == 1 && Regex.IsMatch(t, Regex.Escape(days[0].bit) + @"(?:\s*\([월화수목금토일]\))?\s*(?:까지|전)")) return (D.Short(D.Iso(days[0].date)) + "까지", 0, Math.Max(0, D.DaysLeft(D.Iso(days[0].date))));
        if (days.Count == 1) { int n = D.DaysLeft(D.Iso(days[0].date)); return (n == 0 ? "오늘" : n == 1 ? "내일" : D.Short(D.Iso(days[0].date)), n, n); }
        if (days.Count > 1) return null;
        if (Regex.IsMatch(t, @"다다음\s*주")) return ("다다음 주", 15 - wd, 21 - wd);
        if (Regex.IsMatch(t, @"(?:다음|담|차)\s*주")) return ("다음 주", 8 - wd, 14 - wd);
        if (Regex.IsMatch(t, @"이번\s*주|금주")) return ("이번 주", 0, 7 - wd);
        var first = new DateOnly(D.Today.Year, D.Today.Month, 1);
        if (Regex.IsMatch(t, @"(?:다음|담)\s*달")) return ("다음 달", first.AddMonths(1).DayNumber - D.Today.DayNumber, first.AddMonths(2).DayNumber - D.Today.DayNumber - 1);
        if (Regex.IsMatch(t, @"이번\s*달|이달")) return ("이번 달", 0, first.AddMonths(1).DayNumber - D.Today.DayNumber - 1);
        return null;
    }

    // 묻는 말이면 답, 아니거나 못 알아들으면 null
    public static List<Say> Read(string q, Ev last)
    {
        var t = (q ?? "").Trim();
        if (t.Length is 0 or > 50 || t.Contains('\n') || Orders.IsMatch(t)) return null;
        bool asks = Asks.IsMatch(t), files = false, memo = false, that = false;
        var rest = new List<string>();
        foreach (var w in Names.Words(t))
        {
            if (Files.IsMatch(w)) files = true;
            else if (Memo.IsMatch(w)) memo = true;
            else if (That.IsMatch(w)) that = true;
            else if (!Filler.IsMatch(w)) rest.Add(w);
        }
        var scope = Scope(t);
        bool onlyTasks = Regex.IsMatch(t, "과제|숙제"), onlyEvents = !onlyTasks && Regex.IsMatch(t, "일정|약속");
        if (rest.Count == 0)
        {
            if (that) return asks && last != null ? About(last, files, memo) : null;
            if (files || memo) return null;
            // "이번 주 과제", "내일 일정" 은 물음표가 없어도 목록을 보자는 말이다
            return asks || scope != null || Regex.IsMatch(t, @"^(?:남은\s*)?(?:과제|숙제|일정|할\s*일)(?:들)?(?:\s*(?:전부|모두|다))?$") ? Listed(scope, null, onlyTasks, onlyEvents) : null;
        }
        if (!asks) return null;
        if (rest.Count == 1 && !files && !memo && Subjects.Called(Names.Bare(rest[0])) is { Count: > 0 } fs && (scope != null || onlyTasks || onlyEvents || !Regex.IsMatch(t, "언제|며칠")))
            return Listed(scope, d => fs.Any(f => d.Ev.Folder == f || d.Ev.Folder.StartsWith(f + "/")) || Names.Has(d.Ev, rest[0]), onlyTasks, onlyEvents, Names.Bare(rest[0]));
        var hits = Names.Find(string.Join(" ", rest));
        if (hits.Count == 0) return null;
        // 날짜를 묻는 말의 날짜는 범위가 아니라 이름일 수 있어서, 범위에 드는 것이 있을 때만 거른다
        if (scope is { } sc && hits.Where(d => d.Left >= sc.from && d.Left <= sc.to).ToList() is { Count: > 0 } within) hits = within;
        if (hits.Count == 1) return About(hits[0].Ev, files, memo);
        var res = new List<Say> { new("‘" + string.Join(" ", rest.Select(Names.Bare)) + "’ " + hits.Count, "head") };
        res.AddRange(hits.Take(12).Select(d => Row(d, files)));
        return res;
    }

    static Say Row(DlItem d, bool files = false) => new((d.Left < 0 ? -d.Left + "일 지남" : d.Left == 0 ? "오늘" : d.Left == 1 ? "내일" : D.Short(d.Date)) + "  " + Act.Name(d.Ev)
        + (d.Ev.Folder.Length > 0 ? "  · " + d.Ev.Folder : "") + (Store.IsDeadline(d.Ev) ? "" : "  · 일정") + (files ? "  · 파일 " + FileBox.Shown(d.Ev).Count : ""), "item", d.Ev);

    public static List<Say> Listed((string label, int from, int to)? scope, Func<DlItem, bool> pick, bool onlyTasks, bool onlyEvents, string about = null)
    {
        var res = new List<Say>();
        var all = Store.Items(true).Where(d => !d.Done && !onlyEvents).Concat(Store.Items(false).Where(d => !onlyTasks)).Where(d => pick == null || pick(d)).OrderBy(d => d.Date, StringComparer.Ordinal).ToList();
        string noun = onlyTasks ? "과제" : onlyEvents ? "일정" : "할 일", head = ((scope?.label ?? "남은") + " " + (about != null ? about + " " : "") + noun).Trim();
        // 오늘이 든 범위나 전체를 물으면 지나 버린 것도 알려 준다
        var over = scope == null || scope.Value.from <= 0 && scope.Value.to >= 0 ? all.Where(d => d.Left < 0 && Store.IsDeadline(d.Ev)).ToList() : new();
        var l = all.Where(d => scope == null ? d.Left >= 0 : d.Left >= scope.Value.from && d.Left <= scope.Value.to).Except(over).ToList();
        void Sec(string h, List<DlItem> x) { if (x.Count == 0) return; res.Add(new Say(h + " " + x.Count, "head")); foreach (var d in x.Take(20)) res.Add(Row(d)); if (x.Count > 20) res.Add(new Say("그 밖에 " + (x.Count - 20) + "개", "item")); }
        Sec("지났는데 안 끝낸 것", over);
        if (l.Count > 0) { Sec(head, l); return res; }
        res.Add(new Say(head + (noun == "과제" ? "가" : "이") + " 없어요."));
        if (scope != null && all.FirstOrDefault(d => d.Left > scope.Value.to) is { } next) { res.Add(new Say("그다음은", "head")); res.Add(Row(next)); }
        return res;
    }

    public static List<Say> About(Ev e, bool files, bool memo, bool all = false)
    {
        var res = new List<Say>(); var date = Names.Near(e); int left = D.DaysLeft(date); bool dl = Store.IsDeadline(e);
        if (all || !files && !memo || memo && dl)
        {
            var when = Store.IsDone(e, date) ? D.Short(date) + ", 끝냈어요." : left == 0 ? dl ? "오늘까지예요." : "오늘이에요." : left == 1 ? dl ? "내일까지예요." : "내일이에요."
                : left < 0 ? D.Short(date) + (dl ? "까지였어요. " : "이었어요. ") + -left + "일 지났어요." : D.Short(date) + (dl ? "까지예요. " : "이에요. ") + left + "일 남았어요.";
            res.Add(new Say(Act.Name(e) + " — " + when, "say", e));
        }
        var l = FileBox.Shown(e);
        if (files && l.Count == 0) res.Add(new Say("‘" + Act.Name(e) + "’에 붙은 파일은 없어요.", "say", e));
        else if (files || all && l.Count > 0)
        {
            res.Add(files && !all ? new Say("‘" + Act.Name(e) + "’에 파일 " + l.Count + "개가 붙어 있어요.", "say", e) : new Say("파일 " + l.Count, "head"));
            foreach (var a in l.Take(12)) res.Add(new Say(a.Name, "item", e) { File = Store.AttPath(a) });
            if (l.Count > 12) res.Add(new Say("그 밖에 " + (l.Count - 12) + "개", "item", e));
        }
        if (memo || all)
        {
            var body = string.Join("\n\n", new[] { e.Body, e.SourceText }.Where(s => !string.IsNullOrWhiteSpace(s)).Select(s => Regex.Replace(s.Trim(), @"\r?\n\s*\r?\n(?:\s*\r?\n)+", "\n\n")));
            if (body.Length > 0) { res.Add(new Say("내용", "head")); res.Add(new Say(body.Length > 700 ? body[..700].TrimEnd() + " …" : body, "say", e)); }
            else if (memo) res.Add(new Say("적어 둔 내용이 없어요.", "say", e));
        }
        return res;
    }
}
