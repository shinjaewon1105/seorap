// 긴 글·캡처·카톡 대화에서 할 일들을 찾아 '찾은 것' 후보로 만든다.
// AI 가 고르고(무엇을, 언제라고 적혀 있는지) 날짜는 규칙(KoDate)으로 계산한다. AI 가 꺼져 있으면 규칙만으로 찾는다.
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace Seorap;

public static class Extract
{
    public static string LastError;          // AI 를 못 썼으면 그 까닭 (규칙으로 대신한 것을 알려 주려고)

    public static async Task<List<Found>> FromText(string text, DateOnly bas, string from, string where, CancellationToken ct)
    {
        LastError = null;
        var rule = ByRule(text, bas, from, where);
        List<JsonObject> raw;
        try { raw = await Ai.Items("오늘은 " + D.Iso(bas) + " " + D.WdName(bas) + "요일.\n\n" + text, null, ct); }
        catch (OperationCanceledException) { throw; }
        catch (Exception e) { LastError = e.Message; return rule; }
        var res = new List<Found>();
        foreach (var o in raw) if (Read(o, bas, text, from, where) is { } f) res.Add(f);
        res = Tidy(res);
        // AI 가 빠뜨린 날짜: "…까지", "제출" 처럼 분명한 줄이면 규칙으로 찾은 것을 보탠다
        foreach (var r in rule) if (r.Date != null && !res.Any(x => x.Date == r.Date)) res.Add(r);
        return Tidy(res);
    }

    public static async Task<List<Found>> FromImage(byte[] png, DateOnly bas, string from, string where, CancellationToken ct)
    {
        LastError = null;
        var raw = await Ai.Items(null, png, ct);
        return Tidy(raw.Select(o => Read(o, bas, null, from, where)).Where(f => f != null).ToList());
    }

    static string Str(JsonObject o, string k) => o[k] is JsonValue v && v.TryGetValue<string>(out var s) ? Regex.Replace(s, @"\s+", " ").Trim() : "";

    // 모델이 준 한 칸을 후보로. 원문에 없는 말을 지어낸 것은 버린다.
    internal static Found Read(JsonObject o, DateOnly bas, string text, string from, string where)
    {
        var title = Trim(Str(o, "title"));
        if (title.Length < 2) return null;
        if (text != null)
        {
            var flat = Regex.Replace(text, @"\s+", "");
            if (!Subjects.Words(title).Concat(Regex.Split(title, @"\s+")).Any(w => w.Length >= 2 && flat.Contains(w, StringComparison.OrdinalIgnoreCase))) return null;
        }
        var when = Str(o, "when");
        var d = When(when, bas);
        // 적힌 말을 못 읽으면 원문에서 제목이 있는 줄의 날짜를 본다
        if (d == null && text != null && LineOf(text, title) is { } line) d = When(line, bas);
        bool isEvent = Kind.IsEvent(title, when.Contains("까지")) ?? Str(o, "kind") == "일정";
        var subj = Str(o, "subject");
        return new Found { From = from, Where = where, Title = title, Date = d, IsEvent = isEvent, Folder = isEvent ? "" : Subjects.Map(subj, title), Text = text == null ? null : LineOf(text, title) ?? Around(text, when) };
    }
    static string When(string s, DateOnly bas)
    {
        var l = KoDate.Scan(s ?? "", bas);
        if (l.Count == 0) return null;
        // "…까지" 가 붙은 날짜를 먼저 (12/20 부터 12/26 까지)
        var until = l.Where(h => Regex.IsMatch(s[h.End..], @"^[\s()월화수목금토일요,0-9:시분오전후]*(까지|마감|제출)")).ToList();
        var d = (until.Count > 0 ? until[^1] : l.OrderBy(h => h.Rank).ThenBy(h => h.At).First()).Date;
        return d < bas.AddDays(-1) || d > bas.AddDays(300) ? null : D.Iso(d);
    }
    static string LineOf(string text, string title)
    {
        var words = Subjects.Words(title).ToList();
        if (words.Count == 0) return null;
        var best = text.Split('\n').Select(l => (l: l.Trim(), n: words.Count(w => l.Contains(w, StringComparison.OrdinalIgnoreCase)))).OrderByDescending(x => x.n).First();
        return best.n * 2 >= words.Count && best.n > 0 ? best.l : null;
    }
    static string Around(string text, string bit) { int i = bit.Length > 0 ? text.IndexOf(bit, StringComparison.Ordinal) : -1; if (i < 0) return null; int a = text.LastIndexOf('\n', i) + 1, z = text.IndexOf('\n', i); return text[a..(z < 0 ? text.Length : z)].Trim(); }

    static List<Found> Tidy(List<Found> l)
    {
        var res = new List<Found>();
        foreach (var f in l)
        {
            var k = Regex.Replace(f.Title, @"[\s\p{P}]+", "");
            var same = res.FirstOrDefault(x => x.Date == f.Date && (Regex.Replace(x.Title, @"[\s\p{P}]+", "") is var y && (y.Contains(k) || k.Contains(y))));
            if (same == null) res.Add(f);
        }
        return res;
    }

    // 줄 앞의 번호·기호와 말끝을 뗀다
    static readonly Regex Head = new(@"^\s*(?:\[[^\]\n]{1,12}\]\s*|[\p{P}\p{S}]+\s*|\d{1,2}\s*[.)]\s+|[①-⑳]\s*)+");
    static readonly Regex Ending = new(@"\s*(?:하여|해서|해)?\s*(?:주세요|주십시오|주시기\s*바랍니다|바랍니다|주시면\s*됩니다|주면\s*됩니다|하세요|하십시오|합니다|해야\s*합니다|하면\s*됩니다|됩니다|입니다|이에요|예요|냅니다|내세요|있습니다|있어요|있음|해요|해라|할\s*것|하기)\s*[.!~]*$");
    public static string Trim(string t)
    {
        t = Regex.Replace(t ?? "", @"\s+", " ").Trim();
        t = Head.Replace(t, "");
        for (int i = 0; i < 3; i++) { var n = Ending.Replace(t, "").Trim(); if (n == t || n.Length < 2) break; t = n; }
        t = Regex.Replace(t, @"^(?:은|는|이|가|을|를|까지|에|의)\s+|[\s,·\-:.~]+$", "").Trim();
        t = DropJosa(t);
        return t.Length > 60 ? t[..60].Trim() : t;
    }
    // 앞 글자의 받침과 맞는 조사만 조사로 본다 — '형성평가' 의 '가', '가을' 의 '을' 은 조사가 아니다
    static bool IsJosa(string t, int at)
    {
        if (at < 1 || at >= t.Length || t[at - 1] < '가' || t[at - 1] > '힣') return false;
        bool final = (t[at - 1] - '가') % 28 != 0;
        return t[at] is '은' or '을' or '이' ? final : t[at] is '는' or '를' or '가' && !final;
    }
    static string DropJosa(string t) => t.Length > 2 && IsJosa(t, t.Length - 1) && t[..^1].Split(' ')[^1].Length >= 2 ? t[..^1] : t;
    // "물리 보고서는 클래스룸에 제출" → "물리 보고서"
    static string Topic(string t)
    {
        t = Regex.Replace(t, @"^(?:\d{1,2}\s*교시(?:에)?|저희는?|우리는?|여러분(?:은)?|모두|각자|다들|학생들(?:은)?|이번에?|꼭|반드시)\s+", "");
        for (int i = 2; i < t.Length - 1; i++)
        {
            if (t[i + 1] != ' ' || !IsJosa(t, i)) continue;
            var head = t[..i].Trim();
            if (head.Length >= 3 && head.Split(' ')[^1].Length >= 2 && (Kind.IsEvent(head, false) != null || Hint.IsMatch(head))) return head;
        }
        return t;
    }

    public static readonly Regex Hint = new(@"까지|마감|제출|시험|평가|고사|퀴즈|수행|준비물|발표|숙제|과제|보고서|신청|가져|챙겨|챙기|내야|냅니다|내세요|모집|접수|작성|업로드|올려|준비해|방학식|개학|모임|집합|모이");
    static readonly Regex Vague = new(@"^(?:제출|마감|까지|작성|발표|과제|숙제|보고서|준비물|신청|기한|일시|날짜|일정|장소|제출\s*기한|마감일|제출일|(?:가져|챙겨|챙기|내|제출|작성|준비|올려|올리|보내|출력)[가-힣 ]{0,6})?$");

    // 규칙만으로: 날짜와 할 일 낱말이 같이 있는 줄. 제목이 비면 윗줄에서 가져온다.
    public static List<Found> ByRule(string text, DateOnly bas, string from, string where)
    {
        var res = new List<Found>();
        string above = "";
        foreach (var raw in Regex.Split(text ?? "", @"\r?\n|(?<=[가-힣][.!?])\s+"))
        {
            var line = raw.Trim();
            if (line.Length == 0) continue;
            var hits = KoDate.Scan(line, bas);
            if (hits.Count == 0) { if (line.Length <= 60) above = Trim(line); continue; }
            if (!Hint.IsMatch(line) && !Hint.IsMatch(above)) continue;
            var h = hits.FirstOrDefault(x => Regex.IsMatch(line[x.End..], @"^[\s()월화수목금토일요,0-9:시분오전후]*(까지|마감|제출)"));
            if (h.Len == 0) h = hits.OrderBy(x => x.Rank).ThenBy(x => x.At).First();
            if (h.Date < bas.AddDays(-1) || h.Date > bas.AddDays(300)) continue;
            var title = Trim(KoDate.Cut(line, h, out _, out bool until));
            foreach (var o in KoDate.Scan(title, bas).AsEnumerable().Reverse()) title = Trim(KoDate.Cut(title, o, out _, out _));
            title = Topic(title);
            if (Vague.IsMatch(title) || title.Length < 2) title = above.Length >= 2 ? Topic(above) : title;
            if (title.Length < 2 || Vague.IsMatch(title)) continue;
            bool isEvent = Kind.IsEvent(title, until) ?? false;
            res.Add(new Found { From = from, Where = where, Title = title, Date = D.Iso(h.Date), IsEvent = isEvent, Folder = isEvent ? "" : Subjects.Guess(title), Text = line });
        }
        return Tidy(res);
    }

    // 채팅에 붙여넣은 것이 "읽고 찾아야 할 긴 글"인가
    public static bool LooksLong(string t) => t != null && (t.Split('\n').Count(l => l.Trim().Length > 0) >= 3 || t.Length >= 140 || (t.Contains('\n') && t.Length >= 60)) && KoDate.Scan(t, D.Today).Count > 0;
}
