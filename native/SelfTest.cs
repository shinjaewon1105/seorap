// 자체 시험 — 화면 없이 규칙들을 확인하고 data\selftest.txt 에 적는다. 반드시 자료 사본에 대고 돌린다.
//   서랍.exe --data <사본> --selftest
//   서랍.exe --data <사본> --chattest "말1" "말2" …   (실제 Ollama 로 채팅까지)
// --data 로 켜면 Store.Testing 이라 사본 밖의 원본은 옮기지 않고 복사만 한다.
using System.Text;

namespace Seorap;

static partial class SelfTest
{
    static readonly StringBuilder sb = new();
    static int ok, bad;
    static void W(string s) => sb.AppendLine(s);
    static void T(string name, bool pass, string more = null)
    {
        if (pass) ok++; else bad++;
        sb.AppendLine((pass ? "  o " : "  X ") + name + (pass || more == null ? "" : "   → " + more));
    }
    static string[] only = Array.Empty<string>();      // 묶음 이름을 적으면 그것만 (나눠서 한꺼번에 돌리려고)
    static void Part(string name, Action a)
    {
        if (only.Length > 0 && !only.Contains(name)) return;
        W("[" + name + "]");
        try { a(); } catch (Exception e) { bad++; W("  X 예외: " + e); }
        finally { D.Fake = null; }
    }

    public static void Run(string[] parts)
    {
        if (!Store.Testing) return;
        only = parts; if (only.Length > 0) FileBox.Tidy();
        Part("지금 자료", Existing);
        Part("폴더 연동", Folders);
        Part("날짜 읽기", Dates);
        Part("한 줄 입력", Commands);
        More();
        W("");
        W("통과 " + ok + " · 실패 " + bad);
        Store.Touch(); Store.SaveNow(); Store.SaveSettingsNow();
        File.WriteAllText(Path.Combine(Store.DataDir, "selftest.txt"), sb.ToString());
    }
    static partial void More();

    // 실제 자료의 사본으로 — 정리해도 첨부가 없어지지 않고, 두 번 하면 아무것도 안 바뀐다
    static void Existing()
    {
        int n = Store.AllAttachments().Count(), miss = Store.AllAttachments().Count(x => !File.Exists(Store.AttPath(x.att) ?? "?"));
        FileBox.Tidy();
        var atts = Store.AllAttachments().ToList();
        W("  첨부 " + n + " → " + atts.Count + " · 처음부터 없던 것 " + miss + " · 폴더 가진 항목 " + Store.Events.Count(e => e.FilesDir != null));
        T("붙은 파일이 전부 서랍 파일 안에 있다", atts.All(x => x.att.Missing || FileBox.Inside(Store.AttPath(x.att))));
        var a = Encoding.UTF8.GetString(Store.Snapshot());
        FileBox.Tidy();
        T("두 번째 정리는 아무것도 바꾸지 않는다", a == Encoding.UTF8.GetString(Store.Snapshot()));
    }

    // ── 탐색기에서 할 만한 일을 그대로 해 본다 ──
    static Ev Task_(string title, string subject = "시험과목", int days = 5) => Store.Create(new Ev { Title = title, Date = D.Iso(D.Today.AddDays(days)), Folder = subject, Kind = "deadline" });
    static string Out(string name, string text = null)
    {
        var dir = Path.Combine(Store.DataDir, "바깥"); Directory.CreateDirectory(dir);
        var p = Path.Combine(dir, name);
        Directory.CreateDirectory(Path.GetDirectoryName(p));
        File.WriteAllText(p, text ?? name + Guid.NewGuid());
        return p;
    }
    static string Dir(Ev e) => FileBox.DirOf(e);
    static bool Has(Ev e, string path) => e.Attachments.Any(a => string.Equals(a.Abs, path, StringComparison.OrdinalIgnoreCase));
    static string Show(Ev e) => (e.FilesDir ?? "(폴더 없음)") + " [" + string.Join(", ", e.Attachments.Select(a => a.Name + (a.Missing ? "?" : ""))) + "]";

    static void Folders()
    {
        double grace = FileBox.Grace;
        FileBox.Grace = 0;
        try
        {
            var a = Task_("가 보고서"); var b = Task_("나 발표");
            FileBox.Tidy();
            T("안 끝낸 과제마다 폴더가 생긴다", Directory.Exists(Dir(a)) && a.FilesDir == "시험과목\\가 보고서", Show(a));

            var src = Out("초안.txt");
            var att = FileBox.Attach(a, new[] { src }).FirstOrDefault();
            T("붙이면 원본이 과제 폴더로 옮겨진다", att != null && !File.Exists(src) && Has(a, Path.Combine(Dir(a), "초안.txt")), Show(a));

            var put = Path.Combine(Dir(a), "탐색기로 넣음.txt"); File.WriteAllText(put, "x1");
            FileBox.Tidy();
            T("탐색기에서 넣은 파일이 붙는다", Has(a, put), Show(a));
            var bySub = Path.Combine(Dir(a), "사진", "1.txt"); Directory.CreateDirectory(Path.GetDirectoryName(bySub)); File.WriteAllText(bySub, "x2");
            FileBox.Tidy();
            T("하위 폴더의 파일도 붙고 폴더 이름이 보인다", Has(a, bySub) && FileBox.SubOf(a, a.Attachments.First(x => x.Abs == bySub)) == "사진", Show(a));

            var id = a.Attachments.First(x => x.Abs == put).Id;
            var ren = Path.Combine(Dir(a), "이름 바꿈.txt"); File.Move(put, ren);
            FileBox.Tidy();
            T("파일 이름을 바꾸면 따라간다 (같은 기록)", a.Attachments.Any(x => x.Id == id && x.Abs == ren && x.Name == "이름 바꿈.txt"), Show(a));

            var toB = Path.Combine(Dir(b), "이름 바꿈.txt"); File.Move(ren, toB);
            FileBox.Tidy();
            T("다른 과제 폴더로 옮기면 그 과제로 간다", b.Attachments.Any(x => x.Id == id) && !a.Attachments.Any(x => x.Id == id), Show(a) + " / " + Show(b));

            var outside = Path.Combine(Store.DataDir, "바깥", "뺀 것.txt"); File.Move(toB, outside);
            FileBox.Tidy(); FileBox.Tidy();
            T("폴더 밖으로 빼면 떨어지고, 도로 가져오지 않는다", b.Attachments.Count == 0 && File.Exists(outside) && !Directory.EnumerateFiles(Dir(b)).Any(), Show(b));
            File.Move(outside, toB);
            FileBox.Tidy();
            T("도로 넣으면 같은 기록이 살아난다", b.Attachments.Any(x => x.Id == id), Show(b));
            File.Delete(toB); FileBox.Tidy(); FileBox.Tidy();
            T("지우면 떨어진다", b.Attachments.Count == 0, Show(b));

            // 한글처럼 저장할 때 지웠다가 다시 만드는 프로그램
            FileBox.Grace = 30;
            var doc = Path.Combine(Dir(a), "초안.txt"); var did = a.Attachments.First(x => x.Abs == doc).Id;
            File.Delete(doc); FileBox.Tidy();
            T("잠깐 사라진 파일은 바로 떼지 않는다", a.Attachments.Any(x => x.Id == did) && FileBox.Shown(a).All(x => x.Id != did), Show(a));
            File.WriteAllText(doc, "새로 저장한 내용"); FileBox.Tidy(); Disk.Verify();
            T("다시 저장된 파일은 같은 기록 그대로", a.Attachments.Any(x => x.Id == did && x.Abs == doc && x.Size == new FileInfo(doc).Length), Show(a));
            FileBox.Grace = 0;

            foreach (var j in new[] { "~$초안.hwp", "받는중.crdownload", "초안_backup.txt", "초안.bak" }) File.WriteAllText(Path.Combine(Dir(a), j), "j");
            int before = a.Attachments.Count; FileBox.Tidy();
            T("임시 파일과 자동 백업은 붙지 않는다", a.Attachments.Count == before, Show(a));

            // 폴더 자체
            var old = Dir(a); var neu = Path.Combine(FileBox.Root, "시험과목", "내가 지은 이름"); Directory.Move(old, neu);
            FileBox.Tidy();
            T("폴더 이름을 바꿔도 연결이 이어진다", a.FilesDir == "시험과목\\내가 지은 이름" && a.Attachments.All(x => File.Exists(x.Abs)) && !Directory.Exists(old), Show(a));
            Store.SetDone(a, a.Date, true); Store.SetDone(a, a.Date, false); FileBox.Tidy();
            T("바꾼 이름을 도로 돌려놓지 않는다", Directory.Exists(neu) && !Directory.Exists(old), Show(a));
            var other = Path.Combine(FileBox.Root, "다른과목", "내가 지은 이름"); Directory.CreateDirectory(Path.GetDirectoryName(other)); Directory.Move(neu, other);
            FileBox.Tidy();
            T("다른 과목 폴더로 옮기면 과목이 바뀐다", a.Folder == "다른과목" && a.FilesDir == "다른과목\\내가 지은 이름" && a.Attachments.All(x => File.Exists(x.Abs)), a.Folder + " " + Show(a));
            a.Folder = "시험과목"; Store.Updated(a); FileBox.Tidy();
            T("앱에서 과목을 바꾸면 폴더가 옮겨지고 지은 이름은 지킨다", a.FilesDir == "시험과목\\내가 지은 이름" && a.Attachments.All(x => File.Exists(x.Abs)) && !Directory.Exists(Path.Combine(FileBox.Root, "다른과목")), Show(a));
            FileBox.Editing = a; a.Title = "가"; Store.Updated(a); FileBox.Tidy();
            T("제목을 고치는 동안에는 폴더를 안 건드린다", a.FilesDir == "시험과목\\내가 지은 이름", Show(a));
            FileBox.Editing = null; a.Title = "가 최종 보고서"; Store.Updated(a); FileBox.Tidy();
            T("제목을 바꾸면 폴더 이름도 바뀐다", a.FilesDir == "시험과목\\가 최종 보고서" && a.Attachments.All(x => File.Exists(x.Abs)), Show(a));

            // 앱이 꺼져 있을 때 바꾼 것
            Store.Touch(); Store.SaveNow();
            var off = Path.Combine(FileBox.Root, "시험과목", "꺼진 사이 바꿈"); Directory.Move(Dir(a), off);
            var data = Store.DataDir; var aid = a.Id; var bid = b.Id;
            Store.Load(data); a = Store.Get(aid); b = Store.Get(bid);
            FileBox.Tidy();
            T("앱이 꺼진 사이 바꾼 폴더 이름도 따라간다", a.FilesDir == "시험과목\\꺼진 사이 바꿈" && a.Attachments.Count(x => File.Exists(x.Abs)) == a.Attachments.Count && !Directory.Exists(Path.Combine(FileBox.Root, "시험과목", "가 최종 보고서")), Show(a));

            Directory.Delete(Dir(b), true); FileBox.Tidy(); FileBox.Tidy();
            T("폴더를 지우면 다시 만들지 않는다", b.FilesDir == null && b.NoDir == true && !Directory.Exists(Path.Combine(FileBox.Root, "시험과목", "나 발표")), Show(b));
            FileBox.Attach(b, new[] { Out("다시.txt") });
            T("파일을 붙이면 폴더가 다시 생긴다", b.Attachments.Count == 1 && File.Exists(b.Attachments[0].Abs) && b.NoDir == null, Show(b));

            // 같은 제목
            var c1 = Task_("같은 제목", days: 3); var c2 = Task_("같은 제목", days: 9); FileBox.Tidy();
            T("같은 제목 둘은 두 번째에만 날짜가 붙는다", c1.FilesDir == "시험과목\\같은 제목" && c2.FilesDir.StartsWith("시험과목\\같은 제목 ("), Show(c1) + " / " + Show(c2));
            var keep2 = c2.FilesDir; var d1 = Dir(c1); Store.Remove(c1); FileBox.Tidy();
            T("과제를 지우면 빈 폴더도 없어지고, 남은 것의 이름은 그대로", !Directory.Exists(d1) && c2.FilesDir == keep2, Show(c2));

            // 폴더째 붙이기와 떼기
            Out("묶음\\하나.txt"); Out("묶음\\안쪽\\둘.txt");
            var pack = Path.Combine(Store.DataDir, "바깥", "묶음");
            var added = FileBox.Attach(c2, new[] { pack });
            T("폴더를 붙이면 모양 그대로 들어온다", added.Count == 2 && File.Exists(Path.Combine(Dir(c2), "묶음", "안쪽", "둘.txt")) && !Directory.Exists(pack), Show(c2));
            Store.Testing = true;
            var k = new Keep().Attached(added, c2); k.Back();
            T("되돌리면 원래 자리로 돌아간다", File.Exists(Path.Combine(pack, "안쪽", "둘.txt")) && c2.Attachments.Count == 0, Show(c2));

            // 사본 붙이기
            var orig = Out("원본 둠.txt"); var cp = FileBox.Attach(c2, new[] { orig }, copy: true);
            T("사본으로 붙이면 원본은 제자리", File.Exists(orig) && cp.Count == 1 && File.Exists(cp[0].Abs) && cp[0].Abs != orig, Show(c2));
            var back = FileBox.Detach(cp[0]); FileBox.Tidy(); FileBox.Tidy();
            T("사본을 떼면 사본만 없어진다", back == orig && File.Exists(orig) && c2.Attachments.Count == 0, back);

            // 지운 과제 되돌리기
            FileBox.Attach(c2, new[] { orig });
            var keep = Keep.Of(c2); var cid = c2.Id; var cdir = Dir(c2); Store.Remove(c2); FileBox.Tidy();
            T("파일이 든 폴더는 과제를 지워도 남는다", File.Exists(Path.Combine(cdir, "원본 둠.txt")));
            var bystander = Task_("그사이에 만든 것");
            keep.Back(); c2 = Store.Get(cid);
            T("지운 과제를 되돌리면 파일까지 돌아오고 그사이 만든 것은 그대로", c2 != null && c2.Attachments.Count == 1 && File.Exists(c2.Attachments[0].Abs) && Store.Events.Contains(bystander), c2 == null ? "없음" : Show(c2));

            // 지운 과제가 남긴 폴더를 같은 이름 과제가 물려받는다
            Store.Remove(c2); var c3 = Task_("같은 제목", days: 9); c3.Title = Path.GetFileName(cdir); Store.Updated(c3); FileBox.Tidy();
            T("주인 없는 같은 이름 폴더는 새 과제가 물려받는다", c3.Attachments.Any(x => x.Name == "원본 둠.txt"), Show(c3));

            // 같은 파일을 두 번 가리키는 기록
            var twin = Disk.Link(c3.Attachments[0].Abs); c3.Attachments.Add(twin); FileBox.Tidy();
            T("같은 파일을 가리키는 기록은 하나만 남는다", c3.Attachments.Count == 1, Show(c3));

            // 똑같은 내용의 파일 둘
            var t1 = Out("쌍둥이1.txt", "같은 내용"); var t2 = Out("쌍둥이2.txt", "같은 내용");
            FileBox.Attach(b, new[] { t1, t2 }); File.Delete(Path.Combine(Dir(b), "쌍둥이1.txt")); FileBox.Tidy(); FileBox.Tidy();
            T("내용이 같은 파일 하나를 지워도 다른 기록과 섞이지 않는다", b.Attachments.Count(x => x.Name.StartsWith("쌍둥이")) == 1 && Has(b, Path.Combine(Dir(b), "쌍둥이2.txt")), Show(b));

            // 한꺼번에 사라짐
            var many = Task_("많은 파일");
            for (int i = 0; i < 260; i++) Out("많음\\" + i + ".txt");
            FileBox.Attach(many, new[] { Path.Combine(Store.DataDir, "바깥", "많음") });
            int inroot = Store.AllAttachments().Count(x => FileBox.Inside(Store.AttPath(x.att)));
            var hide = Path.Combine(Store.DataDir, "잠깐 치움"); Directory.Move(Path.Combine(Dir(many), "많음"), hide); FileBox.Tidy(); FileBox.Tidy();
            bool safe = 260 > inroot * 0.6;
            T("한꺼번에 많이 사라지면 떼지 않고 표시만 한다" + (safe ? "" : " (자료가 많아 이 사본에서는 건너뜀)"), !safe || (many.Attachments.Count == 260 && many.Attachments.All(x => x.Missing)), many.Attachments.Count + "개");
            Directory.Move(hide, Path.Combine(Dir(many), "많음")); FileBox.Tidy();
            T("돌아오면 표시가 풀린다", many.Attachments.Count == 260 && many.Attachments.All(x => !x.Missing), many.Attachments.Count + "개");
            Store.Remove(many); Directory.Delete(Path.Combine(FileBox.Root, "시험과목", "많은 파일"), true);

            // 끝낸 과제
            var fin = Task_("끝낸 것"); FileBox.Tidy(); Store.SetDone(fin, fin.Date, true); FileBox.Tidy();
            T("끝낸 과제의 빈 폴더는 치운다", fin.FilesDir == null && !Directory.Exists(Path.Combine(FileBox.Root, "시험과목", "끝낸 것")), Show(fin));

            // 과목 합치기
            var m1 = Task_("합칠 것", "옛과목/하위"); FileBox.Attach(m1, new[] { Out("합침.txt") });
            Store.RenameFolder("옛과목", "새과목"); FileBox.Tidy();
            T("과목 이름을 바꾸면 폴더가 통째로 따라간다", m1.Folder == "새과목/하위" && m1.FilesDir == "새과목\\하위\\합칠 것" && File.Exists(m1.Attachments[0].Abs) && !Directory.Exists(Path.Combine(FileBox.Root, "옛과목")), Show(m1));

            var s1 = Encoding.UTF8.GetString(Store.Snapshot()); FileBox.Tidy();
            T("다 하고 나서 한 번 더 해도 그대로", s1 == Encoding.UTF8.GetString(Store.Snapshot()));
        }
        finally { FileBox.Grace = grace; FileBox.Editing = null; }
    }

    // 2026-12-24 는 목요일
    static void Dates()
    {
        D.Fake = new DateOnly(2026, 12, 24);
        void Q(string text, params string[] want)
        {
            var got = KoDate.FindAll(text, D.Today).Select(x => D.Iso(x.date)).ToArray();
            T(text.Replace("\n", " / ") + " = " + (want.Length == 0 ? "없음" : string.Join(", ", want)), got.SequenceEqual(want), string.Join(", ", got));
        }
        Q("12월 29일 (화) 23:59까지 제출", "2026-12-29");
        Q("12 월 29 일 ( 화 ) 23:59 까지", "2026-12-29");
        Q("2026. 12. 28.(월)까지", "2026-12-28");
        Q("2027년 1월 4일 월요일", "2027-01-04");
        Q("1/4(월)까지 내세요", "2027-01-04");
        Q("12.26.(토) 까지", "2026-12-26");
        Q("다음 주 화요일까지 보고서", "2026-12-29");
        Q("담주 월 발표", "2026-12-28");
        Q("이번주 토요일", "2026-12-26");
        Q("금요일까지 화학 보고서", "2026-12-25");
        Q("내일까지 수학 숙제", "2026-12-25");
        Q("모레 영어 단어", "2026-12-26");
        Q("26일까지 제출", "2026-12-26");
        Q("3일까지 제출", "2027-01-03");
        Q("26일(토)에 만나요", "2026-12-26");
        Q("3일 뒤 발표", "2026-12-27");
        Q("이번 달 말까지", "2026-12-31");
        Q("다음 달 5일 시험", "2027-01-05");
        Q("12월 말까지", "2026-12-31");
        Q("12/20(일)까지였습니다", "2026-12-20");
        Q("보고서 3개 제출하고 2페이지 읽기");
        Q("1학년 3반 10번 문제");
        Q("버전 26.11 설치");
        Q("일정 알려 주세요. 수업 시간에 봐요");
        Q("12/28 초안, 1/3 최종본", "2026-12-28", "2027-01-03");
        T("등교일(28일 월요일) → 28일", KoDate.FindAll("28일 월요일 등교", D.Today).FirstOrDefault().date == new DateOnly(2026, 12, 28));
        T("공지 날짜: 까지 앞의 날짜", Classroom.DateFromText("12/28(월) 발표, 1/3까지 최종본 제출", "2026-12-24T00:00:00Z") == "2027-01-03", Classroom.DateFromText("12/28(월) 발표, 1/3까지 최종본 제출", "2026-12-24T00:00:00Z"));
    }

    static void Commands()
    {
        D.Fake = new DateOnly(2026, 12, 24);
        void Q(string text, string date, string title, string folder = "", bool ev = false, string body = "")
        {
            var c = Command.Parse(text);
            T(text + " → " + date[5..] + " " + title, c.Date == date && c.Title == title && c.Folder == folder && c.IsEvent == ev && c.Body == body,
                c.Date + " / " + c.Title + " / " + c.Folder + " / " + c.IsEvent + " / " + c.Body);
        }
        Q("11/30 적분 수행평가 #수학/적분", "2027-11-30", "적분 수행평가", "수학/적분");
        Q("내일 국어 발표 !", "2026-12-25", "국어 발표", ev: true);
        Q("+3 영단어 > 하루 30개씩", "2026-12-27", "영단어", body: "하루 30개씩");
        Q("다음주 수 실험", "2026-12-30", "실험");
        Q("금 과학 보고서", "2026-12-25", "과학 보고서");
        Q("물리 보고서 금요일", "2026-12-25", "물리 보고서");
        Q("물리 보고서 금요일까지", "2026-12-25", "물리 보고서");
        Q("금요일까지 화학 보고서", "2026-12-25", "화학 보고서");
        Q("1-6 물리 프린트", "2026-12-24", "1-6 물리 프린트");
        Q("화학 형성평가 28일(월)", "2026-12-28", "화학 형성평가");
        Q("토요일 3시 치과", "2026-12-26", "치과 3시");
        Q("내일까지 수학 숙제 있어", "2026-12-25", "수학 숙제");
        Q("다음주 화요일에 영어 단어시험 추가해줘", "2026-12-29", "영어 단어시험");
        Q("12월 29일 23:59까지 정보 과제 제출", "2026-12-29", "정보 과제 제출");
        Q("월 회의 자료", "2026-12-28", "회의 자료");
        // 자료 폴더에 적어 둔 나만의 낱말
        var own = Path.Combine(Store.DataDir, "과목낱말.json"); Store.AddFolder("시험과목"); Store.AddFolder("시험숨김");
        File.WriteAllText(own, """{ "시험과목": ["쿼크동아리"], "빼기": ["시험숨김"] }"""); Subjects.Reread();
        T("과목낱말.json 의 낱말로 과목을 안다", Subjects.Guess("쿼크동아리 신청서") == "시험과목" && Subjects.Called("쿼크동아리").SequenceEqual(new[] { "시험과목" }), Subjects.Guess("쿼크동아리 신청서"));
        T("빼기에 적은 폴더는 과목이 아니다", Subjects.Hidden("시험숨김") && Subjects.Called("시험숨김").Count == 0 && !Subjects.Hidden("시험과목"));
        File.WriteAllText(own, "{ 틀린 글"); Subjects.Reread();
        T("과목낱말.json 이 잘못돼도 나머지는 된다", !Subjects.Hidden("시험숨김") && Subjects.Guess("쿼크동아리 신청서") == "");
        File.Delete(own); Subjects.Reread();

        var r = Command.Parse("금 과학 보고서 ~매주 ~1/30");
        T("반복과 끝나는 날", r.Freq == "weekly" && r.Until == "2027-01-30" && r.Title == "과학 보고서", r.Freq + " " + r.Until + " " + r.Title);
        var at = Command.Parse("12/29 @적분");
        T("@ 로 클래스룸 과제 고르기", at.AssignQuery == "적분" && at.Date == "2026-12-29", at.AssignQuery + " " + at.Date);

        void Fast(string text, string want)
        {
            var c = Quick.Read(text);
            var got = c == null ? "AI" : (c.IsEvent ? "일정 " : "과제 ") + c.Date[5..] + " " + c.Title;
            T("바로 넣기: " + text + " → " + want, got == want, got);
        }
        Fast("물리 보고서 금요일", "과제 12-25 물리 보고서");
        Fast("토요일 3시 치과", "일정 12-26 치과 3시");
        Fast("다음주 화요일까지 영어 에세이", "과제 12-29 영어 에세이");
        Fast("그거 모레로 바꿔", "AI");
        Fast("이번 주 뭐 남았어?", "AI");
        Fast("물리 보고서 금요일로 미뤄줘", "AI");
        Fast("금요일 화학 보고서 다 했어", "AI");
        Fast("금요일 물리 보고서, 토요일 치과", "AI");
        Fast("물리 보고서", "AI");
        Fast("설문은 다음 주 수요일에 할래", "AI");
        Fast("물리 보고서 금요일에 낼게요", "AI");
        Fast("금요일에 물리 보고서 내야 되는데", "AI");
        Fast("금요일까지 화학 실험 결과 보고서 내기", "과제 12-25 화학 실험 결과 보고서 내기");
        T("브리핑 말 알아듣기", Quick.IsBriefing("브리핑해줘") && Quick.IsBriefing("오늘 브리핑") && !Quick.IsBriefing("브리핑 자료 금요일까지"));
        foreach (var u in new[] { "되돌려줘", "방금 거 취소", "방금 넣은 거 취소해", "방금 한 거 되돌려줘", "취소해 줘", "아까 지운 거 되돌려" }) T("되돌리기로 알아듣기: " + u, Quick.IsUndo(u));
        T("되돌리기가 아닌 말", !Quick.IsUndo("치과 취소해줘") && !Quick.IsUndo("물리 보고서 취소"));

        void Say_(string text, string want)
        {
            var got = Quick.Finished(text) is { } f ? "끝 " + f : Quick.Shift(text) is { } sh ? "밀기 " + sh.days + " " + sh.name : Quick.Moved(text) is { } mv ? "옮김 " + mv.date[5..] + " " + mv.name
                : Quick.Erased(text) is { } er ? "지움 " + er : Quick.Opened(text) is { } op ? "열기 " + op : "AI";
            T("알아듣기: " + text + " → " + want, got.Trim() == want, got);
        }
        Say_("폐품 수집은 다 끝냈어", "끝 폐품 수집은");
        Say_("독서인증제 하루만 미뤄줘", "밀기 1 독서인증제");
        Say_("물리 보고서를 이틀 미뤄 줘", "밀기 2 물리 보고서를");
        Say_("치과 일주일 연기해줘", "밀기 7 치과");
        Say_("영어 에세이 3일 당겨줘", "밀기 -3 영어 에세이");
        Say_("하루 미뤄줘", "밀기 1");
        Say_("소감문 1월 3일로 바꿔줘", "옮김 01-03 소감문");
        Say_("물리 보고서 날짜를 다음 주 화요일로 옮겨줘", "옮김 12-29 물리 보고서");
        Say_("치과 지워줘", "지움 치과");
        Say_("방금 거 지워줘", "지움 방금 거");
        Say_("물리 보고서 폴더 열어줘", "열기 물리 보고서");
        Say_("물리 보고서 아직 안 했어", "AI");
        Say_("물리 보고서 하루 미뤄도 돼?", "AI");
        Say_("금요일 거 월요일로 옮기고 치과도 넣어줘", "AI");
    }
}
