// 날짜 읽기와 한 줄 입력. AI 를 거치지 않는다 — 규칙대로만 읽어서 바로 보여 준다.
using System.Text.RegularExpressions;

namespace Seorap;

public static class KoDate
{
    static readonly Dictionary<char, int> WD = new() { ['월'] = 1, ['화'] = 2, ['수'] = 3, ['목'] = 4, ['금'] = 5, ['토'] = 6, ['일'] = 7 };

    static DateOnly? Mk(int y, int m, int d)
    {
        if (m < 1 || m > 12 || d < 1 || y < 1 || y > 9998 || d > DateTime.DaysInMonth(y, m)) return null;
        return new DateOnly(y, m, d);
    }
    // 연도가 없으면 다가오는 쪽으로 읽는다.
    static DateOnly? Upcoming(int m, int d, DateOnly from)
    {
        var v = Mk(from.Year, m, d);
        if (v.HasValue && v.Value < from) v = Mk(from.Year + 1, m, d);
        return v;
    }
    static DateOnly MondayOf(DateOnly d) => d.AddDays(-(D.Wd(d) - 1));
    static DateOnly NextWd(DateOnly from, int wd) { var d = from; for (int i = 0; i < 7 && D.Wd(d) != wd; i++) d = d.AddDays(1); return d; }
    static DateOnly EndOfMonth(DateOnly d) => new(d.Year, d.Month, DateTime.DaysInMonth(d.Year, d.Month));

    static int I(Match m, int g) => int.Parse(m.Groups[g].Value);
    const string Wk = "월화수목금토일";

    // 날짜를 말하는 꼴 — 앞의 것일수록 분명하다. 한 번 읽은 자리는 다시 읽지 않는다.
    static readonly (Regex rx, Func<Match, DateOnly, DateOnly?> read)[] Forms =
    {
        // 2026-12-26 · 2026. 12. 26. · 2026년 12월 26일
        (new(@"(?<!\d)(20\d{2})\s*[.\-/년]\s*(\d{1,2})\s*[.\-/월]\s*(\d{1,2})(?!\d)(?:\s*일|\.)?"), (m, b) => Mk(I(m, 1), I(m, 2), I(m, 3))),
        // 12월 26일 · 12월 26 · 12월 말
        (new(@"(?<!\d)(\d{1,2})\s*월\s*(\d{1,2})(?!\d)(?:\s*일)?"), (m, b) => Upcoming(I(m, 1), I(m, 2), b)),
        (new(@"(?<!\d)(\d{1,2})\s*월\s*말(?=까지|에|\s|$)"), (m, b) => I(m, 1) is >= 1 and <= 12 ? EndOfMonth(new DateOnly(I(m, 1) < b.Month ? b.Year + 1 : b.Year, I(m, 1), 1)) : null),
        // 다음 달 3일
        (new(@"(이번|다음|담)\s*달\s*(\d{1,2})\s*일"), (m, b) => { var f = new DateOnly(b.Year, b.Month, 1).AddMonths(m.Groups[1].Value == "이번" ? 0 : 1); return Mk(f.Year, f.Month, I(m, 2)); }),
        // 12/26
        (new(@"(?<![\d/.:])(\d{1,2})\s?/\s?(\d{1,2})(?![\d/:])"), (m, b) => Upcoming(I(m, 1), I(m, 2), b)),
        // 12.26.(토) · 12.26까지
        (new(@"(?<![\d.])(\d{1,2})\.\s?(\d{1,2})\.?(?=\s*(?:\(\s*[월화수목금토일](?:요일)?\s*[),\s]|까지))"), (m, b) => Upcoming(I(m, 1), I(m, 2), b)),
        // 다음 주 금요일 · 담주 금 · 다다음주 월
        (new(@"(다다음|다음|담|차|이번|금|저번|지난)\s*주\s*([월화수목금토일])(?:요일|욜|(?![가-힣])|(?=까지))"), (m, b) =>
        {
            int off = m.Groups[1].Value switch { "다다음" => 14, "다음" or "담" or "차" => 7, "저번" or "지난" => -7, _ => 0 };
            return MondayOf(b).AddDays(off + WD[m.Groups[2].Value[0]] - 1);
        }),
        // 이번 주말 · 다음 주말
        (new(@"(이번|다음|담)\s*주\s*말(?![가-힣])|(이번|다음|담)\s*주\s*말(?=까지|에)"), (m, b) => MondayOf(b).AddDays((m.Value.StartsWith('이') ? 0 : 7) + 5)),
        // 금요일 · 금욜
        (new(@"(?<![가-힣])([월화수목금토일])(?:요일|욜)"), (m, b) => NextWd(b, WD[m.Groups[1].Value[0]])),
        // 내일 · 모레 · 오늘
        (new(@"(?<![가-힣])(내일\s*모레|낼\s*모레|모레|글피|내일|낼|명일|오늘|금일|어제)"), (m, b) => b.AddDays(m.Groups[1].Value.Replace(" ", "") switch
            { "모레" or "내일모레" or "낼모레" => 2, "글피" => 3, "내일" or "낼" or "명일" => 1, "어제" => -1, _ => 0 })),
        // 3일 뒤 · 2주 후 · 1달 뒤
        (new(@"(?<!\d)(\d{1,3})\s*(일|주일|주|달|개월)\s*(?:뒤|후)"), (m, b) => m.Groups[2].Value switch { "일" => b.AddDays(I(m, 1)), "주" or "주일" => b.AddDays(7 * I(m, 1)), _ => b.AddMonths(Math.Min(24, I(m, 1))) }),
        // 26일까지 · 26일(토)
        (new(@"(?<![\d/.월])(?<![월\d]\s)(\d{1,2})\s*일(?=\s*(?:까지|\(\s*[월화수목금토일](?:요일)?\s*\)|[월화수목금토일]요일)|에(?![가-힣])|날(?![가-힣]))"), (m, b) =>
        {
            var v = Mk(b.Year, b.Month, I(m, 1));
            if (v == null || v < b) { var n = new DateOnly(b.Year, b.Month, 1).AddMonths(1); v = Mk(n.Year, n.Month, I(m, 1)); }
            return v;
        }),
        // 이번 달 말 · 월말까지
        (new(@"(?:이번\s*달|이달)\s*말(?![가-힣])|(?:이번\s*달|이달)\s*말(?=까지|에)|(?<![가-힣])월말(?=까지|\s|$)"), (m, b) => EndOfMonth(b)),
    };

    public readonly record struct Hit(DateOnly Date, int At, int Len, string Bit, int Rank)
    {
        public int End => At + Len;
    }

    // 글 속의 날짜를 있는 자리와 함께 모두 (앞에서부터)
    public static List<Hit> Scan(string text, DateOnly bas)
    {
        var res = new List<Hit>();
        if (string.IsNullOrEmpty(text)) return res;
        for (int i = 0; i < Forms.Length; i++)
            foreach (Match m in Forms[i].rx.Matches(text))
            {
                if (res.Any(h => m.Index < h.End && h.At < m.Index + m.Length)) continue;
                var d = Forms[i].read(m, bas);
                if (d == null) continue;
                // "12/20(일)" 처럼 요일이 적혀 있으면 해를 맞춰 본다 — 이미 지난 날을 내년으로 읽지 않게
                var w = Regex.Match(text[(m.Index + m.Length)..], @"^\s*\(?\s*([월화수목금토일])(?:요일|\s*\)|\s*,)");
                if (w.Success && D.Wd(d.Value) != WD[w.Groups[1].Value[0]] && !m.Value.Contains('주') && d.Value.Year > bas.Year && Mk(d.Value.Year - 1, d.Value.Month, d.Value.Day) is { } prev && D.Wd(prev) == WD[w.Groups[1].Value[0]]) d = prev;
                res.Add(new Hit(d.Value, m.Index, m.Length, m.Value.Trim(), i));
            }
        // "1월 4일 월요일" 의 요일은 앞 날짜에 딸린 말이다 — 따로 세지 않는다
        res.RemoveAll(w => Regex.IsMatch(w.Bit, "^[월화수목금토일](요일|욜)$") && res.Any(h => h != w && h.End <= w.At && text[h.End..w.At].Trim(' ', '(', ',', '\u00a0').Length == 0));
        res.Sort((a, b) => a.At.CompareTo(b.At));
        return res;
    }

    // 문장 하나에서 날짜 하나 — 가장 분명한 꼴로 적힌 것
    public static DateOnly? Resolve(string text, DateOnly bas)
    {
        var l = Scan(Regex.Replace(text ?? "", @"\s+", " "), bas);
        return l.Count == 0 ? null : l.OrderBy(h => h.Rank).ThenBy(h => h.At).First().Date;
    }

    // 공지·과제 안내 속의 날짜를 전부 (같은 날은 한 번만)
    public static List<(DateOnly date, string bit)> FindAll(string text, DateOnly bas)
    {
        var res = new List<(DateOnly, string)>();
        foreach (var h in Scan(text, bas)) if (!res.Any(x => x.Item1 == h.Date)) res.Add((h.Date, h.Bit));
        return res;
    }

    // 날짜 뒤에 붙은 요일·시각·조사
    static readonly Regex Tail = new(@"^\s*(?:\(\s*[월화수목금토일](?:요일)?\s*\)|[월화수목금토일]요일)?\s*,?\s*(?<time>(?:(?:오전|오후|아침|저녁|밤|낮)\s*)?(?:\d{1,2}\s*시(?:\s*\d{1,2}\s*분|\s*반)?|\d{1,2}:\d{2})|자정|정오)?\s*(?<josa>까지(?:는|로|요|야|임|입니다|예요|이에요)?|에는|에(?![가-힣])|날(?![가-힣])|부터|\s*~)?");
    // 날짜 부분을 도려낸 나머지 글과, 적혀 있던 시각
    public static string Cut(string text, Hit h, out string time, out bool until)
    {
        var m = Tail.Match(text[h.End..]);
        time = m.Groups["time"].Value.Trim();
        until = m.Groups["josa"].Value.StartsWith("까지");
        return (text[..h.At].TrimEnd() + " " + text[(h.End + m.Length)..].TrimStart()).Trim();
    }

    // ── 한 줄 입력의 날짜 낱말 하나 ──
    public static DateOnly? Token(string tok, string next, out bool usedNext)
    {
        usedNext = false;
        var today = D.Today;
        var t = Regex.Replace(tok.Trim(), "까지$", "");
        Match m;
        if ((m = Regex.Match(t, @"^(\d{4})[-./](\d{1,2})[-./](\d{1,2})$")).Success) return Mk(I(m, 1), I(m, 2), I(m, 3));
        // 1-6 은 반 이름일 때가 많다. 11-30 처럼 두 자리가 있을 때만 날짜로 본다.
        if ((m = Regex.Match(t, @"^(\d{1,2})([-./])(\d{1,2})$")).Success) return m.Groups[2].Value != "/" && I(m, 1) < 10 && I(m, 3) < 10 ? null : Upcoming(I(m, 1), I(m, 3), today);
        if ((m = Regex.Match(t, @"^(\d{1,2})월(\d{1,2})일?$")).Success) return Upcoming(I(m, 1), I(m, 2), today);
        if ((m = Regex.Match(t, @"^\+(\d{1,3})(일)?$")).Success) return today.AddDays(I(m, 1));
        if ((m = Regex.Match(t, @"^\+(\d{1,2})주$")).Success) return today.AddDays(7 * I(m, 1));
        if ((m = Regex.Match(t, @"^(\d{1,3})(일|주)(뒤|후)$")).Success) return today.AddDays(I(m, 1) * (m.Groups[2].Value == "주" ? 7 : 1));
        switch (t)
        {
            case "오늘": return today;
            case "내일": case "낼": return today.AddDays(1);
            case "모레": case "내일모레": return today.AddDays(2);
            case "글피": return today.AddDays(3);
        }
        if ((m = Regex.Match(t, @"^(이번주|이번|다음주|담주|다음|차주|다다음주)?([월화수목금토일])(요일|욜)?$")).Success)
        {
            int wd = WD[m.Groups[2].Value[0]];
            var scope = m.Groups[1].Value;
            if (scope == "다다음주") return MondayOf(today).AddDays(14 + wd - 1);
            if (scope is "다음주" or "담주" or "다음" or "차주") return MondayOf(today).AddDays(7 + wd - 1);
            if (scope is "이번주" or "이번") return MondayOf(today).AddDays(wd - 1);
            return NextWd(today, wd);
        }
        // "다음주 금" 처럼 두 낱말
        if (t is "다음주" or "담주" or "이번주" or "차주" or "다다음주" && next != null && Regex.IsMatch(next, "^[월화수목금토일](요일|욜)?(까지)?$"))
        {
            usedNext = true;
            return Token(t + next, null, out _);
        }
        return null;
    }
}

// ─────────────────────────────── 한 줄 입력 ───────────────────────────────
//   금요일까지 화학 보고서                평소 말투 그대로
//   11/30 적분 수행평가 #수학/적분        #과목
//   내일 국어 발표 !                      ! = 과제가 아니라 일정
//   금 과학 보고서 ~매주                   ~매일 ~매주 ~매월 ~매년, ~매주월수, ~12/31 = 반복 끝
//   +3 영어 단어 > 30개씩                  > 뒤는 메모
//   12/1 @수학 ...                        @ = 클래스룸의 기한 없는 과제를 골라 날짜 붙이기
public sealed class Cmd
{
    public string Title = "", Date, Folder = "", Body = "", Freq, Until, Time = "";
    public bool IsEvent, DateGiven, FolderGiven, SaidUntil;
    public int Dates;                // 글에 든 날짜 수
    public List<int> Weekdays = new();
    public string AssignQuery;       // @ 뒤에 친 글자 (고르기 전)
}

public static class Command
{
    public static Cmd Parse(string text)
    {
        var c = new Cmd();
        text = (text ?? "").Trim();
        int gt = text.IndexOf(" >", StringComparison.Ordinal);
        if (text.StartsWith('>')) gt = 0;
        if (gt >= 0) { c.Body = text[(gt + (gt == 0 ? 1 : 2))..].Trim(); text = text[..gt]; }

        var rest = new List<string>();
        var toks = text.Split(' ', StringSplitOptions.RemoveEmptyEntries).ToList();
        for (int i = 0; i < toks.Count; i++)
        {
            var t = toks[i];
            if (t.StartsWith('#') && t.Length > 1) { c.Folder = Store.CleanFolder(t[1..]); c.FolderGiven = true; continue; }
            if (t is "!" or "!일정") { c.IsEvent = true; continue; }
            if (t.StartsWith('@')) { c.AssignQuery = string.Join(" ", toks.Skip(i))[1..]; break; }
            if (t.StartsWith('~') && t.Length > 1)
            {
                var r = t[1..];
                var until = KoDate.Token(r, null, out _);
                if (until.HasValue && !Regex.IsMatch(r, "^[월화수목금토일]")) { c.Until = D.Iso(until.Value); continue; }
                if (r.StartsWith("매일")) c.Freq = "daily";
                else if (r.StartsWith("매월") || r.StartsWith("매달")) c.Freq = "monthly";
                else if (r.StartsWith("매년")) c.Freq = "yearly";
                else if (r.StartsWith("매주")) { c.Freq = "weekly"; r = r[2..]; }
                else c.Freq = "weekly";
                if (c.Freq == "weekly")
                    foreach (var ch in r.TrimStart(':')) { int w = "월화수목금토일".IndexOf(ch); if (w >= 0 && !c.Weekdays.Contains(w + 1)) c.Weekdays.Add(w + 1); }
                continue;
            }
            rest.Add(t);
        }

        // 맨 앞이나 맨 뒤 낱말이 "금"·"+3"·"11-30" 같은 짧은 날짜인지 먼저 보고, 아니면 글 속에서 찾는다
        var line = string.Join(" ", rest);
        var hits = KoDate.Scan(line, D.Today);
        c.Dates = hits.Select(h => h.Date).Distinct().Count();
        if (hits.Count > 0)
        {
            var h = hits.OrderBy(x => x.Rank).ThenBy(x => x.At).First();
            c.Date = D.Iso(h.Date); c.DateGiven = true;
            line = KoDate.Cut(line, h, out c.Time, out c.SaidUntil);
        }
        else
            foreach (int i in rest.Count > 1 ? new[] { 0, rest.Count - 1 } : new[] { 0 })
            {
                if (rest.Count == 0) break;
                var d = KoDate.Token(rest[i], i + 1 < rest.Count ? rest[i + 1] : null, out bool used);
                if (!d.HasValue && i == rest.Count - 1 && i > 0) { d = KoDate.Token(rest[i - 1], rest[i], out used); if (d.HasValue && used) { rest.RemoveRange(i - 1, 2); Take(d.Value); break; } d = null; }
                if (!d.HasValue) continue;
                c.SaidUntil = rest[i].EndsWith("까지");
                rest.RemoveRange(i, used ? 2 : 1);
                Take(d.Value);
                break;
            }
        void Take(DateOnly d) { c.Date = D.Iso(d); c.DateGiven = true; c.Dates = 1; line = string.Join(" ", rest); }

        c.Title = Clean(line);
        c.Title = WithTime(c.Title, c.Time, c.SaidUntil);
        c.Date ??= D.TodayIso;
        return c;
    }

    // 적힌 시각은 제목 끝에 남긴다 (하루의 끝을 뜻하는 것은 빼고)
    public static string WithTime(string title, string time, bool until) =>
        time.Length == 0 || time is "23:59" or "자정" or "24시" || Regex.IsMatch(title, @"\d\s*시(?![가-힣])|\d:\d\d") ? title : (title.Length > 0 ? title + " " : "") + (until ? "(" + time + "까지)" : time);
    // 말끝의 군더더기를 뗀다 ("있어", "넣어줘", "과제로 추가해 줘")
    static readonly Regex TailWords = new(@"\s*(?:(?:과제|일정)(?:로|에)?\s*)?(?:추가|등록|기록)?(?:해\s*줘|해\s*주세요|넣어\s*줘|넣어\s*주세요|적어\s*줘|해\s*놔|넣어)\s*[.!~]*$|\s+(?:있어|있음|있다|있어요|있습니다|있대|해야\s*(?:해|함|돼|됨|해요|한다|됩니다)|내야\s*(?:해|함|돼|됨))\s*[.!~]*$|\s+(?:과제|일정)(?:로|에)\s*$|\s+추가\s*$");
    public static string Clean(string t)
    {
        t = Regex.Replace(t ?? "", @"\s+", " ").Trim();
        for (int i = 0; i < 3; i++) { var n = TailWords.Replace(t, "").Trim(); if (n == t || n.Length == 0) break; t = n; }
        t = Regex.Replace(t, @"^(?:까지|에|,|·|-|:)\s*|\s*(?:,|·|-|:|\.)$", "").Trim();
        return t;
    }
}

// 과제인지 일정인지 — 낱말로 분명할 때만
public static class Kind
{
    static readonly Regex Task = new(@"보고서|레포트|리포트|수행|평가|숙제|과제|제출|시험|고사|퀴즈|발표|피피티|ppt|학습지|활동지|문제|풀이|감상문|소감문|독후감|에세이|신청서|양식|설문|원고|대본|자소서|자기소개서|탐구|실험|준비물|마감|단어|암기|복습|예습|계획서|포스터|초안|최종본|써\s*오|해\s*오|가져오", RegexOptions.IgnoreCase);
    static readonly Regex Event = new(@"치과|병원|안과|피부과|정형외과|약속|모임|회의|미팅|여행|생일|학원|과외|영화|캠프|행사|축제|콘서트|공연|봉사|상담|면접|방학식|개학|졸업식|입학식|결혼식|파티|점심|저녁\s*식사|외식|등산|놀러|만나|알바");
    public static bool? IsEvent(string text, bool saidUntil)
    {
        bool t = saidUntil || Task.IsMatch(text), e = Event.IsMatch(text);
        return t == e ? null : e;
    }
}

// AI 없이도 뜻이 분명한 말 — "물리 보고서 금요일", "토요일 3시 치과". 조금이라도 애매하면 null 이고 AI 가 읽는다.
public static class Quick
{
    static readonly Regex Ask = new(@"[?？]|뭐|무엇|무슨|언제|어디|몇|어떤|어떻게|알려|보여|찾아|정리|요약|브리핑|왜");
    static readonly Regex Order = new(@"바꿔|바꾸|변경|수정|고쳐|옮겨|옮기|미뤄|미루|미룰|당겨|연기|지워|지우|삭제|취소|빼\s*줘|끝냈|끝났|끝내|다\s*했|했어|했다|완료|냈어|냈다|제출했|붙여|파일|첨부|되돌|그거|이거|저거|방금|아까|아니|말고|안\s*해");
    static readonly Regex Many = new(@"그리고|이랑\s|랑\s|하고\s|,|;|/\s|&|\s및\s");
    public static Cmd Read(string text)
    {
        var t = (text ?? "").Trim();
        if (t.Length < 4 || t.Length > 60 || t.Contains('\n') || t.Contains("http")) return null;
        if (Ask.IsMatch(t) || Order.IsMatch(t) || Many.IsMatch(t)) return null;
        var c = Command.Parse(t);
        if (!c.DateGiven || c.Dates != 1 || c.AssignQuery != null || c.Title.Length < 2 || Talk(c.Title)) return null;
        if (!c.IsEvent)
        {
            var ev = Kind.IsEvent(c.Title, c.SaidUntil);
            if (ev == null) return null;
            c.IsEvent = ev.Value;
        }
        if (!c.FolderGiven && !c.IsEvent) c.Folder = Subjects.Guess(c.Title);
        return c;
    }
    // 제목이 아니라 하는 말로 끝난다 ("설문은 할래", "보고서 낼게") — 이미 있는 것 이야기일 수 있어서 AI 가 읽는다
    static bool Talk(string t)
    {
        t = Regex.Replace(t.TrimEnd(' ', '.', '!', '~'), "요$", "");
        if (Regex.IsMatch(t, @"(?:거야|거예|건데|는데|인데|은데|지만|니까|라서|해서|려고|하자|가자|싶어|싶다|싶은데|같아|모르겠어|되나|되겠지|됐어|돼|래서|기로\s*했어|기로\s*함|하면|해도)$")) return true;
        return t.Length >= 2 && t[^1] is '래' or '게' or '까' && t[^2] is >= '가' and <= '힣' && (t[^2] - '가') % 28 == 8;      // ㄹ받침 + 래·게·까: 할래, 낼게, 갈까
    }

    // ── 이미 있는 것에 하는 말 ── 이름만 떼어 낸다("수집은" 의 '은' 도 그대로 둔다). 맞는 과제를 찾는 일은 Names 가 한다.
    const string PL = @"\s*(?:줘|줘요|주세요|줄래|주라|놔|놔줘|둬|버려|라|자|요)?\s*[.!~]*$";
    static string Named(Match m) => m.Success ? m.Groups["n"].Value.Trim() : null;
    static bool Doubt(string t) => t == null || t.Length > 60 || t.Contains('\n') || Regex.IsMatch(t, @"안\s|못\s|[?？]");
    public static bool IsThat(string name) => Regex.IsMatch(name ?? "", @"^(?:그거|이거|저거|그것|이것|그\s*과제|이\s*과제|(?:방금|아까)(?:\s*(?:그|넣은|추가한|만든|한|바꾼|말한))?(?:\s*(?:거|것|건|걸))?)?(?:은|는|을|를|도)?$");
    // "물리 보고서 끝냈어"
    public static string Finished(string t) => Doubt(t) ? null : Named(Regex.Match(t.Trim(), @"^(?<n>.{2,40}?)\s*(?:과제|숙제)?\s*(?:다\s*)?(?:끝냈어|끝냈다|끝났어|끝났다|끝냄|했어|했다|제출했어|제출했다|제출함|냈어|완료)(?:요)?\s*[.!~]*$"));
    // "치과 지워줘"
    public static string Erased(string t) => Doubt(t) ? null : Named(Regex.Match(t.Trim(), @"^(?<n>.{0,40}?)\s*(?:좀\s*)?(?:지워|지우기|삭제해|삭제|없애)" + PL));
    // "물리 보고서 폴더 열어줘"
    public static string Opened(string t) => Doubt(t) ? null : Named(Regex.Match(t.Trim(), @"^(?<n>.{0,40}?)\s*(?:폴더|파일)?\s*(?:좀\s*)?(?:열어|열기)" + PL));
    // "하루만 미뤄줘" — 그 과제의 날짜에서 며칠. 당기면 음수
    static readonly Regex ShiftRx = new(@"^(?<n>.{0,40}?)\s*(?<k>하루|이틀|사흘|나흘|닷새|일주일|한\s*주|두\s*주|보름|\d{1,2}\s*일|\d{1,2}\s*주일?)\s*(?:만|정도|쯤|씩)?\s*(?:더\s*)?(?:뒤로|앞으로)?\s*(?<v>미뤄|미루기|늦춰|늦추기|연기해|연기|당겨|당기기|앞당겨|앞당기기)" + PL);
    public static (string name, int days)? Shift(string t)
    {
        if (Doubt(t)) return null;
        var m = ShiftRx.Match(t.Trim());
        if (!m.Success) return null;
        var k = Regex.Replace(m.Groups["k"].Value, @"\s", "");
        int n = k switch { "하루" => 1, "이틀" => 2, "사흘" => 3, "나흘" => 4, "닷새" => 5, "일주일" or "한주" => 7, "두주" => 14, "보름" => 15, _ => int.Parse(Regex.Match(k, @"\d+").Value) * (k.Contains('주') ? 7 : 1) };
        if (n is 0 or > 90) return null;
        return (Named(m), m.Groups["v"].Value.Contains('당') ? -n : n);
    }
    // "소감문 1월 3일로 바꿔줘" — 날짜가 딱 하나일 때
    public static (string name, string date)? Moved(string t)
    {
        if (Doubt(t)) return null;
        t = t.Trim();
        var hits = KoDate.Scan(t, D.Today);
        if (hits.Count != 1) return null;
        var h = hits[0];
        if (!Regex.IsMatch(t[h.End..], @"^\s*(?:\(\s*[월화수목금토일]\s*\)|[월화수목금토일]요일)?\s*(?:까지)?(?:로|으로)?\s*(?:날짜\s*|마감\s*)?(?:바꿔|바꾸기|변경해|변경|수정해|옮겨|옮기기|미뤄|미루기|늦춰|당겨|앞당겨|연기해)" + PL)) return null;
        var name = Regex.Replace(t[..h.At].Trim(), @"\s*(?:날짜|마감|마감일|기한)?\s*(?:은|는|을|를)?$", "");
        return (name, D.Iso(h.Date));
    }
    // 놓은 파일을 어디에 — "물리 보고서에 붙여줘", "물리 보고서"
    public static string AttachTo(string t) => Doubt(t) || Regex.IsMatch(t, @"\d\s*번|찾아|읽|뭐|언제") ? null
        : Named(Regex.Match(t.Trim(), @"^(?:(?:이거|이것|이\s*파일|이\s*그림|파일)\s*(?:들)?\s*(?:을|를|은|는)?\s*)?(?<n>.{2,40}?)\s*(?:과제|숙제)?\s*(?:에다가|에다|에|로)?\s*(?:좀\s*)?(?:붙여|넣어|첨부해|첨부|추가해|추가)?" + PL));

    public static bool IsBriefing(string t) => Regex.IsMatch((t ?? "").Trim(), @"^(?:오늘|이번\s*주|다음\s*주)?\s*(?:브리핑|일정\s*정리|과제\s*정리|할\s*일\s*정리)\s*(?:좀|해\s*줘|해줘요|해\s*주세요|알려\s*줘|보여\s*줘)?\s*[.!~]*$");
    public static bool IsUndo(string t) => Regex.IsMatch((t ?? "").Trim(), @"^(?:(?:방금|아까|지금)\s*)?(?:(?:넣은|추가한|만든|한|바꾼|고친|옮긴|미룬|지운|붙인|끝낸)\s*)?(?:거|것|걸|건)?\s*(?:을|를|은|는)?\s*(?:다시\s*)?(?:되돌려|되돌리기|원래대로|취소|취소해|실행\s*취소)\s*(?:해\s*줘|줘|주세요|놔|놔줘)?\s*[.!~]*$");
}

// 제목을 보고 어느 과목인지 짐작한다 — 과목 이름, 흔한 다른 이름, 지금까지 같은 낱말이 어느 과목에 있었는지
public static class Subjects
{
    static readonly (string key, string[] words)[] Common =
    {
        ("국어", new[] { "국어", "문학", "비문학", "화작", "언매" }),
        ("수학", new[] { "수학", "기하", "벡터", "기벡", "적분", "미적", "확률", "통계", "적통", "행렬" }),
        ("영어", new[] { "영어", "토플", "영단어", "영작" }),
        ("물리", new[] { "물리", "전자기", "역학" }),
        ("화학", new[] { "화학" }),
        ("생명", new[] { "생명", "생물", "생2", "생II", "생Ⅱ" }),
        ("지구과학", new[] { "지구과학", "지학", "지2", "지II", "지Ⅱ", "천문" }),
        ("정보", new[] { "정보", "코딩", "프로그래밍", "컴사", "컴퓨팅", "파이썬", "백준" }),
        ("한국사", new[] { "한국사", "역사" }),
        ("진로", new[] { "진로" }),
        ("자율", new[] { "자율" }),
    };
    // 나만 쓰는 낱말은 소스가 아니라 자료 폴더의 과목낱말.json 에 적는다: { "자율": ["동아리 이름"], "빼기": ["과목이 아닌 폴더"] }
    const string OwnFile = "과목낱말.json";
    static string ownAt; static (string key, string[] words)[] alias; static string[] hide;
    internal static void Reread() => ownAt = null;
    static void Own()
    {
        var p = Path.Combine(Store.DataDir, OwnFile);
        if (ownAt == p) return;
        ownAt = p; hide = Array.Empty<string>();
        var all = Common.ToDictionary(a => a.key, a => a.words);
        try
        {
            if (File.Exists(p) && System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(p)) is System.Text.Json.Nodes.JsonObject o)
                foreach (var (k, v) in o)
                {
                    var l = v.AsArray().Select(x => (string)x).Where(x => !string.IsNullOrWhiteSpace(x)).ToArray();
                    if (k == "빼기") hide = l; else all[k] = all.TryGetValue(k, out var had) ? had.Concat(l).ToArray() : l;
                }
        }
        catch (Exception e) { Classroom.Log(OwnFile + " 을 읽지 못했어요: " + e.Message); }
        alias = all.Select(a => (a.Key, a.Value)).ToArray();
    }
    static (string key, string[] words)[] Alias { get { Own(); return alias; } }
    public static bool Hidden(string folder) { Own(); return hide.Any(h => folder.StartsWith(h, StringComparison.Ordinal)); }
    static readonly HashSet<string> Plain = new() { "제출", "보고서", "과제", "작성", "발표", "안내", "활동", "수행평가", "수행", "평가", "관련", "양식", "최종", "파일", "선생님", "학년", "학년도", "1학년", "마감", "준비", "자료", "계획서", "소감문", "감상문", "시험", "주간", "종합", "안내사항", "실시하는", "이번", "업로드" };

    static string Norm(string s) => Regex.Replace(Regex.Replace(s ?? "", @"\s+", ""), @"(?:Ⅰ|Ⅱ|II|I|\d+)$", "").ToLowerInvariant();
    // 낱말 하나가 과목을 부르는 말이면 그 과목들 (지학 → 지구과학2). 과목이 아니면 빈 목록
    public static List<string> Called(string w)
    {
        var n = Norm(w);
        if (n.Length < 2) return new();
        var all = Store.AllFolders().Where(f => !f.StartsWith("클래스룸") && !Hidden(f)).ToList();
        var key = Alias.FirstOrDefault(a => a.key == n || a.words.Any(x => Norm(x) == n)).key;
        return all.Where(f => Norm(Store.LeafOf(f)) == n || (key != null && Norm(Store.LeafOf(f)).StartsWith(key))).ToList();
    }
    // AI 가 말한 과목 이름을 서랍에 있는 과목으로. 없는 과목은 새로 만들지 않고 제목으로 짐작한다.
    public static string Map(string subject, string title)
    {
        var n = Norm(subject);
        if (n.Length >= 2)
        {
            var all = Store.AllFolders().Where(f => !f.StartsWith("클래스룸") && !Hidden(f)).ToList();
            var hit = all.FirstOrDefault(f => Store.LeafOf(f) == subject) ?? all.Where(f => Norm(Store.LeafOf(f)) == n).OrderBy(f => f.Length).FirstOrDefault()
                ?? all.Where(f => Norm(Store.LeafOf(f)).StartsWith(n) || n.StartsWith(Norm(Store.LeafOf(f)))).OrderBy(f => f.Length).FirstOrDefault();
            if (hit != null) return hit;
        }
        var g = Guess(title);
        return g.Length > 0 ? g : Guess(subject);
    }
    public static IEnumerable<string> Words(string s) => Regex.Split(s ?? "", @"[^\p{L}\p{N}]+").Where(w => w.Length >= 2 && !Plain.Contains(w) && !Regex.IsMatch(w, @"^\d+$")).Select(w => w.ToLowerInvariant()).Distinct();

    public static string Guess(string title)
    {
        if (string.IsNullOrWhiteSpace(title)) return "";
        var flat = Regex.Replace(title, @"\s+", "").ToLowerInvariant();
        var folders = Store.AllFolders().Where(f => !f.StartsWith("클래스룸") && !Hidden(f)).ToList();
        var score = folders.ToDictionary(f => f, f => 0.0);
        foreach (var f in folders)
        {
            var leaf = Norm(Store.LeafOf(f));
            if (leaf.Length >= 2 && flat.Contains(leaf)) score[f] += 10 + leaf.Length;
            foreach (var (key, words) in Alias) if (leaf.StartsWith(key) && words.Any(w => flat.Contains(w.ToLowerInvariant()))) { score[f] += 7; break; }
        }
        foreach (var w in Words(title))
        {
            var with = Store.Events.Where(e => e.Folder.Length > 0 && e.Title.Contains(w, StringComparison.OrdinalIgnoreCase)).GroupBy(e => e.Folder).ToDictionary(g => g.Key, g => g.Count());
            int all = with.Values.Sum();
            foreach (var (f, n) in with) if (n * 5 >= all * 4 && score.ContainsKey(f)) score[f] += 2 + Math.Min(3, n);
        }
        var best = score.OrderByDescending(x => x.Value).ThenBy(x => x.Key.Length).Take(2).ToList();
        if (best.Count == 0 || best[0].Value < 5) return "";
        return best.Count > 1 && best[1].Value == best[0].Value && !best[1].Key.StartsWith(best[0].Key) ? "" : best[0].Key;
    }
}
