// 카톡에서 과제 찾기 — 윈도우 카카오톡 창에 보이는 글을 화면 읽기 기능(UI Automation)으로 읽는다.
// 대화 DB 를 풀거나 비공식 통로를 쓰지 않는다. 고른 방만 보고, 고른 방이 없으면 아무것도 하지 않는다.
//
//  · 평소(1분마다)   채팅 목록에 보이는 마지막 글과, 이미 열어 둔 고른 방에 보이는 글만 읽는다. 방을 열지 않는다.
//  · "카톡 확인"     고른 방을 하나씩 열어 위로 넘기며 지난 글까지 읽고, 서랍이 연 방만 닫는다. 상대에게 읽음으로 보인다.
//
// 대화는 저장하지 않는다. 할 일로 보이는 글만 '찾은 것' 에 담고, 나머지는 다시 읽지 않도록 지문만 남긴다.
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using System.Windows.Automation;

namespace Seorap;

// 대화 속 글 하나
public sealed record Talk(string Who, string Text, DateOnly? Day, string Time);
// 채팅 목록의 한 줄
public sealed record RoomLine(string Room, string Last, string When);

public static class Kakao
{
    public static List<string> Rooms => (Store.Settings["kakaoRooms"] as JsonArray)?.Select(n => (string)n).Where(s => !string.IsNullOrWhiteSpace(s)).ToList() ?? new();
    public static void SetRooms(IEnumerable<string> l)
    {
        Store.Settings["kakaoRooms"] = new JsonArray(l.Distinct().Select(s => (JsonNode)JsonValue.Create(s)).ToArray());
        Store.SaveSettings(); StatusChanged?.Invoke();
        if (Rooms.Count > 0) _ = Quiet();
    }
    public static bool Busy { get; private set; }
    public static string Status { get; private set; } = "";
    public static event Action StatusChanged;
    static void Say(string s) { Status = s; UI.Post(() => StatusChanged?.Invoke()); }
    static CancellationTokenSource cts;
    static readonly SemaphoreSlim one = new(1, 1);
    static System.Windows.Forms.Timer timer;

    public static void Start()
    {
        var last = Store.S("kakaoLast"); if (last != null) Status = last;
        timer = new System.Windows.Forms.Timer { Interval = 60000 };
        timer.Tick += (s, e) => _ = Quiet();
        timer.Start();
        _ = Quiet();
    }
    public static void Stop() => cts?.Cancel();

    // ─────────────────────────── 글 읽기 규칙 (화면 없이 시험할 수 있다) ───────────────────────────

    const string Clock = @"(?:오전|오후)\s*\d{1,2}:\d{2}";
    static readonly Regex EndTime = new(@",\s*(" + Clock + @")\s*$"), DayLine = new(@"^\s*(\d{4})년\s*(\d{1,2})월\s*(\d{1,2})일(?:\s*[월화수목금토일]요일)?\s*$");
    static readonly Regex EndWhen = new(@",\s*(" + Clock + @"|어제|\d{1,2}월\s*\d{1,2}일|\d{2,4}[.\-]\s*\d{1,2}[.\-]\s*\d{1,2}\.?)\s*$");

    // "방 이름, 23명, 새로운 메시지 6개, 알림 꺼짐, 마지막 글, 오전 9:12" — 가운데 셋은 있을 때만. 오래된 것은 "26. 12. 22."
    const string Marks = @"(?:\d{1,4}명|새로운 메시지 \d+\+?개|알림 꺼짐)";
    public static RoomLine ReadRoom(string name, IEnumerable<string> known = null)
    {
        name = (name ?? "").Trim();
        if (name.Length == 0) return null;
        string when = "";
        var t = EndWhen.Match(name);
        var body = name;
        if (t.Success) { when = t.Groups[1].Value; body = name[..t.Index]; }
        // 방 이름에 쉼표가 있을 수 있으니 아는 이름부터
        var k = known?.Where(r => body == r || body.StartsWith(r + ",", StringComparison.Ordinal)).OrderByDescending(r => r.Length).FirstOrDefault();
        string room, rest;
        if (k != null) { room = k; rest = body[k.Length..].TrimStart(',', ' '); }
        else
        {
            var m = Regex.Match(body, @"^(.{1,80}?),\s*(?=" + Marks + @"\s*(?:,|$))");
            if (m.Success) { room = m.Groups[1].Value.Trim(); rest = body[m.Length..].Trim(); }
            else { int c = body.IndexOf(','); room = (c < 0 ? body : body[..c]).Trim(); rest = c < 0 ? "" : body[(c + 1)..].Trim(); }
        }
        rest = Regex.Replace(rest, "^(?:" + Marks + @"\s*(?:,\s*|$)){1,3}", "");
        return room.Length == 0 ? null : new RoomLine(room, rest, when);
    }

    // "보낸 사람, 내용, 오전 9:12" — 내가 보낸 글에는 보낸 사람이 없다. 사진·파일·이모티콘은 건너뛴다.
    public static Talk ReadTalk(string name)
    {
        name = (name ?? "").Replace("\r\n", "\n").Trim();
        var t = EndTime.Match(name);
        if (!t.Success) return null;
        var body = name[..t.Index].Trim();
        string who = null;
        var m = Regex.Match(body, @"^([^,\n]{1,20}),\s*(?=\S)");
        if (m.Success) { who = m.Groups[1].Value.Trim(); body = body[m.Length..].Trim(); }
        if (body.Length == 0) { body = who ?? ""; who = null; }
        if (Regex.IsMatch(body, @"^(?:사진|동영상|이모티콘|스티커|음성메시지|보이스톡.*|페이스톡.*|사진\s*\d+장|삭제된 메시지입니다\.?)$")) return null;
        if (Regex.IsMatch(name, @",\s*유효기간") && Regex.IsMatch(name, @"용량")) return null;
        return new Talk(who, body, null, Regex.Replace(t.Groups[1].Value, @"\s+", " "));
    }
    static int Minutes(string clock) { var m = Regex.Match(clock ?? "", @"(오전|오후)\s*(\d{1,2}):(\d{2})"); return !m.Success ? -1 : (int.Parse(m.Groups[2].Value) % 12 + (m.Groups[1].Value == "오후" ? 12 : 0)) * 60 + int.Parse(m.Groups[3].Value); }

    // ─────────────── 방 창 읽기: 창 속 요소들 → 말 ───────────────
    //
    // 말 하나는 겉 요소(CommonChatItemDelegate, 이름이 "보낸 사람, 내용, 오전 9:12")와 속 요소(본문 TalkObjectText, 사진·링크 상자, 시각 …)로 되어 있다.
    // 카톡이 말풍선을 돌려쓰면서 넘길 때마다 절반쯤은 겉 요소가 빠진다. 그런 말은 속 요소로 읽는다.
    // 막 넘긴 순간에는 거꾸로 겉만 있고 속이 빈 말이 있다. 그럴 때는 채워지기를 기다린다.

    // 창 속 요소 하나. 읽은 순간의 값. Box 는 묶음 상자(Group)
    internal readonly record struct Bit(string Cls, string Name = "", string Value = "", int X = 0, int Y = 0, int W = 0, int H = 0, bool Box = false) { public int End => Y + H; }
    // 말 하나. Day 가 있으면 날짜 줄. Soft 는 글이 아닌 것(공지·일정·사진 …), Skip 은 그중 읽을 것이 없는 것. Time 은 한 사람이 이어 한 말의 맨 끝에만 있기도 하다.
    internal sealed class Line
    {
        public string Who, Text = "", Time = ""; public DateOnly? Day; public bool Soft, Skip, Bare, Sure = true; public int Top, End; public Bit? More;
        public int At, Size;                       // 겉이 있든 없든 똑같이 재어지는 자리 (알맹이 상자의 위끝과 높이)
        public Line Twin; public string Full;      // 이어 붙인 목록 속의 이 말, 500자가 넘는 글의 전체
        public bool Same(Line o) => Day != null || o.Day != null ? Day == o.Day : (Time == "" || o.Time == "" || Time == o.Time) && Soft == o.Soft && (Soft || Text == o.Text);
        public void Fill(Line o) { if (Time == "") Time = o.Time; Who ??= o.Who; More ??= o.More; if (Soft && o.Text.Length > Text.Length) { Text = o.Text; Skip = o.Skip; } }
    }
    static readonly Regex OnlyClock = new("^" + Clock + "$");
    static bool Body(Bit b) => b.Cls == "TalkObjectText" || b.Box && b.Cls is not ("" or "Control");       // 말풍선의 알맹이. 'Control' 상자는 날짜 줄이다
    internal const string TopLine = "지난 대화 보기";                                                                  // 이 컴퓨터에 있는 대화의 맨 위에 붙는 줄
    const string Scrap = "UniversalScrapContainer";                                                         // 링크 미리보기
    // 말 사이의 거리들은 배율 200% 화면에서 잰 것이다. 방 창이 놓인 화면의 거리로 바꾼다
    internal static double Scale = 2;
    static double Px(double n) => n * Scale / 2;
    static bool Boxed(Bit b) => Body(b) || b.Box && b.Cls == "Control";                                     // 자리를 정하는 상자: 말풍선의 알맹이나 날짜 줄
    static bool IsClock(Bit b) => b.Cls == "BaseText" && OnlyClock.IsMatch(b.Name);
    // 겉 요소가 없을 때, 상자 e 가 앞 말에 딸린 것인가 — 앞 상자 안에 있거나, 말풍선에 붙는 리액션이거나, 주소가 든 글 바로 밑의 링크 미리보기
    static bool Belongs(List<Bit> inner, Bit e)
    {
        int k = inner.FindLastIndex(Body); if (k < 0) return false;
        var p = inner[k];
        if (p.Box && e.X >= p.X && e.X + e.W <= p.X + p.W && e.Y >= p.Y && e.End <= p.End || e.Cls.Contains("Reaction")) return true;
        return !inner.Any(IsClock) && e.Cls == Scrap && p.Cls == "TalkObjectText" && e.Y >= p.End && e.Y - p.End < Px(20) && Regex.IsMatch(p.Value, @"https?://|www\.|\.[a-z]{2,}(?:/|\b)");
    }
    // 겉 요소가 없을 때, e 가 지금까지 모은 말과 떨어져 있나 (딴 말의 것이다). 앞 말에 묶으면 둘 다 망가진다
    static bool Away(List<Bit> inner, Bit e)
    {
        var mine = inner.Where(q => Boxed(q) || q.Name == More).ToList();
        if (mine.Count == 0)                                                                                // 아직 이름표나 프로필뿐이다. 시각과 안 읽은 수는 알맹이보다 뒤에 나온다
        {
            int gap = e.Y - inner[^1].End;
            return Boxed(e) && inner.Any(q => q.Cls == "BaseText" && (OnlyClock.IsMatch(q.Name) || Regex.IsMatch(q.Name, @"^\d{1,4}$"))) || gap < Px(-100) || gap > Px(60);
        }
        if (!inner.Any(Body)) return e.Y < mine[0].Y || e.End > mine[0].End;                                 // 날짜 줄이나 안내 줄은 상자 안의 것만
        return e.End < inner.Min(q => q.Y) - Px(16) || e.Name != More && e.Y >= mine.Max(q => q.End) + (OnlyClock.IsMatch(e.Name) ? Px(40) : 0);
    }
    const string More = "전체보기";                                                                          // 500자가 넘는 글은 여기까지만 보이고 이 글자가 붙는다
    static string Flat(string s) => (s ?? "").Replace("\r\n", "\n").Replace('\u2029', '\n').Trim();

    // 자리가 겹쳐도 딴 말의 것인가 — 본문은 하나뿐이고, 시각 뒤에는 이름이나 알맹이가 오지 않는다
    static bool Another(List<Bit> inner, Bit e) => e.Cls == "TalkObjectText" && inner.Any(q => q.Cls == e.Cls) || (Boxed(e) || e.Cls == "TalkProfile") && inner.Any(IsClock);
    // 겉 요소가 없어도 한 줄로 셀 것인가 — 알맹이가 있는 말, 날짜 줄, 가운데에 놓인 안내 줄('Control' 상자와 글자)
    static bool Counts(List<Bit> inner) => inner.Any(e => Body(e) || DayLine.IsMatch(e.Name)) || inner.Any(Boxed) && inner.Any(e => e.Cls == "BaseText" && e.Name.Length > 0);
    // 위에서 아래로. 돌려쓰려고 치워 둔 옛 말풍선이 겹쳐 있는 것은 뺀다.
    internal static List<Line> Read(IReadOnlyList<Bit> l)
    {
        var g = new List<(Bit? top, List<Bit> inner)>();
        int from = 0; for (int i = 0; i < l.Count; i++) if (l[i].Cls == "IconButton") from = i + 1;
        double wide = l.Count > 0 ? l.Max(b => b.W) * .7 : 0;
        for (int i = from; i < l.Count && !Foot(l[i]); i++)
        {
            if (l[i].Cls == "Control" && l[i].W < wide) continue;                                            // 답장을 감싼 상자. 날짜 줄과 안내 줄의 상자는 창 너비만 하다
            var e = l[i]; var (top, inner) = g.Count > 0 ? g[^1] : default;
            if (e.Cls == "CommonChatItemDelegate") g.Add((e, new()));
            else if (top is { } t && e.Y >= t.Y - 4 && e.End <= t.End + 4 && !Another(inner, e)) inner.Add(e);
            else if (e.Cls == "TalkProfile" || inner == null || top != null || Another(inner, e)
                || (Boxed(e) && inner.Any(Boxed) ? !Belongs(inner, e) : Away(inner, e))) g.Add((null, new() { e }));
            else inner.Add(e);
        }
        var res = new List<Line>();
        foreach (var (top, inner) in g)
            if (top != null || Counts(inner)) res.Add(One(top, inner));
            else if (res.Count > 0 && res[^1].Bare && Math.Abs(inner[0].Y - res[^1].End) <= Px(40)) res[^1].End = Math.Max(res[^1].End, inner[0].End + (int)Px(12));      // 말풍선 밑에 달린 조각
        var real = res.Where(x => !x.Bare).ToList();
        res.RemoveAll(x => x.Bare && real.Any(r => Math.Min(x.End, r.End) - Math.Max(x.Top, r.Top) > Px(40)));
        return res.OrderBy(x => x.Top).ToList();
    }
    static bool Foot(Bit b) => b.Cls is "ChatInput" or "TextObjectTextArea" || b.Cls.StartsWith("ChatViewFooter", StringComparison.Ordinal);
    internal static Line One(Bit? top, List<Bit> inner)
    {
        int k0 = Math.Max(0, inner.FindIndex(Boxed)); var key = inner.Count > 0 ? inner[k0] : top ?? default; bool body = inner.Any(Body);
        var more = inner.FirstOrDefault(e => e.Name == More);
        var x = new Line { Bare = top == null, Sure = inner.Count > 0, At = key.Y, Size = key.H };
        if (top is { } o) (x.Top, x.End) = (o.Y, o.End);
        else if (!body && key.Cls == "Control") (x.Top, x.End) = (key.Y, key.End);                       // 날짜 줄은 상자가 곧 자리다
        else (x.Top, x.End) = (inner.Min(e => e.Y) - (int)Px(inner.Any(e => e.Name == "에게 답장" && e.Y == inner.Min(q => q.Y)) ? 30 : 12), more.Name != null ? more.End + (int)Px(32) : inner.Where(e => !body || Body(e)).Max(e => e.End) + (int)Px(12));
        var name = Flat(top?.Name);
        var d = DayLine.Match(name.StartsWith("날짜 ", StringComparison.Ordinal) ? name[3..] : name);
        if (!d.Success && !body) d = inner.Select(e => DayLine.Match(e.Name)).FirstOrDefault(m => m.Success) ?? d;
        if (d.Success) try { x.Day = new DateOnly(int.Parse(d.Groups[1].Value), int.Parse(d.Groups[2].Value), int.Parse(d.Groups[3].Value)); x.Sure = true; return x; } catch { }
        if (name == TopLine || top == null && inner.Any(e => e.Name == TopLine)) { x.Text = TopLine; x.Soft = x.Skip = true; return x; }
        var t = EndTime.Match(name);
        x.Time = Regex.Replace(t.Success ? t.Groups[1].Value : inner.LastOrDefault(e => e.Cls == "BaseText" && OnlyClock.IsMatch(e.Name)).Name ?? "", @"\s+", " ");
        x.Who = inner.FirstOrDefault(e => e.Cls == "TalkProfile" && e.Name.Length > 0).Name;
        var texts = inner.Where(e => e.Cls == "TalkObjectText").Select(e => Flat(e.Value)).Where(s => s.Length > 0).ToList();
        if (texts.Count > 0)
        {
            x.Text = string.Join("\n", texts);
            int at = name.IndexOf(", " + x.Text.Truncate(200), StringComparison.Ordinal);
            if (x.Who == null && at > 0) x.Who = Regex.Replace(name[..at], @",\s*답장$", "");
            if (x.Text.EndsWith("...") && more.Name != null) x.More = more;
            return x;
        }
        if (inner.Any(e => e.Cls == Scrap)) { x.Text = "링크: " + string.Join(" · ", inner.Where(e => e.Cls == "TextArea" && e.Value.Trim().Length > 0).Select(e => Regex.Replace(e.Value.Trim(), @"\s+", " "))); return x; }
        x.Soft = true;
        if (ReadTalk(name) is { } k) { x.Who ??= k.Who; x.Text = k.Text; }
        else if (top == null || !body && key.Cls == "Control") x.Text = string.Join(" ", inner.Where(e => e.Cls is "BaseText" or "EmojiText" && !OnlyClock.IsMatch(e.Name) && !Regex.IsMatch(e.Name, @"^\d{1,4}$")).Select(e => e.Name));
        x.Skip = x.Text.Length == 0 || !body && key.Cls == "Control" || inner.Any(e => Body(e) && Regex.IsMatch(e.Cls, "Photo|Image|Video|Emoticon|File"));
        return x;
    }
    // 보이는 자리(lo~hi)를 둘러싼, 속까지 채워지고 빈틈없이 이어진 말만. 보이는 자리에 덜 채워진 말이 있으면 null
    internal static List<Line> Solid(List<Line> l, int lo, int hi)
    {
        int a = l.FindIndex(x => x.End > lo && x.Top < hi), b = l.FindLastIndex(x => x.End > lo && x.Top < hi);
        if (a < 0) return null;
        bool Next(int i) => l[i].Sure && l[i + 1].Sure && Math.Abs(l[i + 1].Top - l[i].End) <= Px(40);
        for (int i = a; i <= b; i++) if (!l[i].Sure || i < b && !Next(i)) return null;
        while (a > 0 && Next(a - 1)) a--;
        while (b + 1 < l.Count && Next(b)) b++;
        return l.GetRange(a, b - a + 1);
    }

    // 넘기기 전후의 두 화면에서 같은 말들이 얼마나 아래로 밀렸나. 겹치는 데가 없으면 null. guess = 넘긴 칸으로 짐작한 거리
    // 똑같은 짧은 글이나 사진이 많아 엉뚱한 짝이 생기므로, 그 거리만큼 밀렸다면 두 화면에 다 보여야 할 말들이 정말 있는지로 고른다.
    internal static int? Slide(List<Line> now, List<Line> was, int lo, int hi, double? guess = null)
    {
        bool In(int y, int h) => y + h > lo && y < hi;
        List<(int, int, DateOnly?, string, string)> Seen(List<Line> l) => l.Where(x => x.Sure && In(x.At, x.Size)).Select(x => (x.At, x.Size, x.Day, x.Text, x.Time)).ToList();
        if (Seen(now) is { Count: > 0 } s && s.SequenceEqual(Seen(was))) return 0;                          // 자리까지 그대로면 안 움직인 것이다
        var near = new Dictionary<int, List<(Line p, Line q)>>();
        foreach (var p in now) foreach (var q in was)
            if (p.Sure && q.Sure && p.Same(q) && Math.Abs(p.Size - q.Size) <= 3) { if (!near.TryGetValue(p.At - q.At, out var l)) near[p.At - q.At] = l = new(); l.Add((p, q)); }
        (double, double, int)? best = null; var weak = new List<int>();
        foreach (var (d, pairs) in near)
        {
            var due = was.Where(q => q.Sure && In(q.At, q.Size) && In(q.At + d, q.Size)).ToList();
            int miss = due.Count(q => !pairs.Any(x => x.q == q));
            if (miss > due.Count * .4) continue;
            double proof = pairs.Sum(x => x.p.Day != null || !x.p.Soft && x.p.Text.Length > 7 ? 3 : !x.p.Soft ? 2 : x.p.Time != "" && x.q.Time != "" ? 1 : .5);
            if (proof >= 4 || due.Count > 0 && guess is { } w && Math.Abs(d - w) <= 5) { var r = (3 * miss - proof, Math.Abs(d - (guess ?? 0)), d); if (best == null || r.CompareTo(best.Value) < 0) best = r; }
            else if (due.Count > 0 && miss == 0) weak.Add(d);
        }
        if (best != null) return best.Value.Item3;
        return weak.Count == 1 && guess is { } g && Math.Abs(g) < hi - lo && weak[0] >= Math.Min(0, g) && weak[0] <= Math.Max(0, g) ? weak[0] : null;      // 맨 위에 닿아 덜 넘어갔을 때
    }
    // 위로 넘기며 본 화면들을 하나로 잇는다. 글이 모두 같은지가 아니라, 같은 말들이 얼마나 밀렸는지로 자리를 맞춘다.
    // 보이는 자리 밖의 말은 카톡이 치우는 중이라 빠지거나 덜 채워져 있기도 하다. 그래서 새 말은 보이는 자리에 걸친 것만 넣는다.
    internal sealed class Weave
    {
        readonly int lo, hi; List<Line> was; int edge, clash;               // was: 마지막으로 이은 화면, edge: 맨 위 말이 거기서 있던 자리, clash: 자리는 아는데 맨 위 말과 어긋난 횟수
        public readonly List<Line> All = new();
        public Weave(int lo, int hi) { this.lo = lo; this.hi = hi; }
        List<Line> Seen(List<Line> part) => part.Where(x => x.End > lo && x.Top < hi).ToList();
        // 새로 넣은 말 수와 밀린 거리. 겹치는 데가 없거나 사이가 비면 (-1, 0)
        public (int added, int moved) Add(List<Line> part, double? guess = null)
        {
            var now = Seen(part);
            if (was is not { Count: > 0 }) { Put(part, now); return (now.Count, 0); }
            if (Slide(part, was, lo, hi, guess) is not { } moved) return (-1, 0);
            int top = edge + moved;                                          // 이은 것의 맨 위가 지금 있는 자리
            var known = new List<(Line x, Line old)>();
            foreach (var x in part) if (was.FirstOrDefault(q => q.Twin != null && x.Same(q) && Math.Abs(x.At - moved - q.At) <= 3)?.Twin is { } old) known.Add((x, old));
            var add = now.Where(x => (x.Top + x.End) / 2.0 < top).ToList();
            // 맨 위에 이은 말이 있을 자리에 딴 말이 보이나. 아니면 사이가 비거나 겹치나
            bool other = known.Count > 0 && now.Any(x => x.Top < known[0].x.Top && !add.Contains(x) && was.Any(q => q.Twin != null && Math.Min(x.End, q.End + moved) - Math.Max(x.Top, q.Top + moved) > (x.End - x.Top) / 2.0));
            if (other || (add.Count > 0 ? Math.Abs(top - add[^1].End) > Px(40) : top > hi))
            {
                if (++clash < 4 || known.Count == 0) return (-1, 0);
                // 여러 번 봐도 어긋나면 맨 위에 잘못 들어간 말이 있는 것이다. 지금도 보이는 말까지만 남기고 다시 쌓는다
                var (first, stay) = known[0]; All.RemoveRange(0, Math.Max(0, All.FindIndex(x => ReferenceEquals(x, stay)))); top = first.Top;
                add = now.Where(x => x.End <= top + Px(40) && x != first).ToList();
            }
            foreach (var (x, old) in known) if (!add.Contains(x)) { x.Twin = old; old.Fill(x); }
            edge = top; if (add.Count > 0) clash = 0;
            Put(part, add);
            return (add.Count, moved);
        }
        // 끝내 이어지지 않으면 보이는 것을 그대로 위에 놓는다. 겹칠 수는 있어도 빠지지는 않는다
        public int Force(List<Line> part) { var now = Seen(part); Put(part, now); return now.Count; }
        void Put(List<Line> part, List<Line> now)
        {
            foreach (var x in now) x.Twin = x;
            All.InsertRange(0, now); was = part;
            if (now.Count > 0) edge = now[0].Top;
        }
    }

    // 위에서 아래로 늘어놓은 말에 날짜를 매긴다. lastDay = 맨 아래 글의 날짜
    internal static List<Talk> Date_(IEnumerable<Line> lines, DateOnly lastDay)
    {
        var l = new List<(Talk t, DateOnly? sep)>(); var at = "";
        foreach (var x in lines.Reverse())                 // 이어 한 말은 맨 끝에만 시각이 있다 — 아래에서 위로 채운다
        {
            if (x.Day != null) { l.Add((null, x.Day)); at = ""; continue; }
            at = x.Time.Length > 0 ? x.Time : at;
            if (!x.Skip) l.Add((new Talk(x.Who, x.Text, null, at), null));
        }
        l.Reverse();
        var res = new Talk[l.Count];
        DateOnly? cur = null; int first = l.FindIndex(x => x.sep != null);
        if (first >= 0) for (int i = first; i < l.Count; i++) { if (l[i].sep != null) cur = l[i].sep; else res[i] = l[i].t with { Day = cur }; }
        // 날짜 줄이 위에 없는 것은 아래에서 위로 거슬러 가며, 시각이 커지면 하루 앞으로 본다
        var day = first >= 0 ? l[first].sep.Value.AddDays(-1) : lastDay;
        int prev = 24 * 60;
        for (int i = (first >= 0 ? first : l.Count) - 1; i >= 0; i--) { int now = Minutes(l[i].t.Time); if (now > prev) day = day.AddDays(-1); if (now >= 0) prev = now; res[i] = l[i].t with { Day = day }; }
        return res.Where(x => x != null).ToList();
    }
    public static DateOnly WhenDay(string when, DateOnly today)
    {
        if (string.IsNullOrEmpty(when) || when.StartsWith("오")) return today;
        if (when == "어제") return today.AddDays(-1);
        var m = Regex.Match(when, @"^\s*(?:(\d{2,4})\s*[.\-]\s*)?(\d{1,2})\s*[월.\-]\s*(\d{1,2})");
        if (!m.Success) return today;
        int y = m.Groups[1].Success ? int.Parse(m.Groups[1].Value) : today.Year;
        try { var d = new DateOnly(y < 100 ? 2000 + y : y, int.Parse(m.Groups[2].Value), int.Parse(m.Groups[3].Value)); return d > today.AddDays(1) ? d.AddYears(-1) : d; } catch { return today; }
    }

    static string Key(string room, Talk t) => "kakao:" + room + "|" + Regex.Replace(t.Text, @"\s+", "").Truncate(300) + (t.Text.Length > 510 ? "|전체" : "");      // 잘린 채로 본 긴 글도 전체를 읽으면 다시 살핀다

    // 할 일일 수 있는 글만 고른다 — 앞으로 올 날짜가 있고, 그 글이나 바로 앞뒤 글에 제출·시험·까지 같은 말이 있는 것
    public static List<(DateOnly day, string text, string[] keys)> Pick(string room, List<Talk> talks, DateOnly today)
    {
        var res = new List<(DateOnly, string, string[])>();
        for (int i = 0; i < talks.Count; i++)
        {
            var t = talks[i]; var day = t.Day ?? today;
            if (t.Text.Length < 5 || !KoDate.Scan(t.Text, day).Any(h => h.Date >= today && h.Date <= today.AddDays(200))) continue;
            bool Near(int k) => k >= 0 && k < talks.Count && talks[k].Day == t.Day && Math.Abs(Minutes(talks[k].Time) - Minutes(t.Time)) <= 5;
            bool Hint(int k) => Near(k) && Extract.Hint.IsMatch(talks[k].Text);
            // 짧은 글이면 바로 앞 글이 무엇에 대한 말인지 알려 준다 ("화학 준비물" / "모레 가져오래")
            if (Extract.Hint.IsMatch(t.Text)) res.Add((day, (t.Text.Length <= 20 && Near(i - 1) ? talks[i - 1].Text.Truncate(200) + "\n" : "") + t.Text, new[] { Key(room, t) }));
            else if (Hint(i - 1)) res.Add((day, talks[i - 1].Text + "\n" + t.Text, new[] { Key(room, t) }));
            else if (Hint(i + 1)) res.Add((day, t.Text + "\n" + talks[i + 1].Text, new[] { Key(room, t) }));
        }
        return res;
    }

    // 새 글에서 할 일을 찾아 '찾은 것' 에 담는다. 담은 수를 돌려준다. (화면 스레드 밖에서 부른다)
    public static async Task<int> Digest(string room, List<Talk> talks, CancellationToken ct, bool ai = true)
    {
        var today = D.Today;
        var picked = UI.Call(() => { var l = Pick(room, talks, today).Where(p => p.keys.Any(k => !Finds.Seen(k))).ToList(); foreach (var p in l) foreach (var k in p.keys) Finds.FirstTime(k); return l; });
        if (picked.Count == 0) return 0;
        int n = 0;
        try
        {
        // 같은 날 글은 한 번에 읽힌다 (AI 를 여러 번 부르지 않게)
        foreach (var g in picked.GroupBy(p => p.day))
        {
            var chunk = new List<string>(); int len = 0;
            async Task Run()
            {
                if (chunk.Count == 0) return;
                var text = string.Join("\n\n", chunk); chunk.Clear(); len = 0;
                var found = ai ? await Extract.FromText(text, g.Key, "카톡", room, ct) : Extract.ByRule(text, g.Key, "카톡", room);
                n += UI.Call(() => found.Count(f => f.Date != null && Finds.Add(f)));
            }
            foreach (var p in g) { if (len + p.text.Length > 2500) await Run(); chunk.Add(p.text.Truncate(2500)); len += p.text.Length; }
            await Run();
        }
        }
        catch (OperationCanceledException) { UI.Call(() => { foreach (var p in picked) foreach (var k in p.keys) Finds.Forget(k); return 0; }); throw; }      // 멈췄으면 다음에 다시 본다
        return n;
    }

    // ─────────────────────────── 평소 ───────────────────────────

    static readonly Dictionary<string, string> lastSeen = new();
    static async Task Quiet()
    {
        var rooms = Rooms;
        if (rooms.Count == 0 || Busy || !await one.WaitAsync(0)) return;
        try
        {
            int n = await Task.Run(async () =>
            {
                int got = 0;
                var lines = Screen_.ChatList(rooms).ToList();
                foreach (var room in rooms)
                {
                    var line = lines.FirstOrDefault(l => l.Room == room);
                    var day = line == null ? D.Today : WhenDay(line.When, D.Today);
                    var h = Screen_.RoomWindow(room);
                    if (h != IntPtr.Zero && Screen_.Seen(h) is { Count: > 0 } seen) got += await Digest(room, Date_(seen, day), CancellationToken.None);
                    else if (line != null && line.Last.Length > 0)
                    {
                        if (lastSeen.TryGetValue(room, out var was) && was == line.Last + line.When) continue;
                        lastSeen[room] = line.Last + line.When;
                        got += await Digest(room, new() { new Talk(null, line.Last, day, "") }, CancellationToken.None);
                    }
                }
                return got;
            });
            Finds.Flush();
            if (n > 0) Tell(n);
        }
        catch (Exception e) { if (e.Message != oops || DateTime.Now > oopsAt.AddHours(3)) { oops = e.Message; oopsAt = DateTime.Now; Classroom.Log("카톡 보기 실패: " + oops); } }      // 1분마다 같은 말을 쌓지 않는다
        finally { one.Release(); }
    }
    static string oops; static DateTime oopsAt;
    static void Tell(int n)
    {
        if (UI.Main?.Visible == true) UI.Toast("카톡에서 " + n + "개를 찾았어요", "보기", () => UI.Main.Go("home"));
        else UI.Main?.Balloon("카톡에서 과제를 찾았어요", string.Join(", ", Finds.Items.Where(f => f.From == "카톡").TakeLast(Math.Min(3, n)).Select(f => f.Title)), () => UI.Main.Go("home"));
    }

    // ─────────────────────────── "카톡 확인" ───────────────────────────

    public static async Task Check()
    {
        var rooms = Rooms;
        if (rooms.Count == 0) { UI.Toast("설정에서 중요한 채팅방을 먼저 골라 주세요", "설정", () => UI.Main.Go("settings")); return; }
        if (Busy) return;
        Busy = true; cts = new CancellationTokenSource(); var ct = cts.Token;
        await one.WaitAsync();
        int n = 0; var failed = new List<string>(); string stopped = null; Action back = null;
        try
        {
            Say("카톡 여는 중");
            back = await Bring(ct);
            for (int i = 0; i < rooms.Count; i++)
            {
                var room = rooms[i]; int at = i + 1;
                void Now(string s) => Say("카톡 " + at + "/" + rooms.Count + "  " + room + "  " + s);
                Now("여는 중");
                try
                {
                    var (talks, mark) = await Task.Run(() => Screen_.ReadAll(room, Days, Now, ct), ct);
                    Now("읽는 중");
                    n += await Task.Run(() => Digest(room, talks, ct), ct);
                    Screen_.SetMark(room, mark);                                   // 끝까지 살핀 다음에만 '여기까지 읽음'
                }
                catch (OperationCanceledException) { throw; }
                catch (KakaoGone) { throw; }
                catch (Exception e) { failed.Add(room); Classroom.Log("카톡 방 읽기 실패: " + e.Message); }
            }
        }
        catch (OperationCanceledException) { stopped = "멈췄어요"; }
        catch (Exception e) { stopped = e.Message; }
        finally { if (back != null) await Task.Run(back); Busy = false; cts.Dispose(); cts = null; one.Release(); Finds.Flush(); }
        var done = DateTime.Now.ToString("M/d HH:mm") + "  " + (stopped ?? (n > 0 ? n + "개를 찾았어요" : "새로 찾은 것이 없어요")) + (failed.Count > 0 ? ". 못 읽은 방: " + string.Join(", ", failed) : "");
        Store.Settings["kakaoLast"] = done; Store.SaveSettings();
        Say(done);
        UI.Toast(stopped != null ? "카톡 확인 — " + stopped : n > 0 ? "카톡에서 " + n + "개를 찾았어요" : failed.Count > 0 ? "못 읽은 방이 있어요 — " + string.Join(", ", failed) : "카톡에 새로 찾은 것이 없어요");
    }
    const int Days = 14;           // 지난 글은 두 주치까지만 거슬러 읽는다

    // 카톡 본창을 읽을 수 있게 꺼낸다(트레이에 숨었거나 접혀 있으면). 돌려받은 일을 부르면 있던 대로 돌아간다.
    public static Task<Action> Bring(CancellationToken ct) => Task.Run(() => Screen_.Bring(ct), ct);
    // 방 고르기에 보여 줄 이름들. deeper 면 카톡 목록을 넘겨 가며 더 읽고, 끝나면 맨 위로 돌려놓는다.
    public static Task<List<string>> RoomNames(bool deeper, CancellationToken ct) => Task.Run(() => Screen_.RoomNames(deeper, ct), ct);

    public sealed class KakaoGone : Exception { public KakaoGone(string m) : base(m) { } }

    // ─────────────────────────── 화면 읽기 ───────────────────────────

    internal static class Screen_
    {
        [DllImport("user32.dll")] static extern bool EnumWindows(EnumProc p, IntPtr l);
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
        [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
        [DllImport("user32.dll")] static extern bool IsIconic(IntPtr h);
        [DllImport("user32.dll")] static extern bool IsWindow(IntPtr h);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetWindowTextW(IntPtr h, StringBuilder s, int n);
        [DllImport("user32.dll")] static extern bool PostMessage(IntPtr h, int m, IntPtr w, IntPtr l);
        [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr h);
        [DllImport("user32.dll")] static extern bool BringWindowToTop(IntPtr h);
        [DllImport("user32.dll")] static extern bool AttachThreadInput(uint a, uint b, bool on);
        [DllImport("kernel32.dll")] static extern uint GetCurrentThreadId();
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassNameW(IntPtr h, StringBuilder s, int n);
        [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out RECT r);
        [DllImport("user32.dll")] static extern bool ScreenToClient(IntPtr h, ref POINT p);
        [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr h, int c);
        [DllImport("user32.dll")] static extern bool RedrawWindow(IntPtr h, IntPtr r, IntPtr g, uint f);
        [DllImport("user32.dll")] static extern uint GetDpiForWindow(IntPtr h);
        // 가려졌거나 막 연 창은 넘겨도 그리기 전까지 자리가 안 바뀐다 — 지금 그리게 한다
        static void Wake(IntPtr h) => RedrawWindow(h, IntPtr.Zero, IntPtr.Zero, 0x101);
        struct POINT { public int X, Y; }
        struct RECT { public int L, T, R, B; }
        delegate bool EnumProc(IntPtr h, IntPtr l);

        static List<(IntPtr h, string title)> Windows()
        {
            var pids = Process.GetProcessesByName("KakaoTalkUI").Concat(Process.GetProcessesByName("KakaoTalk")).Select(p => (uint)p.Id).ToHashSet();
            var l = new List<(IntPtr, string)>();
            if (pids.Count == 0) return l;
            EnumWindows((h, x) =>
            {
                GetWindowThreadProcessId(h, out var pid);
                if (pids.Contains(pid) && IsWindowVisible(h)) { var s = new StringBuilder(300); GetWindowTextW(h, s, 300); if (s.Length > 0) l.Add((h, s.ToString())); }
                return true;
            }, IntPtr.Zero);
            return l;
        }
        // 지금 쓰고 있는 창. 창을 바꾸는 사이에 잠깐 나오는 것은 치지 않는다
        static IntPtr Front()
        {
            var h = GetForegroundWindow(); if (h == IntPtr.Zero || !IsWindowVisible(h)) return IntPtr.Zero;
            var s = new StringBuilder(100); GetClassNameW(h, s, 100);
            return s.ToString() == "ForegroundStaging" ? IntPtr.Zero : h;
        }
        // 카톡 창은 열리면서 앞으로 나온다. 쓰던 창을 바로 도로 앞에 둔다 — 치고 있던 글이 카톡 입력칸으로 들어가면 안 된다.
        // 카톡이 아닌 다른 창이 앞에 있으면 사용자가 옮겨 간 것이므로 그대로 둔다.
        static void GiveBack(IntPtr was, int ms = 0)
        {
            if (was == IntPtr.Zero) return;
            for (var w = Stopwatch.StartNew(); ; Thread.Sleep(20))
            {
                var fg = GetForegroundWindow();
                if (fg != was && IsWindow(was) && (fg == IntPtr.Zero || Windows().Any(k => k.h == fg)))
                {
                    uint me = GetCurrentThreadId(), other = fg == IntPtr.Zero ? 0 : GetWindowThreadProcessId(fg, out _);
                    if (other != 0) AttachThreadInput(me, other, true);
                    try { BringWindowToTop(was); SetForegroundWindow(was); } finally { if (other != 0) AttachThreadInput(me, other, false); }
                }
                if (w.ElapsedMilliseconds >= ms) return;
            }
        }
        static IntPtr MainWindow() => Windows().FirstOrDefault(w => w.title is "카카오톡" or "KakaoTalk").h;
        // 방 창의 제목은 방 이름과 같다. '나와의 채팅' 만 내 이름이라, 한 번 열어 보고 알게 된 것을 적어 둔다.
        const string Self = "나와의 채팅";
        static string TitleOf(string room) => room == Self ? Store.S("kakaoSelf") ?? room : room;
        static bool IsSelf(IntPtr h) => Bits(h).Any(b => b.Cls == "TalkProfile" && b.Name.StartsWith(Self + ",", StringComparison.Ordinal));      // 방 머리의 "나와의 채팅, 채팅방 프로필"
        public static IntPtr RoomWindow(string room)
        {
            var l = Windows(); var h = l.FirstOrDefault(w => w.title == TitleOf(room)).h;
            if (h != IntPtr.Zero || room != Self || Store.S("kakaoSelf") != null) return h;
            var me = l.FirstOrDefault(w => w.title is not ("카카오톡" or "KakaoTalk" or "KakaoTalkUI") && !IsIconic(w.h) && IsSelf(w.h));
            if (me.h != IntPtr.Zero) UI.Call(() => { Store.Settings["kakaoSelf"] = me.title; Store.SaveSettings(); return 0; });
            return me.h;
        }

        static bool Cls(AutomationElement e, string prefix) { try { return e.Cached.ClassName.StartsWith(prefix, StringComparison.Ordinal); } catch { return false; } }
        static CacheRequest Cache(TreeScope scope = TreeScope.Element)
        {
            var c = new CacheRequest { TreeFilter = Automation.RawViewCondition, TreeScope = scope, AutomationElementMode = AutomationElementMode.Full };
            c.Add(AutomationElement.NameProperty); c.Add(AutomationElement.ClassNameProperty); c.Add(AutomationElement.BoundingRectangleProperty); c.Add(AutomationElement.ControlTypeProperty);
            return c;
        }
        static AutomationElement FindCls(IntPtr h, string prefix, ControlType type) => Again(() => FindCls_(h, prefix, type));
        static AutomationElement FindCls_(IntPtr h, string prefix, ControlType type)
        {
            var root = AutomationElement.FromHandle(h);
            using (Cache().Activate())
                foreach (AutomationElement e in root.FindAll(TreeScope.Descendants, new PropertyCondition(AutomationElement.ControlTypeProperty, type))) if (Cls(e, prefix)) return e;
            return null;
        }
        // 화면이 바뀌는 순간에 읽으면 가끔 실패한다 — 잠깐 쉬고 다시
        static T Again<T>(Func<T> f) { for (int i = 0; ; i++) try { return f(); } catch (Exception e) when (i < 4 && e is not OperationCanceledException) { Thread.Sleep(120); } }
        static List<(AutomationElement e, string name, double y)> Items(AutomationElement list) => Again(() => Items_(list));
        static List<(AutomationElement e, string name, double y)> Items_(AutomationElement list)
        {
            var res = new List<(AutomationElement, string, double)>();
            using (Cache().Activate())
                foreach (AutomationElement e in list.FindAll(TreeScope.Children, new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.ListItem)))
                    try { if (Cls(e, "ChatRoomItemDelegate")) res.Add((e, e.Cached.Name, e.Cached.BoundingRectangle.Y)); } catch (ElementNotAvailableException) { }
            return res.OrderBy(x => x.Item3).ToList();
        }
        public static List<RoomLine> ChatList(IEnumerable<string> known)
        {
            var h = MainWindow();
            if (h == IntPtr.Zero) return new();
            var list = FindCls(h, "ChatRoomList", ControlType.List);
            if (list == null) return new();
            var k = known.ToList();
            return Items(list).Select(x => ReadRoom(x.name, k)).Where(x => x != null).ToList();
        }

        // 방 창 속 요소 전부를 나오는 차례대로
        static List<Bit> Bits(IntPtr h) => Again(() => Bits_(h));
        static List<Bit> Bits_(IntPtr h)
        {
            var c = Cache(); c.AutomationElementMode = AutomationElementMode.None; c.Add(ValuePattern.ValueProperty);
            var res = new List<Bit>();
            var root = AutomationElement.FromHandle(h);
            using (c.Activate())
                foreach (AutomationElement e in root.FindAll(TreeScope.Descendants, Condition.TrueCondition))
                {
                    var r = e.Cached.BoundingRectangle; bool no = r.IsEmpty;
                    res.Add(new Bit(e.Cached.ClassName.Split("_QML")[0], e.Cached.Name ?? "", e.GetCachedPropertyValue(ValuePattern.ValueProperty) as string ?? "", no ? 0 : (int)r.X, no ? 0 : (int)r.Y, no ? 0 : (int)r.Width, no ? 0 : (int)r.Height, e.Cached.ControlType == ControlType.Group));
                }
            return res;
        }
        // 대화가 보이는 자리의 위아래 끝
        static (int lo, int hi) Band(List<Bit> l, IntPtr h) { GetWindowRect(h, out var r); return (l.Where(b => b.Cls == "IconButton").Select(b => b.End).DefaultIfEmpty(r.T).Max(), l.Where(b => Foot(b) && b.H > 0).Select(b => b.Y).DefaultIfEmpty(r.B).Min()); }
        // 넘기던 것이 멈추고 말이 다 채워지면 읽는다
        static List<Line> Look(IntPtr h, double sec = 2.5)
        {
            var w = Stopwatch.StartNew(); List<Bit> was = null;
            if (GetDpiForWindow(h) is > 0 and var dpi) Scale = dpi / 96.0;
            while (true)
            {
                var l = Bits(h); bool late = w.Elapsed.TotalSeconds > sec;
                if (late || was != null && was.Count == l.Count && was.Zip(l).All(p => p.First.Y == p.Second.Y && p.First.H == p.Second.H))
                {
                    var (lo, hi) = Band(l, h); var got = Read(l);
                    if (Solid(got, lo, hi) is { } fit) return fit;
                    if (late) return got.Where(x => x.Sure && x.End > lo && x.Top < hi).ToList();
                }
                was = l; Thread.Sleep(40);
            }
        }
        // 이미 열려 있는 방 창에 보이는 말. 접힌 창은 읽을 것이 없다.
        public static List<Line> Seen(IntPtr h) { if (IsIconic(h)) return null; Wake(h); Thread.Sleep(60); return Look(h, .8); }
        // 500자에서 잘린 글은 '전체보기' 를 눌러 뜨는 '○○님의 메시지' 창에서 읽고 닫는다.
        // 4천 자에 가까운 글은 보관 기간이 지나면 창 대신 알림("기간이 만료된 …")만 뜬다. 그때는 잘린 글을 그대로 돌려준다
        static IntPtr toast;                                                                                 // 앞 글에서 뜬 만료 알림
        static string Whole(IntPtr h, Line x)
        {
            for (int i = 0; i < 60 && toast != IntPtr.Zero && Windows().Any(w => w.h == toast); i++) Thread.Sleep(50);      // 아직 떠 있으면 새로 뜬 것과 구별할 수 없다
            var had = Windows().Select(w => w.h).ToHashSet(); string text = null; var more = x.More.Value;
            List<IntPtr> New(bool viewer) => Windows().Where(w => !had.Contains(w.h) && w.title.EndsWith("의 메시지", StringComparison.Ordinal) == viewer).Select(w => w.h).ToList();
            List<Bit> Try(IntPtr b) { try { return Bits_(b); } catch { return new(); } }                       // 떴다가 곧 사라진 창
            for (int k = 0; k < 2 && text == null; k++)                                                     // 안 열리면 한 번 더
            {
                for (int i = 0; i < 2; i++) Tap(h, more.X + more.W / 2.0, more.Y + more.H / 2.0);           // 대화를 넘긴 뒤의 첫 누름은 먹히지 않는다 — 곧바로 한 번 더
                for (var w = Stopwatch.StartNew(); w.ElapsedMilliseconds < 1500 && text == null; Thread.Sleep(30))
                    if (New(true) is { Count: > 0 } open) { foreach (var b in open) text ??= Try(b).FirstOrDefault(e => e.Cls == "TextSelectArea" && e.Name.Length > 0).Name; }
                    else if (New(false).FirstOrDefault(b => Try(b).Any(e => e.Name.Contains("만료"))) is var late && late != IntPtr.Zero) { toast = late; return x.Text; }
            }
            for (int i = 0; i < 40 && New(true) is { Count: > 0 } left; i++) { if (i % 10 == 0) foreach (var b in left) PostMessage(b, 0x10, IntPtr.Zero, IntPtr.Zero); Thread.Sleep(50); }
            return text == null ? null : Flat(text);
        }

        public static Action Bring(CancellationToken ct)
        {
            var p = Process.GetProcessesByName("KakaoTalkUI").FirstOrDefault() ?? throw new KakaoGone("카톡이 꺼져 있어요");
            var h = MainWindow();
            if (h != IntPtr.Zero && !IsIconic(h)) return () => { };
            if (h != IntPtr.Zero) { ShowWindow(h, 4); Thread.Sleep(500); Wake(h); Thread.Sleep(200); return () => ShowWindow(h, 7); }
            // 트레이에 숨어 있다 — 카톡을 다시 부르면 켜져 있던 것이 창을 꺼내 준다
            var front = Front();
            try { Process.Start(new ProcessStartInfo(p.MainModule.FileName) { UseShellExecute = true }); } catch { throw new KakaoGone("카톡 창을 열어 주세요"); }
            for (int i = 0; i < 500 && (h = MainWindow()) == IntPtr.Zero; i++) { ct.ThrowIfCancellationRequested(); Thread.Sleep(50); }
            if (h == IntPtr.Zero) throw new KakaoGone("카톡 창을 열어 주세요");
            GiveBack(front, 600); Wake(h); Thread.Sleep(200);
            return () => PostMessage(h, 0x10, IntPtr.Zero, IntPtr.Zero);                      // X 를 누른 것과 같다 — 트레이로 돌아간다
        }
        // 채팅 목록. 친구 탭이 열려 있으면 채팅 탭으로 옮긴다
        static AutomationElement Chats(IntPtr main)
        {
            var list = FindCls(main, "ChatRoomList", ControlType.List);
            if (list != null) return list;
            AutomationElement tab = Again(() => { using (Cache().Activate()) foreach (AutomationElement e in AutomationElement.FromHandle(main).FindAll(TreeScope.Descendants, new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.TabItem))) if (Cls(e, "TabMenuButton") && e.Cached.Name.StartsWith("채팅", StringComparison.Ordinal)) return e; return null; });
            if (tab != null)
            {
                var b = tab.Cached.BoundingRectangle; Tap(main, b.X + b.Width / 2, b.Y + b.Height / 2);
                for (int i = 0; i < 12 && list == null; i++) { Thread.Sleep(120); Wake(main); list = FindCls(main, "ChatRoomList", ControlType.List); }
            }
            return list ?? throw new KakaoGone("카톡 채팅 목록이 안 보여요. 잠겨 있으면 풀고, 채팅 탭을 열어 주세요");
        }
        // 화면의 한 자리를 한 번 누른다 (마우스는 그대로)
        // 움직임(WM_MOUSEMOVE)은 보내지 않는다 — 진짜 마우스가 카톡 위에 있으면 그 뒤의 두 번 누르기가 깨진다
        static IntPtr Tap(IntPtr h, double x, double y)
        {
            var p = new POINT { X = (int)x, Y = (int)y };
            if (!ScreenToClient(h, ref p)) throw new Exception("자리를 못 정함");
            var at = new IntPtr(p.Y << 16 | (p.X & 0xFFFF));
            PostMessage(h, 0x201, new IntPtr(1), at); Thread.Sleep(40); PostMessage(h, 0x202, IntPtr.Zero, at); Thread.Sleep(60);
            return at;
        }

        public static List<string> RoomNames(bool deeper, CancellationToken ct)
        {
            if (Process.GetProcessesByName("KakaoTalkUI").Length == 0) throw new KakaoGone("카톡이 꺼져 있어요");
            var h = MainWindow();
            if (h == IntPtr.Zero) throw new KakaoGone("카톡 창을 열어 주세요");
            var list = Chats(h);
            var names = new List<string>();
            int Take() { int had = names.Count; foreach (var x in Items(list)) if (ReadRoom(x.name) is { } r && !names.Contains(r.Room)) names.Add(r.Room); return names.Count - had; }
            Take();
            if (!deeper) return names;
            int dry = 0, turns = 0;
            for (; turns < 60 && dry < 4; turns++) { ct.ThrowIfCancellationRequested(); Wheel(h, list, -5); Wake(h); Thread.Sleep(90); dry = Take() == 0 ? dry + 1 : 0; }
            for (int i = 0; i < turns + 4; i++) { Wheel(h, list, 6); if (i % 4 == 3) Thread.Sleep(30); }
            Wake(h);
            return names;
        }

        // 마우스를 움직이지 않고 그 창에만 넘기기 신호를 보낸다
        static void Wheel(IntPtr h, AutomationElement at, int notches)
        {
            var r = at.Current.BoundingRectangle;
            WheelAt(h, (int)(r.X + r.Width / 2), (int)(r.Y + r.Height / 2), notches);
        }
        static void WheelAt(IntPtr h, int x, int y, int notches) => PostMessage(h, 0x20A, new IntPtr(notches * 120 << 16), new IntPtr(y << 16 | (x & 0xFFFF)));

        // 고른 방 하나를 열어서(이미 열려 있으면 그대로) 지난 글까지 읽고, 내가 열었으면 닫는다
        public static (List<Talk> talks, string mark) ReadAll(string room, int days, Action<string> now, CancellationToken ct)
        {
            if (Process.GetProcessesByName("KakaoTalkUI").Length == 0) throw new KakaoGone("카톡이 꺼져 있어요");
            var h = RoomWindow(room); bool mine = false;
            if (h == IntPtr.Zero)
            {
                h = OpenRoom(room, ct);
                mine = true;
            }
            GetWindowRect(h, out var r);
            void Roll(int n) { for (int left = Math.Abs(n); left > 0; left -= 5) WheelAt(h, (r.L + r.R) / 2, (r.T + r.B) / 2, Math.Sign(n) * Math.Min(5, left)); Wake(h); }
            int up = 0;
            try
            {
                Thread.Sleep(350); Wake(h); Thread.Sleep(200);
                // 안 읽은 글이 있던 방은 중간부터 열린다 — 먼저 맨 아래로
                string was = null;
                for (var w = Stopwatch.StartNew(); ;)                         // '맨 아래로' 단추가 보이면 아직 아래가 아니다
                {
                    ct.ThrowIfCancellationRequested(); Roll(-60); var cur = string.Join("|", Look(h).Select(x => x.Top + x.Text));
                    if (cur == was && !Bits(h).Any(b => b.Cls == "ScrollDownButton" && b.H > 0)) break;
                    if (w.ElapsedMilliseconds > 20000) throw new Exception("맨 아래로 안 넘어감");
                    was = cur;
                }
                var (lo, hi) = Band(Bits(h), h);
                var today = D.Today; var stop = today.AddDays(-days); var mark = Mark(room);
                var weave = new Weave(lo, hi); var all = weave.All;                                        // 위에서 아래로 이어 붙인 것
                int dry = 0, step = 4, net = 0, lost = 0; double unit = 0; bool ever = false; var still = Stopwatch.StartNew();      // step: 한 번에 넘기는 칸 — 앞뒤가 겹칠 만큼만. net: 마지막으로 이은 뒤 넘긴 칸. unit: 한 칸의 거리. ever: 한 번이라도 넘어갔나
                // 더 안 올라갈 때, 정말 대화의 맨 처음인가. 내렸다 도로 올려서 같은 자리에 막히면 맨 처음이고, 내려가지도 않으면 카톡이 신호를 안 받는 중이다.
                // 한 화면에 다 들어가는 짧은 대화(한 번도 안 넘어감)는 맨 위에 날짜 줄이나 '지난 대화 보기' 가 온전히 보인다.
                bool First(List<Line> part)
                {
                    if (!ever) return part.Count > 0 && (part[0].Day != null || part[0].Text == TopLine) && part[0].Top >= lo - 2;
                    Roll(-3); Thread.Sleep(300); var down = Slide(Look(h), part, lo, hi, -3 * unit);
                    Roll(8); Thread.Sleep(300); return down < 0 && Slide(Look(h), part, lo, hi, 0) == 0;
                }
                string end = null;
                for (int turn = 0; turn < 900; turn++)
                {
                    ct.ThrowIfCancellationRequested();
                    var part = Look(h);
                    var (added, moved) = weave.Add(part, unit > 0 ? unit * net : null);
                    if (added < 0 && lost < 8) { lost++; int back = Math.Max(1, step / 2); Roll(-back); up -= back; net -= back; step = back; continue; }      // 너무 넘겨서 끊겼다 — 조금 돌아간다
                    if (added < 0) added = weave.Force(part);
                    foreach (var x in part) if (x.More is { } m && x.Twin is { Full: null } me && m.Y >= lo + Px(24) && m.End < hi) me.Full = Whole(h, x);
                    end = Print(all) ?? end;                                      // 다음에는 여기까지만 읽게 — 맨 끝 글 몇 개의 지문만 남긴다
                    lost = 0; dry = added == 0 && moved <= 0 ? dry + 1 : 0;       // 창보다 긴 글을 지나는 동안은 새 말이 없어도 끝이 아니다
                    if (dry < 2) { ever |= moved > 0; still.Restart(); }          // still: 안 넘어가기 시작한 때부터
                    if (Cut(all, mark)) break;                                    // 지난번에 읽은 데까지 왔다
                    if (all.FirstOrDefault(x => x.Day != null)?.Day < stop || dry >= 4 && First(part)) break;
                    if (dry > 0 && still.ElapsedMilliseconds > 10000) throw new Exception("대화가 더 안 넘어감");      // 다 읽은 척하면 못 본 글을 영영 놓친다
                    now("지난 글 " + all.Count + "개");
                    if (moved > 0 && net > 0) unit = Math.Max(unit, (double)moved / net);
                    if (unit > 0) step = Math.Clamp((int)((hi - lo) * .9 / unit), 1, 20);
                    Roll(step - (dry >= 4 && ever ? 5 : 0)); net = step; up += step;              // 맨 처음인지 보느라 이미 다섯 칸 더 올려 두었다
                    Thread.Sleep(dry > 0 ? 300 : 50);
                }
                foreach (var x in all) x.Text = x.Full ?? x.Text;
                var day = ChatList(new[] { room }).FirstOrDefault(l => l.Room == room) is { } line ? WhenDay(line.When, today) : today;
                return (Date_(all, day).Where(t => t.Day == null || t.Day >= stop).ToList(), end ?? mark);
            }
            finally
            {
                if (mine && IsWindow(h)) { var front = Front(); PostMessage(h, 0x10, IntPtr.Zero, IntPtr.Zero); if (front != h) GiveBack(front, 300); }      // WM_CLOSE
                else if (up > 0) Roll(-up - 10);                                               // 열려 있던 방은 보던 맨 아래로
            }
        }
        // 맨 끝 글들의 지문. "네" 같은 짧은 글이 겹쳐 헷갈리지 않게 글자가 60자 넘게 모일 때까지(셋에서 열둘까지) 묶는다. 모자라면 null
        internal static string Print(List<Line> all)
        {
            var l = all.Where(x => x.Day == null && !x.Soft).Reverse().ToList(); int n = 0, len = 0;
            while (n < l.Count && n < 12 && (n < 3 || len < 60)) len += l[n++].Text.Length;
            return n < 3 ? null : n + ":" + Hash(l.Take(n).Reverse());
        }
        static string Hash(IEnumerable<Line> l) => Convert.ToHexString(System.Security.Cryptography.SHA1.HashData(Encoding.UTF8.GetBytes(string.Join("\n", l.Select(x => x.Text.Truncate(200))))))[..16];
        static string Mark(string room) => UI.Call(() => Store.Settings["kakaoRead"] is JsonObject o && o[room] is JsonValue v ? (string)v : null);
        internal static void SetMark(string room, string print)
        {
            if (Store.Settings["kakaoRead"] is not JsonObject o) Store.Settings["kakaoRead"] = o = new JsonObject();
            if (print == null) o.Remove(room); else o[room] = print;
            Store.SaveSettings();
        }
        // 지난번 맨 끝의 글들이 나오면 그 뒤만 남긴다
        internal static bool Cut(List<Line> all, string mark)
        {
            if (mark == null || !int.TryParse(mark.Split(':')[0], out int n) || n < 1) return false;
            var at = Enumerable.Range(0, all.Count).Where(i => all[i].Day == null && !all[i].Soft).ToList();
            for (int i = at.Count - 1; i >= n - 1; i--)
                if (n + ":" + Hash(at.Skip(i - n + 1).Take(n).Select(j => all[j])) == mark)
                {
                    // 날짜를 알 수 있게 그 앞의 날짜 줄은 남겨 둔다
                    int day = all.FindLastIndex(at[i], x => x.Day != null); var keep = day >= 0 ? all[day] : null;
                    all.RemoveRange(0, at[i] + 1); if (keep != null) all.Insert(0, keep);
                    return true;
                }
            return false;
        }
        // 채팅 목록에서 그 방을 두 번 눌러 연다. 마우스는 움직이지 않고 그 창에만 신호를 보낸다.
        // 방을 여는 것은 상대에게 읽음으로 보이므로, 누르기 직전마다 그 자리에 있는 것이 그 방인지 다시 본다.
        static IntPtr OpenRoom(string room, CancellationToken ct)
        {
            var main = MainWindow();
            if (main == IntPtr.Zero) throw new KakaoGone("카톡 창을 열어 주세요");
            var list = Chats(main);
            var known = new[] { room };
            double? Row() { var x = Items(list).FirstOrDefault(i => ReadRoom(i.name, known)?.Room == room); return x.e == null ? null : x.y; }
            int moved = 0;
            void Roll(int n) { Wheel(main, list, n); moved -= n; Wake(main); Thread.Sleep(130); }
            try
            {
                double? y = Row();
                for (int i = 0; i < 60 && y == null; i++) { ct.ThrowIfCancellationRequested(); Roll(-3); y = Row(); }
                if (y == null) throw new Exception("채팅 목록에서 방을 못 찾음");
                for (int tries = 0; tries < 3; tries++)
                {
                    var box = list.Current.BoundingRectangle; double rowH = Items(list).Select(x => x.e.Cached.BoundingRectangle.Height).DefaultIfEmpty(0).Max();
                    // 줄이 목록 안에 온전히 보일 때까지 넘긴다 (화면 밖에 미리 만들어 둔 줄은 눌러도 소용없다)
                    for (int i = 0; i < 80 && (y = Row()) != null && (y < box.Top + 2 || y + rowH > box.Bottom - 2); i++)
                    {
                        ct.ThrowIfCancellationRequested();
                        double far = y < box.Top ? box.Top - y.Value : y.Value + rowH - box.Bottom;
                        Roll((y < box.Top ? 1 : -1) * (far > rowH * 4 ? 3 : 1));
                    }
                    if (y == null) throw new Exception("채팅 목록에서 방을 못 찾음");
                    Thread.Sleep(120);
                    if (Row() != y) continue;                                     // 아직 움직이는 중
                    var had = Windows().Select(w => w.h).ToHashSet(); var front = Front();
                    var at = Tap(main, box.X + box.Width / 2, y.Value + rowH / 2);     // 한 번 누르면 고르기만 한다
                    if (Row() != y) continue;                                     // 그 사이 새 글이 와서 줄이 밀렸다 — 열지 않고 다시
                    PostMessage(main, 0x203, new IntPtr(1), at); Thread.Sleep(40); PostMessage(main, 0x202, IntPtr.Zero, at);
                    for (var wait = Stopwatch.StartNew(); wait.ElapsedMilliseconds < 4000;)
                    {
                        ct.ThrowIfCancellationRequested(); GiveBack(front, 60);
                        var now = Windows().Where(w => !had.Contains(w.h) && w.title is not ("카카오톡" or "KakaoTalk" or "KakaoTalkUI")).ToList();
                        if (now.FirstOrDefault(w => w.title == TitleOf(room)).h is var h && h != IntPtr.Zero) { GiveBack(front, 500); return h; }
                        if (room == Self && now.FirstOrDefault(w => IsSelf(w.h)) is { title: { } t } me)                     // 그 사이 사용자가 연 다른 방을 잡으면 안 된다
                        {
                            GiveBack(front, 500); UI.Call(() => { Store.Settings["kakaoSelf"] = t; Store.SaveSettings(); return 0; });
                            return me.h;
                        }
                    }
                }
                throw new Exception("방 창이 안 열림");
            }
            finally { if (moved > 0) for (int i = 0; i < moved / 6 + 3; i++) Wheel(main, list, 6); }     // 목록을 맨 위로 돌려놓는다
        }
    }
}
