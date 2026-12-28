// 서랍 파일 폴더 — 과제마다 폴더 하나. 탐색기에서 보는 모습과 앱에서 보는 모습이 늘 같다.
//
//   %USERPROFILE%\서랍 파일\<과목>\<과제 제목>\파일
//
// · 앱에서 붙이면 원본이 그 과제 폴더로 옮겨지고, 떼면 원래 자리(Orig)로 돌아간다.
// · 탐색기에서 한 일이 먼저다. 과제 폴더에 넣으면 붙고, 빼거나 지우면 떨어지고,
//   이름을 바꾸거나 다른 과제 폴더로 옮기면 따라간다. 뺀 파일을 도로 가져다 놓지 않는다.
// · 과제 폴더의 이름을 바꾸거나 다른 과목 폴더로 옮겨도 폴더의 NTFS ID 로 알아본다.
// · 앱에서 제목이나 과목을 바꾸면 폴더도 옮긴다. 그 밖에는 한 번 정한 폴더 이름을 바꾸지 않는다.
// · 옮긴 기록은 data\파일이동기록.txt 에 한 줄씩 남긴다.
using System.Diagnostics;
using System.Text.RegularExpressions;

namespace Seorap;

public static class FileBox
{
    public static string Root => Store.FilesRoot;
    static string LogFile => Path.Combine(Store.DataDir, "파일이동기록.txt");

    public static Ev Editing;            // 제목을 고치는 중인 과제 — 다 고칠 때까지 폴더 이름을 건드리지 않는다
    public static double Grace = 4;      // 사라진 파일을 몇 초 뒤에 뗄지 (한글은 저장할 때 파일을 잠깐 지웠다 만든다)

    static bool busy, again, wait, warnedMany;
    static System.Windows.Forms.Timer later;
    static readonly HashSet<string> warned = new(StringComparer.OrdinalIgnoreCase);
    static readonly Dictionary<string, DateTime> openUntil = new();        // '폴더 열기'로 만든 빈 폴더는 한동안 치우지 않는다
    static readonly Dictionary<string, DateTime> goneAt = new();           // 서랍 파일 안에서 사라진 첨부와 그때
    static readonly List<(Att a, string ev)> dropped = new();              // 방금 뗀 기록 — 파일이 돌아오면(되돌리기) 되살린다

    // ── 이름과 자리 ──
    static readonly char[] Bad = Path.GetInvalidFileNameChars();
    public static string Safe(string s, string def = "(제목 없음)")
    {
        s = new string((s ?? "").Select(c => Bad.Contains(c) ? ' ' : c).ToArray());
        s = Regex.Replace(s, @"\s+", " ").Trim().TrimEnd('.').Trim();
        if (s.Length > 60) s = s[..60].Trim();
        return s.Length == 0 ? def : s;
    }
    const string NoSubject = "미분류";
    static string FolderRel(string folder)
    {
        var parts = (folder ?? "").Split('/', StringSplitOptions.RemoveEmptyEntries).Select(p => Safe(p, "_")).ToList();
        return parts.Count == 0 ? NoSubject : string.Join("\\", parts);
    }
    static string BaseOf(Ev e) => FolderRel(e.Folder) + "\\" + Safe(e.Title);
    public static string DirOf(Ev e) => e?.FilesDir == null ? null : Path.Combine(Root, e.FilesDir);
    static bool Same(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
    static bool Under(string path, string dir) => path != null && dir != null && path.StartsWith(dir.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase);
    public static bool Inside(string path) => Under(path, Root);
    // 과제 폴더 안의 하위 폴더 이름 (바로 안에 있으면 빈 글)
    public static string SubOf(Ev e, Att a)
    {
        var d = DirOf(e); var p = Store.AttPath(a);
        if (!Under(p, d)) return "";
        var sub = Path.GetDirectoryName(Path.GetRelativePath(d, p));
        return sub ?? "";
    }
    // 화면에 보일 첨부 — 방금 사라져 곧 떨어질 것은 뺀다
    public static List<Att> Shown(Ev e) => e.Attachments.Where(a => !goneAt.ContainsKey(a.Id)).ToList();
    static int Live(Ev e) => e.Attachments.Count(a => !goneAt.ContainsKey(a.Id));

    // 폴더가 있어야 하는 과제: 파일이 붙었거나, 아직 안 끝낸 과제(지난 지 3일 안), 방금 폴더를 연 과제
    static bool Wants(Ev e)
    {
        if (Live(e) > 0) return true;
        if (openUntil.TryGetValue(e.Id, out var t) && DateTime.Now < t) return true;
        if (!Store.IsDeadline(e) || e.Title.Trim().Length == 0) return false;
        if (Recur.IsRepeating(e)) return e.Repeat.Until == null || D.DaysLeft(e.Repeat.Until) >= -3;
        return !e.Done && D.DaysLeft(e.Date) >= -3;
    }

    // 폴더 자리를 정한다. 같은 자리를 다른 과제가 쓰고 있을 때만 날짜를 붙여 나눈다.
    static string Allocate(Ev e, string bas = null)
    {
        bas ??= BaseOf(e);
        bool Taken(string rel) => Store.Events.Any(o => o != e && Same(o.FilesDir, rel));
        if (!Taken(bas)) return bas;
        var d = D.Parse(e.Date);
        var t = bas + " (" + d.Month + "-" + d.Day + ")";
        for (int n = 2; Taken(t); n++) t = bas + " (" + d.Month + "-" + d.Day + " " + n + ")";
        return t;
    }

    static void Log(string what, string from, string to)
    {
        try { File.AppendAllText(LogFile, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "\t" + what + "\t" + from + "\t" + to + "\n"); } catch { }
    }

    static string Unique(string target)
    {
        if (!File.Exists(target) && !Directory.Exists(target)) return target;
        var dir = Path.GetDirectoryName(target); var stem = Path.GetFileNameWithoutExtension(target); var ext = Path.GetExtension(target);
        for (int n = 2; ; n++) { var t = Path.Combine(dir, stem + " (" + n + ")" + ext); if (!File.Exists(t) && !Directory.Exists(t)) return t; }
    }

    // ── 붙이기와 떼기 ──

    // 파일 하나를 dir 로 옮긴다(copy 면 사본). 열려 있어서 못 옮기면 false — 다음 정리 때 다시 해 본다.
    static bool MoveInto(Att a, string dir, bool copy = false)
    {
        var src = Store.AttPath(a);
        if (src == null || !File.Exists(src)) return false;
        try
        {
            Directory.CreateDirectory(dir);
            var target = Unique(Path.Combine(dir, Path.GetFileName(src)));
            bool copyOnly = copy || (Store.Testing && !Under(src, Store.DataDir) && !Under(src, Root));
            if (copyOnly) File.Copy(src, target); else File.Move(src, target);
            Log(copyOnly ? "복사" : "옮김", src, target);
            if (!Under(src, Root)) a.Orig ??= src;
            if (copy) a.Copied = true;
            if (a.Name == Path.GetFileName(src)) a.Name = Path.GetFileName(target);
            var fi = new FileInfo(target);
            a.Abs = fi.FullName; a.Mode = "linked"; a.Rel = null; a.Missing = false;
            a.Ino = Disk.FileId(fi.FullName)?.ToString() ?? a.Ino; a.Size = fi.Length;
            a.UpdatedAt = D.NowStamp();
            warned.Remove(src);
            return true;
        }
        catch (Exception e)
        {
            if (warned.Add(src)) UI.Toast("열려 있어서 아직 못 옮겼어요. 닫으면 옮겨 둘게요 — " + Path.GetFileName(src));
            Classroom.Log("파일 옮기기 실패: " + src + " · " + e.Message);
            return false;
        }
    }

    // 과제에 파일을 붙인다 — 원본을 그 과제 폴더로 옮긴다(copy 면 사본). 폴더를 주면 모양 그대로 하위 폴더로 넣는다.
    public static List<Att> Attach(Ev ev, IEnumerable<string> paths, bool copy = false)
    {
        var added = new List<Att>();
        ev.NoDir = null;
        if (ev.FilesDir == null) { ev.FilesDir = Allocate(ev); ev.FilesBase = BaseOf(ev); }
        var dir = DirOf(ev);
        EnsureDir(ev);

        void One(string full, string sub)
        {
            var target = string.IsNullOrEmpty(sub) ? dir : Path.Combine(dir, sub);
            var (att, owner) = Store.AllAttachments().FirstOrDefault(x => Same(Store.AttPath(x.att), full));
            if (att != null)
            {
                if (owner == ev) return;                       // 이미 이 과제에 붙어 있다
                Store.MoveAtt(att, ev, ev.Folder);             // 다른 과제에 붙어 있던 것은 이쪽으로 옮긴다
                MoveInto(att, target);
                added.Add(att);
                return;
            }
            var a = Disk.Link(full);
            if (a == null) return;
            if (!Under(full, dir)) MoveInto(a, target, copy);  // 못 옮기면 제자리에 둔 채 붙이고 나중에 다시 옮긴다
            ev.Attachments.Add(a);
            added.Add(a);
        }

        foreach (var p0 in paths)
        {
            string p;
            try { p = Path.GetFullPath(p0); } catch { continue; }
            if (File.Exists(p)) { One(p, null); continue; }
            if (!Directory.Exists(p) || Same(p, Root) || Under(Root, p) || Under(dir, p) || Same(p, dir)) continue;
            var inside = Disk.Walk(p, 501).ToList();
            if (inside.Count > 500) { UI.Toast("파일이 500개가 넘는 폴더는 붙이지 않아요 — " + Path.GetFileName(p)); continue; }
            var top = Path.GetFileName(p.TrimEnd('\\'));
            foreach (var (rel, full) in inside) One(full, rel.Length > 0 ? Path.Combine(top, rel.Replace('/', '\\')) : top);
            if (!copy) RemoveEmptyTree(p);
        }
        if (added.Count > 0) Store.Updated(ev);
        Tidy();
        return added;
    }

    // 떼기 — 원래 있던 자리로 돌려놓는다. 돌려놓은 곳(없으면 빈 글), 못 옮겼으면 null.
    public static string Detach(Att a)
    {
        var p = Store.AttPath(a);
        string back = null;
        if (p != null && File.Exists(p) && (Under(p, Root) || Under(p, Store.AttachDir)))
        {
            try
            {
                if (a.Copied == true && a.Orig != null && File.Exists(a.Orig))
                {
                    // 사본이었고 원본이 그대로 있으면 사본만 휴지통으로
                    if (Store.Testing) File.Delete(p);
                    else Microsoft.VisualBasic.FileIO.FileSystem.DeleteFile(p, Microsoft.VisualBasic.FileIO.UIOption.OnlyErrorDialogs, Microsoft.VisualBasic.FileIO.RecycleOption.SendToRecycleBin);
                    Log("사본 휴지통", p, a.Orig);
                    back = a.Orig;
                }
                else
                {
                    var target = Unique(Path.Combine(HomeOf(a), Path.GetFileName(a.Orig ?? p)));
                    File.Move(p, target);
                    Log("돌려놓음", p, target);
                    back = target;
                }
            }
            catch (Exception e) { UI.Toast("파일이 열려 있어서 떼지 못했어요 — " + e.Message.Truncate(60)); return null; }
        }
        Store.RemoveAtt(a);
        return back ?? "";
    }
    static string HomeOf(Att a)
    {
        var desk = Environment.GetFolderPath(Environment.SpecialFolder.Desktop);
        var dir = a.Orig != null ? Path.GetDirectoryName(a.Orig) : null;
        if (Store.Testing && !Under(a.Orig, Store.DataDir)) { var t = Path.Combine(Store.DataDir, "돌려놓음"); Directory.CreateDirectory(t); return t; }   // 시험할 때는 사용자 폴더에 쓰지 않는다
        if (dir == null) return desk;
        if (Directory.Exists(dir)) return dir;
        // 폴더째 붙이면서 비어 지워진 폴더는 다시 만든다
        if (Directory.Exists(Path.GetDirectoryName(dir) ?? "?")) { Directory.CreateDirectory(dir); return dir; }
        return desk;
    }

    // 과제를 지웠다 — 빈 폴더면 같이 치운다. 파일이 든 폴더는 그대로 둔다.
    public static void Forget(Ev e)
    {
        openUntil.Remove(e.Id);
        var d = DirOf(e);
        if (d != null && Directory.Exists(d) && IsEmpty(d)) RemoveEmptyUp(d);
    }

    // ── 맞추기 ──
    public static void Tidy()
    {
        if (busy || Root == null || Store.DataDir == null) return;
        busy = true; wait = false;
        bool changed = false, ping = goneAt.Count > 0;
        try
        {
            bool had = Directory.Exists(Root);
            Directory.CreateDirectory(Root);
            for (int pass = 0; pass < 3; pass++)
            {
                again = false;
                if (had) { FollowDirs(ref changed); Sync(ref changed); }
                Place(ref changed);
                if (!again) break;
                had = true;
            }
        }
        catch (Exception ex) { Classroom.Log("서랍 파일 정리 오류: " + ex); }
        finally { busy = false; }
        if (changed) Store.Touch(); else if (ping || wait) Store.Ping();
        if (wait) Later();
    }
    static void Later()
    {
        if (UI.Main == null) return;
        later ??= new System.Windows.Forms.Timer();
        later.Stop();
        later.Interval = (int)(Grace * 1000) + 300;
        later.Tick -= OnLater; later.Tick += OnLater;
        later.Start();
    }
    static void OnLater(object s, EventArgs e) { later.Stop(); Tidy(); }

    static void SetDir(Ev e, string rel) { e.FilesDir = rel; e.FilesBase = BaseOf(e); e.NoDir = null; }
    static void NoDirNow(Ev e, bool byHand) { e.FilesDir = e.FilesBase = null; if (byHand) e.NoDir = true; else e.FilesDirId = null; }

    static bool EnsureDir(Ev e)
    {
        var dir = DirOf(e);
        try
        {
            if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);
            var id = Disk.FileId(dir)?.ToString();
            if (id == null || id == e.FilesDirId) return false;
            e.FilesDirId = id;
            return true;
        }
        catch { return false; }
    }

    static void Rebase(Ev e, string old, string neu)
    {
        foreach (var a in e.Attachments) if (Under(a.Abs, old)) a.Abs = neu + a.Abs[old.TrimEnd('\\').Length..];
    }

    // 탐색기에서 과제 폴더의 이름을 바꾸거나, 다른 과목으로 옮기거나, 지운 것을 따라간다.
    static void FollowDirs(ref bool changed)
    {
        var lost = Store.Events.Where(e => e.FilesDirId != null && (e.FilesDir == null || !Directory.Exists(DirOf(e)) || Disk.FileId(DirOf(e))?.ToString() != e.FilesDirId)).ToList();
        if (lost.Count == 0) return;
        var byId = new Dictionary<string, string>();
        foreach (var d in Dirs(Root)) if (Disk.FileId(d)?.ToString() is string id) byId.TryAdd(id, d);
        foreach (var e in lost)
        {
            var old = DirOf(e);
            if (byId.TryGetValue(e.FilesDirId, out var now))
            {
                // 다른 과제 폴더 안으로 들어갔으면 그 과제의 하위 폴더가 된 것이다. 파일은 Sync 가 그쪽으로 보낸다.
                if (Store.Events.Any(o => o != e && o.FilesDir != null && (Under(now, DirOf(o)) || Same(now, DirOf(o))))) { if (e.FilesDir != null) { NoDirNow(e, true); changed = true; } continue; }
                if (old != null) Rebase(e, old, now);
                var rel = Path.GetRelativePath(Root, now);
                var parent = Path.GetDirectoryName(rel) ?? "";
                if (!Same(parent, FolderRel(e.Folder)))
                {
                    // 다른 과목 폴더로 옮겼다 → 과목도 바꾼다
                    e.Folder = parent.Length == 0 || Same(parent, NoSubject) ? "" : Store.CleanFolder(parent.Replace('\\', '/'));
                    if (e.Folder.Length > 0) Store.AddFolder(e.Folder);
                    e.UpdatedAt = D.NowStamp();
                }
                SetDir(e, rel);
                changed = true;
                Log("탐색기에서 폴더 바꿈", old ?? "(없음)", now);
            }
            else if (e.FilesDir != null && !Directory.Exists(old))
            {
                NoDirNow(e, true);     // 지웠거나 서랍 파일 밖으로 옮겼다. 안에 있던 파일은 Sync 가 뗀다.
                changed = true;
                Log("탐색기에서 폴더 없앰", old, e.Title);
            }
        }
    }
    static IEnumerable<string> Dirs(string root)
    {
        var stack = new Stack<string>(); stack.Push(root);
        int n = 0;
        while (stack.Count > 0 && n < 4000)
        {
            string[] subs;
            try { subs = Directory.GetDirectories(stack.Pop()); } catch { continue; }
            foreach (var s in subs) { if (Disk.SkipDir(Path.GetFileName(s))) continue; n++; yield return s; stack.Push(s); }
        }
    }

    // 과제 폴더 안에 지금 있는 파일과 첨부 기록을 맞춘다.
    static void Sync(ref bool changed)
    {
        var here = new Dictionary<string, Ev>(StringComparer.OrdinalIgnoreCase);
        // 깊은 폴더부터 — 과제 폴더 안에 다른 과제 폴더가 있으면 안쪽 것이 임자다
        foreach (var (e, dir) in Store.Events.Where(e => e.FilesDir != null).Select(e => (e, DirOf(e))).Where(x => Directory.Exists(x.Item2)).OrderByDescending(x => x.Item2.Length).ToList())
            foreach (var (_, f) in Disk.Walk(dir, 500)) if (!Junk(f)) here.TryAdd(f, e);

        var taken = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var lost = new List<(Att a, Ev ev)>();       // 서랍 파일 안에 있다가 사라진 것
        var away = new List<(Att a, Ev ev)>();       // 밖에 있다가 사라진 것 (아직 못 옮긴 원본)
        int inRoot = 0;
        foreach (var (a, ev) in Store.AllAttachments().ToList())
        {
            var p = Store.AttPath(a);
            if (p == null) continue;
            if (Under(p, Root)) inRoot++;
            if (File.Exists(p))
            {
                goneAt.Remove(a.Id);
                if (!taken.Add(p)) { Store.RemoveAtt(a); changed = true; continue; }     // 같은 파일을 가리키는 기록이 둘
                if (a.Missing) { a.Missing = false; changed = true; }
                if (here.TryGetValue(p, out var o) && o != ev) { Store.MoveAtt(a, o, o.Folder); changed = true; }
            }
            else if (Under(p, Root)) lost.Add((a, ev)); else away.Add((a, ev));
        }

        // 기록에 없는 파일: 이름이 바뀌었거나 옮겨 온 것이면 잇고, 아니면 새로 붙인다. 파일 ID 가 같은 것을 먼저 잇는다.
        var fresh = here.Keys.Where(f => !taken.Contains(f)).ToList();
        if (fresh.Count > 0)
        {
            var pool = lost.Concat(away).ToList();
            foreach (bool byId in new[] { true, false })
                foreach (var f in fresh.ToList())
                {
                    if (pool.Count == 0) break;
                    var e = here[f];
                    var hit = Disk.Match(pool.OrderByDescending(x => x.ev == e).ThenByDescending(x => Same(x.a.Name, Path.GetFileName(f))).Select(x => x.a), f, byId);
                    if (hit == null) continue;
                    var from = pool.First(x => x.a == hit).ev;
                    pool.RemoveAll(x => x.a == hit); lost.RemoveAll(x => x.a == hit); fresh.Remove(f);
                    goneAt.Remove(hit.Id);
                    Disk.Relink(hit, f);
                    if (from != e) Store.MoveAtt(hit, e, e.Folder);
                    changed = true;
                }
            foreach (var f in fresh)
            {
                var e = here[f];
                var back = Disk.Match(dropped.Select(x => x.a), f, true) ?? Disk.Match(dropped.Select(x => x.a), f, false);
                if (back != null) { dropped.RemoveAll(x => x.a == back); Disk.Relink(back, f); }
                var a = back ?? Disk.Link(f);
                if (a == null) continue;
                e.Attachments.Add(a);
                changed = true;
                Log("탐색기에서 붙임", f, e.Title);
            }
        }

        // 사라진 것: 잠깐 기다렸다가 뗀다. 한꺼번에 너무 많이 사라졌으면 사고로 보고 떼지 않는다.
        if (lost.Count == 0) { warnedMany = false; return; }
        bool many = lost.Count >= 15 && lost.Count > inRoot * 0.6;
        foreach (var (a, ev) in lost)
        {
            if (many) { if (!a.Missing) { a.Missing = true; changed = true; } continue; }
            if (!goneAt.TryGetValue(a.Id, out var t)) goneAt[a.Id] = t = DateTime.Now;
            if ((DateTime.Now - t).TotalSeconds < Grace) { wait = true; continue; }
            goneAt.Remove(a.Id);
            dropped.Insert(0, (a, ev?.Id)); if (dropped.Count > 300) dropped.RemoveAt(300);
            Log("탐색기에서 뺌", Store.AttPath(a), ev?.Title ?? "");
            Store.RemoveAtt(a);
            changed = true;
        }
        if (many && !warnedMany) { warnedMany = true; UI.Toast("서랍 파일 폴더에서 파일이 한꺼번에 사라졌어요. 떼지 않고 그대로 둘게요."); }
    }

    // 있어야 할 자리: 폴더를 만들고, 제목·과목이 바뀌었으면 옮기고, 밖에 있는 원본을 안으로 들인다.
    static void Place(ref bool changed)
    {
        foreach (var e in Store.Events.ToList())
        {
            if (!Wants(e))
            {
                if (e.FilesDir == null) continue;
                var d = DirOf(e);
                if (Directory.Exists(d)) { if (!IsEmpty(d)) continue; RemoveEmptyUp(d); }
                NoDirNow(e, false); changed = true;
                continue;
            }
            if (e.FilesDir == null)
            {
                bool there = Directory.Exists(Path.Combine(Root, BaseOf(e)));
                if (e == Editing && Live(e) == 0 && !openUntil.ContainsKey(e.Id)) continue;
                if (e.NoDir == true && Live(e) == 0 && !there && !openUntil.ContainsKey(e.Id)) continue;
                SetDir(e, Allocate(e)); changed = true;
                if (Directory.Exists(DirOf(e))) again = true;      // 이미 있던 폴더면 안에 든 파일도 붙인다
            }
            else if (e.FilesBase == null && e.FilesDir.StartsWith(BaseOf(e), StringComparison.OrdinalIgnoreCase)) { e.FilesBase = BaseOf(e); changed = true; }

            if (e.FilesBase != BaseOf(e) && e != Editing)
            {
                // 제목이나 과목을 바꿨다. 탐색기에서 따로 지은 폴더 이름은 과목만 바뀐 때에는 지킨다.
                var want = BaseOf(e);
                var leaf = Path.GetFileName(e.FilesDir);
                bool own = e.FilesBase != null && Same(Path.GetFileName(e.FilesBase), Safe(e.Title)) && !leaf.StartsWith(Safe(e.Title), StringComparison.OrdinalIgnoreCase);
                if (own) want = FolderRel(e.Folder) + "\\" + leaf;
                var rel = Allocate(e, want);
                var old = DirOf(e); var neu = Path.Combine(Root, rel);
                if (MoveDir(old, neu)) { Rebase(e, old, neu); SetDir(e, rel); changed = true; }
            }
            if (EnsureDir(e)) changed = true;
            var dir = DirOf(e);
            foreach (var a in e.Attachments.ToList())
            {
                var p = Store.AttPath(a);
                if (p == null || a.Missing || Under(p, dir)) continue;
                if (MoveInto(a, dir)) changed = true;
            }
        }
        // 어느 과제에도 안 딸린 예전 파일들 → 서랍 파일\<폴더>
        foreach (var a in Store.Db.Files.ToList())
        {
            var p = Store.AttPath(a);
            if (p == null || a.Missing || Under(p, Root)) continue;
            if (MoveInto(a, Path.Combine(Root, FolderRel(a.Folder)))) changed = true;
        }
    }

    // 폴더를 통째로 옮긴다. 갈 곳에 주인 없는 폴더가 있으면 안의 것을 합친다. 열린 파일이 있으면 false (다음에 다시).
    static bool MoveDir(string old, string neu)
    {
        try
        {
            if (old == neu) return true;
            if (!Directory.Exists(old)) return true;
            if (Same(old, neu)) { var tmp = old + ".~"; Directory.Move(old, tmp); Directory.Move(tmp, neu); return true; }   // 대소문자만
            Directory.CreateDirectory(Path.GetDirectoryName(neu));
            if (!Directory.Exists(neu)) Directory.Move(old, neu);
            else
            {
                foreach (var f in Directory.GetFiles(old)) File.Move(f, Unique(Path.Combine(neu, Path.GetFileName(f))));
                foreach (var d in Directory.GetDirectories(old)) Directory.Move(d, Unique(Path.Combine(neu, Path.GetFileName(d))));
                Directory.Delete(old);
                again = true;      // 이름이 겹쳐 바뀐 파일이 있을 수 있다 — 한 번 더 맞춘다
            }
            Log("폴더 옮김", old, neu);
            RemoveEmptyUp(Path.GetDirectoryName(old));
            return true;
        }
        catch (Exception e) { Classroom.Log("폴더 옮기기 미룸: " + old + " · " + e.Message); return false; }
    }

    // ── 잡동사니와 빈 폴더 ──
    static readonly HashSet<string> SkipExt = new(StringComparer.OrdinalIgnoreCase) { ".tmp", ".crdownload", ".part", ".partial", ".download", ".bak", ".asv" };
    public static bool Junk(string f)
    {
        var n = Path.GetFileName(f);
        if (n.StartsWith('~') || n.StartsWith('.') || Same(n, "desktop.ini") || Same(n, "Thumbs.db")) return true;
        var ext = Path.GetExtension(n);
        if (SkipExt.Contains(ext)) return true;
        // 원본 옆에 자동으로 생기는 "○○_backup.hwp"
        var stem = Path.GetFileNameWithoutExtension(n);
        if (stem.EndsWith("_backup", StringComparison.OrdinalIgnoreCase) && File.Exists(Path.Combine(Path.GetDirectoryName(f) ?? "", stem[..^7] + ext))) return true;
        try { return (File.GetAttributes(f) & (FileAttributes.Hidden | FileAttributes.System | FileAttributes.Temporary)) != 0; } catch { return true; }
    }
    static bool Trash(string f) { var n = Path.GetFileName(f); return Same(n, "desktop.ini") || Same(n, "Thumbs.db"); }
    // 비었나 — 파일이 하나라도 있으면(붙지 않는 백업 파일이라도) 비지 않은 것이다
    static bool IsEmpty(string d) { try { return !Directory.EnumerateFileSystemEntries(d).Any(x => !Trash(x)); } catch { return false; } }
    static void RemoveEmptyUp(string d)
    {
        while (d != null && Under(d, Root))
        {
            try
            {
                if (!Directory.Exists(d)) { d = Path.GetDirectoryName(d); continue; }
                if (!IsEmpty(d)) return;
                foreach (var j in Directory.EnumerateFiles(d).ToList()) { File.SetAttributes(j, FileAttributes.Normal); File.Delete(j); }
                Directory.Delete(d);
            }
            catch { return; }
            d = Path.GetDirectoryName(d);
        }
    }
    static void RemoveEmptyTree(string d)
    {
        try
        {
            foreach (var s in Directory.GetDirectories(d)) RemoveEmptyTree(s);
            if (!Directory.EnumerateFileSystemEntries(d).Any()) Directory.Delete(d);
        }
        catch { }
    }
    // 어느 과제의 것도 아닌 빈 폴더들 (지운 과제가 남긴 자리)
    public static List<string> EmptyOrphans()
    {
        var own = Store.Events.Where(e => e.FilesDir != null).Select(DirOf).ToList();
        return Dirs(Root).Where(d => IsEmpty(d) && !own.Any(o => Same(o, d) || Under(o, d) || Under(d, o))).ToList();
    }
    public static int RemoveOrphans() { var l = EmptyOrphans(); foreach (var d in l) { Log("빈 폴더 치움", d, ""); RemoveEmptyUp(d); } return l.Count; }

    // ── 열기 ──
    public static void Open(Ev e)
    {
        openUntil[e.Id] = DateTime.Now.AddHours(12);
        e.NoDir = null;
        Tidy();
        Show(DirOf(e));
    }
    public static void OpenRoot() { Directory.CreateDirectory(Root); Show(Root); }
    static void Show(string d) => Process.Start("explorer.exe", "\"" + (d != null && Directory.Exists(d) ? d : Root) + "\"");

    // 탐색기 왼쪽 '즐겨찾기(바로 가기)'에 한 번 고정한다.
    public static void PinOnce()
    {
        if (Store.Testing || Store.SBool("filesRootPinned")) return;
        Directory.CreateDirectory(Root);
        Store.Settings["filesRootPinned"] = true; Store.SaveSettings();
        try
        {
            var psi = new ProcessStartInfo("powershell.exe",
                "-NoProfile -WindowStyle Hidden -Command \"(New-Object -ComObject Shell.Application).Namespace('" + Root.Replace("'", "''") + "').Self.InvokeVerb('pintohome')\"")
            { CreateNoWindow = true, UseShellExecute = false };
            Process.Start(psi);
        }
        catch { }
    }
}
