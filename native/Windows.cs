// 윈도우에 걸어 두는 것 — 켤 때 시작, 탐색기의 보내기 메뉴
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Text;

namespace Seorap;

public static class AutoStart
{
    const string Key = @"Software\Microsoft\Windows\CurrentVersion\Run", Name = "서랍";
    public static bool On { get { using var k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(Key); return k?.GetValue(Name) is string s && s.Contains(Environment.ProcessPath ?? "?"); } }
    public static void Set(bool on)
    {
        using var k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(Key, true);
        if (k == null) return;
        if (on) k.SetValue(Name, "\"" + Environment.ProcessPath + "\" --hidden");
        else if (k.GetValue(Name) != null) k.DeleteValue(Name);
    }
}

// 탐색기에서 파일을 오른쪽 클릭 → 보내기 → 서랍
public static class SendTo
{
    static string LinkPath => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.SendTo), "서랍.lnk");
    public static bool On => Store.Settings["sendTo"] == null || Store.SBool("sendTo");
    public static void Ensure()
    {
        try
        {
            if (!On) { if (File.Exists(LinkPath)) File.Delete(LinkPath); return; }
            var exe = Environment.ProcessPath;
            if (File.Exists(LinkPath) && Read(LinkPath) == (exe, "--attach")) return;
            Write(LinkPath, exe, "--attach");
        }
        catch (Exception e) { Classroom.Log("보내기 메뉴 넣기 실패: " + e.Message); }
    }

    // 이 자리의 서랍을 가리킬 때만 지운다
    public static void Remove() { try { if (File.Exists(LinkPath) && string.Equals(Read(LinkPath).exe, Environment.ProcessPath, StringComparison.OrdinalIgnoreCase)) File.Delete(LinkPath); } catch { } }

    public static void Write(string lnk, string exe, string args)
    {
        var l = (IShellLinkW)new ShellLink();
        l.SetPath(exe); l.SetArguments(args); l.SetWorkingDirectory(Path.GetDirectoryName(exe)); l.SetIconLocation(exe, 0); l.SetDescription("서랍의 과제에 붙이기");
        ((IPersistFile)l).Save(lnk, true);
        Marshal.ReleaseComObject(l);
    }
    public static (string exe, string args) Read(string lnk)
    {
        var l = (IShellLinkW)new ShellLink();
        ((IPersistFile)l).Load(lnk, 0);
        var p = new StringBuilder(1024); var a = new StringBuilder(1024);
        l.GetPath(p, p.Capacity, IntPtr.Zero, 0); l.GetArguments(a, a.Capacity);
        Marshal.ReleaseComObject(l);
        return (p.ToString(), a.ToString());
    }

    [ComImport, Guid("00021401-0000-0000-C000-000000000046")] class ShellLink { }
    [ComImport, InterfaceType(ComInterfaceType.InterfaceIsIUnknown), Guid("000214F9-0000-0000-C000-000000000046")]
    interface IShellLinkW
    {
        void GetPath([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder file, int max, IntPtr find, int flags);
        void GetIDList(out IntPtr pidl); void SetIDList(IntPtr pidl);
        void GetDescription([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder name, int max); void SetDescription([MarshalAs(UnmanagedType.LPWStr)] string name);
        void GetWorkingDirectory([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder dir, int max); void SetWorkingDirectory([MarshalAs(UnmanagedType.LPWStr)] string dir);
        void GetArguments([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder args, int max); void SetArguments([MarshalAs(UnmanagedType.LPWStr)] string args);
        void GetHotkey(out short key); void SetHotkey(short key);
        void GetShowCmd(out int cmd); void SetShowCmd(int cmd);
        void GetIconLocation([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder path, int max, out int icon); void SetIconLocation([MarshalAs(UnmanagedType.LPWStr)] string path, int icon);
        void SetRelativePath([MarshalAs(UnmanagedType.LPWStr)] string rel, int reserved);
        void Resolve(IntPtr hwnd, int flags);
        void SetPath([MarshalAs(UnmanagedType.LPWStr)] string file);
    }
}
