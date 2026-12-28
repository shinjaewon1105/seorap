// 채팅 화면 — 가운데 한 기둥. 입력칸은 줄 수만큼 자라고(10줄부터 안에서 넘김), 대화는 기록으로 남는다.
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace Seorap;

public sealed class ChatScreen : Panel
{
    readonly ChatLog log = new();
    readonly SlimBar slim;
    readonly GrowBox input = new() { MaxLines = 10, BackColor = UI.Panel, Hint = "말로 적어 주세요", AccessibleName = "말로 적기" };
    readonly FoundList found = new() { Visible = false, Head = "찾은 과제" };
    readonly Rows files = new();
    readonly Bar bar = new() { H = 32 };
    readonly Tap send, stop, undo;
    readonly Word status = new("", UI.FS, UI.Faint);
    readonly List<JsonObject> history = new();
    readonly List<Found> candidates = new();
    readonly HashSet<string> pasted = new(StringComparer.OrdinalIgnoreCase);     // 붙여넣은 그림 — 읽을 것
    readonly ChatTools tools = new();
    readonly System.Windows.Forms.Timer clock = new() { Interval = 1000 };
    Rectangle field;
    DateTime started; string doing;
    CancellationTokenSource cts;
    static string TempDir => Path.Combine(Store.DataDir, "임시");

    public ChatScreen()
    {
        DoubleBuffered = true; BackColor = UI.Bg; AllowDrop = true;
        SetStyle(ControlStyles.ResizeRedraw, true);
        send = new Tap("보내기", () => Send(input.Text.Trim())) { Primary = true };
        stop = new Tap("멈추기", () => cts?.Cancel()) { Visible = false };
        undo = new Tap("되돌리기", () => { Show_(tools.UndoLast()); }) { Quiet = true, Visible = false };
        bar.Add(new Tap("파일", PickFiles) { Quiet = true }, new Tap("브리핑", () => Send("브리핑")) { Quiet = true }, new Tap("새 대화", NewTalk) { Quiet = true }, undo).Right_(status, stop, send);
        slim = new SlimBar(log);
        Controls.AddRange(new Control[] { slim, log, found, files, input, bar });
        log.Pick = Choose;
        input.KeyDown += (s, e) => { if (e.KeyCode == Keys.Enter && !e.Shift && !e.Control) { e.SuppressKeyPress = true; Send(input.Text.Trim()); } };
        input.Pasting = PasteImage;
        input.Grew += PerformLayout;
        foreach (Control c in new Control[] { this, log, input })
        {
            c.AllowDrop = true;
            c.DragEnter += (s, e) => e.Effect = e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None;
            c.DragDrop += (s, e) => { if (e.Data.GetData(DataFormats.FileDrop) is string[] p) { tools.AddPending(p); input.Focus(); } };
        }
        found.Take = Take; found.Drop = f => { candidates.Remove(f); found.Set(candidates); };
        found.TakeAll = l => { foreach (var f in l) Take(f, null); };
        found.DropAll = l => { candidates.Clear(); found.Set(candidates); };
        tools.PendingChanged += PaintFiles;
        clock.Tick += (s, e) => status.Text = doing + " " + (int)(DateTime.Now - started).TotalSeconds + "초";
        try { if (Directory.Exists(TempDir)) foreach (var f in Directory.GetFiles(TempDir)) if (File.GetLastWriteTime(f) < DateTime.Now.AddDays(-7)) File.Delete(f); } catch { }
        ChatHistory.Load();
        // 앞선 대화도 이어서 알아듣게
        int from = ChatHistory.All.FindLastIndex(s => s.Kind == "cut") + 1;
        foreach (var s in ChatHistory.All.Skip(from).TakeLast(12)) Remember(s.Who == "me" ? "user" : "assistant", s.Text);
    }
    void Remember(string role, string text)
    {
        if (history.Count > 0 && (string)history[^1]["role"] == role) history[^1]["content"] = (string)history[^1]["content"] + "\n" + text;
        else history.Add(new JsonObject { ["role"] = role, ["content"] = text });
        if (history.Count > 24) history.RemoveRange(0, history.Count - 24);
    }

    protected override void OnLayout(LayoutEventArgs e)
    {
        int W = ClientSize.Width, H = ClientSize.Height;
        if (W < 100 || H < 100) return;
        int w = Math.Min(UI.Px(760), W - UI.Px(48)), x = (W - w) / 2, pad = UI.Px(16), y = H - UI.Px(8) - UI.Px(32);
        bar.SetBounds(x, y, w, UI.Px(32));
        int iw = w - pad * 2; if (input.Width != iw) input.Width = iw;
        int fh = input.Height + UI.Px(22);
        y -= fh + UI.Px(4);
        field = new Rectangle(x, y, w, fh);
        input.Location = new Point(x + pad, y + UI.Px(11));
        if (files.FitHeight(w) is > 0 and var ph) { y -= ph + UI.Px(6); files.SetBounds(x, y, w, ph); }
        if (found.Count > 0) { int h = found.FitHeight(w); y -= h + UI.Px(8); found.SetBounds(x, y, w, h); }
        var size = new Size(W + SystemInformation.VerticalScrollBarWidth, Math.Max(UI.Px(40), y - UI.Px(8)));
        bool end = log.Size != size && log.AtEnd;                            // 맨 아래를 보고 있었으면 입력칸이 자라도 마지막 말이 가려지지 않게 따라간다
        log.View = W;                                                        // 글칸에 딸린 굵은 막대는 창 밖으로 밀어 두고, 다른 화면과 같은 가는 막대를 쓴다
        log.SetBounds(0, 0, size.Width, size.Height);
        if (end) log.ToEnd();
        slim.SetBounds(W - UI.Px(10), 0, UI.Px(10), log.Height); slim.Sync();
        Invalidate(); UI.Main?.PlaceToast();
    }
    public int Foot => Height - log.Height;                                  // 대화 아래 입력칸 쪽의 높이 — 알림이 입력칸을 가리지 않게
    protected override void OnPaint(PaintEventArgs e) { base.OnPaint(e); UI.Fill(e.Graphics, UI.Panel, field, UI.Px(12)); }
    protected override void OnMouseDown(MouseEventArgs e) { base.OnMouseDown(e); if (field.Contains(e.Location)) input.Focus(); }

    bool shown;
    public void FocusInput()
    {
        if (!shown) { shown = true; PerformLayout(); log.Fill_(ChatHistory.All.TakeLast(120)); }
        log.Tips();
        input.Focus(); Ai.Warm();
    }
    // 다른 화면에서 넘겨받은 글이나 그림
    public void Give(string text, bool image) { if (image) { PasteImage(); Send(""); } else Send(text); }

    void NewTalk()
    {
        cts?.Cancel();
        history.Clear(); tools.Clear(); candidates.Clear(); found.Set(candidates);
        if (ChatHistory.All.Count > 0 && ChatHistory.All[^1].Kind != "cut") { var c = new Say("", "cut"); ChatHistory.Add(new[] { c }); log.Put(c); }
        input.Focus();
    }

    // ── 파일과 그림 ──
    void PickFiles()
    {
        using var d = new OpenFileDialog { Multiselect = true, Title = "과제에 붙일 파일 고르기" };
        if (d.ShowDialog(UI.Main) == DialogResult.OK) { tools.AddPending(d.FileNames); input.Focus(); }
    }
    bool PasteImage()
    {
        if (!Clipboard.ContainsImage() || Clipboard.ContainsText()) return false;
        using var img = Clipboard.GetImage();
        Directory.CreateDirectory(TempDir);
        var p = Path.Combine(TempDir, "붙인 그림 " + DateTime.Now.ToString("HHmmss") + ".png");
        img.Save(p, ImageFormat.Png);
        pasted.Add(p); tools.AddPending(new[] { p });
        return true;
    }
    void PaintFiles()
    {
        var l = tools.Pending;
        files.Set(l.Take(5).Select((p, i) => new Rows.Item
        {
            Text = (l.Count > 1 ? (i + 1) + ". " : "") + Path.GetFileName(p), Sub = pasted.Contains(p) ? "읽어서 과제를 찾을게요" : i == 4 && l.Count > 5 ? "그 밖에 " + (l.Count - 5) + "개" : Path.GetFileName(Path.GetDirectoryName(p)),
            Remove = () => tools.RemovePending(p),
        }));
        input.Hint = l.Count == 0 ? "말로 적어 주세요" : l.All(pasted.Contains) ? "Enter 를 누르면 읽을게요" : "어느 과제에 붙일까요?";
        input.Invalidate();
        PerformLayout();
    }

    // ── 말하기 ──
    void Show_(List<Say> l) { ChatHistory.Add(l); foreach (var s in l) log.Put(s); Remember("assistant", string.Join("\n", l.Select(s => s.Text))); undo.Visible = tools.Undo.Count > 0; bar.PerformLayout(); }

    // "어느 것을 지울까요?" 아래의 줄을 눌렀을 때. 물음이 이미 끝났으면 false — 그때는 그 과제를 연다
    bool Choose(string id)
    {
        if (cts != null || !tools.Waiting(id) || Store.Get(id) is not { } ev) return false;
        var me = new Say(Act.Name(ev)) { Who = "me" };
        ChatHistory.Add(new[] { me }); log.Put(me); Remember("user", me.Text);
        if (tools.Choose(id) is { } r) Show_(r);
        input.Focus();
        return true;
    }

    static readonly Regex AttachWords = new(@"붙여|첨부|넣어|에\s*추가"), ReadWords = new(@"읽|찾아|뭐라|정리|과제\s*(?:있|좀|뽑)|추려|뽑아");
    async void Send(string q)
    {
        if (cts != null) return;
        var images = tools.Pending.Where(p => pasted.Contains(p) || (Disk.IsImage(p) && ReadWords.IsMatch(q))).ToList();
        if (AttachWords.IsMatch(q)) images.Clear();
        if (q.Length == 0 && images.Count == 0)
        {
            if (tools.Pending.Count > 0) { if (tools.Pending.All(Disk.IsImage)) images = tools.Pending.ToList(); else { UI.Toast("어느 과제에 붙일지 적어 주세요"); return; } }
            else return;
        }
        input.Clear();
        var me = new Say(q.Length > 0 ? q : "(그림)") { Who = "me" };
        ChatHistory.Add(new[] { me }); log.Put(me); Remember("user", q.Length > 0 ? q.Truncate(800) : "(그림을 붙였다)");
        tools.LastUser = q;
        if (images.Count == 0 && !Extract.LooksLong(q) && tools.Fast(q) is { } fast) { Show_(fast); return; }

        cts = new CancellationTokenSource(); var token = cts.Token;
        Busy(true);
        try
        {
            if (images.Count > 0 || Extract.LooksLong(q))
            {
                doing = images.Count > 0 ? "그림을 읽고 있어요" : "글을 읽고 있어요"; clock_();
                var l = new List<Found>();
                foreach (var p in images) { var bytes = Shrink(p); l.AddRange(await Task.Run(() => Extract.FromImage(bytes, D.Today, "채팅", null, token), token)); }
                if (images.Count == 0) l = await Task.Run(() => Extract.FromText(q, D.Today, "채팅", null, token), token);
                foreach (var p in images) { pasted.Remove(p); tools.Pending.Remove(p); }
                PaintFiles();
                Offer(l);
            }
            else
            {
                doing = "생각하고 있어요"; clock_();
                var sys = tools.SystemPrompt();
                var msgs = history.Select(m => (JsonObject)m.DeepClone()).ToList();
                var plan = await Task.Run(() => Ai.Plan(msgs, sys, token), token);
                Show_(await tools.Execute(plan));
            }
        }
        catch (OperationCanceledException) { Show_(new() { new Say("멈췄어요.") }); }
        catch (Exception e) { Show_(new() { new Say(e.Message, "warn") }); }
        finally { cts.Dispose(); cts = null; Busy(false); }
    }
    void clock_() { status.Text = doing; bar.PerformLayout(); }
    void Busy(bool on)
    {
        started = DateTime.Now; clock.Enabled = on;
        if (!on) status.Text = "";
        send.Visible = !on; stop.Visible = on; bar.PerformLayout();
        if (Visible) input.Focus();
    }
    // 큰 캡처는 줄여서 보낸다 (글자는 읽을 만큼 남기고)
    static byte[] Shrink(string p)
    {
        using var fs = new MemoryStream(File.ReadAllBytes(p)); using var img = Image.FromStream(fs);
        double k = Math.Min(1, 1800.0 / Math.Max(img.Width, img.Height));
        using var b = new Bitmap(Math.Max(1, (int)(img.Width * k)), Math.Max(1, (int)(img.Height * k)));
        using (var g = Graphics.FromImage(b)) { g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic; g.Clear(Color.White); g.DrawImage(img, 0, 0, b.Width, b.Height); }
        using var ms = new MemoryStream(); b.Save(ms, ImageFormat.Png); return ms.ToArray();
    }
    void Offer(List<Found> l)
    {
        var fresh = l.Where(f => f.Date == null || Act.Same(f.Title, f.Date) == null).ToList();
        int had = l.Count - fresh.Count, past = fresh.RemoveAll(f => f.Date != null && D.DaysLeft(f.Date) < 0);
        candidates.Clear(); candidates.AddRange(fresh); found.Set(candidates);
        var note = (had > 0 ? " " + had + "개는 이미 있어요." : "") + (past > 0 ? " 이미 지난 " + past + "개는 뺐어요." : "") + (Extract.LastError != null ? " AI 를 못 써서 규칙으로만 찾았어요 (" + Extract.LastError + ")." : "");
        Show_(new() { new Say(fresh.Count > 0 ? fresh.Count + "개를 찾았어요. 누르면 들어가요." + note : (had > 0 ? "모두 이미 들어 있어요." : "날짜가 있는 할 일을 못 찾았어요.") + (past > 0 ? " 이미 지난 " + past + "개는 뺐어요." : "")) });
    }
    Ev Take(Found f, string date)
    {
        bool had = Act.Same(f.Title, date ?? f.Date) != null;
        var ev = Finds.Take(f, date, true);
        candidates.Remove(f); found.Set(candidates);
        if (ev == null) return null;
        tools.Touched(ev);
        if (!had) tools.Push(new Keep().Made(ev), Act.Name(ev) + " 넣은 것");
        Show_(new() { new Say((had ? "이미 있어요 — " : f.IsEvent ? "일정에 넣었어요 — " : "넣었어요 — ") + ChatTools.Nice(ev), had ? "say" : "did", ev) });
        return ev;
    }
}

// 대화 글 — 긁어서 복사할 수 있다. 과제 이름이 든 줄은 누르면 그 과제가 열린다.
public sealed class ChatLog : RichTextBox
{
    readonly List<(int a, int b, Say say)> links = new();
    public Func<string, bool> Pick;            // 고르는 줄을 눌렀다
    [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr h, int m, IntPtr w, IntPtr l);
    [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr h, int m, IntPtr w, ref RECT l);
    [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr h, int m, IntPtr w, ref PF2 l);
    [DllImport("user32.dll")] static extern bool HideCaret(IntPtr h);
    struct RECT { public int L, T, R, B; }
    [StructLayout(LayoutKind.Sequential)]
    struct PF2
    {
        public int Size; public uint Mask; public short Numbering, Effects; public int StartIndent, RightIndent, Offset; public short Alignment, TabCount;
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 32)] public int[] Tabs;
        public int Before, After, Line; public short Style; public byte Rule, Outline; public short ShadeW, ShadeS, NumStart, NumStyle, NumTab, BorderSpace, BorderWidth, Borders;
    }
    public ChatLog()
    {
        ReadOnly = true; BorderStyle = BorderStyle.None; BackColor = UI.Bg; Font = UI.F; DetectUrls = true; ScrollBars = RichTextBoxScrollBars.Vertical; TabStop = false; AccessibleName = "대화";
        LinkClicked += (s, e) => Disk.OpenUrl(e.LinkText);
        ContextMenuStrip = UI.NewMenu();
        ContextMenuStrip.Items.Add("복사", null, (s, e) => { if (SelectionLength > 0) Copy(); });
        ContextMenuStrip.Items.Add("기록 모두 지우기", null, (s, e) => { ChatHistory.Clear(); links.Clear(); Clear(); lastWho = null; Tips(); });
    }
    public int View;                           // 보이는 너비 (막대는 이 밖에 있다)
    protected override void OnSizeChanged(EventArgs e) { base.OnSizeChanged(e); Center(); }
    protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); Center(); }
    void Center()
    {
        if (!IsHandleCreated || View < 100) return;
        int w = Math.Min(UI.Px(740), View - UI.Px(60)), x = (View - w) / 2;
        var r = new RECT { L = x, T = UI.Px(16), R = x + w, B = ClientSize.Height };
        SendMessage(Handle, 0xB3, IntPtr.Zero, ref r);
    }
    public void Fill_(IEnumerable<Say> l)
    {
        SendMessage(Handle, 0xB, IntPtr.Zero, IntPtr.Zero);
        foreach (var s in l) Put(s, false);
        SendMessage(Handle, 0xB, new IntPtr(1), IntPtr.Zero); Invalidate();
        Bottom_();
    }
    [DllImport("user32.dll")] static extern bool GetScrollInfo(IntPtr h, int bar, ref SI si);
    struct SI { public int Size, Mask, Min, Max, Page, Pos, Track; }
    // 지금 맨 아래를 보고 있나
    public bool AtEnd
    {
        get
        {
            if (!IsHandleCreated || TextLength == 0) return false;
            var si = new SI { Size = Marshal.SizeOf<SI>(), Mask = 0x17 };
            return !GetScrollInfo(Handle, 1, ref si) || si.Max <= si.Page || si.Pos + si.Page >= si.Max - UI.Px(24);
        }
    }
    public void ToEnd() => SendMessage(Handle, 0x115, new IntPtr(7), IntPtr.Zero);      // 긁어 둔 글은 그대로 둔다
    void Bottom_() { SelectionStart = TextLength; ScrollToCaret(); SendMessage(Handle, 0x115, new IntPtr(7), IntPtr.Zero); }
    // 아직 나눈 말이 없을 때만 무엇을 할 수 있는지 흐리게 적어 둔다
    bool tips;
    public void Tips()
    {
        if (TextLength > 0) return;
        foreach (var s in new[] { "금요일까지 물리 보고서", "긴 공지나 캡처를 붙여 넣으면 과제를 찾아요", "파일을 끌어다 놓고 어느 과제에 붙일지 적어요", "이번 주에 뭐 남았어?" }) Line_(s, UI.F, UI.Faint, 6, 0);
        tips = true;
    }
    string lastWho;
    public void Put(Say s, bool scroll = true)
    {
        if (tips) { tips = false; Clear(); }
        if (s.Kind == "cut") { if (TextLength > 0) Line_("새 대화", UI.FS, UI.Faint, 20, 4, true); lastWho = null; if (scroll) Bottom_(); return; }
        bool turn = s.Who != lastWho; lastWho = s.Who;
        int a = TextLength;
        if (s.Who == "me") Line_(s.Text.Replace("\r\n", "\n").Trim(), UI.FB, UI.Ink, 20, 2);
        else if (s.Kind == "head") Line_(s.Text, UI.FSB, UI.Faint, turn ? 4 : 10, 0);
        else Line_(s.Text, UI.F, s.Kind == "warn" ? UI.Red : UI.Ink, turn ? 2 : 0, 0);
        if (s.Ev != null || s.File != null) links.Add((a, TextLength, s));
        if (scroll) Bottom_();
    }
    void Line_(string text, Font f, Color c, int before, int after, bool center = false)
    {
        SelectionStart = TextLength; SelectionLength = 0;
        SelectionFont = f; SelectionColor = c;
        var p = new PF2 { Size = Marshal.SizeOf<PF2>(), Mask = 0x40 | 0x80 | 0x100 | 0x8, Before = before * 15, After = after * 15, Line = 27, Rule = 5, Alignment = (short)(center ? 3 : 1), Tabs = new int[32] };
        SendMessage(Handle, 0x447, IntPtr.Zero, ref p);
        AppendText(text + "\n");
    }
    Say LinkAt(Point p)
    {
        if (links.Count == 0) return null;
        int i = GetCharIndexFromPosition(p); var q = GetPositionFromCharIndex(i);
        if (Math.Abs(q.Y - p.Y) > UI.Px(40)) return null;
        var hit = links.FirstOrDefault(l => i >= l.a && i < l.b - 1);
        return hit.say != null && (File.Exists(hit.say.File) || Store.Get(hit.say.Ev) != null) ? hit.say : null;
    }
    protected override void OnMouseMove(MouseEventArgs e) { base.OnMouseMove(e); var h = LinkAt(e.Location) != null; if (h) Cursor = Cursors.Hand; else if (Cursor == Cursors.Hand) Cursor = Cursors.IBeam; }
    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if (e.Button == MouseButtons.Left && SelectionLength == 0 && LinkAt(e.Location) is { } say)
        {
            if (say.Kind == "pick" && Pick?.Invoke(say.Ev) == true) { }
            else if (File.Exists(say.File)) Disk.OpenFile(say.File);
            else if (Store.Get(say.Ev) is { } ev) UI.Main.OpenDeadline(ev, ev.Date);
        }
        HideCaret(Handle);
    }
    protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); HideCaret(Handle); }
}

// 대화 옆의 가는 넘김 막대
public sealed class SlimBar : Control
{
    readonly ChatLog log; readonly Thumb thumb = new();
    [DllImport("user32.dll")] static extern bool GetScrollInfo(IntPtr h, int bar, ref SI si);
    [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr h, int m, IntPtr w, ref Point p);
    struct SI { public int Size, Mask, Min, Max, Page, Pos, Track; }
    public SlimBar(ChatLog log)
    {
        this.log = log; Visible = false; BackColor = UI.Bg;
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
        SetStyle(ControlStyles.Selectable, false);
        log.VScroll += (s, e) => Sync(); log.TextChanged += (s, e) => Sync();
    }
    (int page, int pos, int max) Now()
    {
        var si = new SI { Size = Marshal.SizeOf<SI>(), Mask = 0x17 };
        return log.IsHandleCreated && GetScrollInfo(log.Handle, 1, ref si) ? (si.Page, si.Pos, si.Max) : (0, 0, 0);
    }
    public void Sync() { var (page, _, max) = Now(); Visible = page > 0 && max > page; Invalidate(); }
    protected override void OnPaint(PaintEventArgs e) { var (_, pos, max) = Now(); thumb.Draw(e.Graphics, Size, pos, max); }
    protected override void OnMouseDown(MouseEventArgs e) { base.OnMouseDown(e); if (thumb.Down(e.Location, Now().pos)) Invalidate(); }
    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (thumb.Move(e.Location, Height, Now().max) is not int y) return;
        var p = new Point(0, Math.Max(0, y)); SendMessage(log.Handle, 0x4DE, IntPtr.Zero, ref p); Invalidate();
    }
    protected override void OnMouseUp(MouseEventArgs e) { base.OnMouseUp(e); thumb.Up(); Invalidate(); }
}
