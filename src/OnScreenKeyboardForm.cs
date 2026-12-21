using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Runtime.InteropServices;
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
/// current foreground window without stealing focus. Layout follows the
/// Windows taskbar touch keyboard: large keys, no function row.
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
    private float _textFit;
    private float _keyScale = 1f;
    private OskView _view;
    private int _latchedMods;
    private string _status = "";
    private OskHit _hover = OskHit.None;
    private int _hoverIndex = -1;
    private bool _placed;
    private bool _dragging;
    private Point _dragOffset;
    private int _hitPad;

    private Rectangle _closeRect;
    private Rectangle _tabKeys;
    private Rectangle _tabCombos;
    private Rectangle _headerRect;
    private readonly List<OskKey> _keys = new List<OskKey>();
    private readonly List<Rectangle> _comboRects = new List<Rectangle>();

    private const int WmMouseActivate = 0x0021;
    private const int MaNoActivate = 3;
    private const int VkCapital = 0x14;

    public OnScreenKeyboardForm(float dpi, float fit, float textFit)
    {
        _dpi = dpi < 96f ? 96f : dpi;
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
        _fontTitle = ChromeFonts.CreateUi(12f, text);
        _fontKey = ChromeFonts.CreateUi(12f, text);
        _fontSmall = ChromeFonts.CreateLabel(10f, text);
        _fontChip = ChromeFonts.CreateUi(11.5f, text);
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
        // Key labels stay near native DPI size. Laptop Fit/TextFit shrinks the
        // panel chrome; applying it here made mouse targets too small.
        float t = _textFit;
        if (t < 0.9f)
            t = 0.9f;
        return t;
    }

    private int Px(int dip)
    {
        return Math.Max(1, (int)Math.Round(dip * _dpi / 96f * _keyScale));
    }

    private void ApplyLayoutSize()
    {
        _keyScale = 1f;
        int w;
        int h;
        MeasureWindow(out w, out h);
        Rectangle work = CurrentWork();
        int maxW = Math.Max(Px(360), work.Width - Px(16));
        int maxH = Math.Max(Px(240), work.Height - Px(16));
        if (w > maxW || h > maxH)
        {
            float sw = w > 0 ? (float)maxW / (float)w : 1f;
            float sh = h > 0 ? (float)maxH / (float)h : 1f;
            _keyScale = Math.Min(sw, sh);
            if (_keyScale > 1f)
                _keyScale = 1f;
            if (_keyScale < 0.72f)
                _keyScale = 0.72f;
            MeasureWindow(out w, out h);
        }
        Size = new Size(w, h);
        ApplyRegion();
    }

    private void MeasureWindow(out int w, out int h)
    {
        if (_view == OskView.Combos)
        {
            w = KeysWindowWidth();
            int rows = (ComboCatalog.Count + 1) / 2;
            h = HeaderH() + Px(16) + rows * Px(56) + Math.Max(0, rows - 1) * Px(8) + Px(16) + StatusH();
        }
        else
        {
            w = KeysWindowWidth();
            h = HeaderH() + Px(12) + 4 * (KeyH() + Gap()) + BottomH() + Px(16) + StatusH();
        }
    }

    private int KeysWindowWidth()
    {
        return Pad() * 2 + Unit() * 15 + Gap() * 14;
    }

    private Rectangle CurrentWork()
    {
        if (IsHandleCreated)
            return Screen.FromControl(this).WorkingArea;
        if (_placed)
            return Screen.FromPoint(Location).WorkingArea;
        return Screen.PrimaryScreen.WorkingArea;
    }

    private int HeaderH()
    {
        return Px(52);
    }

    private int StatusH()
    {
        return string.IsNullOrEmpty(_status) ? Px(8) : Px(24);
    }

    private int Pad()
    {
        return Px(16);
    }

    private int Gap()
    {
        return Px(6);
    }

    private int Unit()
    {
        return Px(44);
    }

    private int KeyH()
    {
        return Px(44);
    }

    private int BottomH()
    {
        return KeyH() * 2 + Gap();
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
                g.DrawString(_status, _fontSmall, brush, Px(16), Height - Px(22));
        }
    }

    private void LayoutHits()
    {
        _keys.Clear();
        _comboRects.Clear();
        int pad = Pad();
        _hitPad = Math.Max(2, Gap() / 2);
        _headerRect = new Rectangle(0, 0, Width, HeaderH());
        int close = Px(36);
        _closeRect = new Rectangle(Width - pad - close, (HeaderH() - close) / 2, close, close);
        int tabW = Px(92);
        int tabH = Px(36);
        int tabY = (HeaderH() - tabH) / 2;
        int tabsX = Px(120);
        _tabKeys = new Rectangle(tabsX, tabY, tabW, tabH);
        _tabCombos = new Rectangle(tabsX + tabW + Px(8), tabY, tabW, tabH);

        if (_view == OskView.Keys)
            LayoutKeys(pad);
        else
            LayoutCombos(pad);
    }

    private void LayoutKeys(int pad)
    {
        int y = HeaderH() + Px(12);
        int gap = Gap();
        int rowH = KeyH();
        int innerRight = Width - pad;

        AddFilledRow(pad, y, innerRight, rowH, gap,
            new string[] { "`", "1", "2", "3", "4", "5", "6", "7", "8", "9", "0", "-", "=", "Backspace" },
            new string[] { "`", "1", "2", "3", "4", "5", "6", "7", "8", "9", "0", "-", "=", "Back" },
            new string[] { "~", "!", "@", "#", "$", "%", "^", "&", "*", "(", ")", "_", "+", "Back" },
            new float[] { 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 2 },
            null);
        y += rowH + gap;
        AddFilledRow(pad, y, innerRight, rowH, gap,
            new string[] { "Tab", "Q", "W", "E", "R", "T", "Y", "U", "I", "O", "P", "[", "]", "\\" },
            new string[] { "Tab", "Q", "W", "E", "R", "T", "Y", "U", "I", "O", "P", "[", "]", "\\" },
            new string[] { "Tab", "Q", "W", "E", "R", "T", "Y", "U", "I", "O", "P", "{", "}", "|" },
            new float[] { 1.5f, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1.5f },
            null);
        y += rowH + gap;
        AddFilledRow(pad, y, innerRight, rowH, gap,
            new string[] { "Caps", "A", "S", "D", "F", "G", "H", "J", "K", "L", ";", "'", "Enter" },
            new string[] { "Caps", "A", "S", "D", "F", "G", "H", "J", "K", "L", ";", "'", "Enter" },
            new string[] { "Caps", "A", "S", "D", "F", "G", "H", "J", "K", "L", ":", "\"", "Enter" },
            new float[] { 1.75f, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 2.25f },
            null);
        y += rowH + gap;
        AddFilledRow(pad, y, innerRight, rowH, gap,
            new string[] { "Shift", "Z", "X", "C", "V", "B", "N", "M", ",", ".", "/", "Shift" },
            new string[] { "Shift", "Z", "X", "C", "V", "B", "N", "M", ",", ".", "/", "Shift" },
            new string[] { "Shift", "Z", "X", "C", "V", "B", "N", "M", "<", ">", "?", "Shift" },
            new float[] { 2.25f, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 2.75f },
            new int[] { KeyMods.Shift, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, KeyMods.Shift });
        y += rowH + gap;

        int x = pad;
        int ctrlW = Unit() + Unit() / 2;
        int winW = ctrlW;
        int altW = ctrlW;
        int delW = ctrlW;
        int cluster = Unit() * 3 + gap * 2;
        int bottomH = BottomH();
        AddKey("Ctrl", "Ctrl", "Ctrl", x, y, ctrlW, bottomH, KeyMods.Ctrl);
        x += ctrlW + gap;
        AddKey("Win", "Win", "Win", x, y, winW, bottomH, KeyMods.Win);
        x += winW + gap;
        AddKey("Alt", "Alt", "Alt", x, y, altW, bottomH, KeyMods.Alt);
        x += altW + gap;
        int spaceW = innerRight - x - gap - delW - gap - cluster;
        if (spaceW < Unit())
            spaceW = Unit();
        AddKey("Space", "Space", "Space", x, y, spaceW, bottomH, 0);
        x += spaceW + gap;
        AddKey("Delete", "Del", "Del", x, y, delW, bottomH, 0);
        x += delW + gap;
        int arrow = Unit();
        int ax = innerRight - cluster;
        AddKey("Up", "\u2191", "\u2191", ax + arrow + gap, y, arrow, rowH, 0);
        AddKey("Left", "\u2190", "\u2190", ax, y + rowH + gap, arrow, rowH, 0);
        AddKey("Down", "\u2193", "\u2193", ax + arrow + gap, y + rowH + gap, arrow, rowH, 0);
        int rightW = Math.Max(arrow, innerRight - (ax + (arrow + gap) * 2));
        AddKey("Right", "\u2192", "\u2192", ax + (arrow + gap) * 2, y + rowH + gap, rightW, rowH, 0);
    }

    private void AddFilledRow(int x, int y, int innerRight, int h, int gap, string[] tokens, string[] labels, string[] shiftLabels, float[] weights, int[] mods)
    {
        float total = 0f;
        for (int i = 0; i < weights.Length; i++)
            total += weights[i];
        int usable = innerRight - x - gap * (tokens.Length - 1);
        if (usable < tokens.Length)
            usable = tokens.Length;
        int cx = x;
        int remaining = usable;
        float remainWeight = total;
        for (int i = 0; i < tokens.Length; i++)
        {
            int w;
            if (i == tokens.Length - 1)
                w = Math.Max(1, innerRight - cx);
            else
            {
                w = Math.Max(1, (int)Math.Round(remaining * (weights[i] / remainWeight)));
                remaining -= w;
                remainWeight -= weights[i];
            }
            int mod = mods != null ? mods[i] : 0;
            string shift = shiftLabels != null ? shiftLabels[i] : labels[i];
            AddKey(tokens[i], labels[i], shift, cx, y, w, h, mod);
            cx += w + gap;
        }
    }

    private void AddKey(string token, string label, string shiftLabel, int x, int y, int w, int h, int mod)
    {
        OskKey key = new OskKey();
        key.Token = token;
        key.Label = label;
        key.ShiftLabel = shiftLabel;
        key.Rect = new Rectangle(x, y, w, h);
        key.ModBit = mod;
        _keys.Add(key);
    }

    private void LayoutCombos(int pad)
    {
        int y = HeaderH() + Px(16);
        int gap = Px(8);
        int inner = Width - pad * 2;
        int chipW = (inner - gap) / 2;
        int chipH = Px(56);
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
            g.DrawString("Keyboard", _fontTitle, brush, Px(16), Px(14));
        DrawTab(g, _tabKeys, "Keys", _view == OskView.Keys, _hover == OskHit.TabKeys);
        DrawTab(g, _tabCombos, "Combos", _view == OskView.Combos, _hover == OskHit.TabCombos);
        bool closeHot = _hover == OskHit.Close;
        Color ink = closeHot ? TextMain : TextMuted;
        using (Pen pen = new Pen(ink, 1.8f))
        {
            int m = Px(10);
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
        bool shift = (_latchedMods & KeyMods.Shift) != 0;
        bool caps = CapsLockOn();
        for (int i = 0; i < _keys.Count; i++)
        {
            OskKey key = _keys[i];
            bool latched = key.ModBit != 0 && (_latchedMods & key.ModBit) != 0;
            if (string.Equals(key.Token, "Caps", StringComparison.Ordinal))
                latched = caps;
            bool hover = _hover == OskHit.Key && _hoverIndex == i;
            Color back = latched ? Color.FromArgb(255, 54, 72, 104) : (hover ? HoverFill : Track);
            using (GraphicsPath path = Round(key.Rect, Px(8)))
            using (SolidBrush brush = new SolidBrush(back))
                g.FillPath(brush, path);
            if (latched)
            {
                using (Pen pen = new Pen(Accent, 1.2f))
                using (GraphicsPath path = Round(key.Rect, Px(8)))
                    g.DrawPath(pen, path);
            }
            using (SolidBrush brush = new SolidBrush(TextMain))
            using (StringFormat fmt = Centered())
                g.DrawString(KeyCaption(key, shift, caps), _fontKey, brush, key.Rect, fmt);
        }
    }

    private static string KeyCaption(OskKey key, bool shift, bool caps)
    {
        if (shift && !string.IsNullOrEmpty(key.ShiftLabel))
            return key.ShiftLabel;
        if (key.Token.Length == 1)
        {
            char c = key.Token[0];
            if (c >= 'A' && c <= 'Z')
            {
                bool upper = caps;
                return upper ? key.Token : key.Token.ToLowerInvariant();
            }
        }
        return key.Label;
    }

    private void DrawCombos(Graphics g)
    {
        ComboEntry[] all = ComboCatalog.All();
        for (int i = 0; i < all.Length && i < _comboRects.Count; i++)
        {
            Rectangle r = _comboRects[i];
            bool hover = _hover == OskHit.Combo && _hoverIndex == i;
            Color back = hover ? HoverFill : Track;
            using (GraphicsPath path = Round(r, Px(10)))
            using (SolidBrush brush = new SolidBrush(back))
                g.FillPath(brush, path);
            using (SolidBrush title = new SolidBrush(TextMain))
            using (SolidBrush sub = new SolidBrush(TextMuted))
            {
                g.DrawString(all[i].Label, _fontChip, title, r.X + Px(14), r.Y + Px(8));
                g.DrawString(all[i].Chord, _fontSmall, sub, r.X + Px(14), r.Y + Px(30));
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
        if (InflateHit(_closeRect).Contains(p))
            return OskHit.Close;
        if (_tabKeys.Contains(p))
            return OskHit.TabKeys;
        if (_tabCombos.Contains(p))
            return OskHit.TabCombos;
        if (_view == OskView.Keys)
        {
            int best = -1;
            int bestDist = int.MaxValue;
            for (int i = 0; i < _keys.Count; i++)
            {
                Rectangle hit = InflateHit(_keys[i].Rect);
                if (!hit.Contains(p))
                    continue;
                if (_keys[i].Rect.Contains(p))
                {
                    _hoverIndex = i;
                    return OskHit.Key;
                }
                int dx = p.X - (_keys[i].Rect.X + _keys[i].Rect.Width / 2);
                int dy = p.Y - (_keys[i].Rect.Y + _keys[i].Rect.Height / 2);
                int dist = dx * dx + dy * dy;
                if (dist < bestDist)
                {
                    bestDist = dist;
                    best = i;
                }
            }
            if (best >= 0)
            {
                _hoverIndex = best;
                return OskHit.Key;
            }
        }
        else
        {
            for (int i = 0; i < _comboRects.Count; i++)
            {
                if (InflateHit(_comboRects[i]).Contains(p))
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

    private Rectangle InflateHit(Rectangle r)
    {
        Rectangle hit = r;
        hit.Inflate(_hitPad, _hitPad);
        return hit;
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
        if (string.Equals(key.Token, "Caps", StringComparison.Ordinal))
        {
            SendMods(KeyMods.None, KeyInjector.FromUiKey("Caps"));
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

    private static bool CapsLockOn()
    {
        return (GetKeyState(VkCapital) & 1) != 0;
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

    [DllImport("user32.dll")]
    private static extern short GetKeyState(int nVirtKey);

    private sealed class OskKey
    {
        public string Token;
        public string Label;
        public string ShiftLabel;
        public Rectangle Rect;
        public int ModBit;
    }
}
