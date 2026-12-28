// 디스크 파일 — 원본을 연결한다(사본을 만들지 않는다). 과제에 붙은 원본은 FileBox 가 서랍 파일 폴더로 옮긴다.
// 서랍 파일 폴더 안의 일은 FileBox 가 맞추고, 여기서는 아직 밖에 있는 원본이 옮겨지거나 이름이 바뀐 것만 다시 찾는다.
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.RegularExpressions;

namespace Seorap;

public static class Disk
{
    static readonly HashSet<string> ImageExt = new(StringComparer.OrdinalIgnoreCase) { ".png", ".jpg", ".jpeg", ".gif", ".webp", ".svg", ".bmp", ".avif" };
    public static bool IsImage(string p) => ImageExt.Contains(Path.GetExtension(p));

    // ── NTFS 파일 ID ──
    [StructLayout(LayoutKind.Sequential)]
    struct BY_HANDLE_FILE_INFORMATION
    {
        public uint Attr; public long C, A, W; public uint Vol, SizeHigh, SizeLow, Links, IdxHigh, IdxLow;
    }
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern Microsoft.Win32.SafeHandles.SafeFileHandle CreateFileW(string name, uint access, uint share, IntPtr sa, uint disp, uint flags, IntPtr tmpl);
    [DllImport("kernel32.dll", SetLastError = true)]
    static extern bool GetFileInformationByHandle(Microsoft.Win32.SafeHandles.SafeFileHandle h, out BY_HANDLE_FILE_INFORMATION info);

    public static ulong? FileId(string p)
    {
        using var h = CreateFileW(p, 0, 7, IntPtr.Zero, 3, 0x02000000, IntPtr.Zero);
        if (h.IsInvalid) return null;
        if (!GetFileInformationByHandle(h, out var i)) return null;
        return ((ulong)i.IdxHigh << 32) | i.IdxLow;
    }
    // Electron 판은 파일 ID 를 JS 숫자(double)로 적었다. 같은 모양도 만들어 두고 둘 다 맞춰 본다.
    static string JsIno(ulong id) => new System.Numerics.BigInteger((double)id).ToString();
    static bool InoEq(string stored, ulong? id) =>
        stored != null && id.HasValue && (stored == id.Value.ToString() || stored == JsIno(id.Value));

    // 앞 1MB + 크기로 만든 지문 — Electron 판과 똑같이 만든다(예전 기록과 맞춰 보려고).
    public static string QuickHash(string p, long size)
    {
        try
        {
            using var fs = new FileStream(p, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 1, FileOptions.SequentialScan);
            var buf = new byte[Math.Min(size, 1024 * 1024)];
            int got = 0;
            while (got < buf.Length) { int n = fs.Read(buf, got, buf.Length - got); if (n <= 0) break; got += n; }
            using var sha = IncrementalHash.CreateHash(HashAlgorithmName.SHA1);
            sha.AppendData(buf, 0, got);
            sha.AppendData(System.Text.Encoding.UTF8.GetBytes(size.ToString()));
            return Convert.ToHexString(sha.GetHashAndReset()).ToLowerInvariant();
        }
        catch { return null; }
    }

    static double Mtime(FileInfo fi) => Math.Round((fi.LastWriteTimeUtc - DateTime.UnixEpoch).TotalMilliseconds);

    public static Att Link(string path)
    {
        var fi = new FileInfo(path);
        if (!fi.Exists) return null;
        return new Att
        {
            Id = Store.NewId("att"), Name = fi.Name, Mode = "linked", Abs = fi.FullName, IsImage = IsImage(path),
            Missing = false, AddedAt = D.NowStamp(), Size = fi.Length, MtimeMs = Mtime(fi),
            Ino = FileId(fi.FullName)?.ToString(), Hash = QuickHash(fi.FullName, fi.Length), UpdatedAt = D.NowStamp(),
        };
    }

    // 붙여넣은 그림처럼 원본이 없는 것은 앱 폴더에 담는다.
    public static Att SaveBytes(string owner, string name, byte[] bytes)
    {
        var dir = Path.Combine(Store.AttachDir, owner ?? "_library");
        Directory.CreateDirectory(dir);
        var safe = string.Concat(name.Select(ch => "\\/:*?\"<>|".IndexOf(ch) >= 0 ? '_' : ch));
        var target = Path.Combine(dir, safe);
        for (int n = 2; File.Exists(target); n++) target = Path.Combine(dir, Path.GetFileNameWithoutExtension(safe) + " (" + n + ")" + Path.GetExtension(safe));
        File.WriteAllBytes(target, bytes);
        var fi = new FileInfo(target);
        return new Att
        {
            Id = Store.NewId("att"), Name = fi.Name, Mode = "managed",
            Rel = Path.GetRelativePath(Store.DataDir, target).Replace('\\', '/'),
            IsImage = IsImage(target), AddedAt = D.NowStamp(), Size = fi.Length, MtimeMs = Mtime(fi),
            Hash = QuickHash(target, fi.Length), UpdatedAt = D.NowStamp(),
        };
    }

    // 폴더를 넣으면 안의 파일을 전부 (폴더 구조 그대로) 돌려준다.
    static readonly HashSet<string> Skip = new(StringComparer.OrdinalIgnoreCase) { "node_modules", ".git", "$RECYCLE.BIN", "System Volume Information", "AppData" };
    public static bool SkipDir(string name) => name.StartsWith('.') || Skip.Contains(name);
    public static IEnumerable<(string rel, string full)> Walk(string dir, int max = 3000)
    {
        int n = 0;
        var stack = new Stack<(string, string)>();
        stack.Push((dir, ""));
        while (stack.Count > 0 && n < max)
        {
            var (d, rel) = stack.Pop();
            string[] files, dirs;
            try { files = Directory.GetFiles(d); dirs = Directory.GetDirectories(d); } catch { continue; }
            foreach (var f in files.OrderBy(x => x, StringComparer.Ordinal))
            {
                var name = Path.GetFileName(f);
                if (name.StartsWith('.') || name.StartsWith("~$")) continue;
                if ((File.GetAttributes(f) & (FileAttributes.Hidden | FileAttributes.System)) != 0) continue;
                n++;
                yield return (rel, f);
            }
            foreach (var s in dirs.OrderByDescending(x => x, StringComparer.Ordinal))
            {
                var name = Path.GetFileName(s);
                if (SkipDir(name)) continue;
                stack.Push((s, rel.Length == 0 ? name : rel + "/" + name));
            }
        }
    }

    public static void Open(Att a)
    {
        var p = Store.AttPath(a);
        if (p == null || !File.Exists(p)) { UI.Toast("파일이 없어요 — " + a.Name); return; }
        OpenFile(p);
    }
    public static void OpenFile(string p) { try { Process.Start(new ProcessStartInfo(p) { UseShellExecute = true }); } catch (Exception e) { UI.Toast("열지 못했어요 — " + e.Message); } }
    public static void Reveal(Att a)
    {
        var p = Store.AttPath(a);
        if (p == null) return;
        if (File.Exists(p)) Process.Start("explorer.exe", "/select,\"" + p + "\"");
        else if (Directory.Exists(Path.GetDirectoryName(p))) Process.Start("explorer.exe", "\"" + Path.GetDirectoryName(p) + "\"");
    }
    public static void OpenUrl(string url)
    {
        if (string.IsNullOrEmpty(url) || !Regex.IsMatch(url, "^(https?|mailto):", RegexOptions.IgnoreCase)) return;
        try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); } catch { }
    }

    // ─────────────────────── 감시와 다시 찾기 ───────────────────────

    static readonly List<FileSystemWatcher> watchers = new();
    static readonly HashSet<string> touched = new(StringComparer.OrdinalIgnoreCase);
    static System.Windows.Forms.Timer debounce;
    static bool walking;
    static (string sig, DateTime at) lastWalk = ("", DateTime.MinValue);

    public static void StartWatch()
    {
        foreach (var w in watchers) w.Dispose();
        watchers.Clear();
        debounce ??= new System.Windows.Forms.Timer { Interval = 700 };
        debounce.Tick -= OnDebounce; debounce.Tick += OnDebounce;
        try { Directory.CreateDirectory(Store.FilesRoot); } catch { }
        foreach (var dir in Store.WatchFolders.Append(Store.AttachDir).Append(Store.FilesRoot).Distinct(StringComparer.OrdinalIgnoreCase).Where(Directory.Exists))
        {
            try
            {
                var w = new FileSystemWatcher(dir) { IncludeSubdirectories = true, InternalBufferSize = 32768, NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName | NotifyFilters.LastWrite | NotifyFilters.Size };
                w.Renamed += (s, e) => Hit(e.FullPath);
                w.Created += (s, e) => Hit(e.FullPath);
                w.Deleted += (s, e) => Hit(null);
                w.Changed += (s, e) => Hit(null);
                w.Error += (s, e) => UI.Post(() => { StartWatch(); Hit(null); });     // 한꺼번에 많이 바뀌면 감시가 끊긴다 — 다시 건다
                w.EnableRaisingEvents = true;
                watchers.Add(w);
            }
            catch { }
        }
    }
    static void Hit(string path)
    {
        lock (touched) if (path != null && touched.Count < 500) touched.Add(path);
        UI.Post(() => { debounce.Stop(); debounce.Start(); });
    }
    static void OnDebounce(object s, EventArgs e) { debounce.Stop(); Verify(); }

    public static void Verify()
    {
        bool changed = false;
        var missing = new List<Att>();
        foreach (var (a, _) in Store.AllAttachments().ToList())
        {
            var p = Store.AttPath(a);
            FileInfo fi = p != null ? new FileInfo(p) : null;
            if (fi == null || !fi.Exists)
            {
                if (FileBox.Inside(p)) continue;                     // 서랍 파일 안의 일은 FileBox.Tidy 가 맞춘다
                if (!a.Missing) { a.Missing = true; changed = true; }
                if (p != null) missing.Add(a);
                continue;
            }
            if (a.Missing) { a.Missing = false; changed = true; }
            var m = Mtime(fi);
            if (a.MtimeMs != m || a.Size != fi.Length)
            {
                a.MtimeMs = m; a.Size = fi.Length;
                a.Ino = FileId(fi.FullName)?.ToString() ?? a.Ino;
                a.Hash = QuickHash(fi.FullName, fi.Length);
                changed = true;
            }
        }
        string[] fresh;
        lock (touched) { fresh = touched.ToArray(); touched.Clear(); }
        if (missing.Count > 0) foreach (var p in fresh) if (TryRelink(missing, p)) changed = true;
        if (changed) Store.Touch();
        FileBox.Tidy();

        var still = missing.Where(a => a.Missing && (a.Ino != null || a.Hash != null)).ToList();
        var sig = string.Join("|", still.Select(a => a.Id).OrderBy(x => x));
        if (still.Count > 0 && !walking && (sig != lastWalk.sig || DateTime.Now - lastWalk.at > TimeSpan.FromMinutes(30)))
        {
            lastWalk = (sig, DateTime.Now);
            walking = true;
            var roots = Store.WatchFolders.Distinct(StringComparer.OrdinalIgnoreCase).Where(Directory.Exists).ToList();
            // 감시 폴더 전체 훑기는 무겁다 — 다른 스레드에서. 찾은 결과만 화면 스레드에서 붙인다.
            Task.Run(() =>
            {
                var hits = new List<(Att, string)>();
                var want = still.ToList();
                foreach (var r in roots)
                    foreach (var (_, f) in Disk.Walk(r, 80000))
                    {
                        if (want.Count == 0) break;
                        var hit = Same(want, f);
                        if (hit != null) { hits.Add((hit, f)); want.Remove(hit); }
                    }
                return hits;
            }).ContinueWith(t =>
            {
                walking = false;
                if (t.IsFaulted || t.Result.Count == 0) return;
                foreach (var (a, f) in t.Result) Relink(a, f);
                Store.Touch();
                FileBox.Tidy();
            }, TaskScheduler.FromCurrentSynchronizationContext());
        }
    }

    // 기록들 가운데 이 파일이었던 것. byId 면 파일 ID 로, 아니면 크기와 내용 지문으로 찾는다.
    public static Att Match(IEnumerable<Att> cands, string p, bool byId)
    {
        FileInfo fi;
        try { fi = new FileInfo(p); if (!fi.Exists) return null; } catch { return null; }
        if (byId)
        {
            var id = FileId(p);
            // 이름을 바꾸고 내용까지 고쳤을 수 있으니, 정확한 ID 면 크기가 달라도 종류(확장자)만 같으면 같은 파일로 본다
            return cands.FirstOrDefault(a => InoEq(a.Ino, id) && (a.Size == fi.Length || (a.Ino == id.ToString() && string.Equals(Path.GetExtension(a.Name), fi.Extension, StringComparison.OrdinalIgnoreCase))));
        }
        var same = cands.Where(a => a.Hash != null && a.Size == fi.Length).ToList();
        if (same.Count == 0) return null;
        var h = QuickHash(p, fi.Length);
        return same.FirstOrDefault(a => a.Hash == h);
    }

    // ⚠ 파일 ID 만으로 같다고 보지 않는다 — 지운 파일의 ID 를 새 파일이 물려받는다. 크기도 본다.
    static Att Same(List<Att> cands, string p)
    {
        FileInfo fi;
        try { fi = new FileInfo(p); if (!fi.Exists) return null; } catch { return null; }
        var bySize = cands.Where(a => a.Missing && a.Size == fi.Length).ToList();
        if (bySize.Count == 0) return null;
        var id = FileId(p);
        var hit = bySize.FirstOrDefault(a => InoEq(a.Ino, id));
        if (hit != null) return hit;
        var withHash = bySize.Where(a => a.Hash != null).ToList();
        if (withHash.Count == 0) return null;
        var h = QuickHash(p, fi.Length);
        return withHash.FirstOrDefault(a => a.Hash == h);
    }
    static bool TryRelink(List<Att> missing, string p)
    {
        if (!File.Exists(p)) return false;
        var hit = Same(missing, p);
        if (hit == null) return false;
        Relink(hit, p);
        return true;
    }
    public static void Relink(Att a, string p)
    {
        var old = Store.AttPath(a);
        if (old == null || a.Name == Path.GetFileName(old) || FileBox.Inside(p)) a.Name = Path.GetFileName(p);
        var fi = new FileInfo(p);
        if (a.Size != fi.Length || a.MtimeMs != Mtime(fi)) a.Hash = QuickHash(fi.FullName, fi.Length);
        a.Abs = fi.FullName; a.Mode = "linked"; a.Missing = false; a.Rel = null; a.Size = fi.Length;
        a.Ino = FileId(p)?.ToString(); a.MtimeMs = Mtime(fi); a.IsImage = IsImage(p);
        a.UpdatedAt = D.NowStamp();
    }
}
