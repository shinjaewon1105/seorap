// 자체 시험 둘째 — 찾은 것, 채팅, 카톡 글 읽기, 새 파일 이름 맞추기, 밖에서 시키는 통로
using System.Text.Json.Nodes;

namespace Seorap;

static partial class SelfTest
{
    static partial void More()
    {
        Part("긴 글에서 찾기", Extracts);
        Part("찾은 것", FoundThings);
        Part("채팅", Chats);
        Part("카톡 글 읽기", Kakaos);
        Part("새 파일", Incoming);
        Part("통로", Apis);
        Part("화면", Looks);
    }

    [System.Runtime.InteropServices.DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr h, int m, IntPtr w, IntPtr l);
    sealed class Unseen : Form { protected override bool ShowWithoutActivation => true; }
    // 화면 밖에 창을 띄워 부품을 본다(보이지 않는 창에서는 글칸이 넘어가지 않아 시험이 안 된다): 여러 줄 입력칸, 줄에 파일 끌어다 놓기
    static void Looks()
    {
        using var f = new Unseen { ShowInTaskbar = false, StartPosition = FormStartPosition.Manual, Location = new Point(-4000, -4000), ClientSize = new Size(UI.Px(700), UI.Px(900)) };
        var box = new GrowBox { MaxLines = 10, Width = UI.Px(400) };
        var list = new TaskList { Bounds = new Rectangle(0, UI.Px(300), UI.Px(600), UI.Px(560)) };
        f.Controls.Add(box); f.Controls.Add(list);
        f.Show(); Application.DoEvents();
        int First() => (int)SendMessage(box.Handle, 0xCE, IntPtr.Zero, IntPtr.Zero);
        box.Text = "한 줄"; int one = box.Height;
        bool fine = true; string at = "";
        for (int n = 2; n <= 10; n++) { box.AppendText("\r\n" + n + "째 줄"); if (First() != 0 || box.Height < one + (n - 1) * UI.LineH(box.Font) - UI.Px(2)) { fine = false; at += " " + n + "줄(첫 줄 " + First() + ", 높이 " + box.Height + ")"; } }
        T("한 줄씩 늘려도 첫 줄이 계속 보인다", fine, at);
        int ten = box.Height;
        for (int n = 11; n <= 30; n++) box.AppendText("\r\n" + n + "째 줄");
        T("열 줄이 넘으면 그 높이에서 넘겨 본다", box.Height == ten && First() is 19 or 20, box.Height + " / " + First());
        box.Text = "짧게"; T("지우면 도로 줄어든다", box.Height == one && First() == 0);
        box.Text = string.Concat(Enumerable.Repeat("줄을 바꾸지 않고 길게 적으면 저절로 접힌다 ", 6));
        T("길게 적어 접혀도 첫 줄이 보인다", box.LineCount > 2 && First() == 0 && box.Height >= box.LineCount * UI.LineH(box.Font), box.LineCount + "줄 " + box.Height);

        // 대화 아래를 보고 있을 때 입력칸이 자라면 대화도 따라 올라간다
        var chat = new ChatScreen { Bounds = new Rectangle(0, 0, UI.Px(690), UI.Px(600)) }; f.Controls.Add(chat); chat.BringToFront();
        object In(string n) => typeof(ChatScreen).GetField(n, System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).GetValue(chat);
        var log = (ChatLog)In("log"); var say = (GrowBox)In("input");
        for (int i = 1; i <= 40; i++) log.Put(new Say(i + "번째 말") { Who = i % 2 == 0 ? "me" : null });
        Application.DoEvents();
        int End() => log.GetPositionFromCharIndex(log.TextLength - 2).Y + UI.LineH(log.Font);      // 마지막 글의 아래쪽
        string See() => "글 아래 " + End() + " / 칸 " + log.Height; bool Seen() => End() <= log.Height && End() > log.Height / 2;
        bool was = Seen(); string w0 = See(); int tall = log.Height;
        var eight = string.Join("\r\n", Enumerable.Repeat("줄", 8));
        say.Text = eight; Application.DoEvents();
        T("입력칸이 자라도 마지막 말이 보인다", was && log.Height < tall && Seen(), w0 + " → " + See());
        say.Text = ""; Application.DoEvents();
        T("도로 줄어도 마지막 말이 보인다", log.Height == tall && Seen(), See());
        SendMessage(log.Handle, 0x115, new IntPtr(6), IntPtr.Zero); int top = log.GetPositionFromCharIndex(0).Y;
        say.Text = eight; Application.DoEvents();
        T("위쪽을 읽던 중이면 그대로 둔다", log.GetPositionFromCharIndex(0).Y == top, top + " → " + log.GetPositionFromCharIndex(0).Y);
        f.Controls.Remove(chat); chat.Dispose();

        var ev = Task_("시험용 끌어다 놓기"); FileBox.Tidy();
        list.SetItems(Store.Items(true));
        using (var bmp = new Bitmap(list.Width, 4000)) { list.Height = 4000; list.DrawToBitmap(bmp, new Rectangle(0, 0, list.Width, 4000)); }
        var rows = (List<(Rectangle r, DlItem it)>)typeof(TaskList).GetField("rows", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).GetValue(list);
        var row = rows.FirstOrDefault(x => x.it.Ev == ev);
        T("목록에 줄이 있다", row.it != null, rows.Count + "줄");
        if (row.it == null) return;
        var file = Out("끌어다 놓은 파일.txt", "x");
        var p = list.PointToScreen(new Point(row.r.X + row.r.Width / 2, row.r.Y + row.r.Height / 2));
        void Fire(string name) => typeof(Control).GetMethod(name, System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).Invoke(list, new object[] { new DragEventArgs(new DataObject(DataFormats.FileDrop, new[] { file }), 0, p.X, p.Y, DragDropEffects.Copy, DragDropEffects.None) });
        Fire("OnDragOver"); Fire("OnDragDrop"); Application.DoEvents();
        T("과제 줄에 놓으면 그 과제에 붙는다", ev.Attachments.Count == 1 && FileBox.SubOf(ev, ev.Attachments[0]) == "" && File.Exists(Store.AttPath(ev.Attachments[0])) && FileBox.Inside(Store.AttPath(ev.Attachments[0])), string.Join(", ", ev.Attachments.Select(Store.AttPath)));
        Store.Remove(ev); FileBox.Tidy();
    }

    const string Notice = """
        [1학년 공지]
        안녕하세요. 겨울방학 전에 챙길 것 안내합니다.

        1. 물리 실험 보고서는 12월 29일(화) 23:59까지 클래스룸에 제출하세요.
        2. 독서 감상문은 다음 주 수요일까지 담임선생님께 출력해서 냅니다.
        3. 1월 4일(월) 5교시에 화학 형성평가가 있습니다. 범위는 3단원 전체입니다.
        4. 방학식은 1/8 입니다. 사물함을 모두 비워 주세요.

        문의는 반장에게 하세요.
        """;
    static JsonObject It(string title, string when, string kind = "과제", string subject = "") => new() { ["title"] = title, ["when"] = when, ["kind"] = kind, ["subject"] = subject };

    static void Extracts()
    {
        D.Fake = new DateOnly(2026, 12, 24);
        var l = Extract.ByRule(Notice, D.Today, "채팅", null);
        T("규칙만으로 네 개를 찾는다", l.Count == 4, string.Join(" / ", l.Select(f => f.Date + " " + f.Title)));
        T("날짜가 모두 맞다", string.Join(",", l.Select(f => f.Date)) == "2026-12-29,2026-12-30,2027-01-04,2027-01-08", string.Join(",", l.Select(f => f.Date)));
        W("     " + string.Join(" / ", l.Select(f => f.Title + (f.IsEvent ? "(일정)" : "") + (f.Folder.Length > 0 ? "[" + f.Folder + "]" : ""))));
        T("방학식은 일정", l.Any(f => f.Title.Contains("방학식") && f.IsEvent));
        var a = Extract.Read(It("물리 실험 보고서 제출", "12 월 29 일 ( 화 ) 23:59 까지", subject: "물리"), D.Today, Notice, "채팅", null);
        T("띄어쓰기가 벌어진 날짜도 읽는다", a?.Date == "2026-12-29", a?.Date);
        T("원문에 없는 것은 버린다", Extract.Read(It("수학 경시대회 접수", "내일"), D.Today, Notice, "채팅", null) == null);
        var b = Extract.Read(It("화학 형성평가", "", "일정"), D.Today, Notice, "채팅", null);
        T("날짜를 못 받으면 원문 줄에서 찾고, 평가는 과제로", b?.Date == "2027-01-04" && !b.IsEvent, b?.Date + " " + b?.IsEvent);
        T("시작과 끝이 있으면 끝 날짜", Extract.ByRule("탐구 보고서 접수는 12/26부터 12/30까지입니다", D.Today, "", null).FirstOrDefault()?.Date == "2026-12-30");
        T("규칙으로 뽑은 제목이 깔끔하다", string.Join("/", l.Select(f => f.Title)) == "물리 실험 보고서/독서 감상문/화학 형성평가/방학식", string.Join("/", l.Select(f => f.Title)));
        T("잡담에는 아무것도 없다", Extract.ByRule("ㅋㅋㅋ 내일 급식 뭐임\n나도 모름", D.Today, "", null).Count == 0);
        T("긴 글 알아보기", Extract.LooksLong(Notice) && !Extract.LooksLong("금요일까지 물리 보고서") && !Extract.LooksLong("이번 주에 뭐 남았어?"));
        foreach (var (raw, want) in new[] { ("1. 물리 보고서를 제출하세요.", "물리 보고서를 제출"), ("- 준비물 가져오기", "준비물 가져오기"), ("[공지] 독서 감상문은 ", "독서 감상문"), ("화학 형성평가", "화학 형성평가"), ("가을 축제 준비물", "가을 축제 준비물"), ("물리 시험이 있습니다", "물리 시험") }) T("제목 다듬기 " + raw.Trim(), Extract.Trim(raw) == want, Extract.Trim(raw));
    }

    static void FoundThings()
    {
        Finds.DropAll(Finds.Items);
        var d = D.Iso(D.Today.AddDays(6));
        var f = new Found { From = "카톡", Title = "시험용 찾은 과제", Date = d, Where = "시험 방", Text = "시험용 찾은 과제 " + d + "까지", Folder = "시험과목" };
        T("담긴다", Finds.Add(f));
        T("같은 것은 두 번 안 담긴다", !Finds.Add(new Found { From = "카톡", Title = "시험용  찾은 과제", Date = d }));
        T("지난 것은 안 담긴다", !Finds.Add(new Found { From = "카톡", Title = "지난 것", Date = D.Iso(D.Today.AddDays(-1)) }));
        Finds.Load();
        T("다시 켜도 남아 있다", Finds.Items.Count == 1 && Finds.Items[0].Where == "시험 방");
        var ev = Finds.Take(Finds.Items[0], null, true);
        T("누르면 과제가 된다", ev != null && Store.Get(ev.Id) != null && ev.Date == d && ev.Source == "kakao" && ev.SourceText.Contains("까지") && Finds.Items.Count == 0);
        T("이미 있는 과제는 안 담긴다", !Finds.Add(new Found { From = "카톡", Title = "시험용 찾은 과제", Date = d }));
        var two = new List<Found> { new() { From = "카톡", Title = "버릴 것 하나", Date = d, Where = "시험 방", Text = string.Join(" ", Enumerable.Repeat("낱말이", 40)) }, new() { From = "카톡", Title = "버릴 것 둘", Where = "시험 방", Text = "가나다" } };
        foreach (var x in two) Finds.Add(x);
        Finds.Drop(two); int gone = Finds.Items.Count; Finds.Back(two); Finds.Back(two);
        T("버린 것은 되돌릴 수 있다", gone == 0 && Finds.Items.Count == 2);
        var whole = FoundList.Whole(two[0]).Split('\n');
        T("원문은 방 이름과 함께 줄을 나눠 보인다", whole[0] == "시험 방" && whole.Length > 3 && whole.All(x => x.Length <= 44) && whole.Skip(1).Sum(x => x.Split(' ').Length) == 40, string.Join("|", whole));
        Finds.DropAll(two);
        T("지문은 한 번만 처음", Finds.FirstTime("시험 지문") && !Finds.FirstTime("시험 지문") && Finds.Seen("시험 지문"));
        Store.Remove(ev);
    }

    // 묻는 말, 여러 개가 맞을 때 고르기, 며칠 미루기, 시각
    static void Asking()
    {
        string Day(int n) => D.Iso(D.Today.AddDays(n));
        string All(List<Say> l) => l == null ? "(없음)" : string.Join(" / ", l.Select(x => (x.Kind is "head" or "pick" ? x.Kind + ":" : "") + x.Text));
        var a = Store.Create(new Ev { Title = "쿼크 관찰 소감문", Date = Day(5), Folder = "시험과목", Kind = "deadline" });
        var b = Store.Create(new Ev { Title = "쿼크 관찰 소감문", Date = Day(9), Folder = "시험과목", Kind = "deadline" });
        var c = Store.Create(new Ev { Title = "렙톤 실험 보고서", Date = Day(3), Folder = "시험과목", Kind = "deadline", Body = "3단원 전체" });
        var v = Store.Create(new Ev { Title = "뮤온 치과", Date = Day(2), Kind = "event" });
        FileBox.Attach(c, new[] { Out("렙톤 표.txt", "x"), Out("렙톤 그림.txt", "y") }); FileBox.Tidy();
        var t = new ChatTools();

        var r = t.Fast("이번 달 말까지 뭐 남았어?") ?? t.Fast("남은 과제 뭐 있어?");
        bool ThisMonth(int n) => D.Today.AddDays(n).Month == D.Today.Month;      // 월말에는 며칠 뒤가 다음 달이다
        T("남은 목록은 바로 답한다", r != null && r.Any(x => x.Ev == c.Id) == ThisMonth(3) && r.Any(x => x.Ev == a.Id) == ThisMonth(5), All(r).Truncate(200));
        r = t.Fast("내일모레 일정 뭐 있어?");
        T("어느 날 일정", r != null && r.Any(x => x.Ev == v.Id) && !r.Any(x => x.Ev == c.Id), All(r));
        r = t.Fast("이번 주 뭐 남았어?")?.TakeWhile(x => x.Text != "그다음은").ToList(); int wd = 7 - D.Wd(D.Today);
        T("이번 주는 일요일까지", r != null && r.Any(x => x.Ev == v.Id) == wd >= 2 && r.Any(x => x.Ev == c.Id) == wd >= 3 && !r.Any(x => x.Ev == b.Id), All(r).Truncate(300));
        r = t.Fast("렙톤 보고서 언제까지야?");
        T("언제까지인지", r?.Count == 1 && r[0].Text.Contains(D.Short(Day(3)) + "까지예요. 3일 남았어요"), All(r));
        r = t.Fast("렙톤 실험 보고서에 뭐 붙어 있어?");
        T("무엇이 붙어 있는지", r?.Count == 3 && r[0].Text.Contains("파일 2개") && r.Skip(1).All(x => File.Exists(x.File)), All(r));
        r = t.Fast("쿼크 소감문에 파일 있어?");
        T("여럿이면 다 보여 준다", r?.Count == 3 && r[0].Kind == "head" && r[1].Text.Contains("파일 0"), All(r));
        r = t.Fast("렙톤 보고서 범위 뭐야?");
        T("내용을 묻기", r != null && r.Any(x => x.Text.Contains("3단원 전체")), All(r));
        r = t.Fast("렙톤 보고서를 하루 당겨줘"); T("이름 끝의 조사는 알아서", c.Date == Day(2), All(r)); t.Fast("되돌려"); c = Store.Get(c.Id);
        T("넣는 말을 묻는 말로 잘못 읽지 않는다", Answer.Read("내일 수학 시험 있어", null) == null && Answer.Read("뮤온 붕괴 조사 금요일까지", null) == null && Answer.Read("렙톤 보고서 금요일로 바꿔줘", null) == null);

        r = t.Fast("렙톤 보고서 하루만 미뤄줘");
        T("하루 미루기는 그 과제 날짜에서", c.Date == Day(4) && r[0].Kind == "did", c.Date + " " + All(r));
        t.Fast("방금 한 거 되돌려줘"); c = Store.Get(c.Id);
        T("미룬 것 되돌리기", c.Date == Day(3), c.Date);

        r = t.Fast("쿼크 소감문 이틀 미뤄줘");
        T("여러 개가 맞으면 묻는다", r?.Count == 3 && r.Skip(1).All(x => x.Kind == "pick") && a.Date == Day(5) && b.Date == Day(9), All(r));
        r = t.Fast("2번");
        T("번호로 고르면 그것만", a.Date == Day(5) && b.Date == Day(11) && r[0].Kind == "did", a.Date + " " + b.Date + " " + All(r));
        t.Fast("쿼크 소감문 이틀 미뤄줘"); r = t.Choose(a.Id);
        T("눌러서 고르기", a.Date == Day(7) && b.Date == Day(11), All(r));
        T("고르고 나면 물음이 끝난다", !t.Waiting(b.Id) && t.Choose(b.Id) == null);
        t.Fast("쿼크 소감문 지워줘"); r = t.Fast("둘 다");
        T("둘 다", Store.Get(a.Id) == null && Store.Get(b.Id) == null, All(r));
        t.Fast("되돌려"); a = Store.Get(a.Id); b = Store.Get(b.Id);
        T("한 번에 되살아난다", a != null && b != null);
        t.Fast("쿼크 소감문 끝냈어"); r = t.Fast("렙톤 보고서 언제까지야?");
        T("딴말을 하면 물음을 거둔다", r?.Count == 1 && !t.Waiting(a.Id) && !a.Done && !b.Done, All(r));
        t.Fast("쿼크 소감문 끝냈어"); r = t.Fast(D.Parse(b.Date).Day + "일 거");
        T("날짜로 고르기", b.Done && !a.Done, All(r));
        t.Fast("되돌려"); b = Store.Get(b.Id);

        // 모델이 마음대로 둘 다 고친 계획
        string ia = ChatTools.ShortId(a), ib = ChatTools.ShortId(b);
        JsonObject Up(string id) => new() { ["type"] = "update", ["id"] = id, ["date"] = Day(20) };
        r = Run_(t, "쿼크 소감문은 그냥 " + D.Parse(Day(20)).Month + "월 " + D.Parse(Day(20)).Day + "일에 할래", Plan(Up(ia), Up(ib)));
        T("모델이 여럿을 고쳐도 먼저 묻는다", r.Count == 3 && r[0].Text.Contains(D.Short(Day(20))) && a.Date == Day(7) && b.Date == Day(11), All(r));
        r = t.Fast("첫 번째 거");
        T("고른 것만 고친다", a.Date == Day(20) && b.Date == Day(11), All(r));
        r = Run_(t, "쿼크 소감문 둘 다 지워줘", Plan(new JsonObject { ["type"] = "delete", ["id"] = ia }, new JsonObject { ["type"] = "delete", ["id"] = ib }));
        T("둘 다라고 하면 묻지 않는다", Store.Get(a.Id) == null && Store.Get(b.Id) == null, All(r));
        r = Run_(t, "렙톤 그거 언제였더라", Plan(new JsonObject { ["type"] = "show", ["id"] = ChatTools.ShortId(c) }));
        T("모델이 보여 주자고 하면 앱이 쓴다", r.Count == 1 && r[0].Text.Contains("3일 남았어요"), All(r));
        r = Run_(t, "렙톤 그거 좀 볼래", Plan(new JsonObject { ["type"] = "show", ["id"] = ChatTools.ShortId(c) }));
        T("무엇을 물었는지 모르면 다 보여 준다", r[0].Text.Contains("3일 남았어요") && r.Count(x => x.File != null) == 2 && r.Any(x => x.Text.Contains("3단원")), All(r));
        r = Run_(t, "다음 주에 뭐 해", Plan(new JsonObject { ["type"] = "list", ["date"] = "다음 주" }));
        T("모델이 목록이라고 하면 앱이 쓴다", r.Count > 0 && !r.Any(x => x.Text.Contains('[')), All(r).Truncate(200));
        r = Run_(t, "고마워", new JsonObject { ["actions"] = new JsonArray(), ["reply"] = "[abc123] 천만에요." });
        T("안에서 쓰는 id 는 보이지 않는다", r.Count == 1 && r[0].Text == "천만에요.", All(r));

        r = Run_(t, "토요일 3시에 뮤온 병원 가고 월요일까지 뮤온 문제집 풀어야 돼", Plan(new JsonObject { ["type"] = "add", ["kind"] = "일정", ["title"] = "뮤온 병원", ["date"] = "토요일 3시" }, new JsonObject { ["type"] = "add", ["kind"] = "과제", ["title"] = "뮤온 문제집 풀기", ["date"] = "월요일" }));
        T("시각이 제목에 남는다", Store.Events.Any(e => e.Title == "뮤온 병원 3시") && Store.Events.Any(e => e.Title == "뮤온 문제집 풀기"), All(r));
        t.Fast("방금 넣은 거 취소해");
        T("한 말로 넣은 것은 한 번에 취소", !Store.Events.Any(e => e.Title.StartsWith("뮤온 병원") || e.Title.StartsWith("뮤온 문제집")));

        t.AddPending(new[] { Out("렙톤 결과.txt", "z") });
        r = t.Fast("렙톤 보고서에 붙여줘");
        T("놓은 파일을 이름으로 바로 붙인다", c.Attachments.Count == 3 && t.Pending.Count == 0, All(r));
        t.AddPending(new[] { Out("글루온 초안.txt", "z") });
        r = t.Fast("금요일까지 글루온 보고서");
        var g = Store.Events.FirstOrDefault(e => e.Title == "글루온 보고서");
        T("놓은 파일과 함께 새로 만든다", g?.Attachments.Count == 1 && r.Count == 2, All(r));

        var w = Store.Create(new Ev { Title = "보손 단어 숙제", Date = Day(-13), Folder = "시험과목", Kind = "deadline", Repeat = new Repeat { Freq = "weekly" } });
        T("반복은 가장 가까운 회차", Names.Near(w) == Day(1), Names.Near(w));
        r = t.Fast("보손 단어 하루 미뤄줘");
        var one = Store.Events.FirstOrDefault(e => e != w && e.Title == w.Title);
        T("반복은 이번 것만 미룬다", one?.Date == Day(2) && w.Date == Day(-13) && w.Exceptions.Contains(Day(1)), All(r));
        t.Fast("되돌려"); w = Store.Get(w.Id);
        T("반복 미루기 되돌리기", !Store.Events.Any(e => e != w && e.Title == w.Title) && !w.Exceptions.Contains(Day(1)));

        foreach (var e in new[] { a, b, c, v, g, w, one }) if (e != null && Store.Get(e.Id) is { } x) Store.Remove(x);
        FileBox.Tidy();
    }

    static JsonObject Plan(params JsonObject[] a) => new() { ["actions"] = new JsonArray(a), ["reply"] = "" };
    static List<Say> Run_(ChatTools t, string said, JsonObject plan) { t.LastUser = said; return t.Execute(plan).GetAwaiter().GetResult(); }
    static void Chats()
    {
        var t = new ChatTools(); int n0 = Store.Events.Count;
        var soon = D.Today.AddDays(3); var said = "시험용 화학 보고서 " + soon.Month + "/" + soon.Day;      // 날짜를 박아 두면 그날이 지난 뒤 내년 것이 된다
        var r = t.Fast(said);
        var ev = Store.Events.FirstOrDefault(e => e.Title == "시험용 화학 보고서");
        T("분명한 말은 바로 넣는다", r != null && r[0].Kind == "did" && ev?.Date == D.Iso(soon), r?[0].Text);
        T("또 말하면 이미 있다고 한다", t.Fast(said) is { } r2 && r2[0].Text.StartsWith("이미"));
        T("모르는 말은 모델에게", t.Fast("요즘 너무 피곤한데 어떡하지") == null && t.Fast("없는쿼크 보고서 지워줘") == null && t.Fast("없는쿼크 언제까지야?") == null);
        r = t.Fast("시험용 화학 보고서 끝냈어");
        T("끝냈다는 말", r != null && Store.IsDone(ev, ev.Date), r?[0].Text);
        t.Fast("되돌려");
        T("되돌리기 하나", !Store.IsDone(Store.Get(ev.Id), ev.Date));
        t.Fast("되돌려");
        T("되돌리기 둘 — 넣은 것도 사라진다", Store.Get(ev.Id) == null && Store.Events.Count == n0);

        r = Run_(t, "다음 주 화요일까지 시험용 영어 발표 준비", Plan(new JsonObject { ["type"] = "add", ["kind"] = "과제", ["title"] = "시험용 영어 발표 준비", ["date"] = "2026-12-25", ["subject"] = "영어" }));
        ev = Store.Events.FirstOrDefault(e => e.Title == "시험용 영어 발표 준비");
        var want = D.Iso(KoDate.Resolve("다음 주 화요일", D.Today).Value);
        T("모델이 날짜를 잘못 계산해도 말한 날로", ev?.Date == want, ev?.Date);
        var id = ChatTools.ShortId(ev);
        Run_(t, "그거 하루 뒤로 메모는 대본 외우기", Plan(new JsonObject { ["type"] = "update", ["id"] = "그거", ["memo"] = "대본 외우기" }));
        T("그거로 고치기", ev.Body == "대본 외우기");
        var p = Out("채팅 시험용 자료.txt", "x"); t.AddPending(new[] { p });
        r = Run_(t, "이거 붙여줘", Plan(new JsonObject { ["type"] = "attach", ["id"] = id, ["files"] = new JsonArray("1") }));
        T("놓은 파일 붙이기", ev.Attachments.Count == 1 && t.Pending.Count == 0, string.Join("/", r.Select(x => x.Text)));
        r = Run_(t, "영어 발표 지워줘", Plan(new JsonObject { ["type"] = "delete", ["id"] = id }));
        T("지우기", Store.Get(ev.Id) == null);
        t.UndoLast(); ev = Store.Get(ev.Id);
        T("지운 것 되살리기 — 메모와 파일까지", ev != null && ev.Body == "대본 외우기" && ev.Attachments.Count == 1 && File.Exists(Store.AttPath(ev.Attachments[0])));
        r = Run_(t, "없는 과제 끝냈어", Plan(new JsonObject { ["type"] = "update", ["id"] = "zzzzzz", ["done"] = true }));
        T("못 찾으면 묻는다", r.Count == 1 && r[0].Kind == "say" && r[0].Text.Contains("못 찾"));
        r = Run_(t, "국어 숙제 넣어줘", Plan(new JsonObject { ["type"] = "add", ["title"] = "국어 숙제", ["date"] = "" }));
        T("날짜가 없으면 묻는다", r[0].Text.Contains("언제"), r[0].Text);
        T("브리핑", ChatTools.Briefing().Count > 0 && t.Fast("브리핑")?.Count > 0);
        Asking();
        var sys = t.SystemPrompt();
        W("     모델에게 주는 글 " + sys.Length + "자");
        T("모델에게 주는 글에 클래스룸 주소나 비밀이 없다", !sys.Contains("script.google.com"));
        Store.Remove(ev); FileBox.Tidy();

        ChatHistory.Load(); int h0 = ChatHistory.All.Count;
        ChatHistory.Add(new[] { new Say("시험") { Who = "me" }, new Say("답", "did", ev) }); ChatHistory.Load();
        T("대화 기록이 남는다", ChatHistory.All.Count == h0 + 2 && ChatHistory.All[^1].Kind == "did" && ChatHistory.All[^1].At != null);
        ChatHistory.Clear();
    }

    static void Kakaos()
    {
        D.Fake = new DateOnly(2026, 12, 24);
        var r = Kakao.ReadRoom("1학년 3반 공지방, 31명, 내일까지 동의서 가져오세요, 안 내면 못 가요, 오전 9:12");
        T("단체방", r.Room == "1학년 3반 공지방" && r.Last == "내일까지 동의서 가져오세요, 안 내면 못 가요" && r.When == "오전 9:12", r.ToString());
        r = Kakao.ReadRoom("홍길동, 보고서 12/29까지래, 어제");
        T("한 사람 방", r.Room == "홍길동" && r.Last == "보고서 12/29까지래" && r.When == "어제", r.ToString());
        r = Kakao.ReadRoom("물리, 화학 모임, 5명, 안녕, 12월 20일", new[] { "물리, 화학 모임" });
        T("이름에 쉼표가 있는 방", r.Room == "물리, 화학 모임" && r.Last == "안녕" && r.When == "12월 20일", r.ToString());
        r = Kakao.ReadRoom("우리 반, 30명, 새로운 메시지 6개, 알림 꺼짐, 내일, 30명 다 와, 26. 12. 22.");
        T("안 읽은 수와 알림 꺼짐은 글이 아니다", r.Room == "우리 반" && r.Last == "내일, 30명 다 와" && r.When == "26. 12. 22.", r.ToString());
        r = Kakao.ReadRoom("가, 나 모임, 새로운 메시지 2개, 응, 알겠어, 오전 9:12");
        T("안 읽은 글이 있는 한 사람 방", r.Room == "가, 나 모임" && r.Last == "응, 알겠어", r.ToString());
        T("방 이름에 쉼표, 모르는 방", Kakao.ReadRoom("가나다, 라마바, 사아자, 3명, 사진, 오후 1:10").Room == "가나다, 라마바, 사아자");
        T("언제", Kakao.WhenDay("오후 3:10", D.Today) == D.Today && Kakao.WhenDay("어제", D.Today) == D.Today.AddDays(-1) && Kakao.WhenDay("12월 20일", D.Today).Day == 20 && Kakao.WhenDay("2025. 3. 2.", D.Today).Year == 2025 && Kakao.WhenDay("26. 12. 22.", D.Today) == new DateOnly(2026, 12, 22) && Kakao.WhenDay("25. 7. 1.", D.Today) == new DateOnly(2025, 7, 1));

        var t = Kakao.ReadTalk("김선생, 물리 보고서는 29일까지 내세요, 꼭이요, 오전 8:50");
        T("남이 보낸 글", t.Who == "김선생" && t.Text == "물리 보고서는 29일까지 내세요, 꼭이요" && t.Time == "오전 8:50", t.ToString());
        t = Kakao.ReadTalk("네 알겠습니다, 오전 8:51");
        T("내가 보낸 글", t.Who == null && t.Text == "네 알겠습니다", t.ToString());
        T("사진과 파일은 건너뛴다", Kakao.ReadTalk("김선생, 사진, 오전 8:50") == null && Kakao.ReadTalk("안내문.pdf, 유효기간 ~ 2027. 1. 7., 용량 120KB, 오전 9:00") == null);

        Kakao.Line One(string x) => Kakao.One(new("CommonChatItemDelegate", x), new());
        var l = Kakao.Date_(new[] { "가, 어제 밤 글, 오후 11:20", "가, 오늘 새벽 글, 오전 12:10", "2026년 12월 23일 수요일", "가, 날짜 줄 아래, 오전 9:00", "2026년 12월 24일 목요일", "가, 맨 아래, 오전 7:00" }.Select(One), D.Today);
        T("날짜 매기기", string.Join(",", l.Select(x => x.Day?.Day)) == "21,22,23,24", string.Join(",", l.Select(x => x.Day?.Day)));
        l = Kakao.Date_(new[] { "가, 그저께, 오후 9:00", "가, 어제, 오후 8:00", "가, 어제 밤, 오후 10:00", "가, 오늘, 오전 9:00" }.Select(One), D.Today);
        T("날짜 줄이 없으면 거슬러 센다", string.Join(",", l.Select(x => x.Day?.Day)) == "22,23,23,24", string.Join(",", l.Select(x => x.Day?.Day)));

        var talks = new List<Talk> { new("가", "내일 점심 뭐 먹지", D.Today, "오전 9:00"), new("선생님", "독서 감상문은 다음 주 수요일까지 제출하세요", D.Today, "오전 9:30"), new("나", "넵 알겠습니다", D.Today, "오전 9:31"), new("가", "지난주 보고서 12/10까지였어", D.Today, "오전 10:00"), new("나", "화학 준비물", D.Today, "오전 11:00"), new("가", "모레 가져오래", D.Today, "오전 11:01") };
        var pick = Kakao.Pick("방", talks, D.Today);
        T("할 일로 보이는 글만 고른다", pick.Count == 2 && pick[0].text.StartsWith("독서") && pick[1].text.Contains("화학 준비물") && pick[1].text.Contains("모레"), string.Join(" / ", pick.Select(x => x.text)));
        Finds.DropAll(Finds.Items);
        int n = Kakao.Digest("시험 방", talks, default, false).GetAwaiter().GetResult();
        T("찾은 것에 담긴다", n >= 2 && Finds.Items.Any(f => f.Date == "2026-12-30" && f.Where == "시험 방") && Finds.Items.Any(f => f.Date == "2026-12-26" && f.Title == "화학 준비물"), string.Join(" / ", Finds.Items.Select(f => f.Date + " " + f.Title)));
        W("     " + string.Join(" / ", Finds.Items.Select(f => f.Date + " " + f.Title)));
        T("두 번째에는 다시 안 담는다", Kakao.Digest("시험 방", talks, default, false).GetAwaiter().GetResult() == 0);
        Finds.DropAll(Finds.Items);

        RoomWindowText();
        List<Kakao.Line> L(params string[] s) => s.Select(x => One(x) is { Day: not null } d ? d : new Kakao.Line { Text = x }).ToList();
        string S(IEnumerable<Kakao.Line> x) => string.Join(" ", x.Select(q => q.Day?.ToString("M/d") ?? q.Text));
        {
            var c = L("2026년 12월 20일 일요일", "가", "나", "다", "2026년 12월 21일 월요일", "라", "마"); var mark = Kakao.Screen_.Print(L("가", "나", "다"));
            T("읽은 데까지 자르기", Kakao.Screen_.Cut(c, mark) && S(c) == "12/20 12/21 라 마", S(c));
            T("읽은 데가 없으면 그대로", !Kakao.Screen_.Cut(c, mark) && c.Count == 4 && !Kakao.Screen_.Cut(c, null) && !Kakao.Screen_.Cut(c, "0123456789ABCDEF"));
            mark = Kakao.Screen_.Print(L("내일 준비물은 자와 각도기입니다", "네", "네", "감사합니다"));
            c = L("내일 준비물은 자와 각도기입니다", "네", "네", "감사합니다", "모레까지 보고서도 내세요", "네", "네", "감사합니다");
            T("같은 대답이 되풀이돼도 새 글을 놓치지 않는다", Kakao.Screen_.Cut(c, mark) && S(c).StartsWith("모레까지"), S(c));
            T("글이 셋이 안 되면 표시하지 않는다", Kakao.Screen_.Print(L("가", "나")) == null);
        }
    }
    // 방 창 속 요소들을 지어내어 읽는다 (화면 자리: 너비 800, 남의 말은 왼쪽, 내 말은 오른쪽)
    static void RoomWindowText()
    {
        const string Scrap = "UniversalScrapContainer";
        Kakao.Bit Out(int y, int h, string n) => new("CommonChatItemDelegate", n, "", 10, y, 780, h);
        Kakao.Bit Txt(int y, int h, string v, bool mine = false) => new("TalkObjectText", "", v, mine ? 400 : 90, y + 12, 370, h - 24);
        Kakao.Bit Sm(int y, string n) => new("BaseText", n, "", 470, y, 60, 20);
        Kakao.Bit Face(int y, string n) => new("TalkProfile", n, "", 20, y + 6, 50, 50);
        Kakao.Bit Box(int y, int h, string cls) => cls == "Control" ? new(cls, "", "", 10, y, 780, h, true) : new(cls, "", "", 90, y, 300, h, true);
        Kakao.Bit Ar(int y, string v) => new("TextArea", "", v, 100, y, 280, 20);
        var head = new[] { new Kakao.Bit("IconButton", "검색"), new Kakao.Bit("IconButton", "더보기") }; var foot = new Kakao.Bit("ChatInput", "", "", 0, 1200, 800, 100);
        List<Kakao.Line> Read(params Kakao.Bit[] b) => Kakao.Read(head.Concat(b).Append(foot).Append(Txt(900, 60, "입력창 뒤의 것")).ToList());
        string S(IEnumerable<Kakao.Line> l) => string.Join(" / ", Kakao.Date_(l, D.Today).Select(t => t.Day?.ToString("M/d") + " " + t.Time + " " + (t.Who ?? "나") + ": " + t.Text));

        var a = Read(Out(100, 40, "날짜 2026년 12월 23일 수요일"), Sm(110, "2026년 12월 23일 수요일"),
            Out(140, 80, "김선생, 선생 말이야, 29일까지 내세요, 읽지 않음 3, 오전 9:12"), Face(140, "김선생"), Txt(140, 80, "선생 말이야, 29일까지 내세요"), Sm(190, "3"), Sm(200, "오전 9:12"),
            Out(220, 60, "수학, 내일까지, 읽지 않음 1, 오전 9:13"), Txt(220, 60, "수학, 내일까지", true), Sm(260, "오전 9:13"),
            Out(280, 40, "박둘님이 들어왔습니다."), Sm(290, "박둘님이 들어왔습니다."),
            Out(320, 100, "박둘, 사진, 오전 9:20"), Box(330, 80, "ChatLogContentPhoto"), Sm(400, "오전 9:20"),
            Out(420, 100, "김선생, 공지, 준비물은 자, 오전 9:21"), Box(430, 80, "ChatLogContentNotice"), Sm(440, "준비물은 자"), Sm(500, "오전 9:21"));
        T("방 창의 글", S(a) == "12/23 오전 9:12 김선생: 선생 말이야, 29일까지 내세요 / 12/23 오전 9:13 나: 수학, 내일까지 / 12/23 오전 9:21 김선생: 공지, 준비물은 자", S(a));

        var b = Read(Face(100, "김선생"), Txt(100, 60, "하나"), Txt(160, 60, "둘"), Txt(220, 60, "셋"), Sm(262, "오전 9:15"), Out(280, 60, "넷, 오전 9:16"), Txt(280, 60, "넷", true), Sm(320, "오전 9:16"));
        T("겉이 빠진 글도 읽는다", S(b) == "12/24 오전 9:15 김선생: 하나 / 12/24 오전 9:15 나: 둘 / 12/24 오전 9:15 나: 셋 / 12/24 오전 9:16 나: 넷", S(b));
        var f = Read(Out(100, 60, "앞 글, 오후 9:10"), Txt(100, 60, "앞 글", true), Box(160, 80, "Control"), Sm(190, "2026년 12월 24일 목요일"), Out(240, 60, "뒤 글, 오전 7:00"), Txt(240, 60, "뒤 글", true));
        T("겉이 빠진 날짜 줄", f.Count == 3 && Kakao.Solid(f, 90, 310)?.Count == 3 && S(f) == "12/23 오후 9:10 나: 앞 글 / 12/24 오전 7:00 나: 뒤 글", S(f));
        var first = Read(Out(100, 78, Kakao.TopLine), Sm(130, Kakao.TopLine), Out(178, 80, "날짜 2026년 12월 24일 목요일"), Sm(208, "2026년 12월 24일 목요일"), Out(258, 60, "첫 글, 오전 7:00"), Txt(258, 60, "첫 글", true));
        T("대화 맨 위의 '지난 대화 보기'", first.Count == 3 && first[0].Text == Kakao.TopLine && Kakao.Solid(first, 90, 310)?.Count == 3 && S(first) == "12/24 오전 7:00 나: 첫 글", first[0].Text + " / " + S(first));
        foreach (var bare in new[] { false, true })
        {
            Kakao.Bit[] Tk(int y, int h, string n, params Kakao.Bit[] b) => bare ? b : b.Prepend(Out(y, h, n)).ToArray();
            var u = Read(Tk(100, 232, "신청은 https://a.kr/x, 오전 9:12", Txt(100, 70, "신청은 https://a.kr/x"), Box(170, 150, Scrap), Ar(260, "겨울 캠프 신청"), Ar(290, "a.kr"))
                .Concat(Tk(332, 174, "겨울 캠프 신청 a.kr 링크, 오전 9:12", Box(344, 150, Scrap), Ar(434, "겨울 캠프 신청"), Ar(460, "a.kr"), Sm(480, "오전 9:12")))
                .Concat(Tk(506, 60, "끝, 오전 9:13", Txt(506, 60, "끝"), Sm(546, "오전 9:13"))).ToArray());
            T("링크 미리보기" + (bare ? " (겉이 빠짐)" : ""), u.Count == 3 && S(u) == "12/24 오전 9:12 나: 신청은 https://a.kr/x / 12/24 오전 9:12 나: 링크: 겨울 캠프 신청 · a.kr / 12/24 오전 9:13 나: 끝", S(u));
        }
        var d = Read(Out(100, 80, "새 말, 오전 9:12"), Txt(100, 80, "새 말", true), Txt(110, 500, "치워 둔 옛 말풍선", true), Out(180, 440, "다음 말, 오전 9:13"), Txt(180, 440, "다음 말", true));
        T("겹쳐 있는 옛 말풍선은 뺀다", d.Count == 2 && d[1].Text == "다음 말", S(d));
        var e = Read(Out(100, 80, "하나, 오전 9:12"), Txt(100, 80, "하나", true), Out(180, 80, "둘, 오전 9:12"));
        T("덜 채워졌으면 기다린다", Kakao.Solid(e, 90, 1200) == null && Kakao.Solid(e, 90, 170)?.Count == 1);
        var g = Read(Txt(100, 300, new string('가', 500) + "..."), Sm(380, "전체보기"), Out(400, 60, "글쎄..., 오전 9:12"), Txt(400, 60, "글쎄...", true));
        T("잘린 긴 글을 안다", g[0].More != null && g[1].More == null);

        // 위로 넘기며 이어 붙이기. 보이는 자리는 90~700
        Kakao.Bit[] Say(int y, string v, int t, int h = 60) => new[] { Out(y, h, v + ", 오전 9:" + t), Txt(y, h, v, true), Sm(y + h - 20, "오전 9:" + t) };
        List<Kakao.Line> See(params Kakao.Bit[][] b) => Read(b.SelectMany(x => x).ToArray());
        (List<Kakao.Line> all, (int, int) last) Knit(double? guess, params List<Kakao.Line>[] screens) { var w = new Kakao.Weave(90, 700); (int, int) r = default; foreach (var x in screens) r = w.Add(x, guess); return (w.All, r); }
        string All(List<Kakao.Line> l) => string.Join(" ", l.Select(x => x.Day?.ToString("M/d") ?? x.Text));
        var low = new[] { Say(100, "넷째이야기입니다", 14), Say(160, "네", 14), Say(220, "네", 14), Say(280, "끝났습니다여러분", 15) };
        var (all, last) = Knit(null, See(low), See(Say(100, "처음입니다여러분", 10), Say(160, "둘", 12), Say(220, "넷째이야기입니다", 14), Say(280, "네", 14), Say(340, "네", 14), Say(400, "끝났습니다여러분", 15)));
        T("넘긴 글 이어 붙이기", last == (2, 120) && All(all) == "처음입니다여러분 둘 넷째이야기입니다 네 네 끝났습니다여러분", last + " " + All(all));
        (all, last) = Knit(null, See(low), See(low));
        T("안 넘어갔으면 0", last == (0, 0) && all.Count == 4, last + " " + All(all));
        (all, last) = Knit(null, See(low), See(Say(100, "딴데서한이야기입니다", 11)));
        T("끊겼으면 붙이지 않는다", last == (-1, 0) && all.Count == 4, last + " " + All(all));
        (all, last) = Knit(null, See(low), See(Say(100, "멀리있는이야기입니다", 11), Say(660, "넷째이야기입니다", 14), Say(720, "네", 14)));
        T("사이가 비면 붙이지 않는다", last == (-1, 0) && all.Count == 4, last + " " + All(all));
        (all, _) = Knit(null, Read(Face(100, "김선생"), Txt(100, 60, "하나"), Txt(160, 60, "둘"), Txt(220, 60, "셋"), Sm(262, "오전 9:15")),
            See(Say(100, "앞에서한이야기입니다", 14), new[] { Out(160, 60, "김선생, 하나, 오전 9:15"), Txt(160, 60, "하나") }, new[] { Out(220, 60, "김선생, 둘, 오전 9:15"), Txt(220, 60, "둘") }));
        T("겉이 있다가 없어져도 같은 글로 안다", all.Count == 4 && all[1].Time == "오전 9:15" && all[2].Who == "김선생", S(all));
        // 보이는 자리 밖에서 카톡이 치우던 말이 엉뚱하게 읽혀도 겹치거나 빠지지 않는다
        var six = new[] { Say(100, "넷째이야기입니다", 14), Say(160, "다섯째이야기입니다", 14), Say(220, "여섯째이야기입니다", 15) };
        (all, last) = Knit(null, See(six), See(Say(500, "셋째이야기입니다", 13), Say(560, "넷째이야기입니다", 14), Say(620, "다섯째이야기입니다", 14), new[] { Out(680, 60, "날짜 2026년 6월 1일 월요일"), Sm(700, "2026년 6월 1일 월요일") }));
        T("아래쪽에 틀린 줄이 있어도 잇는다", last == (1, 460) && All(all) == "셋째이야기입니다 넷째이야기입니다 다섯째이야기입니다 여섯째이야기입니다", last + " " + All(all));
        (all, last) = Knit(null, See(new[] { Say(20, "잘못읽힌말입니다", 11) }.Concat(six).ToArray()), See(Say(100, "셋째이야기입니다", 13), Say(160, "넷째이야기입니다", 14), Say(220, "다섯째이야기입니다", 14), Say(280, "여섯째이야기입니다", 15)));
        T("위쪽에 틀린 줄은 넣지 않는다", All(all) == "셋째이야기입니다 넷째이야기입니다 다섯째이야기입니다 여섯째이야기입니다", last + " " + All(all));
        // 맨 위에 잘못 들어간 말이 있으면 스스로 빼고 다시 쌓는다. 처음 세 번은 지금 화면이 틀렸을 수도 있으니 기다린다
        List<Kakao.Line> Up(int y) => See(Say(y, "둘째이야기입니다", 12), Say(y + 60, "셋째이야기입니다", 13), Say(y + 120, "넷째이야기입니다", 14), Say(y + 180, "다섯째이야기입니다", 14), Say(y + 240, "여섯째이야기입니다", 15));
        foreach (int h in new[] { 60, 150 })
        {
            var bad = See(new[] { Say(100 - h, "잘못들어간말입니다", 11, h) }.Concat(six).ToArray());
            var three = Knit(null, bad, Up(100), Up(110), Up(120)).last; (all, last) = Knit(null, bad, Up(100), Up(110), Up(120), Up(130));
            T("잘못 들어간 맨 위 말을 뺀다 (높이 " + h + ")", three == (-1, 0) && last.Item1 == 2 && All(all) == "둘째이야기입니다 셋째이야기입니다 넷째이야기입니다 다섯째이야기입니다 여섯째이야기입니다", three + " " + last + " " + All(all));
        }
        // 막 나타나 속이 빈 날짜 줄도 자리를 안다
        (all, last) = Knit(null, See(new[] { Out(100, 80, "날짜 2026년 12월 21일 월요일") }, Say(180, "첫이야기입니다여러분", 10)), See(Say(160, "앞날이야기입니다여러분", 59), new[] { Out(220, 80, "날짜 2026년 12월 21일 월요일"), Box(220, 80, "Control"), Sm(244, "2026년 12월 21일 월요일") }, Say(300, "첫이야기입니다여러분", 10)));
        T("속이 빈 날짜 줄", last == (1, 120) && all.Count == 3, last + " " + All(all));
        // 사진만 이어진 자리는 글이 없어 넘긴 거리로 안다
        Kakao.Bit[] Pic(int y, int t = 0) => new[] { Out(y, 200, "사진" + (t > 0 ? ", 오전 9:" + t : "")), Box(y + 12, 176, "ChatLogContentPhoto") }.Concat(t > 0 ? new[] { Sm(y + 170, "오전 9:" + t) } : new Kakao.Bit[0]).ToArray();
        (all, last) = Knit(400, See(Pic(100), Pic(300), Pic(500, 20)), See(Pic(100), Pic(300), Pic(500)));
        T("사진뿐인 자리", last == (2, 400) && all.Count == 5, last + " " + all.Count);
        (all, last) = Knit(400, See(Pic(100), Pic(300), Pic(500, 20)), See(Pic(100), Pic(300), Pic(500, 20)));
        T("사진뿐인데 안 넘어감", last == (0, 0) && all.Count == 3, last + " " + all.Count);
        (all, last) = Knit(400, See(Pic(100, 21), Pic(300, 22), Pic(500, 23)), See(Pic(200, 21), Pic(400, 22), Pic(600, 23)));
        T("사진뿐인데 맨 위에 닿아 덜 넘어감", last == (0, 100) && all.Count == 3, last + " " + all.Count);
        // 첫머리가 같은 긴 글 둘은 저마다 제 전체 글을 가진다
        Kakao.Bit[] Long(int y, int t) => new[] { Txt(y, 160, new string('가', 500) + "..."), Sm(y + 160, "전체보기"), Sm(y + 176, "오전 9:" + t) };
        var again = See(Say(100, "위에있던말입니다", 10), Long(160, 10), Long(360, 11));
        (all, last) = Knit(null, See(Long(100, 10), Long(300, 11)), again);
        again[1].Twin.Full = "첫째"; again[2].Twin.Full = "둘째";
        T("긴 글마다 제 전체 글", all.Count == 3 && all[1].Full == "첫째" && all[2].Full == "둘째" && all.All(x => x.Twin == x), last + " " + all.Count);
        // 겉이 빠지고 속도 이름표와 시각뿐인 말 뒤에 날짜 줄이 오면 날짜 줄이 먹히지 않는다
        var q = See(Say(100, "앞 글", 10), new[] { new Kakao.Bit("BaseText", "카카오톡", "", 120, 172, 60, 20), Sm(240, "오후 11:30"), Box(294, 80, "Control"), Sm(318, "2026년 12월 24일 목요일") }, Say(374, "뒤 글", 20));
        T("빈 말 뒤의 날짜 줄", q.Count == 3 && q[1].Day != null && q[1].End - q[1].Top == 80, string.Join(" ", q.Select(x => x.Top + "~" + x.End)));
        q = See(new[] { Box(100, 80, "Control"), Sm(124, "2026년 12월 23일 수요일"), new Kakao.Bit("BaseText", "카카오톡", "", 120, 192, 60, 20), Txt(224, 70, "지우개"), Sm(270, "오후 11:30") });
        T("날짜 줄 바로 밑의 이름표", q.Count == 2 && q[0].End == 180 && S(q) == "12/23 오후 11:30 나: 지우개", S(q));
        // 가운데에 놓인 안내 줄은 겉이 있든 없든 한 줄로 세고, 읽을 것은 없는 것으로 친다
        foreach (var bare in new[] { false, true })
        {
            Kakao.Bit[] Note(int y, string n) { var l = new[] { Box(y, 78, "Control"), Sm(y + 23, n) }; return bare ? l : l.Prepend(Out(y, 78, n)).ToArray(); }
            q = See(Say(100, "앞 글", 10), Note(160, "박둘님이 나갔습니다."), Say(238, "뒤 글", 20));
            T("안내 줄" + (bare ? " (겉이 빠짐)" : ""), q.Count == 3 && q[1].Skip && Kakao.Solid(q, 90, 290)?.Count == 3 && All(q) == "앞 글 박둘님이 나갔습니다. 뒤 글" && S(q).Split(" / ").Length == 2, S(q));
            q = See(Note(100, Kakao.TopLine), Say(178, "첫 글", 10));
            T("대화 맨 위" + (bare ? " (겉이 빠짐)" : ""), q.Count == 2 && q[0].Text == Kakao.TopLine && q[0].Skip && Kakao.Solid(q, 90, 230)?.Count == 2, All(q));
        }
        // 답장은 좁은 'Control' 상자 둘이 감싼다. 안내 줄로 세지 않고, 겉이 빠져도 한 말로 읽는다
        foreach (var bare in new[] { false, true })
        {
            var l = new[] { new Kakao.Bit("Control", "", "", 400, 172, 329, 176, true), new Kakao.Bit("Control", "", "", 420, 172, 212, 108, true), new Kakao.Bit("BaseText", "박둘", "", 440, 190, 50, 32), new Kakao.Bit("BaseText", "에게 답장", "", 490, 190, 104, 32), Ar(228, "아까 한 말"), new Kakao.Bit("TalkObjectText", "", "네 그렇게 할게요", 420, 293, 212, 55) };
            q = See(Say(100, "앞 글", 10), bare ? l : l.Prepend(Out(160, 200, "답장, 네 그렇게 할게요, 박둘에게 답장, 원본 메시지, 아까 한 말")).ToArray(), Say(360, "뒤 글", 10));
            T("답장" + (bare ? " (겉이 빠짐)" : ""), q.Count == 3 && (q[1].Top, q[1].End) == (160, 360) && Kakao.Solid(q, 90, 420)?.Count == 3 && All(q) == "앞 글 네 그렇게 할게요 뒤 글", string.Join(" ", q.Select(x => x.Top + "~" + x.End)) + " " + All(q));
        }
        // 카톡이 치우던 말의 찌꺼기는 옆의 딴 말에 붙지 않는다
        q = See(new[] { Sm(140, "오전 8:00") }, new[] { Txt(150, 60, "시각이 없는 말") }, new[] { Txt(210, 60, "다음 말"), Sm(250, "오전 9:15") });
        T("앞에 남은 시각", q.Count == 2 && q[0].Text == "시각이 없는 말" && q[0].Time == "" && q[1].Time == "오전 9:15", S(q));
        q = See(new[] { Out(100, 200, "김선생, 진짜 말, 오전 9:12"), Txt(100, 200, "진짜 말"), Sm(270, "오전 9:12") }, new[] { Face(120, "박둘"), Txt(120, 60, "겹친 옛 말"), Sm(160, "오전 8:00") });
        T("겹친 옛 말풍선의 본문", q.Count == 1 && S(q) == "12/24 오전 9:12 김선생: 진짜 말", S(q));
    }

    static void Incoming()
    {
        var a = Task_("시험용 전자기 실험 보고서"); var b = Task_("나비효과 감상문"); var c = Task_("나비효과 발표 자료");
        foreach (var (name, want) in new[] { ("전자기실험_보고서_양식.hwp", a), ("시험용 전자기 실험 결과.pdf", a), ("나비효과.pdf", null), ("보고서.hwp", null), ("1234_수행평가.hwpx", null), ("나비효과_감상문_최종(1).hwp", b), ("나비효과 발표자료.pptx", c), ("가족사진.jpg", null) })
        {
            var best = Alike.Best(name);
            T("이름 맞추기 " + name, best == want, best == null ? "없음" : Act.Name(best) + " " + Alike.Score(name, best).ToString("0.00"));
        }
        Finds.DropAll(Finds.Items);
        var dir = Path.Combine(Store.DataDir, "받은 파일"); Directory.CreateDirectory(dir);
        var p = Path.Combine(dir, "전자기 실험 보고서 양식.txt"); File.WriteAllText(p, "양식");
        T("새 파일을 묻는다", NewFiles.Look(p) && Finds.Items.Count == 1 && Finds.Items[0].EvId == a.Id);
        T("한 번만 묻는다", !NewFiles.Look(p) && Finds.Items.Count == 1);
        Finds.Take(Finds.Items[0]);
        T("누르면 그 과제 폴더로 간다", a.Attachments.Count == 1 && FileBox.Inside(Store.AttPath(a.Attachments[0])) && Finds.Items.Count == 0);
        var old = Path.Combine(dir, "나비효과 감상문 옛날.txt"); File.WriteAllText(old, "옛것"); File.SetCreationTimeUtc(old, DateTime.UtcNow.AddDays(-3));
        T("옮겨 온 옛 파일은 안 묻는다", !NewFiles.Look(old));
        foreach (var e in new[] { a, b, c }) Store.Remove(e);
        FileBox.Tidy();
        var lnk = Path.Combine(Store.DataDir, "시험 서랍.lnk"); SendTo.Write(lnk, Environment.ProcessPath, "--attach");
        T("보내기 바로가기", SendTo.Read(lnk) == (Environment.ProcessPath, "--attach"), SendTo.Read(lnk).ToString());
    }

    static void Apis()
    {
        JsonObject Do(string s) { try { return Api.Do((JsonObject)JsonNode.Parse(s)); } catch (Exception e) { return new JsonObject { ["ok"] = false, ["error"] = e.Message, ["json"] = e.GetType().GetMethod("Json")?.Invoke(e, null) as JsonNode }; } }
        static string J(string s) => System.Text.Json.JsonSerializer.Serialize(s, SayJson.Default.String);
        static bool Good(JsonObject o) => (bool)o["ok"];
        int n0 = Store.Events.Count;
        var f1 = Out("통로 시험 자료.txt", "1"); var f2 = Out("통로 시험 둘째.txt", "2");
        T("상태", Good(Do("""{"cmd":"status"}""")));
        var r = Do("{\"cmd\":\"add\",\"title\":\"시험용 통로 과제\",\"date\":\"다음 주 화요일\",\"subject\":\"시험과목\",\"memo\":\"메모\",\"files\":[" + J(f1) + "]}");
        var id = (string)r["item"]?["id"]; var ev = Store.Get(id);
        T("넣기 — 말로 쓴 날짜, 파일까지", Good(r) && ev != null && ev.Date == D.Iso(KoDate.Resolve("다음 주 화요일", D.Today).Value) && ev.Attachments.Count == 1 && ev.Body == "메모", r.ToJsonString());
        T("또 넣으면 이미 있다고", (string)Do("{\"cmd\":\"add\",\"title\":\"시험용 통로 과제\",\"date\":" + J(ev.Date) + "}")["did"] == "이미 있어요");
        T("한 줄로 넣기", Good(r = Do("""{"cmd":"add","text":"12/30까지 시험용 통로 둘째"}""")) && ((string)r["item"]["date"]).EndsWith("12-30"));
        T("되돌리기", Good(Do("""{"cmd":"undo"}""")) && Store.Events.All(e => e.Title != "시험용 통로 둘째"));
        T("찾기", (int)Do("""{"cmd":"list","query":"통로 과제"}""")["count"] == 1);
        T("제목으로 붙이기", Good(r = Do("{\"cmd\":\"attach\",\"id\":\"시험용 통로 과제\",\"files\":[" + J(f2) + "]}")) && ev.Attachments.Count == 2, r.ToJsonString());
        T("없는 파일은 거절", !Good(Do("""{"cmd":"attach","id":"시험용 통로 과제","files":["C:\\없는\\파일.txt"]}""")) && ev.Attachments.Count == 2);
        r = Do("{\"cmd\":\"detach\",\"id\":" + J(id) + ",\"file\":\"둘째\"}");
        T("떼기", Good(r) && ev.Attachments.Count == 1 && File.Exists((string)r["moved_to"]?[0] ?? "?"), r.ToJsonString());
        T("뗀 것 되돌리기", Good(Do("""{"cmd":"undo"}""")) && ev.Attachments.Count == 2 && ev.Attachments.All(a => FileBox.Inside(Store.AttPath(a))), string.Join(", ", ev.Attachments.Select(a => Store.AttPath(a))));
        var f3 = Out("통로 시험 둘째_최종.txt", "3");
        T("바꿔 붙이기 — 못 찾는 이름이면 그대로 둔다", !Good(Do("{\"cmd\":\"attach\",\"id\":" + J(id) + ",\"remove\":[\"세상에 없는 파일\"],\"files\":[" + J(f3) + "]}")) && ev.Attachments.Count == 2);
        r = Do("{\"cmd\":\"attach\",\"id\":" + J(id) + ",\"remove\":[\"통로 시험 둘째.txt\"],\"files\":[" + J(f3) + "]}");
        T("바꿔 붙이기 — 예전 것은 떨어지고 새것이 붙는다", Good(r) && ev.Attachments.Count == 2 && ev.Attachments.Any(a => a.Name == "통로 시험 둘째_최종.txt") && ev.Attachments.All(a => a.Name != "통로 시험 둘째.txt"), r.ToJsonString());
        T("바꿔 붙이기 되돌리기", Good(Do("""{"cmd":"undo"}""")) && ev.Attachments.Count == 2 && ev.Attachments.Any(a => a.Name.StartsWith("통로 시험 둘째") && !a.Name.Contains("최종")) && ev.Attachments.All(a => !a.Name.Contains("최종")), string.Join(", ", ev.Attachments.Select(a => a.Name)));
        Do("{\"cmd\":\"detach\",\"id\":" + J(id) + ",\"file\":\"둘째\"}");
        T("고치기와 끝냄", Good(Do("{\"cmd\":\"update\",\"id\":" + J(id) + ",\"append\":\"덧붙임\",\"done\":true}")) && ev.Body == "메모\n덧붙임" && ev.Done);
        T("없는 과제", !Good(Do("""{"cmd":"show","id":"세상에 없는 과제"}""")));
        T("모르는 날짜", !Good(Do("""{"cmd":"add","title":"x","date":"언젠가"}""")) && Store.Events.Count == n0 + 1);
        T("지우기", Good(Do("{\"cmd\":\"delete\",\"id\":" + J(id) + "}")) && Store.Get(id) == null && Store.Events.Count == n0);
        T("지운 것 되돌리기", Good(Do("""{"cmd":"undo"}""")) && Store.Get(id)?.Attachments.Count == 1);
        Do("{\"cmd\":\"delete\",\"id\":" + J(id) + "}");
        // 과목 합치기
        var s1 = Task_("합칠 과제", "합칠과목"); s1.SourceCourse = null; var s2 = Store.Create(new Ev { Title = "수업에서 온 과제", Date = s1.Date, Folder = "클래스룸/시험수업(2026)", Kind = "deadline", Source = "classroom", SourceCourse = "시험수업(2026)" });
        FileBox.Attach(s1, new[] { Out("합칠 파일.txt", "x") }); FileBox.Tidy();
        T("과목 이름 바꾸기", Good(Do("""{"cmd":"subject","from":"합칠과목","to":"새로운과목"}""")) && s1.Folder == "새로운과목" && File.Exists(Path.Combine(FileBox.Root, "새로운과목", "합칠 과제", "합칠 파일.txt")) && !Directory.Exists(Path.Combine(FileBox.Root, "합칠과목")), s1.FilesDir);
        T("과목 합치기", Good(Do("""{"cmd":"subject","from":"클래스룸/시험수업(2026)","to":"새로운과목"}""")) && s2.Folder == "새로운과목" && !Store.AllFolders().Contains("클래스룸/시험수업(2026)") && (string)Store.Settings["courseFolders"]?["시험수업(2026)"] == "새로운과목", s2.Folder);
        T("과목 합치기 되돌리기", Good(Do("""{"cmd":"undo"}""")) && Store.Get(s2.Id).Folder == "클래스룸/시험수업(2026)" && s1.Folder == "새로운과목" && Store.Settings["courseFolders"]?["시험수업(2026)"] == null);
        T("없는 과목", !Good(Do("""{"cmd":"subject","from":"없는과목이름","to":"새로운과목"}""")));
        var lone = Path.Combine(FileBox.Root, "시험과목", "주인 없는 빈 폴더"); Directory.CreateDirectory(lone); var kept = Path.Combine(FileBox.Root, "시험과목", "파일 든 폴더"); Directory.CreateDirectory(kept); File.WriteAllText(Path.Combine(kept, "a.txt"), "x");
        T("빈 폴더 보기만 하면 그대로", Good(Do("""{"cmd":"tidy"}""")) && Directory.Exists(lone));
        T("빈 폴더 치우기", Good(Do("""{"cmd":"tidy","write":true}""")) && !Directory.Exists(lone) && File.Exists(Path.Combine(kept, "a.txt")) && Directory.Exists(FileBox.DirOf(s1)));
        foreach (var e in new[] { s1.Id, s2.Id }) if (Store.Get(e) is { } x) Store.Remove(x);
        FileBox.Tidy();

        T("모르는 명령", !Good(Do("""{"cmd":"무엇"}""")));

        // 진짜 파이프로 한 번
        Api.Id = "selftest" + Environment.ProcessId; Api.Start();
        T("파이프", Api.Send(new JsonObject { ["cmd"] = "status" }));
    }

    // 실제 Ollama 로: 서랍.exe --data <사본> --chattest "말1" "말2" …   (@파일 이면 그 파일의 글, 그림 파일이면 그림)
    public static void Chat(string[] lines)
    {
        if (!Store.Testing) return;
        var t = new ChatTools(); var history = new List<JsonObject>();
        foreach (var raw in lines)
        {
            var q = raw.StartsWith('@') && !Disk.IsImage(raw) ? File.ReadAllText(raw[1..]) : raw;
            var sw = System.Diagnostics.Stopwatch.StartNew(); string how; List<Say> res;
            t.LastUser = q;
            try
            {
                if (raw.StartsWith('@') || Extract.LooksLong(q))
                {
                    how = "읽기"; var img = raw.StartsWith('@') && Disk.IsImage(raw);
                    var l = Task.Run(() => img ? Extract.FromImage(File.ReadAllBytes(raw[1..]), D.Today, "채팅", null, default) : Extract.FromText(q, D.Today, "채팅", null, default)).GetAwaiter().GetResult();
                    res = l.Select(f => new Say((f.Date ?? "날짜 없음") + "  " + f.Title + (f.IsEvent ? "  일정" : "") + (f.Folder.Length > 0 ? "  · " + f.Folder : ""))).ToList();
                    if (Extract.LastError != null) res.Add(new Say(Extract.LastError, "warn"));
                }
                else if (t.Fast(q) is { } fast) { how = "바로"; res = fast; }
                else
                {
                    how = "모델";
                    history.Add(new JsonObject { ["role"] = "user", ["content"] = q });
                    var sys = t.SystemPrompt(); var msgs = history.Select(m => (JsonObject)m.DeepClone()).ToList();
                    var plan = Task.Run(() => Ai.Plan(msgs, sys, default)).GetAwaiter().GetResult();
                    W("     계획 " + plan.ToJsonString(new System.Text.Json.JsonSerializerOptions { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping }));
                    res = t.Execute(plan).GetAwaiter().GetResult();
                }
            }
            catch (Exception e) { how = "실패"; res = new() { new Say(e.Message, "warn") }; }
            if (how != "모델") history.Add(new JsonObject { ["role"] = "user", ["content"] = q.Truncate(500) });
            history.Add(new JsonObject { ["role"] = "assistant", ["content"] = string.Join("\n", res.Select(s => s.Text)) });
            W("> " + q.Truncate(200).Replace("\n", " ⏎ ") + "   (" + how + ", " + sw.Elapsed.TotalSeconds.ToString("0.0") + "초)");
            foreach (var s in res) W("   " + (s.Kind == "did" ? "✓ " : s.Kind == "warn" ? "! " : "") + s.Text);
        }
        File.WriteAllText(Path.Combine(Store.DataDir, "chattest.txt"), sb.ToString());
    }
}
