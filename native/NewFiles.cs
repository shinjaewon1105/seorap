// 새로 받은 파일 — 다운로드와 카톡 받은 파일 폴더에 과제와 이름이 맞는 파일이 생기면 붙일지 한 번 묻는다.
// 이름이 확실히 맞을 때만 묻고, 물은 것은 '찾은 것' 목록에도 남는다.
using System.Text.RegularExpressions;

namespace Seorap;

// 파일 이름과 과제 제목이 얼마나 맞나 — 0 에서 1
public static class Alike
{
    static readonly string[] Plain = { "제출", "보고서", "과제", "작성", "발표", "안내", "활동", "활동지", "수행평가", "수행", "평가", "관련", "양식", "최종", "파일", "선생님", "자료", "계획서", "소감문", "감상문", "시험", "준비", "마감", "학년", "학기", "1학기", "2학기", "1학년", "이번", "업로드", "내기", "하기", "문제", "정리" };
    static string Flat(string s) => Regex.Replace(s ?? "", @"[\s\p{P}\p{S}]+", "").ToLowerInvariant();
    static List<string> Tokens(string s) => Regex.Split(Regex.Replace(s ?? "", @"\d{1,2}\s*[./월-]\s*\d{1,2}\s*일?|\d{4}학년도", " "), @"[^\p{L}\p{N}]+").Select(w => w.ToLowerInvariant()).Where(w => w.Length >= 2 && !Regex.IsMatch(w, @"^\d+$")).Distinct().ToList();
    static bool IsPlain(string w) => Plain.Contains(w);

    public static double Score(string file, Ev ev)
    {
        var name = Flat(Path.GetFileNameWithoutExtension(file ?? ""));
        var title = Flat(ev.Title);
        if (name.Length < 2 || title.Length < 2) return 0;
        if (title.Length >= 4 && name.Contains(title)) return 1;
        double all = 0, got = 0; int real = 0, longest = 0;
        foreach (var w in Tokens(ev.Title))
        {
            double v = (IsPlain(w) ? .35 : 1) * Math.Min(6, w.Length);
            all += v;
            var hit = name.Contains(w) ? w : Stem(w) is { Length: >= 2 } s && name.Contains(s) ? s : null;
            if (hit == null) continue;
            got += v;
            if (!IsPlain(w)) { real++; longest = Math.Max(longest, hit.Length); }
        }
        if (all == 0 || real == 0) return 0;
        // 과목 이름이 파일 이름에도 있으면 조금 더 믿는다
        var leaf = Regex.Replace(Flat(Store.LeafOf(ev.Folder)), @"(ⅰ|ⅱ|ii|i|\d)+$", "");
        double score = got / all + (leaf.Length >= 2 && name.Contains(leaf) && !Flat(ev.Title).Contains(leaf) ? .1 : 0);
        return got >= all || real >= 2 || longest >= 4 ? Math.Min(1, score) : Math.Min(.45, score);
    }
    // 조사와 말끝을 뗀 앞부분 (실험을 → 실험)
    static string Stem(string w) => Regex.Replace(w, @"(으로|에서|까지|하기|의|을|를|은|는|이|가|과|와|로|에)$", "");

    // 안 끝낸 과제 중에 확실히 맞는 것 하나. 둘이 비슷하면 묻지 않는다.
    public static Ev Best(string file)
    {
        var l = Store.Items(true).Where(d => !d.Done && d.Left >= -14).Select(d => d.Ev).Distinct().Select(e => (e, s: Score(file, e))).OrderByDescending(x => x.s).ThenBy(x => x.e.Date, StringComparer.Ordinal).Take(2).ToList();
        if (l.Count == 0 || l[0].s < .6) return null;
        return l.Count > 1 && l[1].s > l[0].s * .8 ? null : l[0].e;
    }
}

public static class NewFiles
{
    static readonly HashSet<string> Exts = new(StringComparer.OrdinalIgnoreCase) { ".hwp", ".hwpx", ".doc", ".docx", ".pdf", ".ppt", ".pptx", ".xls", ".xlsx", ".csv", ".txt", ".md", ".zip", ".png", ".jpg", ".jpeg", ".heic", ".mp4", ".mov", ".mp3", ".m4a", ".wav", ".ipynb", ".py", ".ggb", ".html", ".cell", ".show" };
    static readonly List<FileSystemWatcher> watchers = new();
    static readonly Dictionary<string, (long size, int same, DateTime since)> waiting = new(StringComparer.OrdinalIgnoreCase);
    static System.Windows.Forms.Timer timer;

    public static bool On => Store.Settings["askNewFiles"] == null || Store.SBool("askNewFiles");
    public static List<string> Folders()
    {
        if (Store.Testing) return new() { Path.Combine(Store.DataDir, "받은 파일") };
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        return new() { Path.Combine(home, "Downloads"), Path.Combine(home, "Desktop", "카카오톡 받은 파일"), Path.Combine(home, "Documents", "카카오톡 받은 파일") };
    }
    public static void Start()
    {
        foreach (var w in watchers) w.Dispose();
        watchers.Clear(); waiting.Clear();
        if (timer == null) { timer = new System.Windows.Forms.Timer { Interval = 1200 }; timer.Tick += (s, e) => Tick(); }
        timer.Stop();
        if (!On) return;
        foreach (var dir in Folders().Where(Directory.Exists))
            try
            {
                var w = new FileSystemWatcher(dir) { NotifyFilter = NotifyFilters.FileName, IncludeSubdirectories = false };
                w.Created += (s, e) => Came(e.FullPath);
                w.Renamed += (s, e) => { if (!Exts.Contains(Path.GetExtension(e.OldFullPath)) || e.OldName.StartsWith('~')) Came(e.FullPath); };     // 받는 중 이름(.crdownload)에서 바뀐 것
                w.EnableRaisingEvents = true;
                watchers.Add(w);
            }
            catch (Exception e) { Classroom.Log("새 파일 지켜보기 실패: " + dir + " " + e.Message); }
    }
    static void Came(string path)
    {
        if (!Exts.Contains(Path.GetExtension(path)) || Path.GetFileName(path) is var n && (n.StartsWith('~') || n.StartsWith('.'))) return;
        UI.Post(() => { waiting[path] = (-1, 0, DateTime.Now); timer.Start(); });
    }
    // 다 받아질 때까지(크기가 두 번 그대로이고 아무도 쓰고 있지 않을 때까지) 기다린다
    static void Tick()
    {
        foreach (var (p, st) in waiting.ToList())
        {
            long size = -1;
            try { var fi = new FileInfo(p); if (!fi.Exists) { waiting.Remove(p); continue; } size = fi.Length; using var fs = new FileStream(p, FileMode.Open, FileAccess.Read, FileShare.Read); } catch { size = -1; }
            if (size > 0 && size == st.size) { waiting.Remove(p); try { Look(p); } catch (Exception e) { Classroom.Log("새 파일 보기 실패: " + e.Message); } }
            else if ((DateTime.Now - st.since).TotalMinutes > 30) waiting.Remove(p);
            else waiting[p] = (size, 0, st.since);
        }
        if (waiting.Count == 0) { timer.Stop(); Finds.Flush(); }
    }
    public static bool Look(string path)
    {
        var fi = new FileInfo(path);
        bool first = Finds.FirstTime("file:" + fi.Name + "|" + fi.Length + "|" + fi.LastWriteTimeUtc.Ticks);
        // 밖에서 옮겨 온 옛 파일(뗀 파일이 되돌아온 것도)은 새 파일이 아니다
        if (!first || (DateTime.UtcNow - fi.CreationTimeUtc).TotalMinutes > 10) return false;
        var ev = Alike.Best(fi.Name);
        if (ev == null || ev.Attachments.Any(a => string.Equals(a.Name, fi.Name, StringComparison.OrdinalIgnoreCase) && a.Size == fi.Length)) return false;
        var f = new Found { From = "파일", File = path, EvId = ev.Id, Title = fi.Name };
        if (!Finds.Add(f)) return false;
        void Yes() { if (Finds.Items.Contains(f)) Finds.Take(f); }
        if (UI.Main?.Visible == true) UI.Toast(Name(fi.Name) + " — ‘" + Name(Act.Name(ev)) + "’에 붙일까요?", "붙이기", Yes);
        else UI.Main?.Balloon("‘" + Act.Name(ev) + "’에 붙일까요?", fi.Name, () => UI.Main.Go("home"));
        return true;
    }
    static string Name(string s) => s.Length > 30 ? s[..29] + "…" : s;
}
