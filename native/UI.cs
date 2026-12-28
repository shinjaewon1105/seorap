// 공통 화면 도구 — 색, 글꼴, 글자 단추, 자라는 입력칸, 쌓기, 메뉴, 달력 고르기, 알림 띠.
//
// 색은 몇 개만 쓴다: 글자 셋(검정·회색·옅은 회색), 선, 파랑(고른 것·누를 것), 빨강(지난 것·지우기).
// 상자 테두리와 그림 글자는 쓰지 않는다. 구분은 빈 곳으로 한다.
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;

namespace Seorap;

public static class UI
{
    public static Color C(string hex) => ColorTranslator.FromHtml(hex);
    public static readonly Color Ink = C("#1f2328"), Sub = C("#69707a"), Faint = C("#a0a6af"), Line = C("#e8eaed"), Hover = C("#f3f4f6"), Panel = C("#f7f8f9"),
        Bg = Color.White, Blue = C("#1a73e8"), BlueSoft = C("#eaf2fd"), Red = C("#d3372c");

    public static float Scale = 1f;
    public static int Px(int n) => (int)Math.Round(n * Scale);
    public static Font F, FB, FS, FSB, FT, FTitle;
    public static MainForm Main;

    public static void Init()
    {
        using (var g = Graphics.FromHwnd(IntPtr.Zero)) Scale = g.DpiX / 96f;
        F = new Font("Malgun Gothic", 10f);
        FB = new Font("Malgun Gothic", 10f, FontStyle.Bold);
        FS = new Font("Malgun Gothic", 9f);
        FSB = new Font("Malgun Gothic", 9f, FontStyle.Bold);
        FT = new Font("Malgun Gothic", 12f, FontStyle.Bold);
        FTitle = new Font("Malgun Gothic", 17f, FontStyle.Bold);
    }

    public static void Post(Action a)
    {
        var m = Main;
        if (m == null || m.IsDisposed || !m.IsHandleCreated) return;
        if (m.InvokeRequired) m.BeginInvoke(a); else a();
    }

    // 다른 스레드에서 화면 스레드로 넘겨 돌리고 결과를 기다린다 (자료는 화면 스레드에서만 고친다)
    public static T Call<T>(Func<T> f)
    {
        var m = Main;
        if (m != null && !m.IsDisposed && m.IsHandleCreated && m.InvokeRequired) return (T)m.Invoke(f);
        return f();
    }

    public static void Toast(string msg, string action = null, Action fn = null) => Post(() => Main?.ShowToast(msg, action, fn));

    // ── 그리기 ──
    public static void Text_(Graphics g, string s, Font f, Color c, Rectangle r, TextFormatFlags extra = 0) =>
        TextRenderer.DrawText(g, s, f, r, c, TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine | extra);
    public static void Wrap_(Graphics g, string s, Font f, Color c, Rectangle r) =>
        TextRenderer.DrawText(g, s, f, r, c, TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding | TextFormatFlags.WordBreak | TextFormatFlags.TextBoxControl);
    public static Size Measure(string s, Font f) => TextRenderer.MeasureText(s, f, new Size(int.MaxValue, int.MaxValue), TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding | TextFormatFlags.SingleLine);
    public static int WrapHeight(string s, Font f, int w) => string.IsNullOrEmpty(s) ? 0 : TextRenderer.MeasureText(s, f, new Size(Math.Max(20, w), int.MaxValue), TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding | TextFormatFlags.WordBreak | TextFormatFlags.TextBoxControl).Height;
    public static int LineH(Font f) => TextRenderer.MeasureText("가", f, new Size(1000, 1000), TextFormatFlags.NoPadding).Height;

    public static GraphicsPath Round(RectangleF r, float rad)
    {
        var p = new GraphicsPath();
        float d = Math.Min(rad * 2, Math.Min(r.Width, r.Height));
        if (d <= 0) { p.AddRectangle(r); return p; }
        p.AddArc(r.X, r.Y, d, d, 180, 90); p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90); p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        p.CloseFigure();
        return p;
    }
    public static void Fill(Graphics g, Color c, Rectangle r, int rad)
    {
        var old = g.SmoothingMode; g.SmoothingMode = SmoothingMode.AntiAlias;
        using var b = new SolidBrush(c); using var p = Round(r, rad); g.FillPath(b, p);
        g.SmoothingMode = old;
    }
    // 동그란 체크 — 안 끝낸 것은 빈 동그라미, 끝낸 것은 채운 동그라미에 체크
    public static void Circle(Graphics g, Rectangle r, bool on, bool hover)
    {
        var old = g.SmoothingMode; g.SmoothingMode = SmoothingMode.AntiAlias;
        float w = Px(15) / 10f;
        if (on)
        {
            using var b = new SolidBrush(hover ? Faint : Blue); g.FillEllipse(b, r);
            using var p = new Pen(Color.White, w * 1.15f) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
            g.DrawLines(p, new[] { new PointF(r.X + r.Width * .28f, r.Y + r.Height * .52f), new PointF(r.X + r.Width * .44f, r.Y + r.Height * .67f), new PointF(r.X + r.Width * .73f, r.Y + r.Height * .36f) });
        }
        else
        {
            using var p = new Pen(hover ? Blue : C("#c3c8cf"), w);
            g.DrawEllipse(p, r.X + w / 2, r.Y + w / 2, r.Width - w, r.Height - w);
        }
        g.SmoothingMode = old;
    }

    // ── 창 모양 (윈도우 11) ──
    [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr h, int attr, ref int v, int size);
    public static void Soft(IntPtr h, bool small = true) { int v = small ? 3 : 2; try { DwmSetWindowAttribute(h, 33, ref v, 4); } catch { } }
    public static void WhiteCaption(IntPtr h) { int v = 0xFFFFFF, l = 0xEDEAE8; try { DwmSetWindowAttribute(h, 35, ref v, 4); DwmSetWindowAttribute(h, 34, ref l, 4); } catch { } }

    // ── 메뉴 ──
    // (이름, 할 일) 을 차례로. 이름이 "-" 면 줄, null 은 건너뛴다.
    public static void Menu(Control at, Point p, params (string text, Action fn)[] items) => Menu(at, p, -1, items);
    public static void Menu(Control at, Point p, int mark, params (string text, Action fn)[] items)
    {
        var m = NewMenu();
        for (int i = 0; i < items.Length; i++)
        {
            var (text, fn) = items[i];
            if (text == null) continue;
            if (text == "-") { m.Items.Add(new ToolStripSeparator()); continue; }
            var it = new ToolStripMenuItem(text.Replace("&", "&&")) { Padding = new Padding(Px(4), Px(4), Px(4), Px(4)), Font = i == mark ? FB : F, ForeColor = fn == null ? Faint : text == "삭제" ? Red : Ink, Enabled = fn != null };
            if (fn != null) it.Click += (s, e) => fn();
            m.Items.Add(it);
        }
        m.Closed += (s, e) => m.BeginInvoke(m.Dispose);
        m.Show(at, p);
    }
    public static ContextMenuStrip NewMenu()
    {
        var m = new ContextMenuStrip { Font = F, ShowImageMargin = false, Renderer = new FlatMenu(), BackColor = Bg, ForeColor = Ink, Padding = new Padding(Px(4)), DropShadowEnabled = true };
        m.HandleCreated += (s, e) => Soft(m.Handle);
        return m;
    }
    sealed class FlatMenu : ToolStripProfessionalRenderer
    {
        public FlatMenu() { RoundedEdges = false; }
        protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs e) => e.Graphics.Clear(Bg);
        protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e) { using var p = new Pen(Line); e.Graphics.DrawRectangle(p, 0, 0, e.ToolStrip.Width - 1, e.ToolStrip.Height - 1); }
        protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e) { if (e.Item.Selected && e.Item.Enabled) Fill(e.Graphics, Hover, new Rectangle(Px(2), 0, e.Item.Width - Px(4), e.Item.Height), Px(5)); }
        protected override void OnRenderSeparator(ToolStripSeparatorRenderEventArgs e) { using var p = new Pen(Line); int y = e.Item.Height / 2; e.Graphics.DrawLine(p, Px(8), y, e.Item.Width - Px(8), y); }
        protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e) { e.TextColor = e.Item.ForeColor; base.OnRenderItemText(e); }
    }

    // ── 묻기 ──
    static Form Dialog(string title)
    {
        var f = new Form
        {
            Text = title, FormBorderStyle = FormBorderStyle.FixedDialog, StartPosition = Main != null && Main.Visible ? FormStartPosition.CenterParent : FormStartPosition.CenterScreen, MinimizeBox = false, MaximizeBox = false,
            ShowInTaskbar = false, BackColor = Bg, ForeColor = Ink, Font = F, AutoScaleMode = AutoScaleMode.None, KeyPreview = true, ShowIcon = false,
        };
        f.HandleCreated += (s, e) => WhiteCaption(f.Handle);
        f.KeyDown += (s, e) => { if (e.KeyCode == Keys.Escape) { e.SuppressKeyPress = true; f.Close(); } };
        return f;
    }
    public static T Ask<T>(string title, string text, params (string label, T value, bool primary)[] buttons)
    {
        using var f = Dialog(title);
        int w = Px(420), pad = Px(22);
        var para = new Para(text) { Left = pad, Top = pad, Width = w };
        para.Height = para.FitHeight(w);
        f.Controls.Add(para);
        T result = default;
        int x = pad + w, y = para.Bottom + Px(20);
        foreach (var (label, value, primary) in buttons.Reverse())
        {
            var v = value;
            var b = new Tap(label, () => { result = v; f.DialogResult = DialogResult.OK; }) { Primary = primary };
            b.Size = b.GetPreferredSize(Size.Empty);
            x -= b.Width; b.Location = new Point(x, y); x -= Px(4);
            f.Controls.Add(b);
            if (primary) { f.AcceptButton = b; f.ActiveControl = b; }
        }
        f.ClientSize = new Size(w + pad * 2, y + Px(34) + Px(14));
        f.ShowDialog(Main != null && Main.Visible ? Main : null);
        return result;
    }
    public static bool Confirm(string title, string text, string yes) => Ask(title, text, ("취소", false, false), (yes, true, true));

    public static string Prompt(string title, string hint, string value)
    {
        using var f = Dialog(title);
        int w = Px(420), pad = Px(22);
        var tb = new Box { Hint = hint, Text = value ?? "", Location = new Point(pad, pad), Width = w };
        var line = new Panel { BackColor = Line, Bounds = new Rectangle(pad, tb.Bottom + Px(6), w, 1) };
        string result = null;
        var ok = new Tap("확인", () => { result = tb.Text; f.DialogResult = DialogResult.OK; }) { Primary = true };
        var no = new Tap("취소", () => f.Close());
        ok.Size = ok.GetPreferredSize(Size.Empty); no.Size = no.GetPreferredSize(Size.Empty);
        ok.Location = new Point(pad + w - ok.Width, line.Bottom + Px(16)); no.Location = new Point(ok.Left - no.Width - Px(4), ok.Top);
        f.Controls.AddRange(new Control[] { tb, line, no, ok });
        f.AcceptButton = ok;
        f.ClientSize = new Size(w + pad * 2, ok.Bottom + Px(14));
        f.Shown += (s, e) => { tb.Focus(); tb.SelectAll(); };
        f.ShowDialog(Main != null && Main.Visible ? Main : null);
        return result;
    }

    // 달력 팝업 — 누르면 바로 그 날. Windows 기본 날짜 칸은 불편해서 쓰지 않는다.
    public static string PickDate(Control anchor, string iso, Point? at = null)
    {
        using var f = new Popup();
        var cal = new MiniCal(D.IsIso(iso) ? D.Parse(iso) : D.Today) { Location = new Point(1, 1) };
        f.ClientSize = new Size(cal.Width + 2, cal.Height + 2);
        string result = null;
        cal.Picked += d => { result = D.Iso(d); f.DialogResult = DialogResult.OK; };
        f.Controls.Add(cal);
        f.Place(anchor, at ?? new Point(0, anchor.Height + Px(2)));
        f.ShowDialog(anchor.FindForm());
        return result;
    }
}

// 테두리 없는 작은 창 — 밖을 누르거나 Esc 면 닫힌다
public class Popup : Form
{
    public Popup()
    {
        FormBorderStyle = FormBorderStyle.None; StartPosition = FormStartPosition.Manual; ShowInTaskbar = false; BackColor = UI.Bg; ForeColor = UI.Ink; Font = UI.F; KeyPreview = true; AutoScaleMode = AutoScaleMode.None;
        KeyDown += (s, e) => { if (e.KeyCode == Keys.Escape) { e.SuppressKeyPress = true; Close(); } };
        Deactivate += (s, e) => { if (DialogResult == DialogResult.None && Visible) BeginInvoke(Close); };
        HandleCreated += (s, e) => UI.Soft(Handle);
    }
    protected override CreateParams CreateParams { get { var cp = base.CreateParams; cp.ClassStyle |= 0x20000; return cp; } }     // 그림자
    protected override void OnPaint(PaintEventArgs e) { using var p = new Pen(UI.Line); e.Graphics.DrawRectangle(p, 0, 0, Width - 1, Height - 1); }
    public void Place(Control anchor, Point at)
    {
        var p = anchor.PointToScreen(at);
        var wa = Screen.FromPoint(p).WorkingArea;
        Location = new Point(Math.Clamp(p.X, wa.Left, Math.Max(wa.Left, wa.Right - Width)), p.Y + Height > wa.Bottom ? Math.Max(wa.Top, p.Y - Height - anchor.Height - UI.Px(4)) : p.Y);
    }
}

sealed class MiniCal : Canvas
{
    DateOnly month, sel;
    readonly List<(Rectangle r, DateOnly d)> cells = new();
    Rectangle prev, next, today;
    public event Action<DateOnly> Picked;
    public MiniCal(DateOnly d)
    {
        sel = d; month = new DateOnly(d.Year, d.Month, 1);
        Size = new Size(UI.Px(7 * 36 + 24), UI.Px(44 + 26 + 6 * 34 + 40));
    }
    protected override void OnMouseWheel(MouseEventArgs e) { month = month.AddMonths(e.Delta > 0 ? -1 : 1); Invalidate(); }
    protected override bool IsInputKey(Keys k) => true;
    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        int n = e.KeyCode switch { Keys.Left => -1, Keys.Right => 1, Keys.Up => -7, Keys.Down => 7, _ => 0 };
        if (n != 0) { sel = sel.AddDays(n); month = new DateOnly(sel.Year, sel.Month, 1); Invalidate(); }
        if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; Picked?.Invoke(sel); }
    }
    protected override void Draw(Graphics g)
    {
        g.Clear(UI.Bg);
        cells.Clear();
        int pad = S(12), cw = S(36), ch = S(34);
        UI.Text_(g, month.Year + "년 " + month.Month + "월", UI.FB, UI.Ink, new Rectangle(pad + S(6), S(8), S(160), S(32)));
        next = new Rectangle(Width - pad - S(32), S(8), S(32), S(32)); prev = new Rectangle(next.X - S(34), S(8), S(32), S(32));
        foreach (var (r, t) in new[] { (prev, "‹"), (next, "›") }) { if (r.Contains(Mouse)) UI.Fill(g, UI.Hover, r, S(6)); UI.Text_(g, t, UI.FT, UI.Sub, r, TextFormatFlags.HorizontalCenter); }
        for (int c = 0; c < 7; c++) UI.Text_(g, D.WdKo[c], UI.FS, c == 0 ? UI.Red : UI.Faint, new Rectangle(pad + c * cw, S(44), cw, S(26)), TextFormatFlags.HorizontalCenter);
        var start = month.AddDays(-(int)month.DayOfWeek);
        for (int i = 0; i < 42; i++)
        {
            var d = start.AddDays(i);
            var r = new Rectangle(pad + i % 7 * cw, S(70) + i / 7 * ch, cw, ch);
            cells.Add((r, d));
            var dot = new Rectangle(r.X + (cw - S(30)) / 2, r.Y + (ch - S(30)) / 2, S(30), S(30));
            bool on = d == sel;
            if (on) UI.Fill(g, UI.Blue, dot, S(15)); else if (r.Contains(Mouse)) UI.Fill(g, UI.Hover, dot, S(15));
            UI.Text_(g, d.Day.ToString(), on || d == D.Today ? UI.FB : UI.F, on ? Color.White : d.Month != month.Month ? UI.Faint : d == D.Today ? UI.Blue : i % 7 == 0 ? UI.Red : UI.Ink, r, TextFormatFlags.HorizontalCenter);
        }
        today = new Rectangle(pad, S(70) + 6 * ch + S(4), Width - pad * 2, S(30));
        if (today.Contains(Mouse)) UI.Fill(g, UI.Hover, today, S(6));
        UI.Text_(g, "오늘", UI.F, UI.Blue, today, TextFormatFlags.HorizontalCenter);
    }
    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if (prev.Contains(e.Location)) { month = month.AddMonths(-1); Invalidate(); return; }
        if (next.Contains(e.Location)) { month = month.AddMonths(1); Invalidate(); return; }
        if (today.Contains(e.Location)) { Picked?.Invoke(D.Today); return; }
        foreach (var (r, d) in cells) if (r.Contains(e.Location)) { Picked?.Invoke(d); return; }
    }
}

// ─────────────────────────────── 부품 ───────────────────────────────

// 글자 단추 — 테두리 없이 글자만. 올리면 옅은 회색이 깔린다.
public sealed class Tap : Button
{
    bool on, hover, down;
    public bool Primary, Danger, Quiet, Small, LeftAlign, Big;
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public bool On { get => on; set { if (on != value) { on = value; Invalidate(); } } }
    public Tap(string text, Action click = null)
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
        FlatStyle = FlatStyle.Flat; FlatAppearance.BorderSize = 0; UseMnemonic = false; UseVisualStyleBackColor = false; BackColor = UI.Bg;
        AutoSize = true; Margin = new Padding(0); Cursor = Cursors.Hand; Font = UI.F; Text = text;
        if (click != null) Click += (s, e) => click();
    }
    public override Size GetPreferredSize(Size p) => new(UI.Measure(Text, Big ? UI.FT : Small ? UI.FSB : UI.FB).Width + UI.Px(Small ? 14 : 20), UI.Px(Small ? 26 : 32));
    protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { hover = down = false; Invalidate(); base.OnMouseLeave(e); }
    protected override void OnMouseDown(MouseEventArgs e) { down = true; Invalidate(); base.OnMouseDown(e); }
    protected override void OnMouseUp(MouseEventArgs e) { down = false; Invalidate(); base.OnMouseUp(e); }
    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(Parent?.BackColor ?? UI.Bg);
        var r = new Rectangle(0, 0, Width, Height);
        if (Enabled && (hover || down)) UI.Fill(g, Parent?.BackColor == UI.Panel ? UI.Line : down ? UI.Line : UI.Hover, r, UI.Px(6));
        else if (Focused && ShowFocusCues) UI.Fill(g, UI.Hover, r, UI.Px(6));
        var c = !Enabled ? UI.Faint : Primary ? UI.Blue : Danger ? UI.Red : on ? UI.Ink : Quiet ? UI.Faint : UI.Sub;
        var f = Big ? UI.FT : Small ? (on || Primary ? UI.FSB : UI.FS) : on || Primary ? UI.FB : UI.F;
        if (LeftAlign) { r.X += UI.Px(Small ? 7 : 10); r.Width -= UI.Px(Small ? 14 : 20); }
        UI.Text_(g, Text, f, c, r, LeftAlign ? TextFormatFlags.Left : TextFormatFlags.HorizontalCenter);
    }
}

// 켜고 끄기 — 동그란 체크와 글자
public sealed class Tick : CheckBox
{
    bool hover;
    public Tick(string text)
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
        Text = text; AutoSize = true; Cursor = Cursors.Hand; Margin = new Padding(0); Font = UI.F; UseMnemonic = false;
    }
    public override Size GetPreferredSize(Size p) => new(UI.Measure(Text, UI.F).Width + UI.Px(34), UI.Px(32));
    protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { hover = false; Invalidate(); base.OnMouseLeave(e); }
    protected override void OnPaint(PaintEventArgs e)
    {
        e.Graphics.Clear(Parent?.BackColor ?? UI.Bg);
        int d = UI.Px(18);
        UI.Circle(e.Graphics, new Rectangle(UI.Px(2), (Height - d) / 2, d, d), Checked, hover);
        UI.Text_(e.Graphics, Text, UI.F, Enabled ? (Checked ? UI.Ink : UI.Sub) : UI.Faint, new Rectangle(UI.Px(28), 0, Width - UI.Px(28), Height));
    }
}

// 너비가 정해지면 스스로 높이를 정하는 것
public interface IFit { int FitHeight(int width); }

// 짧은 글 한 줄 — 기본 Label 은 글자 앞에 제멋대로 틈을 둬서 줄이 안 맞는다
public sealed class Word : Control
{
    public int Left_;
    public Word(string text, Font f = null, Color? c = null, int left = 0)
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
        SetStyle(ControlStyles.Selectable, false);
        AutoSize = true; TabStop = false; Font = f ?? UI.F; ForeColor = c ?? UI.Ink; Left_ = left; Text = text;
    }
    public override Size GetPreferredSize(Size p) => new(UI.Measure(Text, Font).Width + UI.Px(Left_) + UI.Px(2), UI.Px(32));
    protected override void OnTextChanged(EventArgs e) { base.OnTextChanged(e); Invalidate(); Parent?.PerformLayout(); }
    protected override void OnForeColorChanged(EventArgs e) { base.OnForeColorChanged(e); Invalidate(); }
    protected override void OnPaint(PaintEventArgs e) { e.Graphics.Clear(Parent?.BackColor ?? UI.Bg); UI.Text_(e.Graphics, Text, Font, ForeColor, new Rectangle(UI.Px(Left_), 0, Width - UI.Px(Left_), Height)); }
}

// 여러 줄 글
public sealed class Para : Control, IFit
{
    public Para(string text, Font f = null, Color? c = null)
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
        SetStyle(ControlStyles.Selectable, false);
        Font = f ?? UI.F; ForeColor = c ?? UI.Ink; Text = text; TabStop = false;
    }
    public int FitHeight(int w) => UI.WrapHeight(Text, Font, w) + UI.Px(2);
    protected override void OnTextChanged(EventArgs e) { base.OnTextChanged(e); Invalidate(); Parent?.PerformLayout(); }
    protected override void OnPaint(PaintEventArgs e) { e.Graphics.Clear(Parent?.BackColor ?? UI.Bg); UI.Wrap_(e.Graphics, Text, Font, ForeColor, new Rectangle(0, 0, Width, Height)); }
}

// 가로 한 줄 — 왼쪽부터 놓고, 오른쪽 것은 오른쪽 끝에, 늘어나는 것 하나가 남는 너비를 쓴다
public sealed class Bar : Panel, IFit
{
    readonly HashSet<Control> right = new();
    Control fill;
    public int Gap = 2, H = 32;
    public Bar() { DoubleBuffered = true; BackColor = UI.Bg; }
    public Bar Add(params Control[] cs) { foreach (var c in cs) Controls.Add(c); return this; }
    public Bar Right_(params Control[] cs) { foreach (var c in cs) { right.Add(c); Controls.Add(c); } return this; }
    public Bar Fill_(Control c) { fill = c; Controls.Add(c); return this; }
    public int FitHeight(int w) => UI.Px(H);
    protected override void OnLayout(LayoutEventArgs e)
    {
        int gap = UI.Px(Gap), x = Padding.Left, rx = ClientSize.Width - Padding.Right, h = ClientSize.Height;
        void Put(Control c, int left, int w) { int ch = c is Box ? c.Height : Math.Min(h, c.AutoSize ? c.GetPreferredSize(Size.Empty).Height : c.Height); c.SetBounds(left, (h - ch) / 2, Math.Max(0, w), ch); }
        var all = Controls.Cast<Control>().Where(c => c.Visible).ToList();
        foreach (var c in all.Where(c => right.Contains(c)).Reverse()) { int w = c.AutoSize ? c.GetPreferredSize(Size.Empty).Width : c.Width; rx -= w; Put(c, rx, w); rx -= gap; }
        foreach (var c in all.Where(c => !right.Contains(c) && c != fill)) { int w = c.AutoSize ? c.GetPreferredSize(Size.Empty).Width : c.Width; w = Math.Min(w, Math.Max(0, rx - x)); Put(c, x, w); x += w + gap; }
        if (fill != null && fill.Visible) Put(fill, x, rx - x);
    }
}

// 위에서 아래로 쌓기 — 너비는 모두 같고 높이는 저마다. 내 높이도 스스로 정한다.
public class Stack : Panel, IFit
{
    bool laying;
    public int Gap;
    public Stack() { DoubleBuffered = true; BackColor = UI.Bg; }
    // 따로 정하지 않은 여백(윈도우 기본값 3)은 위아래만 쓴다 — 왼쪽까지 쓰면 겹쳐 쌓을 때마다 줄이 조금씩 밀린다
    public Stack Add(params Control[] cs) { foreach (var c in cs) { if (c.Margin == new Padding(3)) c.Margin = new Padding(0, 3, 0, 3); Controls.Add(c); } return this; }
    public static T Space<T>(T c, int top, int bottom = 0, int left = 0) where T : Control { c.Margin = new Padding(left, top, 0, bottom); return c; }
    public int FitHeight(int w) { Lay(w, true); return tall; }
    int tall;
    void Lay(int w, bool place)
    {
        laying = true;
        int y = Padding.Top, iw = w - Padding.Horizontal;
        foreach (Control c in Controls)
        {
            if (!Shown_(c)) continue;
            y += UI.Px(c.Margin.Top);
            int cw = Math.Max(10, iw - UI.Px(c.Margin.Left)), h;
            if (c is GrowBox gb) { if (c.Width != cw) c.Width = cw; gb.Fit(); h = c.Height; }
            else if (c is IFit f) h = f.FitHeight(cw);
            else if (c.AutoSize) { var p = c.GetPreferredSize(Size.Empty); h = p.Height; cw = Math.Min(cw, p.Width); }
            else h = c.Height;
            if (place) c.SetBounds(Padding.Left + UI.Px(c.Margin.Left), y, cw, h);
            y += h + UI.Px(c.Margin.Bottom) + UI.Px(Gap);
        }
        tall = y + Padding.Bottom;
        laying = false;
    }
    // 부모가 아직 안 보여도 스스로 보이게 해 둔 것인지 (Control.Visible 은 부모까지 따진다)
    static readonly System.Reflection.MethodInfo getState = typeof(Control).GetMethod("GetState", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
    static bool Shown_(Control c) { try { return getState != null ? (bool)getState.Invoke(c, new object[] { Enum.ToObject(getState.GetParameters()[0].ParameterType, 2) }) : c.Visible; } catch { return c.Visible; } }
    protected override void OnLayout(LayoutEventArgs e)
    {
        if (laying || Width <= 0) return;
        Lay(Width, true);
        if (Height != tall) { Height = tall; if (Parent is Stack or Page) Parent.PerformLayout(); }
    }
}

// 가운데 한 기둥으로 쌓은 것을 위아래로 넘겨 보는 쪽
public class Page : Panel
{
    public readonly Stack Col = new();
    public int MaxW = 720;
    int scroll;
    readonly Thumb thumb = new();
    public Page()
    {
        SetStyle(ControlStyles.ResizeRedraw, true);
        DoubleBuffered = true; BackColor = UI.Bg; Col.Padding = new Padding(0, UI.Px(12), 0, UI.Px(60));
        Controls.Add(Col);
    }
    int Max => Math.Max(0, Col.Height - ClientSize.Height);
    protected override void OnLayout(LayoutEventArgs e)
    {
        int w = Math.Min(UI.Px(MaxW), ClientSize.Width - UI.Px(48));
        if (w < 50) return;
        if (Col.Width != w) Col.Width = w;
        int h = Col.FitHeight(w);
        if (Col.Height != h) Col.Height = h;
        scroll = Math.Clamp(scroll, 0, Max);
        Col.Location = new Point((ClientSize.Width - w) / 2, -scroll);
        Invalidate();
    }
    public void ScrollTo(int y) { y = Math.Clamp(y, 0, Max); if (y == scroll) return; scroll = y; Col.Top = -scroll; Invalidate(); Update(); }
    public void Top_() => ScrollTo(0);
    protected override void OnMouseWheel(MouseEventArgs e) { ScrollTo(scroll - e.Delta * UI.Px(60) / 120); if (e is HandledMouseEventArgs h) h.Handled = true; }
    // 글을 쓰는 줄이 화면 밖으로 나가면 따라간다
    public void Reveal(Control c, int y, int h)
    {
        var p = PointToClient(c.PointToScreen(new Point(0, y)));
        if (p.Y < UI.Px(8)) ScrollTo(scroll + p.Y - UI.Px(8));
        else if (p.Y + h > ClientSize.Height - UI.Px(16)) ScrollTo(scroll + p.Y + h - ClientSize.Height + UI.Px(16));
    }
    protected override Point ScrollToControl(Control c) => DisplayRectangle.Location;
    protected override void OnPaint(PaintEventArgs e) { base.OnPaint(e); thumb.Draw(e.Graphics, ClientSize, scroll, Col.Height); }
    protected override void OnMouseDown(MouseEventArgs e) { if (!thumb.Down(e.Location, scroll)) Focus(); base.OnMouseDown(e); }
    protected override void OnMouseMove(MouseEventArgs e) { if (thumb.Move(e.Location, ClientSize.Height, Col.Height) is int y) ScrollTo(y); base.OnMouseMove(e); }
    protected override void OnMouseUp(MouseEventArgs e) { thumb.Up(); base.OnMouseUp(e); }
}

// 가는 넘김 막대 — 끌 수도 있다
public sealed class Thumb
{
    Rectangle r; bool drag; int fromY, fromScroll;
    public void Draw(Graphics g, Size view, int scroll, int content)
    {
        r = Rectangle.Empty;
        if (content <= view.Height || view.Height < 20) return;
        int h = Math.Max(UI.Px(36), (int)((long)view.Height * view.Height / content));
        int y = (int)((long)(view.Height - h) * scroll / Math.Max(1, content - view.Height));
        r = new Rectangle(view.Width - UI.Px(10), y, UI.Px(10), h);
        UI.Fill(g, drag ? UI.Faint : UI.C("#d5d9de"), new Rectangle(view.Width - UI.Px(7), y + 2, UI.Px(4), h - 4), UI.Px(2));
    }
    public bool Down(Point p, int scroll) { if (!r.Contains(p)) return false; drag = true; fromY = p.Y; fromScroll = scroll; return true; }
    public int? Move(Point p, int view, int content) => drag && view > r.Height ? fromScroll + (int)((long)(p.Y - fromY) * (content - view) / (view - r.Height)) : null;
    public bool Up() { bool was = drag; drag = false; return was; }
    public bool Over(Point p) => r.Contains(p);
}

// 한 줄 입력 — 흐린 안내 글을 커서가 있어도 보여 준다 (기본 PlaceholderText 는 커서가 오면 사라진다)
public class Box : TextBox
{
    public string Hint = "";
    public Func<bool> Pasting;              // 그림이나 여러 줄을 붙일 때 먼저 묻는다. true 면 거기서 처리한 것
    protected bool composing;
    [DllImport("user32.dll")] protected static extern IntPtr SendMessage(IntPtr h, int m, IntPtr w, IntPtr l);
    [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr h, int m, IntPtr w, ref RECT l);
    struct RECT { public int L, T, R, B; }
    public Box() { BorderStyle = BorderStyle.None; Font = UI.F; ForeColor = UI.Ink; BackColor = UI.Bg; }
    protected override void WndProc(ref Message m)
    {
        if (m.Msg == 0x302 && Pasting?.Invoke() == true) return;
        if (m.Msg == 0x10D) { composing = true; Invalidate(); }
        if (m.Msg == 0x10E) { composing = false; Invalidate(); }
        base.WndProc(ref m);
        if (m.Msg != 0xF || TextLength > 0 || composing || string.IsNullOrEmpty(Hint)) return;
        var r = new RECT();
        if (Multiline) SendMessage(Handle, 0xB2, IntPtr.Zero, ref r);
        using var g = Graphics.FromHwnd(Handle);
        TextRenderer.DrawText(g, Hint, Font, new Rectangle(r.L, r.T, Math.Max(0, ClientSize.Width - r.L), ClientSize.Height), UI.Faint, TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis | (Multiline ? TextFormatFlags.Top : TextFormatFlags.VerticalCenter) | TextFormatFlags.SingleLine);
    }
    protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); SendMessage(Handle, 0xD3, new IntPtr(3), IntPtr.Zero); }
    protected override void OnFontChanged(EventArgs e) { base.OnFontChanged(e); if (IsHandleCreated) SendMessage(Handle, 0xD3, new IntPtr(3), IntPtr.Zero); }
    int lastLen;
    protected override void OnTextChanged(EventArgs e) { if ((lastLen == 0) != (TextLength == 0)) Invalidate(); lastLen = TextLength; base.OnTextChanged(e); }
    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Handled) return;
        if (e.Control && e.KeyCode == Keys.V && Pasting?.Invoke() == true) e.SuppressKeyPress = true;
        if (e.Control && e.KeyCode == Keys.Back && !ReadOnly)
        {
            // Ctrl+Backspace 는 낱말 하나 지우기 (기본은 네모 글자가 들어간다)
            e.SuppressKeyPress = true;
            if (SelectionLength == 0)
            {
                int end = SelectionStart, i = end;
                while (i > 0 && char.IsWhiteSpace(Text[i - 1])) i--;
                while (i > 0 && !char.IsWhiteSpace(Text[i - 1])) i--;
                Select(i, end - i);
            }
            SelectedText = "";
        }
    }
}

// 줄 수만큼 자라는 입력칸 — MaxLines 를 넘으면 그때부터 안에서 넘긴다. 위쪽 줄이 가려지지 않는다.
public sealed class GrowBox : Box
{
    public int MinLines = 1, MaxLines = 10;
    public bool OneParagraph;                // 제목처럼 줄바꿈 없이 길면 접히기만 하는 칸
    public event Action Grew;
    bool bar, fitting;
    [DllImport("user32.dll")] static extern bool ShowScrollBar(IntPtr h, int bar, bool show);
    public GrowBox() { Multiline = true; AcceptsReturn = true; WordWrap = true; }
    public int LineCount => IsHandleCreated ? (int)SendMessage(Handle, 0xBA, IntPtr.Zero, IntPtr.Zero) : Math.Max(1, Lines.Length);
    protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); bar = false; Fit(); }
    public void Fit()
    {
        if (fitting || Width < 10) return;
        fitting = true;
        int n = LineCount, lh = UI.LineH(Font), want = Math.Clamp(n, MinLines, MaxLines) * lh + UI.Px(2);
        bool need = n > MaxLines, grew = Height != want;
        if (IsHandleCreated && need != bar) { bar = need; ShowScrollBar(Handle, 1, need); }
        if (grew) Height = want;
        if (IsHandleCreated && !need && (grew || SendMessage(Handle, 0xCE, IntPtr.Zero, IntPtr.Zero) != IntPtr.Zero)) SendMessage(Handle, 0xB6, IntPtr.Zero, new IntPtr(-n));   // 다 들어가면 첫 줄부터 보이게
        fitting = false;
        if (grew) Grew?.Invoke();
    }
    // 커서가 있는 줄 (이 칸 안에서의 자리)
    public (int y, int h) Caret()
    {
        int line = (int)SendMessage(Handle, 0xC9, new IntPtr(-1), IntPtr.Zero), first = (int)SendMessage(Handle, 0xCE, IntPtr.Zero, IntPtr.Zero), lh = UI.LineH(Font);
        return ((line - first) * lh, lh);
    }
    protected override void OnTextChanged(EventArgs e) { base.OnTextChanged(e); Fit(); }
    protected override void OnSizeChanged(EventArgs e) { base.OnSizeChanged(e); Fit(); }
    protected override void OnKeyDown(KeyEventArgs e) { if (OneParagraph && e.KeyCode == Keys.Enter) e.SuppressKeyPress = true; base.OnKeyDown(e); }
    protected override void WndProc(ref Message m)
    {
        if (m.Msg == 0x20A && !bar && Parent != null) { SendMessage(Parent.Handle, m.Msg, m.WParam, m.LParam); return; }     // 넘길 것이 없으면 바깥 쪽을 넘긴다
        base.WndProc(ref m);
    }
}

// 스크롤되는 그림판 — 칸이 수백 개여도 컨트롤 하나로 그린다(빠르고 가볍다).
public abstract class Canvas : Control
{
    protected int ScrollY;
    protected int ContentHeight;
    protected Point Mouse = new(-1, -1);
    protected readonly Thumb thumb = new();
    protected bool Dragged;                  // 이번에 누른 것은 넘김 막대였다
    protected Canvas()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
        BackColor = UI.Bg;
        TabStop = true;
    }
    protected static int S(int px) => UI.Px(px);
    protected int MaxScroll => Math.Max(0, ContentHeight - Height);
    public void ScrollTo(int y) { ScrollY = Math.Clamp(y, 0, MaxScroll); Invalidate(); }
    protected override void OnMouseWheel(MouseEventArgs e) { ScrollTo(ScrollY - e.Delta * S(60) / 120); OnMouseMove(e); }
    protected override void OnMouseMove(MouseEventArgs e)
    {
        if (thumb.Move(e.Location, Height, ContentHeight) is int y) { ScrollTo(y); return; }
        Mouse = e.Location; Invalidate(); base.OnMouseMove(e);
    }
    protected override void OnMouseLeave(EventArgs e) { Mouse = new(-1, -1); Invalidate(); base.OnMouseLeave(e); }
    protected override void OnMouseDown(MouseEventArgs e) { Focus(); Dragged = e.Button == MouseButtons.Left && thumb.Down(e.Location, ScrollY); base.OnMouseDown(e); }
    protected override void OnMouseUp(MouseEventArgs e) { thumb.Up(); base.OnMouseUp(e); }
    protected override void OnPaint(PaintEventArgs e)
    {
        if (ScrollY > MaxScroll) ScrollY = MaxScroll;
        Draw(e.Graphics);
        thumb.Draw(e.Graphics, Size, ScrollY, ContentHeight);
    }
    protected abstract void Draw(Graphics g);
}

// 아래쪽에 잠깐 뜨는 알림 띠
public sealed class ToastBar : Control
{
    string text = "", action; Action fn; bool hover;
    Rectangle act;
    readonly System.Windows.Forms.Timer timer = new();
    static readonly Color Dark = UI.C("#2b2f35"), Soft = UI.C("#8ab8ff");
    public ToastBar()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint, true);
        Visible = false;
        timer.Tick += (s, e) => { if (hover) return; timer.Stop(); Visible = false; };
    }
    public void Pop(string msg, string actionText, Action f)
    {
        text = msg; action = actionText; fn = f; hover = false;
        AccessibleName = msg;
        int max = Math.Max(UI.Px(200), Parent.ClientSize.Width - UI.Px(60));
        int w = UI.Measure(msg, UI.F).Width + UI.Px(36) + (action != null ? UI.Measure(action, UI.FB).Width + UI.Px(28) : 0);
        Size = new Size(Math.Min(w, max), UI.Px(42));
        Place(); Visible = true; BringToFront(); Invalidate();
        timer.Stop(); timer.Interval = action != null ? 8000 : 3500; timer.Start();
    }
    public Func<int> Lift = () => 0;           // 화면 아래에서 비켜 갈 높이
    public void Place() { if (Parent != null) Location = new Point((Parent.ClientSize.Width - Width) / 2, Parent.ClientSize.Height - Height - Math.Max(UI.Px(24), Lift())); }
    public bool Act() { if (!Visible || fn == null) return false; var f = fn; fn = null; Visible = false; f(); return true; }
    protected override void OnMouseEnter(EventArgs e) { hover = true; base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { hover = false; base.OnMouseLeave(e); }
    protected override void OnMouseMove(MouseEventArgs e) { Cursor = act.Contains(e.Location) ? Cursors.Hand : Cursors.Default; base.OnMouseMove(e); }
    protected override void OnMouseUp(MouseEventArgs e) { base.OnMouseUp(e); if (act.Contains(e.Location)) Act(); else Visible = false; }
    protected override void OnPaint(PaintEventArgs e)
    {
        e.Graphics.Clear(UI.Bg);
        UI.Fill(e.Graphics, Dark, new Rectangle(0, 0, Width, Height), UI.Px(10));
        int aw = action != null ? UI.Measure(action, UI.FB).Width + UI.Px(28) : 0;
        act = action != null ? new Rectangle(Width - aw - UI.Px(6), 0, aw + UI.Px(6), Height) : Rectangle.Empty;
        UI.Text_(e.Graphics, text, UI.F, Color.White, new Rectangle(UI.Px(18), 0, Width - UI.Px(36) - aw, Height));
        if (action != null) UI.Text_(e.Graphics, action, UI.FB, Soft, act, TextFormatFlags.HorizontalCenter);
    }
}
