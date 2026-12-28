// 줄 목록 — 파일·링크·폴더·방처럼 "이름 하나씩" 늘어놓는 곳에 다 쓴다. 누르면 열고, 오른쪽 끝 글자를 누르면 뺀다.
using System.Runtime.InteropServices;

namespace Seorap;

public sealed class Rows : Canvas, IFit
{
    public sealed class Item
    {
        public string Text, Sub, RemoveText = "빼기", Path;      // Path 가 있으면 끌어서 밖으로 꺼낼 수 있다
        public bool Bad;
        public Action Open, Remove;
        public Action<Control, Point> Menu;
    }
    public string Empty = "";
    public static bool DraggingOut;
    List<Item> items = new();
    Point downAt; int downRow = -1;
    const int H = 34;

    public Rows() { AccessibleRole = AccessibleRole.List; }
    public void Set(IEnumerable<Item> l)
    {
        items = l.ToList();
        AccessibleName = string.Join(", ", items.Select(x => x.Text));
        Invalidate(); Parent?.PerformLayout();
    }
    public int FitHeight(int w) => items.Count == 0 ? (Empty.Length > 0 ? S(H) : 0) : items.Count * S(H);
    int RowAt(Point p) { int i = p.Y / Math.Max(1, S(H)); return p.Y >= 0 && i < items.Count && p.X >= 0 && p.X < Width ? i : -1; }
    Rectangle RemoveAt(int i)
    {
        int w = UI.Measure(items[i].RemoveText, UI.FS).Width + S(18);
        return new Rectangle(Width - w, i * S(H), w, S(H));
    }
    protected override void Draw(Graphics g)
    {
        g.Clear(Parent?.BackColor ?? UI.Bg);
        if (items.Count == 0) { UI.Text_(g, Empty, UI.F, UI.Faint, new Rectangle(S(10), 0, Width - S(20), S(H))); ContentHeight = 0; return; }
        for (int i = 0; i < items.Count; i++)
        {
            var it = items[i];
            var r = new Rectangle(0, i * S(H), Width, S(H));
            bool hover = r.Contains(Mouse);
            if (hover) UI.Fill(g, UI.Hover, r, S(6));
            int right = r.Right - S(10);
            if (hover && it.Remove != null) { var x = RemoveAt(i); UI.Text_(g, it.RemoveText, UI.FS, x.Contains(Mouse) ? UI.Red : UI.Sub, x, TextFormatFlags.HorizontalCenter); right = x.X - S(6); }
            int tw = Math.Min(UI.Measure(it.Text, UI.F).Width, right - S(10));
            UI.Text_(g, it.Text, UI.F, it.Bad ? UI.Faint : UI.Ink, new Rectangle(S(10), r.Y, tw, r.Height));
            if (!string.IsNullOrEmpty(it.Sub)) UI.Text_(g, it.Sub, UI.FS, it.Bad ? UI.Red : UI.Faint, new Rectangle(S(20) + tw, r.Y + S(1), Math.Max(0, right - tw - S(20)), r.Height));
        }
        ContentHeight = 0;
    }
    protected override void OnMouseWheel(MouseEventArgs e) { }
    [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr h, int m, IntPtr w, IntPtr l);
    protected override void WndProc(ref Message m) { if (m.Msg == 0x20A && Parent != null) { SendMessage(Parent.Handle, m.Msg, m.WParam, m.LParam); return; } base.WndProc(ref m); }
    protected override void OnMouseDown(MouseEventArgs e) { base.OnMouseDown(e); downAt = e.Location; downRow = e.Button == MouseButtons.Left ? RowAt(e.Location) : -1; }
    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        int i = RowAt(e.Location);
        Cursor = i >= 0 && (items[i].Open != null || items[i].Remove != null) ? Cursors.Hand : Cursors.Default;
        if (downRow >= 0 && downRow < items.Count && e.Button == MouseButtons.Left && items[downRow].Path is { } p && File.Exists(p) && Math.Abs(e.X - downAt.X) + Math.Abs(e.Y - downAt.Y) > S(8))
        {
            downRow = -1; DraggingOut = true;
            try { DoDragDrop(new DataObject(DataFormats.FileDrop, new[] { p }), DragDropEffects.Copy); } finally { DraggingOut = false; }
        }
    }
    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        int i = RowAt(e.Location);
        if (i < 0) return;
        if (e.Button == MouseButtons.Right) { items[i].Menu?.Invoke(this, e.Location); return; }
        if (i != downRow) return;
        downRow = -1;
        if (items[i].Remove != null && RemoveAt(i).Contains(e.Location)) items[i].Remove(); else items[i].Open?.Invoke();
    }
}

// 읽기만 하는 글 — 긁어서 복사할 수 있고 주소를 누르면 열린다. 높이는 글에 맞춘다.
public sealed class Reader : RichTextBox
{
    [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr h, int m, IntPtr w, IntPtr l);
    public Reader()
    {
        ReadOnly = true; BorderStyle = BorderStyle.None; BackColor = UI.Bg; ForeColor = UI.Ink; Font = UI.F; DetectUrls = true; ScrollBars = RichTextBoxScrollBars.None; TabStop = false; Height = UI.Px(20);
        LinkClicked += (s, e) => Disk.OpenUrl(e.LinkText);
        ContentsResized += (s, e) => { int h = e.NewRectangle.Height + UI.Px(4); if (Height != h) { Height = h; Parent?.PerformLayout(); } };
    }
    protected override void WndProc(ref Message m) { if (m.Msg == 0x20A && Parent != null) { SendMessage(Parent.Handle, m.Msg, m.WParam, m.LParam); return; } base.WndProc(ref m); }
}
