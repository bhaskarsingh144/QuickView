using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Windows.Forms;

internal enum OskView
{
    Keys,
    Combos
}

internal enum OskHit
{
    None,
    Close,
    TabKeys,
    TabCombos,
    Header,
    Key,
    Combo
}

/// <summary>
/// Persistent no-activate on-screen keyboard. Clicks inject chords into the
/// current foreground window without stealing focus.
/// </summary>
internal sealed class OnScreenKeyboardForm : Form
{
    private static readonly Color Fill = UiTheme.Bg;
    private static readonly Color Line = UiTheme.Border;
    private static readonly Color Track = UiTheme.Raised;
    private static readonly Color TextMain = UiTheme.Text;
    private static readonly Color TextMuted = UiTheme.Muted;
    private static readonly Color HoverFill = UiTheme.Hover;
    private static readonly Color Accent = UiTheme.Accent;

    /// <summary>Remembered for the process lifetime.</summary>
    public static OskView LastView = OskView.Keys;

    private readonly Font _fontTitle;
    private readonly Font _fontKey;
    private readonly Font _fontSmall;
    private readonly Font _fontChip;
    private float _dpi;
    private float _fit;
    private float _textFit;
    private OskView _view;
    private int _latchedMods;
    private string _status = "";
    private OskHit _hover = OskHit.None;
    private int _hoverIndex = -1;
    private bool _placed;
    private bool _dragging;
    private Point _dragOffset;

    private Rectangle _closeRect;
    private Rectangle _tabKeys;
    private Rectangle _tabCombos;
    private Rectangle _headerRect;
    private readonly List<OskKey> _keys = new List<OskKey>();
    private readonly List<Rectangle> _comboRects = new List<Rectangle>();

    private const int WmMouseActivate = 0x0021;
    private const int MaNoActivate = 3;

    public OnScreenKeyboardForm(float dpi, float fit, float textFit)
    {
        _dpi = dpi < 96f ? 96f : dpi;
        _fit = fit < 0.62f ? 0.62f : fit;
        _textFit = textFit < 0.8f ? 0.8f : textFit;
        _view = LastView;
        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.Manual;
        ShowInTaskbar = false;
        TopMost = true;
        BackColor = Fill;
        Opacity = OpacityFade.Normal;
        DoubleBuffered = true;
        Text = "Keyboard";
        AutoScaleMode = AutoScaleMode.None;
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.UserPaint, true);
        float text = FontEm();
        _fontTitle = ChromeFonts.CreateUi(11.5f, text);
        _fontKey = ChromeFonts.CreateUi(10.5f, text);
        _fontSmall = ChromeFonts.CreateLabel(9f, text);
        _fontChip = ChromeFonts.CreateUi(10.5f, text);
        KeyPreview = true;
        ApplyLayoutSize();
    }

    protected override bool ShowWithoutActivation
    {
        get { return true; }
    }

    protected override CreateParams CreateParams
    {
        get
        {
            CreateParams cp = base.CreateParams;
            cp.ExStyle |= 0x00000080;
            cp.ExStyle |= 0x08000000;
            cp.ExStyle &= ~0x00040000;
            return cp;
        }
    }

    public bool ContainsScreenPoint(Point screenPt)
    {
        return Visible && Bounds.Contains(screenPt);
    }

    public void ShowKeyboard(Rectangle panelScreen, Rectangle drawerScreen)
    {
        ApplyLayoutSize();
        if (!_placed)
            PlaceInitial(panelScreen, drawerScreen);
        else
            ClampToWork();
        if (!Visible)
        {
            Opacity = OpacityFade.Normal;
            Show();
        }
        else
            Opacity = OpacityFade.Normal;
        ForegroundTarget.RestoreIfWeAreForeground();
        RaiseAbove();
        Invalidate();
    }

    public void HideKeyboard()
    {
        _latchedMods = KeyMods.None;
        _status = "";
        _dragging = false;
        if (Visible)
            Hide();
    }

    public void RaiseAbove()
    {
        if (!IsHandleCreated || !Visible)
            return;
        ShellChrome.ZOrder(Handle, true);
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        ShellChrome.Pin(Handle);
    }

    protected override void OnFormClosed(FormClosedEventArgs e)
    {
        _fontTitle.Dispose();
        _fontKey.Dispose();
        _fontSmall.Dispose();
        _fontChip.Dispose();
        base.OnFormClosed(e);
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == WmMouseActivate)
        {
            m.Result = (IntPtr)MaNoActivate;
            return;
        }
        base.WndProc(ref m);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.KeyCode == Keys.Escape)
        {
            HideKeyboard();
            e.Handled = true;
            return;
        }
        base.OnKeyDown(e);
    }

    private float FontEm()
    {
        float t = _fit * _textFit;
        if (t < 0.55f)
            t = 0.55f;
        return t;
    }

    private int Px(int dip)
    {
        return (int)Math.Round(dip * _dpi / 96f * _fit);
    }

    private void ApplyLayoutSize()
    {
        int w;
        int h;
        if (_view == OskView.Combos)
        {
            w = Px(420);
            int rows = (ComboCatalog.Count + 1) / 2;
            h = HeaderH() + Px(12) + rows * Px(44) + Math.Max(0, rows - 1) * Px(8) + Px(16) + StatusH();
        }
        else
        {
            w = Px(760);
            h = HeaderH() + Px(8) + Px(26) + Px(6) + 4 * (Px(36) + Px(5)) + Px(36) + Px(14) + StatusH();
        }
        Size = new Size(w, h);
        ApplyRegion();
    }

    private int HeaderH()
    {
        return Px(40);
    }

    private int StatusH()
    {
        return string.IsNullOrEmpty(_status) ? Px(8) : Px(22);
    }

    private void ApplyRegion()
    {
        if (Width < 4 || Height < 4)
            return;
        using (GraphicsPath path = Round(new Rectangle(0, 0, Width, Height), Px(14)))
        {
            Region old = Region;
            Region = new Region(path);
            if (old != null)
                old.Dispose();
        }
    }

    private void PlaceInitial(Rectangle panelScreen, Rectangle drawerScreen)
    {
        Rectangle work = Screen.FromRectangle(panelScreen).WorkingArea;
        int gap = Px(8);
        int left;
        int top;
        if (drawerScreen.Width > 0 && drawerScreen.Height > 0)
        {
            // Keep the wide Keys view off the docked strip: sit under the drawer,
            // right-aligned with the drawer so the keyboard grows leftward.
            left = drawerScreen.Right - Width;
            top = drawerScreen.Bottom + gap;
            if (top + Height > work.Bottom - gap)
            {
                left = drawerScreen.Left - Width - gap;
                top = drawerScreen.Top;
            }
        }
        else
        {
            left = panelScreen.Left - Width - gap;
            top = panelScreen.Top;
        }
        if (left < work.Left + gap)
            left = work.Left + gap;
        if (left + Width > work.Right - gap)
            left = work.Right - Width - gap;
        if (top < work.Top + gap)
            top = work.Top + gap;
        if (top + Height > work.Bottom - gap)
            top = Math.Max(work.Top + gap, work.Bottom - Height - gap);
        Location = new Point(left, top);
        _placed = true;
    }

    private void ClampToWork()
    {
        Rectangle work = Screen.FromControl(this).WorkingArea;
        int gap = Px(8);
        int left = Left;
        int top = Top;
        if (left < work.Left + gap)
            left = work.Left + gap;
        if (top < work.Top + gap)
            top = work.Top + gap;
        if (left + Width > work.Right - gap)
            left = work.Right - Width - gap;
        if (top + Height > work.Bottom - gap)
            top = work.Bottom - Height - gap;
        Location = new Point(left, top);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
        g.Clear(Fill);
        using (GraphicsPath path = Round(new Rectangle(0, 0, Width - 1, Height - 1), Px(14)))
        using (Pen pen = new Pen(Line, 1f))
            g.DrawPath(pen, path);
        LayoutHits();
        DrawHeader(g);
        if (_view == OskView.Keys)
            DrawKeys(g);
        else
            DrawCombos(g);
        if (!string.IsNullOrEmpty(_status))
        {
            using (SolidBrush brush = new SolidBrush(UiTheme.TempHot))
                g.DrawString(_status, _fontSmall, brush, Px(14), Height - Px(20));
        }
    }

    private void LayoutHits()
    {
        _keys.Clear();
        _comboRects.Clear();
        int pad = Px(12);
        _headerRect = new Rectangle(0, 0, Width, HeaderH());
        int close = Px(22);
        _closeRect = new Rectangle(Width - pad - close, (HeaderH() - close) / 2, close, close);
        int tabW = Px(72);
        int tabH = Px(24);
        int tabY = (HeaderH() - tabH) / 2;
        int tabsX = Px(96);
        _tabKeys = new Rectangle(tabsX, tabY, tabW, tabH);
        _tabCombos = new Rectangle(tabsX + tabW + Px(6), tabY, tabW, tabH);

        if (_view == OskView.Keys)
            LayoutKeys(pad);
        else
            LayoutCombos(pad);
    }

    private void LayoutKeys(int pad)
    {
        int y = HeaderH() + Px(8);
        int inner = Width - pad * 2;
        int gap = Px(5);
        int unit = Math.Max(Px(28), (inner - gap * 13) / 15);
        int rowH = Px(36);
        int fH = Px(26);

        string[] fRow = new string[] { "Esc", "F1", "F2", "F3", "F4", "F5", "F6", "F7", "F8", "F9", "F10", "F11", "F12" };
        int fW = Math.Max(Px(28), (inner - gap * (fRow.Length - 1)) / fRow.Length);
        int fx = pad;
        for (int i = 0; i < fRow.Length; i++)
        {
            AddKey(fRow[i], fRow[i], fx, y, fW, fH, 0);
            fx += fW + gap;
        }
        y += fH + Px(6);

        AddRow(pad, y, unit, rowH, gap, new string[] { "`", "1", "2", "3", "4", "5", "6", "7", "8", "9", "0", "-", "=", "Backspace" },
            new float[] { 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 2 });
        y += rowH + gap;
        AddRow(pad, y, unit, rowH, gap, new string[] { "Tab", "Q", "W", "E", "R", "T", "Y", "U", "I", "O", "P", "[", "]", "\\" },
            new float[] { 1.5f, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1.5f });
        y += rowH + gap;
        AddRow(pad, y, unit, rowH, gap, new string[] { "A", "S", "D", "F", "G", "H", "J", "K", "L", ";", "'", "Enter" },
            new float[] { 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 2.2f });
        y += rowH + gap;
        AddRow(pad, y, unit, rowH, gap, new string[] { "Shift", "Z", "X", "C", "V", "B", "N", "M", ",", ".", "/", "Shift" },
            new float[] { 2.2f, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 2.2f },
            new int[] { KeyMods.Shift, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, KeyMods.Shift });
        y += rowH + gap;

        int ctrlW = unit + unit / 2;
        int x = pad;
        AddKey("Ctrl", "Ctrl", x, y, ctrlW, rowH, KeyMods.Ctrl);
        x += ctrlW + gap;
        AddKey("Win", "Win", x, y, ctrlW, rowH, KeyMods.Win);
        x += ctrlW + gap;
        AddKey("Alt", "Alt", x, y, ctrlW, rowH, KeyMods.Alt);
        x += ctrlW + gap;
        int rest = (Width - pad) - x;
        int usable = rest - gap * 5;
        if (usable < Px(120))
            usable = Px(120);
        int arrow = Math.Max(Px(26), usable / 12);
        int delW = arrow + arrow / 2;
        int spaceW = usable - delW - arrow * 4;
        if (spaceW < Px(72))
        {
            spaceW = Px(72);
            arrow = Math.Max(Px(22), (usable - spaceW - delW) / 4);
            delW = arrow + arrow / 2;
            spaceW = usable - delW - arrow * 4;
        }
        AddKey("Space", "Space", x, y, spaceW, rowH, 0);
        x += spaceW + gap;
        AddKey("Delete", "Del", x, y, delW, rowH, 0);
        x += delW + gap;
        AddKey("Left", "Left", x, y, arrow, rowH, 0);
        x += arrow + gap;
        AddKey("Up", "Up", x, y, arrow, rowH, 0);
        x += arrow + gap;
        AddKey("Down", "Dn", x, y, arrow, rowH, 0);
        x += arrow + gap;
        int rightW = Math.Max(arrow, (Width - pad) - x);
        AddKey("Right", "Rt", x, y, rightW, rowH, 0);
    }

    private void AddRow(int x, int y, int unit, int h, int gap, string[] labels, float[] weights)
    {
        AddRow(x, y, unit, h, gap, labels, weights, null);
    }

    private void AddRow(int x, int y, int unit, int h, int gap, string[] labels, float[] weights, int[] mods)
    {
        int cx = x;
        for (int i = 0; i < labels.Length; i++)
        {
            int w = Math.Max(unit, (int)Math.Round(unit * weights[i]));
            int mod = mods != null ? mods[i] : 0;
            AddKey(labels[i], labels[i], cx, y, w, h, mod);
            cx += w + gap;
        }
    }

    private void AddKey(string token, string label, int x, int y, int w, int h, int mod)
    {
        OskKey key = new OskKey();
        key.Token = token;
        key.Label = label;
        key.Rect = new Rectangle(x, y, w, h);
        key.ModBit = mod;
        _keys.Add(key);
    }

    private void LayoutCombos(int pad)
    {
        int y = HeaderH() + Px(12);
        int gap = Px(8);
        int inner = Width - pad * 2;
        int chipW = (inner - gap) / 2;
        int chipH = Px(44);
        ComboEntry[] all = ComboCatalog.All();
        for (int i = 0; i < all.Length; i++)
        {
            int col = i % 2;
            int row = i / 2;
            _comboRects.Add(new Rectangle(pad + col * (chipW + gap), y + row * (chipH + gap), chipW, chipH));
        }
    }

    private void DrawHeader(Graphics g)
    {
        using (SolidBrush brush = new SolidBrush(TextMuted))
            g.DrawString("Keyboard", _fontTitle, brush, Px(14), Px(11));
        DrawTab(g, _tabKeys, "Keys", _view == OskView.Keys, _hover == OskHit.TabKeys);
        DrawTab(g, _tabCombos, "Combos", _view == OskView.Combos, _hover == OskHit.TabCombos);
        bool closeHot = _hover == OskHit.Close;
        Color ink = closeHot ? TextMain : TextMuted;
        using (Pen pen = new Pen(ink, 1.5f))
        {
            int m = Px(6);
            g.DrawLine(pen, _closeRect.X + m, _closeRect.Y + m, _closeRect.Right - m, _closeRect.Bottom - m);
            g.DrawLine(pen, _closeRect.Right - m, _closeRect.Y + m, _closeRect.X + m, _closeRect.Bottom - m);
        }
    }

    private void DrawTab(Graphics g, Rectangle r, string label, bool on, bool hover)
    {
        Color back = on ? Color.FromArgb(255, 54, 72, 104) : (hover ? HoverFill : Track);
        using (GraphicsPath path = Round(r, Px(8)))
        using (SolidBrush brush = new SolidBrush(back))
            g.FillPath(brush, path);
        if (on)
        {
            using (Pen pen = new Pen(Accent, 1.2f))
            using (GraphicsPath path = Round(r, Px(8)))
                g.DrawPath(pen, path);
        }
        using (SolidBrush brush = new SolidBrush(on || hover ? TextMain : TextMuted))
        using (StringFormat fmt = Centered())
            g.DrawString(label, _fontSmall, brush, r, fmt);
    }

    private void DrawKeys(Graphics g)
    {
        for (int i = 0; i < _keys.Count; i++)
        {
            OskKey key = _keys[i];
            bool latched = key.ModBit != 0 && (_latchedMods & key.ModBit) != 0;
            bool hover = _hover == OskHit.Key && _hoverIndex == i;
            Color back = latched ? Color.FromArgb(255, 54, 72, 104) : (hover ? HoverFill : Track);
            using (GraphicsPath path = Round(key.Rect, Px(6)))
            using (SolidBrush brush = new SolidBrush(back))
                g.FillPath(brush, path);
            if (latched)
            {
                using (Pen pen = new Pen(Accent, 1.2f))
                using (GraphicsPath path = Round(key.Rect, Px(6)))
                    g.DrawPath(pen, path);
            }
            using (SolidBrush brush = new SolidBrush(TextMain))
            using (StringFormat fmt = Centered())
                g.DrawString(key.Label, key.Rect.Height < Px(30) ? _fontSmall : _fontKey, brush, key.Rect, fmt);
        }
    }

    private void DrawCombos(Graphics g)
    {
        ComboEntry[] all = ComboCatalog.All();
        for (int i = 0; i < all.Length && i < _comboRects.Count; i++)
        {
            Rectangle r = _comboRects[i];
            bool hover = _hover == OskHit.Combo && _hoverIndex == i;
            Color back = hover ? HoverFill : Track;
            using (GraphicsPath path = Round(r, Px(8)))
            using (SolidBrush brush = new SolidBrush(back))
                g.FillPath(brush, path);
            using (SolidBrush title = new SolidBrush(TextMain))
            using (SolidBrush sub = new SolidBrush(TextMuted))
            {
                g.DrawString(all[i].Label, _fontChip, title, r.X + Px(10), r.Y + Px(6));
                g.DrawString(all[i].Chord, _fontSmall, sub, r.X + Px(10), r.Y + Px(24));
            }
        }
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button != MouseButtons.Left)
            return;
        LayoutHits();
        OskHit hit = HitTest(e.Location);
        if (hit == OskHit.Header)
        {
            _dragging = true;
            _dragOffset = e.Location;
            Capture = true;
        }
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (_dragging)
        {
            Point screen = PointToScreen(e.Location);
            Location = new Point(screen.X - _dragOffset.X, screen.Y - _dragOffset.Y);
            return;
        }
        LayoutHits();
        int prevIndex = _hoverIndex;
        OskHit prev = _hover;
        _hover = HitTest(e.Location);
        Cursor = (_hover == OskHit.Close || _hover == OskHit.TabKeys || _hover == OskHit.TabCombos
            || _hover == OskHit.Key || _hover == OskHit.Combo) ? Cursors.Hand : Cursors.Default;
        if (prev != _hover || prevIndex != _hoverIndex)
            Invalidate();
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if (_dragging)
        {
            _dragging = false;
            Capture = false;
            return;
        }
        if (e.Button != MouseButtons.Left)
            return;
        LayoutHits();
        HandleClick(e.Location);
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        if (_hover != OskHit.None)
        {
            _hover = OskHit.None;
            _hoverIndex = -1;
            Invalidate();
        }
    }

    private OskHit HitTest(Point p)
    {
        _hoverIndex = -1;
        if (_closeRect.Contains(p))
            return OskHit.Close;
        if (_tabKeys.Contains(p))
            return OskHit.TabKeys;
        if (_tabCombos.Contains(p))
            return OskHit.TabCombos;
        if (_view == OskView.Keys)
        {
            for (int i = 0; i < _keys.Count; i++)
            {
                if (_keys[i].Rect.Contains(p))
                {
                    _hoverIndex = i;
                    return OskHit.Key;
                }
            }
        }
        else
        {
            for (int i = 0; i < _comboRects.Count; i++)
            {
                if (_comboRects[i].Contains(p))
                {
                    _hoverIndex = i;
                    return OskHit.Combo;
                }
            }
        }
        if (_headerRect.Contains(p))
            return OskHit.Header;
        return OskHit.None;
    }

    private void HandleClick(Point p)
    {
        OskHit hit = HitTest(p);
        if (hit == OskHit.Close)
        {
            HideKeyboard();
            return;
        }
        if (hit == OskHit.TabKeys)
        {
            SetView(OskView.Keys);
            return;
        }
        if (hit == OskHit.TabCombos)
        {
            SetView(OskView.Combos);
            return;
        }
        if (hit == OskHit.Key && _hoverIndex >= 0 && _hoverIndex < _keys.Count)
        {
            PressKey(_keys[_hoverIndex]);
            return;
        }
        if (hit == OskHit.Combo && _hoverIndex >= 0)
        {
            ComboEntry[] all = ComboCatalog.All();
            if (_hoverIndex < all.Length)
                SendMods(all[_hoverIndex].Mods, all[_hoverIndex].Vk);
        }
    }

    private void SetView(OskView view)
    {
        if (_view == view)
            return;
        _view = view;
        LastView = view;
        ApplyLayoutSize();
        ClampToWork();
        Invalidate();
    }

    private void PressKey(OskKey key)
    {
        if (key.ModBit != 0)
        {
            _latchedMods ^= key.ModBit;
            Invalidate();
            return;
        }
        ushort vk = KeyInjector.FromUiKey(key.Token);
        SendMods(_latchedMods, vk);
        _latchedMods = KeyMods.None;
        Invalidate();
    }

    private void SendMods(int mods, ushort vk)
    {
        ForegroundTarget.RestoreIfWeAreForeground();
        if (KeyInjector.SendChord(mods, vk))
            _status = "";
        else
            _status = string.IsNullOrEmpty(KeyInjector.LastError) ? "Could not send keys" : KeyInjector.LastError;
        if (!string.IsNullOrEmpty(_status))
            ApplyLayoutSize();
        RaiseAbove();
        Invalidate();
    }

    private static StringFormat Centered()
    {
        StringFormat fmt = new StringFormat();
        fmt.Alignment = StringAlignment.Center;
        fmt.LineAlignment = StringAlignment.Center;
        fmt.Trimming = StringTrimming.EllipsisCharacter;
        fmt.FormatFlags = StringFormatFlags.NoWrap;
        return fmt;
    }

    private static GraphicsPath Round(Rectangle r, int radius)
    {
        GraphicsPath path = new GraphicsPath();
        int d = Math.Max(2, radius * 2);
        if (d > r.Width) d = Math.Max(1, r.Width);
        if (d > r.Height) d = Math.Max(1, r.Height);
        path.AddArc(r.X, r.Y, d, d, 180, 90);
        path.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        path.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }

    private sealed class OskKey
    {
        public string Token;
        public string Label;
        public Rectangle Rect;
        public int ModBit;
    }
}
