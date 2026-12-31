using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Runtime.InteropServices;
using System.Windows.Forms;

internal enum DetailMode
{
    None,
    Cpu,
    Memory,
    Gpu,
    Disk
}

internal sealed class PanelForm : Form
{
    private static readonly Color Fill = UiTheme.Bg;
    private static readonly Color Line = UiTheme.Border;
    private static readonly Color Track = UiTheme.Raised;
    private static readonly Color TextMain = UiTheme.Text;
    private static readonly Color TextMuted = UiTheme.Muted;
    private static readonly Color Cpu = UiTheme.Cpu;
    private static readonly Color Mem = UiTheme.Mem;
    private static readonly Color Gpu = UiTheme.Gpu;
    private static readonly Color InternalInk = UiTheme.InternalInk;
    private static readonly Color PlatformInk = UiTheme.PlatformInk;
    private static readonly Color InstalledInk = UiTheme.InstalledInk;
    private static readonly Color TempCool = UiTheme.TempCool;
    private static readonly Color TempWarm = UiTheme.TempWarm;
    private static readonly Color TempHot = UiTheme.TempHot;

    private readonly Sampler _sampler;
    private readonly System.Windows.Forms.Timer _mouseTimer;
    private Font _fontLabel;
    private Font _fontValue;
    private Font _fontRate;
    private Font _fontLevel;
    private Font _fontVolLevel;
    private Font _fontBattery;
    private Snapshot _snap = Snapshot.Empty();
    private DetailMode _detail = DetailMode.None;
    private bool _shown;
    private bool _syncing;
    private float _dpi = 96f;
    private float _fit = 1f;
    private float _textFit = 1f;
    private DisplayProfile _display;
    private int _textH;
    private int _scroll;
    private float _scrollPos;
    private int _scrollTarget;
    private int _headH;
    private int _docH;
    private int _gutter;
    private bool _dragging;
    private int _dragY;
    private int _dragScroll;
    private Rectangle _barRect;
    private Rectangle _thumbRect;
    private readonly WheelFilter _wheel;
    private readonly QuickActions _quick = new QuickActions();
    private readonly AudioControl _audio = new AudioControl();
    private readonly BrightnessControl _brightness = new BrightnessControl();
    private QuickSettingsPopup _quickPopup;
    private OnScreenKeyboardForm _osk;
    private DateTime _quickLeaveSince = DateTime.MinValue;
    /// <summary>After click/Esc close, skip hover-reopen until the pointer leaves the drawer hit.</summary>
    private bool _quickSuppressHoverOpen;
    private bool _chevronHot;
    /// <summary>Leave dwell before auto-hiding the drawer (open is immediate).</summary>
    private const int DrawerLeaveMs = 280;
    private bool _wifiHot;
    private Rectangle _chevronHit;
    private bool _chipHoverCpu;
    private bool _chipHoverMem;
    private bool _chipHoverGpu;
    private bool _chipHoverDisk;
    private bool _trimHover;

    private Rectangle _cpuChip;
    private Rectangle _memChip;
    private Rectangle _gpuChip;
    private Rectangle _diskChip;
    private Rectangle _trimRect;
    private Rectangle _wifiHit;
    private Rectangle _batteryHit;
    private bool _batteryHot;
    private Rectangle _brightTrack;
    private string _brightId = "";
    /// <summary>Second strip when two identified displays; empty otherwise.</summary>
    private Rectangle _brightTrack2;
    private string _brightId2 = "";
    /// <summary>True when the matching strip accepts drag/wheel (software brightness).</summary>
    private bool _brightTrackLive;
    private bool _brightTrack2Live;
    private Rectangle _brightDragRect;
    private string _brightDragId = "";
    private bool _brightDragging;
    private bool _brightHover;
    private bool _brightHover2;
    private Rectangle _volTrack;
    /// <summary>Fill segment of the volume column (badge sits above this).</summary>
    private Rectangle _volFill;
    private bool _volDragging;
    private bool _volHover;
    private float _volume01;
    private bool _volumeMuted;
    private bool _volumeKnown;
    private readonly System.Windows.Forms.Timer _fade;
    private double _fadeFrom = OpacityFade.PanelNormal;
    private double _fadeTo = OpacityFade.PanelNormal;
    private DateTime _fadeStartedUtc = DateTime.MinValue;
    private int _fadeDurationMs;
    private bool _fadeRunning;
    private DateTime _dimIdleUntil = DateTime.MinValue;
    private bool _brightnessPreview;

    private delegate bool EnumWindowsProc(IntPtr hwnd, IntPtr lParam);

    [DllImport("user32.dll")]
    private static extern uint GetDpiForWindow(IntPtr hwnd);

    [DllImport("user32.dll")]
    private static extern bool EnumWindows(EnumWindowsProc callback, IntPtr lParam);

    [DllImport("user32.dll")]
    private static extern bool IsWindowVisible(IntPtr hwnd);

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint processId);

    [DllImport("kernel32.dll")]
    private static extern IntPtr OpenProcess(uint access, bool inherit, uint processId);

    [DllImport("kernel32.dll")]
    private static extern bool CloseHandle(IntPtr handle);

    [DllImport("psapi.dll")]
    private static extern bool EmptyWorkingSet(IntPtr process);

    public PanelForm()
    {
        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.Manual;
        ShowInTaskbar = false;
        TopMost = false;
        BackColor = Fill;
        Opacity = OpacityFade.PanelNormal;
        DoubleBuffered = true;
        Text = "QuickView";
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.UserPaint, true);
        AutoScaleMode = AutoScaleMode.None;
        RemeasureDisplay();
        RebuildFonts();
        _sampler = new Sampler();
        _sampler.Sampled += OnSampled;
        _mouseTimer = new System.Windows.Forms.Timer();
        _mouseTimer.Interval = 16;
        _mouseTimer.Tick += MouseTick;
        _mouseTimer.Start();
        _fade = new System.Windows.Forms.Timer();
        _fade.Interval = 16;
        _fade.Tick += FadeTick;
        _wheel = new WheelFilter(this);
        Application.AddMessageFilter(_wheel);
        ApplySize();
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
            ShellChrome.Prepare(cp);
            cp.ExStyle |= 0x08000000;
            return cp;
        }
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        RemeasureDisplay();
        RebuildFonts();
        ApplySize();
        Place(false, false);
        ShellChrome.Pin(Handle);
    }

    protected override void OnFormClosed(FormClosedEventArgs e)
    {
        _mouseTimer.Stop();
        _fade.Stop();
        _sampler.Sampled -= OnSampled;
        _sampler.Dispose();
        CloseQuickPopup();
        if (_quickPopup != null)
        {
            _quickPopup.Dispose();
            _quickPopup = null;
        }
        DisposeOnScreenKeyboard();
        _audio.Dispose();
        _brightness.Dispose();
        _fontLabel.Dispose();
        _fontValue.Dispose();
        if (_fontRate != null)
            _fontRate.Dispose();
        if (_fontLevel != null)
            _fontLevel.Dispose();
        if (_fontVolLevel != null)
            _fontVolLevel.Dispose();
        if (_fontBattery != null)
            _fontBattery.Dispose();
        Application.RemoveMessageFilter(_wheel);
        base.OnFormClosed(e);
    }

    private void OnSampled(Snapshot snap)
    {
        if (snap == null)
            return;
        if (!IsHandleCreated)
        {
            _snap = snap;
            return;
        }
        try
        {
            BeginInvoke(new Action(delegate
            {
                _snap = snap;
                if (!_volDragging)
                    RefreshPanelVolume();
                ApplySize();
                Invalidate();
            }));
        }
        catch
        {
        }
    }

    private void RefreshDpi()
    {
        try
        {
            if (IsHandleCreated)
            {
                uint dpi = GetDpiForWindow(Handle);
                if (dpi >= 96)
                {
                    _dpi = dpi;
                    return;
                }
            }
        }
        catch
        {
        }
        _dpi = 96f;
    }

    // First start, restart, DPI change, and monitor plug/unplug.
    private void RemeasureDisplay()
    {
        RefreshDpi();
        _display = DisplayScale.Measure(_dpi, DisplayScale.BoundsFor(this));
        _dpi = _display.Dpi;
        _fit = _display.Fit;
        _textFit = _display.TextFit < 0.8f ? 0.8f : _display.TextFit;
    }

    private void RebuildFonts()
    {
        float text = FontEm();
        Font oldLabel = _fontLabel;
        Font oldValue = _fontValue;
        Font oldRate = _fontRate;
        Font oldLevel = _fontLevel;
        Font oldVolLevel = _fontVolLevel;
        Font oldBattery = _fontBattery;
        // Semibold UI + metric faces (same quality as network rates); ink colors unchanged.
        _fontLabel = ChromeFonts.CreateLabel(11f, text);
        _fontValue = ChromeFonts.CreateUi(12f, text);
        _fontRate = ChromeFonts.CreateMetric(ChromeLayout.RateFontPt, text);
        _fontLevel = ChromeFonts.CreateMetric(ChromeLayout.LevelFontPt, text);
        _fontVolLevel = ChromeFonts.CreateMetric(ChromeLayout.VolLevelFontPt, text);
        _fontBattery = ChromeFonts.CreateMetric(ChromeLayout.BatteryFontPt, text);
        _textH = (int)Math.Ceiling(_fontValue.GetHeight()) + 1;
        if (oldLabel != null)
            oldLabel.Dispose();
        if (oldValue != null)
            oldValue.Dispose();
        if (oldRate != null)
            oldRate.Dispose();
        if (oldLevel != null)
            oldLevel.Dispose();
        if (oldVolLevel != null)
            oldVolLevel.Dispose();
        if (oldBattery != null)
            oldBattery.Dispose();
    }

    private float Fit()
    {
        return _fit < 0.62f ? 0.62f : _fit;
    }

    private float FontEm()
    {
        return ChromeLayout.FontEm(Fit(), _textFit);
    }

    private int Px(int dip)
    {
        return ChromeLayout.Px(dip, _dpi, Fit());
    }

    private int MaxHeight()
    {
        Rectangle area = DisplayScale.WorkAreaFor(this);
        int room = area.Height - Px(96);
        int prefer = Px(820);
        if (room > prefer)
            room = prefer;
        if (room < Px(240))
            room = Px(240);
        return room;
    }

    private int ContentInner()
    {
        return ChromeLayout.ContentInnerPx(_dpi, Fit(), _gutter);
    }

    private void ApplySize()
    {
        int w = Px(ChromeLayout.PanelWidthDip);
        _gutter = 0;
        _headH = Chrome(null);
        _docH = Body(null, _headH);
        int maxH = MaxHeight();
        if (_docH > maxH)
        {
            _gutter = Px(12);
            _headH = Chrome(null);
            _docH = Body(null, _headH);
        }
        int h = _docH < maxH ? _docH : maxH;
        ClampScroll(h);
        if (Width != w || Height != h)
        {
            bool keepTop = _shown && Bounds.Contains(Control.MousePosition);
            int heldTop = Top;
            Size = new Size(w, h);
            if (keepTop)
                Top = heldTop;
            ApplyRegion();
            if (_shown)
                Place(true, true);
        }
        else if (Region == null)
        {
            ApplyRegion();
        }
    }

    private void ClampScroll(int height)
    {
        int max = _docH - height;
        if (max < 0)
            max = 0;
        if (_scroll > max)
            _scroll = max;
        if (_scroll < 0)
            _scroll = 0;
        if (_scrollTarget > max)
            _scrollTarget = max;
        if (_scrollTarget < 0)
            _scrollTarget = 0;
        if (_scrollPos > max)
            _scrollPos = max;
        if (_scrollPos < 0f)
            _scrollPos = 0f;
    }

    private void ApplyRegion()
    {
        if (Width < 4 || Height < 4)
            return;
        using (GraphicsPath path = Round(new Rectangle(0, 0, Width, Height), Px(16)))
        {
            Region old = Region;
            Region = new Region(path);
            if (old != null)
                old.Dispose();
        }
    }

    private void MouseTick(object sender, EventArgs e)
    {
        if (_syncing)
            return;
        _syncing = true;
        try
        {
            ForegroundTarget.Poll();
            TickSmoothScroll();
            TickQuickPopup(Control.MousePosition);
            Point pt = Control.MousePosition;
            bool inside = Bounds.Contains(pt);
            // Panel-only: DPI inset leaves a gap between the 24px edge strip and the
            // panel's right edge. Count that strip as still "on us". Does not change dock.
            Rectangle screen = DisplayScale.BoundsFor(this);
            ShellChrome.SetScreenBounds(screen);
            ShellChrome.SetDipScale(_dpi, _fit);
            bool edgeBridge = _shown
                && pt.X > Bounds.Right && pt.X <= screen.Right
                && pt.Y >= Bounds.Top && pt.Y <= Bounds.Bottom;
            bool onPopup = _quickPopup != null && _quickPopup.ContainsScreenPoint(pt);
            bool onPanel = inside || edgeBridge || onPopup;
            bool pressing = (Control.MouseButtons & MouseButtons.Left) == MouseButtons.Left && onPanel;
            bool pointerOnUs = onPanel;
            ShellView view = ShellChrome.Decide(ShellEdge.Right, pointerOnUs, pressing, false);
            if (view == ShellView.Park)
                Place(false, false);
            else
                Place(true, view == ShellView.Reveal);
            if (IsHandleCreated)
                ShellChrome.PinSoon(Handle);
            RaiseQuickPopup();
            RaiseOnScreenKeyboard();
        }
        catch
        {
        }
        finally
        {
            _syncing = false;
        }
    }

    private void TickSmoothScroll()
    {
        float gap = _scrollTarget - _scrollPos;
        if (Math.Abs(gap) < 0.5f)
        {
            if (_scroll == _scrollTarget)
                return;
            _scrollPos = _scrollTarget;
            _scroll = _scrollTarget;
            ClampScroll(Height);
            Invalidate();
            return;
        }
        // Snappy ease — the 7 ms / 0.18 path felt laggy on 144 Hz.
        _scrollPos += gap * 0.55f;
        _scroll = (int)Math.Round(_scrollPos);
        ClampScroll(Height);
        Invalidate();
    }

    private void TickQuickPopup(Point screenPt)
    {
        bool overChevron = false;
        if (IsHandleCreated && _chevronHit.Width > 0)
            overChevron = _chevronHit.Contains(PointToClient(screenPt));
        bool overPopup = _quickPopup != null && _quickPopup.ContainsScreenPoint(screenPt);
        bool wasHot = _chevronHot;
        _chevronHot = overChevron;
        if (overChevron)
        {
            _quickLeaveSince = DateTime.MinValue;
            // Open immediately — no dwell. Suppress only after intentional close while still hot.
            if (!_quickSuppressHoverOpen && (_quickPopup == null || !_quickPopup.Visible))
                OpenQuickPopup();
        }
        else
            _quickSuppressHoverOpen = false;

        if (_quickPopup != null && _quickPopup.Visible)
        {
            if (overChevron || overPopup)
                _quickLeaveSince = DateTime.MinValue;
            else
            {
                if (_quickLeaveSince == DateTime.MinValue)
                    _quickLeaveSince = DateTime.UtcNow;
                else if ((DateTime.UtcNow - _quickLeaveSince).TotalMilliseconds >= DrawerLeaveMs)
                    CloseQuickPopup(false);
            }
        }
        if (wasHot != _chevronHot)
            Invalidate();
    }

    private void OpenQuickPopup()
    {
        if (!IsHandleCreated)
            return;
        _quickSuppressHoverOpen = false;
        if (_quickPopup == null || _quickPopup.IsDisposed)
            _quickPopup = new QuickSettingsPopup(_audio, _dpi, Fit(), _textFit, ToggleOnScreenKeyboard, OnScreenKeyboardOpen);
        _quickPopup.ShowBesidePanel(Bounds);
        RaiseQuickPopup();
        _quickLeaveSince = DateTime.MinValue;
        Invalidate();
    }

    /// <param name="intentional">Click/Esc/chip — suppress hover-reopen until pointer leaves the hit.</param>
    private void CloseQuickPopup(bool intentional)
    {
        if (_quickPopup != null && !_quickPopup.IsDisposed && _quickPopup.Visible)
            _quickPopup.HidePopup();
        _quickLeaveSince = DateTime.MinValue;
        if (intentional)
            _quickSuppressHoverOpen = true;
        Invalidate();
    }

    private void CloseQuickPopup()
    {
        CloseQuickPopup(true);
    }

    private bool QuickPopupOpen()
    {
        return _quickPopup != null && !_quickPopup.IsDisposed && _quickPopup.Visible;
    }

    private void RaiseQuickPopup()
    {
        if (_quickPopup != null && !_quickPopup.IsDisposed && _quickPopup.Visible)
            _quickPopup.SyncBesidePanel(Bounds);
    }

    private void RaiseOnScreenKeyboard()
    {
        if (_osk != null && !_osk.IsDisposed && _osk.Visible)
            _osk.RaiseAbove();
    }

    private bool OnScreenKeyboardOpen()
    {
        return _osk != null && !_osk.IsDisposed && _osk.Visible;
    }

    private void ToggleOnScreenKeyboard()
    {
        if (OnScreenKeyboardOpen())
        {
            CloseOnScreenKeyboard();
            return;
        }
        OpenOnScreenKeyboard();
    }

    private void OpenOnScreenKeyboard()
    {
        if (!IsHandleCreated)
            return;
        if (_osk == null || _osk.IsDisposed)
            _osk = new OnScreenKeyboardForm(_dpi, Fit(), _textFit);
        ForegroundTarget.Poll();
        Rectangle drawer = Rectangle.Empty;
        if (QuickPopupOpen())
            drawer = _quickPopup.Bounds;
        _osk.ShowKeyboard(Bounds, drawer);
        RaiseOnScreenKeyboard();
        if (_quickPopup != null && !_quickPopup.IsDisposed && _quickPopup.Visible)
            _quickPopup.Invalidate();
    }

    private void CloseOnScreenKeyboard()
    {
        if (_osk != null && !_osk.IsDisposed && _osk.Visible)
            _osk.HideKeyboard();
        if (_quickPopup != null && !_quickPopup.IsDisposed && _quickPopup.Visible)
            _quickPopup.Invalidate();
    }

    private void DisposeOnScreenKeyboard()
    {
        if (_osk != null)
        {
            if (!_osk.IsDisposed)
                _osk.Dispose();
            _osk = null;
        }
    }

    private void ToggleQuickPopup()
    {
        if (QuickPopupOpen())
            CloseQuickPopup(true);
        else
            OpenQuickPopup();
    }

    private void Place(bool show, bool topmost)
    {
        Rectangle screen = DisplayScale.WorkAreaFor(this);
        int left = show ? screen.Right - Width - Px(20) : -32000;
        int top = screen.Top + Math.Max(Px(16), (screen.Height - Height) / 2);
        Point cursor = Control.MousePosition;
        bool here = _shown && Bounds.Contains(cursor);
        if (show && here)
            top = Top;
        if (show && !here)
        {
            int limit = screen.Bottom - Height - Px(12);
            if (top > limit)
                top = limit;
            int min = screen.Top + Px(8);
            if (top < min)
                top = min;
        }
        if (show && IsHandleCreated)
            ShellChrome.RestoreIfIconic(Handle);
        bool staleRest = show && (_shown == false || Left < -10000 || (IsHandleCreated && !Visible));
        if (_shown != show || Left != left || Top != top || staleRest)
        {
            if (!show && _shown)
            {
                CloseQuickPopup();
                ResetOpacityImmediate();
            }
            if (show && !_shown)
            {
                _brightness.Refresh();
                _audio.Refresh();
                RefreshPanelVolume();
            }
            _shown = show;
            Left = left;
            Top = top;
        }
        if (show && IsHandleCreated)
        {
            ShellChrome.ZOrder(Handle, topmost);
            RaiseQuickPopup();
        }
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (keyData == Keys.Escape && QuickPopupOpen())
        {
            CloseQuickPopup();
            return true;
        }
        return base.ProcessCmdKey(ref msg, keyData);
    }

    protected override void WndProc(ref Message m)
    {
        const int WM_DPICHANGED = 0x02E0;
        const int WM_DISPLAYCHANGE = 0x007E;
        const int WM_MOUSEACTIVATE = 0x0021;
        const int MA_NOACTIVATE = 3;
        if (m.Msg == WM_MOUSEACTIVATE)
        {
            m.Result = (IntPtr)MA_NOACTIVATE;
            return;
        }
        if (ShellChrome.SwallowMinimize(ref m))
            return;
        if (m.Msg == WM_DPICHANGED || m.Msg == WM_DISPLAYCHANGE)
        {
            if (m.Msg == WM_DPICHANGED)
            {
                int dpi = m.WParam.ToInt32() & 0xFFFF;
                if (dpi >= 96)
                    _dpi = dpi;
            }
            RemeasureDisplay();
            RebuildFonts();
            CloseQuickPopup();
            if (_quickPopup != null)
            {
                _quickPopup.Dispose();
                _quickPopup = null;
            }
            bool oskWasOpen = OnScreenKeyboardOpen();
            DisposeOnScreenKeyboard();
            ApplySize();
            if (oskWasOpen)
                OpenOnScreenKeyboard();
            if (_shown)
                Place(true, true);
            Invalidate();
            if (m.Msg == WM_DPICHANGED)
                return;
        }
        base.WndProc(ref m);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        // ClearType looks soft on a translucent window; grayscale AA stays sharp.
        g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
        g.Clear(Fill);
        using (GraphicsPath path = Round(new Rectangle(0, 0, Width - 1, Height - 1), Px(16)))
        using (Pen pen = new Pen(Line, 1f))
        {
            g.DrawPath(pen, path);
        }
        _barRect = Rectangle.Empty;
        _thumbRect = Rectangle.Empty;
        _headH = Chrome(g);
        GraphicsState state = g.Save();
        g.SetClip(new Rectangle(0, _headH, Width, Math.Max(0, Height - _headH)));
        g.TranslateTransform(0, -_scroll);
        _docH = Body(g, _headH);
        g.Restore(state);
        if (_gutter > 0)
            DrawBar(g);
    }

    private int Chrome(Graphics g)
    {
        _trimRect = Rectangle.Empty;
        int x = Px(16);
        int y = Px(14);
        int inner = ContentInner();
        int volW = Px(ChromeLayout.VolWidthDip);
        int gap = Px(ChromeLayout.VolMainGapDip);
        int mainW = Math.Max(Px(ChromeLayout.MainMinWidthDip), inner - volW - gap);
        int y0 = y;
        y = Header(g, x, y, mainW);
        int afterHeader = y;
        y = BrightnessStrip(g, x, y, mainW);
        // Match volume column to brightness chrome whenever any strip is drawn (live or frosted).
        int volBottom = y > afterHeader
            ? y - Px(10)
            : afterHeader - Px(14);
        if (volBottom < y0 + Px(ChromeLayout.VolMinHeightDip))
            volBottom = y0 + Px(ChromeLayout.VolMinHeightDip);
        // Full column hit; shorten fill from the top so the speaker sits above the track.
        _volTrack = new Rectangle(x + mainW + gap, y0, volW, Math.Max(Px(ChromeLayout.VolMinHeightDip), volBottom - y0));
        ChromeLayout.VolumeColumnGeom vol = ChromeLayout.LayoutVolumeColumnForDisplay(
            _volTrack.Width, _volTrack.Height, _dpi, Fit());
        _volFill = new Rectangle(_volTrack.X, _volTrack.Y + vol.BadgeHeight, _volTrack.Width, vol.FillHeight);
        if (g != null)
            DrawVolumeColumn(g, vol);
        return Chips(g, x, y, inner);
    }

    private void DrawVolumeColumn(Graphics g, ChromeLayout.VolumeColumnGeom vol)
    {
        if (_volTrack.Width < 1 || _volTrack.Height < 1)
            return;
        Color back = _volHover || _volDragging
            ? Color.FromArgb(255, 0x38, 0x3D, 0x46)
            : Track;
        float v = _volumeKnown ? _volume01 : 0f;
        if (_volumeMuted)
            v = 0f;
        bool muted = !_volumeKnown || _volumeMuted;
        int icon = vol.IconSize;
        int badgeH = vol.BadgeHeight;
        if (icon > 0 && badgeH > 0)
        {
            Rectangle iconRect = new Rectangle(
                _volTrack.X + (_volTrack.Width - icon) / 2,
                _volTrack.Y + Math.Max(0, (badgeH - icon) / 2),
                icon,
                icon);
            QuickActions.GlyphSpeaker(g, iconRect, TextMain, muted);
        }
        if (_volFill.Height > 0)
        {
            QuickActions.DrawFillBlockVertical(g, _volFill, v, back, UiTheme.Accent);
            // Level digits stay inside the fill — icon only is above.
            int pct = _volumeKnown ? (int)Math.Round((_volumeMuted ? 0f : _volume01) * 100f) : 0;
            DrawLevelDigits(g, _volFill, pct.ToString(), _fontVolLevel ?? _fontLevel);
        }
    }

    /// <summary>Centered level digits only (no identity glyph) — used inside the volume fill.</summary>
    private void DrawLevelDigits(Graphics g, Rectangle bounds, string text, Font font)
    {
        if (font == null || string.IsNullOrEmpty(text))
            return;
        using (StringFormat fmt = new StringFormat())
        {
            fmt.Alignment = StringAlignment.Center;
            fmt.LineAlignment = StringAlignment.Center;
            fmt.FormatFlags = StringFormatFlags.NoWrap;
            using (SolidBrush shadow = new SolidBrush(Color.FromArgb(150, 0, 0, 0)))
                g.DrawString(text, font, shadow,
                    new Rectangle(bounds.X + 1, bounds.Y + 1, bounds.Width, bounds.Height), fmt);
            using (SolidBrush brush = new SolidBrush(TextMain))
                g.DrawString(text, font, brush, bounds, fmt);
        }
    }

    private int BrightnessStrip(Graphics g, int x, int y, int inner)
    {
        _brightTrack = Rectangle.Empty;
        _brightTrack2 = Rectangle.Empty;
        _brightId = "";
        _brightId2 = "";
        _brightTrackLive = false;
        _brightTrack2Live = false;
        BrightnessMonitor[] present = new BrightnessMonitor[2];
        int presentCount;
        _brightness.CopyPresent(present, 2, out presentCount);
        BrightnessMonitor a;
        BrightnessMonitor b;
        BrightnessChrome.LayoutKind layout = BrightnessChrome.Resolve(present, presentCount, out a, out b);
        if (layout == BrightnessChrome.LayoutKind.Dual)
            return BrightnessStripDual(g, x, y, inner, a, b);
        if (layout != BrightnessChrome.LayoutKind.Single || a == null)
            return y;

        // Single controllable: keep the original full-height strip path untouched.
        _brightId = a.Id ?? "";
        _brightTrackLive = true;
        int blockH = Px(ChromeLayout.BrightBlockDip);
        int gapBelow = Px(ChromeLayout.BrightGapBelowDip);
        _brightTrack = new Rectangle(x, y, inner, blockH);
        if (g != null)
        {
            float v = a.Percent / 100f;
            if (v < 0f) v = 0f;
            if (v > 1f) v = 1f;
            Color back = _brightHover || _brightDragging
                ? Color.FromArgb(255, 0x38, 0x3D, 0x46)
                : Track;
            QuickActions.DrawFillBlock(g, _brightTrack, v, back, UiTheme.Accent);
            DrawBrightnessBadge(g, _brightTrack, a.Percent.ToString(), _fontLevel);
        }
        return y + blockH + gapBelow;
    }

    /// <summary>
    /// Two identified displays: split BrightBlockDip into thin named rows (same total height).
    /// Non-controllable rows stay visible but frosted — brand + resolution, no interaction.
    /// </summary>
    private int BrightnessStripDual(Graphics g, int x, int y, int inner, BrightnessMonitor a, BrightnessMonitor b)
    {
        int blockH = Px(ChromeLayout.BrightBlockDip);
        int gapBelow = Px(ChromeLayout.BrightGapBelowDip);
        ChromeLayout.DualBrightRows rows = ChromeLayout.DualBrightRowHeights(
            blockH, Px(ChromeLayout.BrightDualGapDip));
        _brightId = a != null ? (a.Id ?? "") : "";
        _brightId2 = b != null ? (b.Id ?? "") : "";
        _brightTrackLive = a != null && a.Controllable;
        _brightTrack2Live = b != null && b.Controllable;
        _brightTrack = new Rectangle(x, y, inner, rows.RowA);
        _brightTrack2 = new Rectangle(x, y + rows.RowA + rows.Gap, inner, rows.RowB);
        if (g != null)
        {
            DrawDualBrightRow(g, _brightTrack, a, DualRowHot(0));
            DrawDualBrightRow(g, _brightTrack2, b, DualRowHot(1));
        }
        return y + blockH + gapBelow;
    }

    private bool DualRowHot(int slot)
    {
        bool live = slot == 0 ? _brightTrackLive : _brightTrack2Live;
        if (!live)
            return false;
        if (_brightDragging)
            return string.Equals(_brightDragId, slot == 0 ? _brightId : _brightId2, StringComparison.Ordinal);
        return slot == 0 ? _brightHover : _brightHover2;
    }

    private void DrawDualBrightRow(Graphics g, Rectangle track, BrightnessMonitor mon, bool hot)
    {
        if (track.Width < 1 || track.Height < 1 || mon == null)
            return;
        Font font = _fontVolLevel ?? _fontLevel;
        if (!mon.Controllable)
        {
            Color back = Color.FromArgb(255, 0x26, 0x29, 0x2E);
            Color sheen = Color.FromArgb(255, 0x5A, 0x60, 0x6A);
            QuickActions.DrawFillBlockDisabled(g, track, back, sheen);
            DrawDualBrightnessBadge(g, track, mon.Name, BrightnessChrome.DualRightLabel(mon), font, TextMuted);
            return;
        }
        float v = mon.Percent / 100f;
        if (v < 0f) v = 0f;
        if (v > 1f) v = 1f;
        Color liveBack = hot
            ? Color.FromArgb(255, 0x38, 0x3D, 0x46)
            : Track;
        QuickActions.DrawFillBlock(g, track, v, liveBack, UiTheme.Accent);
        // Thin dual rows: compact face so name/% stay inside the fill.
        DrawDualBrightnessBadge(g, track, mon.Name, BrightnessChrome.DualRightLabel(mon), font, TextMain);
    }

    /// <summary>Sun + level digits centered horizontally in the brightness fill block.</summary>
    private void DrawBrightnessBadge(Graphics g, Rectangle bounds, string text, Font font)
    {
        if (font == null || string.IsNullOrEmpty(text))
            return;
        SizeF textSize = g.MeasureString(text, font);
        int textW = (int)Math.Ceiling(textSize.Width);
        int textH = (int)Math.Ceiling(font.GetHeight());
        int gap = Px(4);
        int icon = Math.Min(Px(14), Math.Max(Px(10), bounds.Height - Px(8)));
        int groupW = icon + gap + textW;
        int groupH = Math.Max(icon, textH);
        int left = bounds.X + Math.Max(0, (bounds.Width - groupW) / 2);
        int top = bounds.Y + Math.Max(0, (bounds.Height - groupH) / 2);
        Rectangle iconRect = new Rectangle(left, top + (groupH - icon) / 2, icon, icon);
        Rectangle textRect = new Rectangle(left + icon + gap, top + (groupH - textH) / 2, textW, textH);
        QuickActions.GlyphSun(g, iconRect, TextMain);
        using (StringFormat fmt = new StringFormat())
        {
            fmt.Alignment = StringAlignment.Center;
            fmt.LineAlignment = StringAlignment.Center;
            fmt.FormatFlags = StringFormatFlags.NoWrap;
            using (SolidBrush shadow = new SolidBrush(Color.FromArgb(150, 0, 0, 0)))
                g.DrawString(text, font, shadow,
                    new Rectangle(textRect.X + 1, textRect.Y + 1, textRect.Width, textRect.Height), fmt);
            using (SolidBrush brush = new SolidBrush(TextMain))
                g.DrawString(text, font, brush, textRect, fmt);
        }
    }

    /// <summary>Dual rows only: truncated name near-left, percent or resolution far-right (no sun).</summary>
    private void DrawDualBrightnessBadge(Graphics g, Rectangle bounds, string name, string right, Font font, Color ink)
    {
        if (font == null || bounds.Width < 1 || bounds.Height < 1)
            return;
        int pad = Math.Max(2, Px(6));
        int gap = Px(4);
        string label = right ?? "";
        SizeF rightSize = g.MeasureString(label, font);
        int rightW = (int)Math.Ceiling(rightSize.Width);
        int rightH = (int)Math.Ceiling(font.GetHeight());
        int rightX = bounds.Right - pad - rightW;
        if (rightX < bounds.X + pad)
            rightX = bounds.X + pad;
        Rectangle rightRect = new Rectangle(rightX, bounds.Y + Math.Max(0, (bounds.Height - rightH) / 2), rightW, rightH);
        int nameRight = rightX - gap;
        int nameW = Math.Max(0, nameRight - (bounds.X + pad));
        if (nameW > 0 && !string.IsNullOrEmpty(name))
        {
            Rectangle nameRect = new Rectangle(bounds.X + pad, bounds.Y, nameW, bounds.Height);
            using (StringFormat near = new StringFormat())
            {
                near.Alignment = StringAlignment.Near;
                near.LineAlignment = StringAlignment.Center;
                near.Trimming = StringTrimming.EllipsisCharacter;
                near.FormatFlags = StringFormatFlags.NoWrap;
                using (SolidBrush shadow = new SolidBrush(Color.FromArgb(120, 0, 0, 0)))
                    g.DrawString(name, font, shadow,
                        new Rectangle(nameRect.X + 1, nameRect.Y + 1, nameRect.Width, nameRect.Height), near);
                using (SolidBrush brush = new SolidBrush(ink))
                    g.DrawString(name, font, brush, nameRect, near);
            }
        }
        if (!string.IsNullOrEmpty(label))
        {
            using (StringFormat fmt = new StringFormat())
            {
                fmt.Alignment = StringAlignment.Center;
                fmt.LineAlignment = StringAlignment.Center;
                fmt.FormatFlags = StringFormatFlags.NoWrap;
                using (SolidBrush shadow = new SolidBrush(Color.FromArgb(120, 0, 0, 0)))
                    g.DrawString(label, font, shadow,
                        new Rectangle(rightRect.X + 1, rightRect.Y + 1, rightRect.Width, rightRect.Height), fmt);
                using (SolidBrush brush = new SolidBrush(ink))
                    g.DrawString(label, font, brush, rightRect, fmt);
            }
        }
    }

    internal bool BrightnessStripContains(Point clientPt)
    {
        // Wheel/drag only on live (software-controllable) strips.
        if (_brightTrackLive && _brightTrack.Width > 0 && _brightTrack.Contains(clientPt))
            return true;
        return _brightTrack2Live && _brightTrack2.Width > 0 && _brightTrack2.Contains(clientPt);
    }

    private bool TryBrightnessHit(Point clientPt, out Rectangle track, out string id)
    {
        if (_brightTrack2Live && _brightTrack2.Width > 0 && _brightTrack2.Contains(clientPt))
        {
            track = _brightTrack2;
            id = _brightId2;
            return !string.IsNullOrEmpty(id);
        }
        if (_brightTrackLive && _brightTrack.Width > 0 && _brightTrack.Contains(clientPt))
        {
            track = _brightTrack;
            id = _brightId;
            return !string.IsNullOrEmpty(id);
        }
        track = Rectangle.Empty;
        id = "";
        return false;
    }

    internal bool VolumeColumnContains(Point clientPt)
    {
        return _volTrack.Width > 0 && _volTrack.Contains(clientPt);
    }

    private void RefreshPanelVolume()
    {
        float vol;
        bool muted;
        if (_audio.TryGetVolume(out vol, out muted))
        {
            _volume01 = vol;
            _volumeMuted = muted;
            _volumeKnown = true;
        }
        else
            _volumeKnown = false;
    }

    private int Body(Graphics g, int y)
    {
        int x = Px(16);
        int inner = ContentInner();
        if (_detail == DetailMode.None)
            y = Resting(g, x, y, inner);
        else
        {
            y = PxGap(y, 4);
            if (g != null)
            {
                using (Pen hair = new Pen(Line, 1f))
                    g.DrawLine(hair, x, y, x + inner, y);
            }
            y = PxGap(y, 10);
            if (_detail == DetailMode.Cpu)
                y = CpuDetail(g, x, y, inner);
            else if (_detail == DetailMode.Memory)
                y = MemoryDetail(g, x, y, inner);
            else if (_detail == DetailMode.Gpu)
                y = GpuDetail(g, x, y, inner);
            else if (_detail == DetailMode.Disk)
                y = DiskDetail(g, x, y, inner);
        }
        return y + Px(14);
    }

    private int Header(Graphics g, int x, int y, int inner)
    {
        // Compact header row — network rates + Wi-Fi fit without dominating the drawer hit.
        int row = Px(ChromeLayout.HeaderRowDip);
        if (g != null)
        {
            DrawStatus(g, x, y, inner, row);
            int lineY = y + row + Px(4);
            using (Pen hair = new Pen(Line, 1f))
                g.DrawLine(hair, x, lineY, x + inner, lineY);
        }
        return y + row + Px(10);
    }

    private void DrawStatus(Graphics g, int x, int y, int inner, int row)
    {
        _wifiHit = Rectangle.Empty;
        _batteryHit = Rectangle.Empty;
        _chevronHit = Rectangle.Empty;
        _quick.IconRect = Rectangle.Empty;
        if (g == null)
            return;

        int gap = Px(ChromeLayout.HeaderGapDip);
        int right = x + inner;
        int padY = Px(4);
        int chevReserve = Math.Max(Px(ChromeLayout.ChevronReserveMinDip), row); // minimum left zone before network

        // 1) Battery flush right
        int battW = _snap.BatteryKnown ? EstimateBatteryWidth(g) : 0;
        int battLeft = _snap.BatteryKnown ? right - battW : right;
        int midRight = _snap.BatteryKnown ? battLeft - gap - Px(ChromeLayout.HeaderMidGapDip) : right;

        // 2) Measure network; right-align against battery
        NetworkCluster net = MeasureNetworkCluster(g, row);
        int wifiLeft = midRight - net.Width;
        int minWifiLeft = x + chevReserve + gap;
        if (wifiLeft < minWifiLeft)
            wifiLeft = minWifiLeft;
        int clusterTop = y + Math.Max(0, (row - net.RatesH) / 2);

        // 3) Drawer hit = leftover left space; glyph fills that rect symmetrically
        int chevRight = Math.Max(x + chevReserve, wifiLeft - gap);
        _chevronHit = new Rectangle(x, y, Math.Max(chevReserve, chevRight - x), row);
        bool open = QuickPopupOpen();
        if (_chevronHot || open)
            FillRound(g, _chevronHit, Px(8), UiTheme.Hover);
        int facePad = Math.Max(Px(4), Math.Min(_chevronHit.Width, _chevronHit.Height) / 10);
        Rectangle drawerFace = Rectangle.Inflate(_chevronHit, -facePad, -facePad);
        if (drawerFace.Width < Px(18) || drawerFace.Height < Px(18))
            drawerFace = _chevronHit;
        DrawHeaderDrawerGlyph(g, drawerFace, open || _chevronHot ? TextMain : TextMuted);

        // 4) Network cluster
        _wifiHit = new Rectangle(wifiLeft - Px(2), y, net.Width + Px(4), row);
        if (_wifiHot)
            FillRound(g, _wifiHit, Px(8), UiTheme.Hover);
        DrawNetworkCluster(g, wifiLeft, clusterTop, net);

        // 5) Battery
        if (_snap.BatteryKnown)
        {
            int divX = Math.Max(_wifiHit.Right + gap, battLeft - Px(4));
            using (Pen pen = new Pen(Line, 1f))
                g.DrawLine(pen, divX, y + padY, divX, y + row - padY);
            _batteryHit = new Rectangle(battLeft - Px(2), y, right - battLeft + Px(2), row);
            if (_batteryHot)
                FillRound(g, _batteryHit, Px(8), UiTheme.Hover);
            DrawHeaderBatteryLeft(g, battLeft, y, row, right);
        }
    }

    private struct NetworkCluster
    {
        public int Width;
        public int Wifi;
        public int RatesH;
        public int LineH;
        public int RowGap;
        public int ClusterGap;
        public int ArrowColW;
        public int RateTextW;
        public string DownSpeed;
        public string UpSpeed;
        public Font RateFont;
    }

    private NetworkCluster MeasureNetworkCluster(Graphics g, int row)
    {
        NetworkCluster net = new NetworkCluster();
        float down = _snap.NetKnown ? _snap.DownMBps : 0f;
        float up = _snap.NetKnown ? _snap.UpMBps : 0f;
        net.DownSpeed = down.ToString("0.00") + " MB/s";
        net.UpSpeed = up.ToString("0.00") + " MB/s";
        const string ArrowDown = "\u2193";
        const string ArrowUp = "\u2191";
        // Fixed sample so digit changes (0.09 → 12.34) do not resize the cluster / drawer hit.
        string rateSample = ChromeLayout.NetworkRateSample;
        net.RateFont = _fontRate ?? _fontLabel;
        net.LineH = Math.Max(Px(12), (int)Math.Ceiling(net.RateFont.GetHeight()));
        net.RowGap = Math.Max(1, Px(2));
        SizeF arrowDownSize;
        SizeF arrowUpSize;
        SizeF sampleSize;
        using (StringFormat measure = new StringFormat(StringFormat.GenericTypographic))
        {
            measure.FormatFlags |= StringFormatFlags.MeasureTrailingSpaces;
            arrowDownSize = g.MeasureString(ArrowDown, net.RateFont, int.MaxValue, measure);
            arrowUpSize = g.MeasureString(ArrowUp, net.RateFont, int.MaxValue, measure);
            sampleSize = g.MeasureString(rateSample, net.RateFont, int.MaxValue, measure);
        }
        net.ArrowColW = Math.Max((int)Math.Ceiling(arrowDownSize.Width), (int)Math.Ceiling(arrowUpSize.Width)) + Px(4);
        net.RateTextW = (int)Math.Ceiling(sampleSize.Width) + Px(2);
        int rateColW = net.ArrowColW + net.RateTextW;
        net.RatesH = net.LineH * 2 + net.RowGap;
        int maxSide = row - Px(6);
        if (net.RatesH > maxSide)
        {
            net.LineH = Math.Max(Px(10), (maxSide - net.RowGap) / 2);
            net.RatesH = net.LineH * 2 + net.RowGap;
        }
        net.Wifi = net.RatesH;
        net.ClusterGap = Px(6);
        net.Width = net.Wifi + net.ClusterGap + rateColW;
        return net;
    }

    private void DrawNetworkCluster(Graphics g, int wifiLeft, int clusterTop, NetworkCluster net)
    {
        const string ArrowDown = "\u2193";
        const string ArrowUp = "\u2191";
        DrawWifi(g, new Rectangle(wifiLeft, clusterTop, net.Wifi, net.Wifi),
            _snap.WifiUp || _snap.NetKnown, true);
        int ratesX = wifiLeft + net.Wifi + net.ClusterGap;
        DrawNetworkRateRow(g, ratesX, clusterTop, net.LineH, net.ArrowColW, net.RateTextW,
            ArrowDown, net.DownSpeed, net.RateFont, UiTheme.Down);
        DrawNetworkRateRow(g, ratesX, clusterTop + net.LineH + net.RowGap, net.LineH, net.ArrowColW, net.RateTextW,
            ArrowUp, net.UpSpeed, net.RateFont, UiTheme.Up);
    }

    /// <summary>
    /// Quick-settings control that fills the drawer hit zone: rounded plate + centered 2×2
    /// tile grid. No open/close caret — drawer auto-dismisses; hover fill is the affordance.
    /// </summary>
    private static void DrawHeaderDrawerGlyph(Graphics g, Rectangle r, Color ink)
    {
        if (r.Width < 4 || r.Height < 4)
            return;

        SmoothingMode prev = g.SmoothingMode;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        int radius = Math.Max(4, Math.Min(r.Width, r.Height) / 5);
        float plateStroke = Math.Max(1.5f, Math.Min(r.Width, r.Height) * 0.04f);
        using (Pen platePen = new Pen(Color.FromArgb(120, ink), plateStroke))
        using (GraphicsPath path = Round(r, radius))
            g.DrawPath(platePen, path);

        // Content sits in the largest centered square inside the plate (symmetric in a wide hit).
        int contentPad = Math.Max(3, Math.Min(r.Width, r.Height) / 6);
        int side = Math.Min(r.Width, r.Height) - contentPad * 2;
        if (side < 8)
            side = Math.Min(r.Width, r.Height) - 2;
        if (side < 4)
        {
            g.SmoothingMode = prev;
            return;
        }
        Rectangle content = new Rectangle(
            r.X + (r.Width - side) / 2,
            r.Y + (r.Height - side) / 2,
            side,
            side);

        int gap = Math.Max(3, side / 8);
        int cell = (side - gap) / 2;
        if (cell < 3)
            cell = 3;
        int grid = cell * 2 + gap;
        int gx = content.X + (content.Width - grid) / 2;
        int gy = content.Y + (content.Height - grid) / 2;
        int tileR = Math.Max(2, cell / 4);
        using (SolidBrush brush = new SolidBrush(ink))
        {
            for (int row = 0; row < 2; row++)
            {
                for (int col = 0; col < 2; col++)
                {
                    Rectangle tile = new Rectangle(
                        gx + col * (cell + gap),
                        gy + row * (cell + gap),
                        cell,
                        cell);
                    using (GraphicsPath tilePath = Round(tile, tileR))
                        g.FillPath(brush, tilePath);
                }
            }
        }
        g.SmoothingMode = prev;
    }

    private int EstimateBatteryWidth(Graphics g)
    {
        Font battFont = _fontBattery ?? _fontValue;
        // Fixed slot (100% + icon pair) so 9%→100% and plug/bolt changes do not twitch the header.
        SizeF size = g.MeasureString("100%", battFont);
        int icon = Px(ChromeLayout.BatteryIconDip);
        int gap = Px(ChromeLayout.BatteryIconGapDip);
        return (int)Math.Ceiling(size.Width) + 2 * (icon + gap) + Px(ChromeLayout.BatterySlotPadDip);
    }

    private void DrawHeaderBatteryLeft(Graphics g, int x, int y, int row, int rightLimit)
    {
        string percent = _snap.BatteryPercent + "%";
        Font battFont = _fontBattery ?? _fontValue;
        bool plug = _snap.AcKnown && _snap.PluggedIn;
        bool cell = _snap.AcKnown && !_snap.PluggedIn;
        bool bolt = _snap.Charging;
        int s = Px(ChromeLayout.BatteryIconDip);
        int gap = Px(ChromeLayout.BatteryIconGapDip);
        int slot = EstimateBatteryWidth(g);
        if (x + slot > rightLimit)
            slot = Math.Max(Px(40), rightLimit - x);
        // Center the icon+% group inside the fixed slot (symmetric in the battery hit).
        SizeF pctSize = g.MeasureString(percent, battFont);
        int pctW = (int)Math.Ceiling(pctSize.Width) + Px(1);
        int iconsW = 0;
        if (plug || cell)
            iconsW += s + gap;
        if (bolt)
            iconsW += s + gap;
        int groupW = iconsW + pctW;
        int cursor = x + Math.Max(0, (slot - groupW) / 2);
        int gy = y + (row - s) / 2;
        if (plug)
        {
            DrawPlug(g, new Rectangle(cursor, gy, s, s), TextMuted);
            cursor += s + gap;
        }
        else if (cell)
        {
            DrawCell(g, new Rectangle(cursor, gy, s, s), TextMuted);
            cursor += s + gap;
        }
        if (bolt)
        {
            DrawBolt(g, new Rectangle(cursor, gy, s, s), TextMuted);
            cursor += s + gap;
        }
        using (SolidBrush brush = new SolidBrush(TextMain))
        using (StringFormat fmt = new StringFormat())
        {
            fmt.Alignment = StringAlignment.Near;
            fmt.LineAlignment = StringAlignment.Center;
            fmt.FormatFlags = StringFormatFlags.NoWrap;
            fmt.Trimming = StringTrimming.None;
            g.DrawString(percent, battFont, brush, new Rectangle(cursor, y, pctW, row), fmt);
        }
    }

    private static void DrawWifi(Graphics g, Rectangle r, bool up, bool accent)
    {
        Color ink = !up ? UiTheme.Muted : (accent ? UiTheme.Down : UiTheme.Text);
        float pad = Math.Max(1f, Math.Min(r.Width, r.Height) * 0.06f);
        float size = Math.Min(r.Width, r.Height) - pad * 2f;
        float left = r.Left + (r.Width - size) / 2f;
        float top = r.Top + (r.Height - size) / 2f;
        float cx = left + size / 2f;
        // Fan centered in the square (not sunk to the bottom — that looked lower than the meters).
        float cy = top + size * 0.78f;
        float stroke = Math.Max(2.2f, size * 0.12f);
        SmoothingMode prev = g.SmoothingMode;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using (Pen pen = new Pen(ink, stroke))
        {
            pen.StartCap = LineCap.Round;
            pen.EndCap = LineCap.Round;
            pen.LineJoin = LineJoin.Round;
            float[] diams = new float[] { size * 0.90f, size * 0.58f, size * 0.28f };
            const float start = 215f;
            const float sweep = 110f;
            for (int i = 0; i < diams.Length; i++)
            {
                float d = diams[i];
                g.DrawArc(pen, cx - d / 2f, cy - d / 2f, d, d, start, sweep);
            }
            float dot = Math.Max(3f, size * 0.14f);
            using (SolidBrush brush = new SolidBrush(ink))
                g.FillEllipse(brush, cx - dot / 2f, cy - dot / 2f, dot, dot);
            if (!up)
            {
                using (Pen slash = new Pen(ink, stroke))
                {
                    slash.StartCap = LineCap.Round;
                    slash.EndCap = LineCap.Round;
                    g.DrawLine(slash, left + size * 0.12f, top + size * 0.12f,
                        left + size * 0.88f, top + size * 0.78f);
                }
            }
        }
        g.SmoothingMode = prev;
    }

    /// <summary>
    /// One rate line: arrow and speed share the same font + LineAlignment so they sit on one baseline.
    /// Fixed arrow + rate text columns keep ↓/↑ aligned and stop width twitch as digits change.
    /// </summary>
    private static void DrawNetworkRateRow(Graphics g, int x, int y, int lineH, int arrowColW, int rateTextW,
        string arrow, string speed, Font font, Color color)
    {
        Rectangle arrowRect = new Rectangle(x, y, arrowColW, lineH);
        Rectangle textRect = new Rectangle(x + arrowColW, y, rateTextW, lineH);
        using (SolidBrush brush = new SolidBrush(color))
        using (StringFormat arrowFmt = new StringFormat(StringFormat.GenericTypographic))
        using (StringFormat textFmt = new StringFormat(StringFormat.GenericTypographic))
        {
            arrowFmt.Alignment = StringAlignment.Center;
            arrowFmt.LineAlignment = StringAlignment.Center;
            arrowFmt.FormatFlags |= StringFormatFlags.NoWrap;
            textFmt.Alignment = StringAlignment.Near;
            textFmt.LineAlignment = StringAlignment.Center;
            textFmt.FormatFlags |= StringFormatFlags.NoWrap;
            g.DrawString(arrow, font, brush, arrowRect, arrowFmt);
            g.DrawString(speed, font, brush, textRect, textFmt);
        }
    }

    private int Chips(Graphics g, int x, int y, int inner)
    {
        int gap = Px(8);
        int chipW = (inner - gap * 3) / 4;
        int h = Px(28);
        _cpuChip = new Rectangle(x, y, chipW, h);
        _memChip = new Rectangle(x + (chipW + gap), y, chipW, h);
        _gpuChip = new Rectangle(x + (chipW + gap) * 2, y, chipW, h);
        _diskChip = new Rectangle(x + (chipW + gap) * 3, y, inner - (chipW + gap) * 3, h);
        if (g != null)
        {
            DrawChip(g, _cpuChip, "CPU", _detail == DetailMode.Cpu, Cpu, _chipHoverCpu);
            DrawChip(g, _memChip, "Memory", _detail == DetailMode.Memory, Mem, _chipHoverMem);
            DrawChip(g, _gpuChip, "GPU", _detail == DetailMode.Gpu, Gpu, _chipHoverGpu);
            DrawChip(g, _diskChip, "Disk", _detail == DetailMode.Disk, TextMain, _chipHoverDisk);
        }
        return y + h + Px(14);
    }

    private int Resting(Graphics g, int x, int y, int inner)
    {
        // Glance only: CPU + Memory. GPU / Disk live behind metric chips.
        y = CpuSection(g, x, y, inner);
        return MemorySection(g, x, y, inner);
    }

    private int CpuSection(Graphics g, int x, int y, int inner)
    {
        string pct = _snap.CpuKnown ? Percent(_snap.CpuPercent) : "--";
        y = RestingGraph(g, x, y, inner, _snap.CpuHistory, Cpu, "CPU", pct,
            _snap.CpuTempKnown, _snap.CpuCelsius);
        y = ProcessorSection(g, x, y, inner);
        if (_snap.ClockKnown)
            y = RestingFact(g, x, y, inner, "Clock", FormatGHz(_snap.ClockMHz));
        if (_snap.CoreMHz != null && _snap.CoreMHz.Length > 0)
        {
            y = Caption(g, x, y, "Cores");
            y = CoreGrid(g, x, y, inner, _snap.CoreMHz);
        }
        return y + Px(6);
    }

    private int MemorySection(Graphics g, int x, int y, int inner)
    {
        string pct = "--";
        if (_snap.MemoryTotal > 0)
            pct = Percent(100f * (float)_snap.MemoryUsed / (float)_snap.MemoryTotal);
        y = RestingGraph(g, x, y, inner, _snap.MemoryHistory, Mem, "Memory", pct,
            _snap.MemTempKnown, _snap.MemCelsius);
        if (_snap.MemoryTotal > 0)
            y = RestingFact(g, x, y, inner, "In use", FormatBytes(_snap.MemoryUsed) + " of " + FormatBytes(_snap.MemoryTotal));
        if (_snap.CommitKnown)
            y = RestingFact(g, x, y, inner, "Committed", FormatBytes(_snap.Committed) + " / " + FormatBytes(_snap.CommitLimit));
        if (_snap.CachedKnown)
            y = RestingFact(g, x, y, inner, "Cached", FormatBytes(_snap.Cached));
        // Pools stay on Memory detail (chip view).
        return ModuleFacts(g, x, y, inner);
    }

    private int CpuDetail(Graphics g, int x, int y, int inner)
    {
        y = Heading(g, x, y, inner, "CPU", false, _snap.CpuTempKnown, _snap.CpuCelsius);
        y = Graph(g, x, y, inner, _snap.CpuHistory, Cpu, false);
        y = Fact(g, x, y, inner, "Usage", _snap.CpuKnown ? Percent(_snap.CpuPercent) : "--");
        y = ProcessorSection(g, x, y, inner);
        if (_snap.ClockKnown)
            y = Fact(g, x, y, inner, "Clock", FormatGHz(_snap.ClockMHz));
        if (_snap.CoreMHz != null && _snap.CoreMHz.Length > 0)
        {
            y = Caption(g, x, y, "Cores");
            y = CoreGrid(g, x, y, inner, _snap.CoreMHz);
        }
        y = ProcessSection(g, x, y, inner, false);
        return AppList(g, x, y, inner, _snap.ByCpu, true, 6);
    }

    private int MemoryDetail(Graphics g, int x, int y, int inner)
    {
        y = Heading(g, x, y, inner, "Memory", false, _snap.MemTempKnown, _snap.MemCelsius);
        y = Graph(g, x, y, inner, _snap.MemoryHistory, Mem, true);
        y = Fact(g, x, y, inner, "In use", FormatBytes(_snap.MemoryUsed) + " of " + FormatBytes(_snap.MemoryTotal));
        if (_snap.CommitKnown)
            y = Fact(g, x, y, inner, "Committed", FormatBytes(_snap.Committed) + " / " + FormatBytes(_snap.CommitLimit));
        if (_snap.CachedKnown)
            y = Fact(g, x, y, inner, "Cached", FormatBytes(_snap.Cached));
        if (_snap.PoolKnown)
        {
            y = Fact(g, x, y, inner, "Paged pool", FormatBytes(_snap.PagedPool));
            y = Fact(g, x, y, inner, "Nonpaged pool", FormatBytes(_snap.NonPagedPool));
        }
        if (_snap.SpeedKnown)
            y = Fact(g, x, y, inner, "Speed", _snap.SpeedMHz + " MHz");
        if (_snap.ModuleCount > 0)
            y = Fact(g, x, y, inner, "Installed", _snap.ModuleCount + " modules  " + FormatBytes(_snap.InstalledBytes));
        if (_snap.ReservedKnown)
            y = Fact(g, x, y, inner, "Reserved", FormatBytes(_snap.HardwareReserved));
        y = ProcessSection(g, x, y, inner, true);
        return AppList(g, x, y, inner, _snap.ByMemory, false, 0);
    }

    private int GpuDetail(Graphics g, int x, int y, int inner)
    {
        y = Heading(g, x, y, inner, "GPU", false, _snap.GpuTempKnown, _snap.GpuCelsius);
        if (!_snap.GpuKnown)
            return Fact(g, x, y, inner, "GPU", "Counters are not available");
        y = Fact(g, x, y, inner, "Usage", Percent(_snap.GpuPercent));
        y = Graph(g, x, y, inner, _snap.GpuHistory, Gpu, true);
        if (!_snap.GpuMemoryKnown && !_snap.GpuSharedKnown)
            return y;
        y = SectionBreak(g, x, y, inner);
        if (g != null)
        {
            using (SolidBrush brush = new SolidBrush(TextMain))
                g.DrawString("Adapter", _fontLabel, brush, x, y);
        }
        y += _textH + Px(8);
        if (_snap.GpuMemoryKnown)
            y = Fact(g, x, y, inner, "Dedicated", FormatBytes(_snap.GpuMemoryUsed));
        if (_snap.GpuSharedKnown)
            y = Fact(g, x, y, inner, "Shared", FormatBytes(_snap.GpuShared));
        return y;
    }

    private int DiskDetail(Graphics g, int x, int y, int inner)
    {
        if (!_snap.DiskKnown && !_snap.DiskSpaceKnown && (_snap.Drives == null || _snap.Drives.Length == 0))
            return Fact(g, x, y, inner, "Disk", "Counters are not available");
        if (_snap.DiskKnown)
            y = Graph(g, x, y, inner, _snap.DiskHistory, TextMain, true);
        if (_snap.DiskSpaceKnown)
            y = Fact(g, x, y, inner, "In use", FormatBytes(_snap.DiskUsed) + " of " + FormatBytes(_snap.DiskTotal));
        if (_snap.DiskKnown)
        {
            y = Fact(g, x, y, inner, "Read", FormatRate(_snap.DiskReadMBps));
            y = Fact(g, x, y, inner, "Write", FormatRate(_snap.DiskWriteMBps));
        }
        if (_snap.Drives == null)
            return y;
        for (int i = 0; i < _snap.Drives.Length; i++)
        {
            DiskDrive drive = _snap.Drives[i];
            string name = string.IsNullOrEmpty(drive.Name) ? "Disk" : drive.Name;
            string value = FormatBytes(drive.Bytes);
            if (!string.IsNullOrEmpty(drive.Media))
                value = value + "  " + drive.Media;
            y = Fact(g, x, y, inner, name, value);
        }
        return y;
    }

    private int Heading(Graphics g, int x, int y, int inner, string title, bool rule)
    {
        return Heading(g, x, y, inner, title, rule, false, 0);
    }

    private int Heading(Graphics g, int x, int y, int inner, string title, bool rule, bool tempKnown, int celsius)
    {
        if (rule)
            y = SectionBreak(g, x, y, inner);
        if (g != null)
        {
            int tempW = 0;
            if (tempKnown)
            {
                string tempText = celsius.ToString() + " \u00b0C";
                SizeF size = g.MeasureString(tempText, _fontValue);
                tempW = (int)Math.Ceiling(size.Width) + Px(4);
                Rectangle box = new Rectangle(x + inner - tempW, y, tempW, _textH);
                using (SolidBrush brush = new SolidBrush(TempInk(celsius)))
                using (StringFormat fmt = new StringFormat())
                {
                    fmt.Alignment = StringAlignment.Far;
                    fmt.LineAlignment = StringAlignment.Center;
                    fmt.FormatFlags = StringFormatFlags.NoWrap;
                    g.DrawString(tempText, _fontValue, brush, box, fmt);
                }
            }
            Rectangle titleBox = new Rectangle(x, y, Math.Max(Px(24), inner - tempW), _textH);
            using (SolidBrush brush = new SolidBrush(TextMain))
            using (StringFormat left = new StringFormat())
            {
                left.Alignment = StringAlignment.Near;
                left.LineAlignment = StringAlignment.Center;
                left.FormatFlags = StringFormatFlags.NoWrap;
                left.Trimming = StringTrimming.EllipsisCharacter;
                g.DrawString(title, _fontLabel, brush, titleBox, left);
            }
        }
        return y + _textH + Px(8);
    }

    private static Color TempInk(int celsius)
    {
        if (celsius >= 85)
            return TempHot;
        if (celsius >= 70)
            return TempWarm;
        return TempCool;
    }

    private int ModuleFacts(Graphics g, int x, int y, int inner)
    {
        bool speed = _snap.SpeedKnown && _snap.SpeedMHz > 0;
        bool count = _snap.ModuleCount > 0;
        bool installed = _snap.InstalledBytes > 0;
        bool reserved = _snap.ReservedKnown;
        if (!speed && !count && !installed && !reserved)
            return y;
        int gap = Px(16);
        int half = (inner - gap) / 2;
        if (speed && count)
            y = PairRow(g, x, y, half, gap, "Speed", _snap.SpeedMHz + " MHz", "Modules", _snap.ModuleCount.ToString());
        else if (speed)
            y = Fact(g, x, y, inner, "Speed", _snap.SpeedMHz + " MHz");
        else if (count)
            y = Fact(g, x, y, inner, "Modules", _snap.ModuleCount.ToString());
        if (installed && reserved)
            y = PairRow(g, x, y, half, gap, "Installed", FormatBytes(_snap.InstalledBytes), "Reserved", FormatBytes(_snap.HardwareReserved));
        else if (installed)
            y = Fact(g, x, y, inner, "Installed", FormatBytes(_snap.InstalledBytes));
        else if (reserved)
            y = Fact(g, x, y, inner, "Reserved", FormatBytes(_snap.HardwareReserved));
        return y;
    }

    private int AppList(Graphics g, int x, int y, int inner, AppUse[] rows, bool cpu, int max)
    {
        int n = 0;
        if (rows != null)
        {
            n = rows.Length;
            if (max > 0 && n > max)
                n = max;
        }
        if (n == 0)
            return Fact(g, x, y, inner, "Apps", "None yet");
        float peak = 1f;
        for (int i = 0; i < n; i++)
        {
            float v = cpu ? rows[i].CpuPercent : rows[i].MemoryBytes;
            if (v > peak) peak = v;
        }
        for (int i = 0; i < n; i++)
        {
            string label = rows[i].Name;
            if (rows[i].Count > 1)
                label = label + " \u00d7" + rows[i].Count;
            string value = cpu ? Percent(rows[i].CpuPercent) : FormatBytes(rows[i].MemoryBytes);
            float frac = cpu ? rows[i].CpuPercent / peak : rows[i].MemoryBytes / peak;
            y = AppRow(g, x, y, inner, label, value, frac, BarColor(rows[i].Name));
        }
        return y;
    }

    private int AppRow(Graphics g, int x, int y, int inner, string name, string value, float frac, Color color)
    {
        if (frac < 0f) frac = 0f;
        if (frac > 1f) frac = 1f;
        int barY = y + _textH + Px(4);
        int barH = Px(4);
        if (g != null)
        {
            TextPair(g, x, y, inner, name, value, true);
            FillRound(g, new Rectangle(x, barY, inner, barH), Px(2), Track);
            int fill = (int)(inner * frac);
            if (fill > 0)
                FillRound(g, new Rectangle(x, barY, Math.Max(fill, Px(3)), barH), Px(2), color);
        }
        return barY + barH + Px(10);
    }

    private int ProcessSection(Graphics g, int x, int y, int inner, bool trim)
    {
        y = SectionBreak(g, x, y, inner);
        int rowH = Px(28);
        if (trim)
        {
            _trimRect = new Rectangle(x + inner - Px(72), y, Px(72), rowH);
            if (g != null)
                DrawChip(g, _trimRect, "Trim", false, Mem, _trimHover);
        }
        if (g != null)
        {
            using (SolidBrush brush = new SolidBrush(TextMain))
                g.DrawString("Current processes", _fontLabel, brush, x, y + (rowH - _textH) / 2);
        }
        return y + rowH + Px(8);
    }

    private int SectionBreak(Graphics g, int x, int y, int inner)
    {
        y = PxGap(y, 6);
        if (g != null)
        {
            using (Pen hair = new Pen(Line, 1f))
                g.DrawLine(hair, x, y, x + inner, y);
        }
        return PxGap(y, 12);
    }

    private int Fact(Graphics g, int x, int y, int inner, string label, string value)
    {
        if (g != null)
            TextPair(g, x, y, inner, label, value, false);
        return y + _textH + Px(8);
    }

    /// <summary>Tighter fact row for the compact CPU+Memory resting overview.</summary>
    private int RestingFact(Graphics g, int x, int y, int inner, string label, string value)
    {
        if (g != null)
            TextPair(g, x, y, inner, label, value, false);
        return y + _textH + Px(5);
    }

    private int ProcessorSection(Graphics g, int x, int y, int inner)
    {
        bool named = !string.IsNullOrEmpty(_snap.CpuName);
        bool cores = _snap.CpuCores > 0 || _snap.CpuThreads > 0;
        bool rated = _snap.CpuMaxMHz > 0 || _snap.CpuL3Kb > 0;
        if (!named && !cores && !rated)
            return y;
        if (named)
        {
            if (g != null)
            {
                using (SolidBrush brush = new SolidBrush(TextMain))
                using (StringFormat fmt = CenterFormat())
                {
                    Rectangle box = new Rectangle(x, y, inner, _textH);
                    g.DrawString(_snap.CpuName, _fontValue, brush, box, fmt);
                }
            }
            y += _textH + Px(8);
        }
        int gap = Px(16);
        int half = (inner - gap) / 2;
        if (cores)
        {
            string coreText = _snap.CpuCores > 0 ? _snap.CpuCores.ToString() : "--";
            string threadText = _snap.CpuThreads > 0 ? _snap.CpuThreads.ToString() : "--";
            y = PairRow(g, x, y, half, gap, "Cores", coreText, "Threads", threadText);
        }
        if (rated)
        {
            string clockText = _snap.CpuMaxMHz > 0 ? FormatGHz(_snap.CpuMaxMHz) : "--";
            string cacheText = _snap.CpuL3Kb > 0 ? FormatCache(_snap.CpuL3Kb) : "--";
            y = PairRow(g, x, y, half, gap, "Rated", clockText, "L3", cacheText);
        }
        return y;
    }

    private int PairRow(Graphics g, int x, int y, int half, int gap, string leftLabel, string leftValue, string rightLabel, string rightValue)
    {
        if (g != null)
        {
            TextPair(g, x, y, half, leftLabel, leftValue, false);
            TextPair(g, x + half + gap, y, half, rightLabel, rightValue, false);
        }
        return y + _textH + Px(6);
    }

    private static string FormatCache(int kb)
    {
        if (kb >= 1024 && kb % 1024 == 0)
            return (kb / 1024).ToString() + " MB";
        if (kb >= 1024)
            return (kb / 1024f).ToString("0.0") + " MB";
        return kb.ToString() + " KB";
    }

    private int Caption(Graphics g, int x, int y, string text)
    {
        if (g != null)
        {
            using (SolidBrush brush = new SolidBrush(TextMuted))
                g.DrawString(text, _fontLabel, brush, x, y);
        }
        return y + _textH + Px(6);
    }

    private int Graph(Graphics g, int x, int y, int inner, float[] values, Color color, bool rangeLabel)
    {
        return DrawGraph(g, x, y, inner, values, color, rangeLabel, null, null, false, 0, Px(12));
    }

    /// <summary>
    /// Resting sparkline with title + current % (+ temp) in the graph chrome — no separate heading row.
    /// </summary>
    private int RestingGraph(Graphics g, int x, int y, int inner, float[] values, Color color,
        string title, string percentText, bool tempKnown, int celsius)
    {
        return DrawGraph(g, x, y, inner, values, color, false, title, percentText, tempKnown, celsius, Px(8));
    }

    private int DrawGraph(Graphics g, int x, int y, int inner, float[] values, Color color, bool rangeLabel,
        string title, string percentText, bool tempKnown, int celsius, int afterGap)
    {
        int h = Px(78);
        Rectangle bounds = new Rectangle(x, y, inner, h);
        bool chrome = !string.IsNullOrEmpty(title) || !string.IsNullOrEmpty(percentText) || tempKnown;
        if (g != null)
        {
            FillRound(g, bounds, Px(8), Track);
            int chromeBottom = bounds.Top + Px(4);
            if (chrome)
            {
                int pad = Px(8);
                int top = bounds.Top + Px(4);
                int cursor = bounds.Right - pad;
                int cluster = 0;
                if (!string.IsNullOrEmpty(percentText))
                {
                    SizeF pctSize = g.MeasureString(percentText, _fontValue);
                    int pctW = (int)Math.Ceiling(pctSize.Width);
                    cursor -= pctW;
                    using (SolidBrush brush = new SolidBrush(TextMain))
                        g.DrawString(percentText, _fontValue, brush, cursor, top);
                    cluster += pctW;
                }
                if (tempKnown)
                {
                    string tempText = celsius.ToString() + " \u00b0C";
                    SizeF tempSize = g.MeasureString(tempText, _fontLabel);
                    int tempW = (int)Math.Ceiling(tempSize.Width);
                    if (cluster > 0)
                        cursor -= Px(8);
                    cursor -= tempW;
                    using (SolidBrush brush = new SolidBrush(TempInk(celsius)))
                        g.DrawString(tempText, _fontLabel, brush, cursor, top);
                    cluster += tempW + (cluster > 0 ? Px(8) : 0);
                }
                if (!string.IsNullOrEmpty(title))
                {
                    int titleMax = Math.Max(Px(24), inner - pad * 2 - cluster - Px(8));
                    Rectangle titleBox = new Rectangle(bounds.X + pad, top, titleMax, _textH);
                    using (SolidBrush brush = new SolidBrush(TextMain))
                    using (StringFormat left = new StringFormat())
                    {
                        left.Alignment = StringAlignment.Near;
                        left.LineAlignment = StringAlignment.Near;
                        left.FormatFlags = StringFormatFlags.NoWrap;
                        left.Trimming = StringTrimming.EllipsisCharacter;
                        g.DrawString(title, _fontLabel, brush, titleBox, left);
                    }
                }
                chromeBottom = top + Math.Max(_textH, (int)Math.Ceiling(_fontValue.GetHeight()));
            }
            if (values != null && values.Length >= 2)
            {
                float max = 100f;
                PointF[] pts = new PointF[values.Length];
                float step = (bounds.Width - Px(16)) / (float)(values.Length - 1);
                float lo = values[0];
                float hi = values[0];
                int topPad = chrome ? Math.Max(Px(22), chromeBottom - bounds.Top + Px(4)) : Px(12);
                float plotH = bounds.Height - topPad - Px(8);
                if (plotH < Px(24))
                    plotH = Px(24);
                for (int i = 0; i < values.Length; i++)
                {
                    float v = values[i];
                    if (v < 0f) v = 0f;
                    if (v > max) v = max;
                    if (v < lo) lo = v;
                    if (v > hi) hi = v;
                    float py = bounds.Bottom - Px(8) - plotH * (v / max);
                    pts[i] = new PointF(bounds.X + Px(8) + step * i, py);
                }
                int mid = bounds.Top + topPad + (int)(plotH / 2f);
                using (Pen grid = new Pen(Color.FromArgb(80, Line), 1f))
                    g.DrawLine(grid, bounds.Left + Px(8), mid, bounds.Right - Px(8), mid);
                PointF[] area = new PointF[pts.Length + 2];
                for (int i = 0; i < pts.Length; i++)
                    area[i] = pts[i];
                area[pts.Length] = new PointF(pts[pts.Length - 1].X, bounds.Bottom - Px(8));
                area[pts.Length + 1] = new PointF(pts[0].X, bounds.Bottom - Px(8));
                using (SolidBrush wash = new SolidBrush(Color.FromArgb(56, color)))
                    g.FillPolygon(wash, area);
                using (Pen pen = new Pen(color, 1.6f))
                {
                    pen.LineJoin = LineJoin.Round;
                    g.DrawLines(pen, pts);
                }
                if (rangeLabel && !chrome)
                {
                    string span = ((int)Math.Round(lo)).ToString() + "-" + ((int)Math.Round(hi)).ToString() + "%";
                    SizeF size = g.MeasureString(span, _fontLabel);
                    using (SolidBrush brush = new SolidBrush(TextMuted))
                        g.DrawString(span, _fontLabel, brush, bounds.Right - Px(8) - size.Width, bounds.Top + Px(4));
                }
            }
        }
        return y + h + afterGap;
    }

    private int CoreGrid(Graphics g, int x, int y, int inner, int[] mhz)
    {
        int cols = 6;
        int rows = (mhz.Length + cols - 1) / cols;
        int cellH = Px(28);
        int cellW = inner / cols;
        if (g != null)
        {
            for (int i = 0; i < mhz.Length; i++)
            {
                int col = i % cols;
                int row = i / cols;
                Rectangle cell = new Rectangle(x + col * cellW, y + row * cellH, cellW, cellH);
                using (SolidBrush brush = new SolidBrush(TextMain))
                using (StringFormat fmt = CenterFormat())
                {
                    g.DrawString((mhz[i] / 1000f).ToString("0.00"), _fontLabel, brush, cell, fmt);
                }
            }
        }
        return y + rows * cellH + Px(8);
    }

    private static void DrawPlug(Graphics g, Rectangle r, Color color)
    {
        using (Pen pen = new Pen(color, 1.6f))
        {
            pen.StartCap = LineCap.Round;
            pen.EndCap = LineCap.Round;
            int left = r.Left + r.Width / 4;
            int right = r.Right - r.Width / 4;
            int prongBot = r.Top + r.Height / 3;
            g.DrawLine(pen, left, r.Top + 1, left, prongBot);
            g.DrawLine(pen, right, r.Top + 1, right, prongBot);
            int bodyBot = r.Top + (r.Height * 2) / 3;
            g.DrawRectangle(pen, left - 1, prongBot, (right - left) + 2, bodyBot - prongBot);
            g.DrawLine(pen, r.Left + r.Width / 2, bodyBot, r.Left + r.Width / 2, r.Bottom - 1);
        }
    }

    private static void DrawCell(Graphics g, Rectangle r, Color color)
    {
        int nub = Math.Max(2, r.Width / 8);
        Rectangle body = new Rectangle(r.Left, r.Top + 2, r.Width - nub - 1, r.Height - 4);
        using (Pen pen = new Pen(color, 1.6f))
            g.DrawRectangle(pen, body);
        int nubH = Math.Max(2, r.Height / 3);
        using (SolidBrush brush = new SolidBrush(color))
            g.FillRectangle(brush, body.Right, r.Top + (r.Height - nubH) / 2, nub, nubH);
    }

    private static void DrawBolt(Graphics g, Rectangle r, Color color)
    {
        Point[] pts = new Point[]
        {
            new Point(r.Left + r.Width * 3 / 5, r.Top + 1),
            new Point(r.Left + r.Width / 5, r.Top + r.Height / 2),
            new Point(r.Left + r.Width / 2, r.Top + r.Height / 2),
            new Point(r.Left + r.Width * 2 / 5, r.Bottom - 1),
            new Point(r.Left + r.Width * 4 / 5, r.Top + r.Height / 2),
            new Point(r.Left + r.Width * 11 / 20, r.Top + r.Height / 2)
        };
        using (SolidBrush brush = new SolidBrush(color))
            g.FillPolygon(brush, pts);
    }

    private void TextPair(Graphics g, int x, int y, int inner, string label, string value, bool hugValue)
    {
        using (StringFormat measure = new StringFormat(StringFormat.GenericTypographic))
        {
            measure.FormatFlags = StringFormatFlags.NoWrap;
            int valueW;
            if (hugValue)
            {
                SizeF measured = g.MeasureString(value, _fontValue, 1000, measure);
                valueW = (int)Math.Ceiling(measured.Width) + Px(4);
                int maxW = inner - Px(24);
                if (valueW > maxW)
                    valueW = maxW;
            }
            else
            {
                valueW = Px(220);
                int nameMin = Px(72);
                if (valueW > inner - nameMin)
                    valueW = inner - nameMin;
                if (valueW < Px(48))
                    valueW = Px(48);
            }
            int gap = Px(6);
            int nameW = inner - valueW - gap;
            if (nameW < Px(24))
                nameW = Px(24);
            Rectangle nameRect = new Rectangle(x, y, nameW, _textH);
            Rectangle valueRect = new Rectangle(x + inner - valueW, y, valueW, _textH);
            SizeF nameSize = g.MeasureString(label, _fontLabel, 4000, measure);
            bool clip = nameSize.Width > nameW;
            using (SolidBrush muted = new SolidBrush(TextMuted))
            using (SolidBrush main = new SolidBrush(TextMain))
            using (StringFormat left = new StringFormat())
            using (StringFormat right = new StringFormat())
            {
                left.Trimming = clip ? StringTrimming.EllipsisCharacter : StringTrimming.None;
                left.FormatFlags = StringFormatFlags.NoWrap;
                left.LineAlignment = StringAlignment.Center;
                right.Alignment = StringAlignment.Far;
                right.Trimming = StringTrimming.None;
                right.FormatFlags = StringFormatFlags.NoWrap;
                right.LineAlignment = StringAlignment.Center;
                g.DrawString(label, _fontLabel, muted, nameRect, left);
                g.DrawString(value, _fontValue, main, valueRect, right);
            }
        }
    }

    private void DrawChip(Graphics g, Rectangle rect, string text, bool on, Color accent)
    {
        DrawChip(g, rect, text, on, accent, false);
    }

    private void DrawChip(Graphics g, Rectangle rect, string text, bool on, Color accent, bool hover)
    {
        Color back = on || hover ? Color.FromArgb(255, 54, 58, 66) : Track;
        FillRound(g, rect, Px(6), back);
        if (on)
        {
            using (Pen pen = new Pen(accent, 1.5f))
            using (GraphicsPath path = Round(rect, Px(6)))
                g.DrawPath(pen, path);
        }
        using (SolidBrush brush = new SolidBrush(on || hover ? TextMain : TextMuted))
        using (StringFormat fmt = CenterFormat())
        {
            g.DrawString(text, _fontLabel, brush, rect, fmt);
        }
    }

    private static StringFormat CenterFormat()
    {
        StringFormat fmt = new StringFormat();
        fmt.Alignment = StringAlignment.Center;
        fmt.LineAlignment = StringAlignment.Center;
        fmt.Trimming = StringTrimming.EllipsisCharacter;
        fmt.FormatFlags = StringFormatFlags.NoWrap;
        return fmt;
    }

    private int PxGap(int y, int dip)
    {
        return y + Px(dip);
    }

    private static string Percent(float value)
    {
        return ((int)Math.Round(value)).ToString() + "%";
    }

    private static string FormatRate(float mbps)
    {
        if (mbps < 0f)
            mbps = 0f;
        return mbps.ToString("0.00") + " MB/s";
    }

    private static string FormatGHz(int mhz)
    {
        return (mhz / 1000f).ToString("0.00") + " GHz";
    }

    private static string FormatBytes(long bytes)
    {
        if (bytes < 0) bytes = 0;
        double gb = bytes / 1024d / 1024d / 1024d;
        if (gb >= 1d)
            return gb.ToString("0.00") + " GB";
        double mb = bytes / 1024d / 1024d;
        return mb.ToString("0") + " MB";
    }

    private static void FillRound(Graphics g, Rectangle rect, int radius, Color color)
    {
        using (GraphicsPath path = Round(rect, radius))
        using (SolidBrush brush = new SolidBrush(color))
            g.FillPath(brush, path);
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

    protected override void OnMouseEnter(EventArgs e)
    {
        base.OnMouseEnter(e);
        if (!ContainsFocus)
            Focus();
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if (e.Button != MouseButtons.Left)
            return;
        if (_brightDragging)
        {
            _brightDragging = false;
            _brightDragRect = Rectangle.Empty;
            _brightDragId = "";
            Capture = false;
            return;
        }
        if (_volDragging)
        {
            _volDragging = false;
            Capture = false;
            return;
        }
        if (_dragging)
        {
            _dragging = false;
            Capture = false;
            return;
        }
        Point p = e.Location;
        if (_barRect.Contains(p))
            return;
        Point body = p.Y > _headH ? new Point(p.X, p.Y + _scroll) : p;
        if (_chevronHit.Contains(p))
        {
            ToggleQuickPopup();
            return;
        }
        if (_wifiHit.Contains(p))
        {
            if (!SystemActions.OpenSettings("ms-settings:network-wifi"))
                SystemActions.OpenSettings("ms-settings:network");
            return;
        }
        if (_batteryHit.Contains(p))
        {
            if (!SystemActions.OpenSettings("ms-settings:powersleep"))
                SystemActions.OpenSettings("ms-settings:batterysaver");
            return;
        }
        if (_cpuChip.Contains(p)) { CloseQuickPopup(); SetDetail(Toggle(DetailMode.Cpu)); return; }
        if (_memChip.Contains(p)) { CloseQuickPopup(); SetDetail(Toggle(DetailMode.Memory)); return; }
        if (_gpuChip.Contains(p)) { CloseQuickPopup(); SetDetail(Toggle(DetailMode.Gpu)); return; }
        if (_diskChip.Contains(p)) { CloseQuickPopup(); SetDetail(Toggle(DetailMode.Disk)); return; }
        if (_detail == DetailMode.Memory && _trimRect.Contains(body))
        {
            TrimBackground();
            return;
        }
    }

    private void SetDetail(DetailMode next)
    {
        if (next != _detail)
        {
            _scroll = 0;
            _scrollPos = 0f;
            _scrollTarget = 0;
        }
        _detail = next;
        ApplySize();
        Invalidate();
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button != MouseButtons.Left)
            return;
        Rectangle brightHit;
        string brightId;
        if (TryBrightnessHit(e.Location, out brightHit, out brightId))
        {
            _brightDragging = true;
            _brightDragRect = brightHit;
            _brightDragId = brightId;
            Capture = true;
            ApplyPanelBrightnessAt(e.X);
            return;
        }
        if (VolumeColumnContains(e.Location) && _volumeKnown)
        {
            _volDragging = true;
            Capture = true;
            ApplyPanelVolumeAt(e.Y);
            return;
        }
        if (_gutter <= 0)
            return;
        if (_thumbRect.Contains(e.Location))
        {
            _dragging = true;
            _dragY = e.Y;
            _dragScroll = _scroll;
            Capture = true;
            return;
        }
        if (!_barRect.Contains(e.Location))
            return;
        int page = Math.Max(Px(48), Height - _headH - Px(24));
        if (e.Y < _thumbRect.Top)
            ScrollBy(-page);
        else
            ScrollBy(page);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        Point p = e.Location;
        Point body = p.Y > _headH ? new Point(p.X, p.Y + _scroll) : p;
        if (_brightDragging)
        {
            ApplyPanelBrightnessAt(e.X);
            return;
        }
        if (_volDragging)
        {
            ApplyPanelVolumeAt(e.Y);
            return;
        }
        if (_dragging)
        {
            int travel = _barRect.Height - _thumbRect.Height;
            int max = MaxScroll(Height);
            if (travel < 1 || max < 1)
                return;
            int delta = e.Y - _dragY;
            _scroll = _dragScroll + (int)(delta * (max / (float)travel));
            _scrollTarget = _scroll;
            _scrollPos = _scroll;
            ClampScroll(Height);
            Invalidate();
            return;
        }
        UpdateHover(p, body);
    }

    private void UpdateHover(Point p, Point body)
    {
        bool prevCpu = _chipHoverCpu;
        bool prevMem = _chipHoverMem;
        bool prevGpu = _chipHoverGpu;
        bool prevDisk = _chipHoverDisk;
        bool prevTrim = _trimHover;
        bool prevWifi = _wifiHot;
        bool prevChevron = _chevronHot;
        bool prevBatt = _batteryHot;
        bool prevBright = _brightHover;
        bool prevBright2 = _brightHover2;
        bool prevVol = _volHover;

        _chipHoverCpu = _cpuChip.Contains(p);
        _chipHoverMem = _memChip.Contains(p);
        _chipHoverGpu = _gpuChip.Contains(p);
        _chipHoverDisk = _diskChip.Contains(p);
        _trimHover = _detail == DetailMode.Memory && _trimRect.Contains(body);
        _wifiHot = _wifiHit.Contains(p);
        _chevronHot = _chevronHit.Contains(p);
        _batteryHot = _batteryHit.Contains(p);
        _brightHover = _brightTrackLive && _brightTrack.Width > 0 && _brightTrack.Contains(p);
        _brightHover2 = _brightTrack2Live && _brightTrack2.Width > 0 && _brightTrack2.Contains(p);
        _volHover = VolumeColumnContains(p);

        // MouseMove path: open drawer immediately (same rules as TickQuickPopup).
        if (_chevronHot)
        {
            _quickLeaveSince = DateTime.MinValue;
            if (!_quickSuppressHoverOpen && !QuickPopupOpen())
                OpenQuickPopup();
        }

        bool hand = _wifiHot || _chevronHot || _batteryHot || _brightHover || _brightHover2 || _volHover
            || _chipHoverCpu || _chipHoverMem || _chipHoverGpu || _chipHoverDisk || _trimHover;
        Cursor = hand ? Cursors.Hand : Cursors.Default;

        if (prevCpu != _chipHoverCpu || prevMem != _chipHoverMem || prevGpu != _chipHoverGpu
            || prevDisk != _chipHoverDisk || prevTrim != _trimHover || prevWifi != _wifiHot || prevChevron != _chevronHot
            || prevBatt != _batteryHot || prevBright != _brightHover || prevBright2 != _brightHover2 || prevVol != _volHover)
            Invalidate();
    }

    internal void ScrollBy(int delta)
    {
        _scrollTarget += delta;
        int max = MaxScroll(Height);
        if (_scrollTarget < 0) _scrollTarget = 0;
        if (_scrollTarget > max) _scrollTarget = max;
        Invalidate();
    }

    internal void ScrollByWheel(int wheelDelta)
    {
        // Five text lines per standard 120-notch; scales with DPI fit via _textH / Px.
        int line = Math.Max(Px(18), _textH + Px(2));
        int step = (int)Math.Round((wheelDelta / 120f) * line * 5f);
        if (step == 0)
            step = wheelDelta > 0 ? line : -line;
        ScrollBy(-step);
    }

    private void ApplyPanelBrightnessAt(int x)
    {
        Rectangle track = _brightDragging && _brightDragRect.Width > 0 ? _brightDragRect : _brightTrack;
        string id = _brightDragging && !string.IsNullOrEmpty(_brightDragId) ? _brightDragId : _brightId;
        if (track.Width < 1 || string.IsNullOrEmpty(id))
            return;
        float v = (x - track.X) / (float)track.Width;
        if (v < 0f) v = 0f;
        if (v > 1f) v = 1f;
        int pct = (int)Math.Round(v * 100f);
        if (_brightness.TrySet(id, pct))
            Invalidate();
    }

    private void ApplyPanelVolumeAt(int y)
    {
        // Map against the fill segment only — badge above is display, not the drag range.
        Rectangle fill = _volFill.Height > 0 ? _volFill : _volTrack;
        if (fill.Height < 1 || !_volumeKnown)
            return;
        float v = SliderWheel.VolumeFromVerticalY(y, fill.Y, fill.Height);
        if (_audio.TrySetVolume(v))
        {
            _volume01 = v;
            if (v > 0.001f && _volumeMuted)
            {
                _audio.TrySetMute(false);
                _volumeMuted = false;
            }
            Invalidate();
        }
    }

    internal void NudgePanelBrightness(int wheelDelta)
    {
        Rectangle track;
        string id;
        if (!TryBrightnessHit(PointToClient(Cursor.Position), out track, out id))
        {
            id = _brightId;
            if (string.IsNullOrEmpty(id))
                return;
        }
        int current = 0;
        for (int i = 0; i < _brightness.Items.Count; i++)
        {
            if (string.Equals(_brightness.Items[i].Id, id, StringComparison.Ordinal))
            {
                current = _brightness.Items[i].Percent;
                break;
            }
        }
        int next = SliderWheel.AdjustBrightness(current, wheelDelta);
        if (_brightness.TrySet(id, next))
        {
            BeginBrightnessPreview();
            Invalidate();
        }
    }

    internal void NudgePanelVolume(int wheelDelta)
    {
        if (!_volumeKnown)
            return;
        float next = SliderWheel.AdjustVolume01(_volume01, wheelDelta);
        if (_audio.TrySetVolume(next))
        {
            _volume01 = next;
            if (next > 0.001f && _volumeMuted)
            {
                _audio.TrySetMute(false);
                _volumeMuted = false;
            }
            Invalidate();
        }
    }

    private void BeginBrightnessPreview()
    {
        _brightnessPreview = true;
        _dimIdleUntil = OpacityFade.IdleDeadline(DateTime.UtcNow);
        if (Math.Abs(Opacity - OpacityFade.Preview) < 0.02 && !_fadeRunning)
            return;
        StartFade(Opacity, OpacityFade.Preview, OpacityFade.FadeOutMs);
    }

    private void StartFade(double from, double to, int durationMs)
    {
        _fadeFrom = from;
        _fadeTo = to;
        _fadeDurationMs = durationMs < 1 ? 1 : durationMs;
        _fadeStartedUtc = DateTime.UtcNow;
        _fadeRunning = true;
        if (!_fade.Enabled)
            _fade.Start();
    }

    private void FadeTick(object sender, EventArgs e)
    {
        DateTime now = DateTime.UtcNow;
        if (_fadeRunning)
        {
            int elapsed = (int)(now - _fadeStartedUtc).TotalMilliseconds;
            Opacity = OpacityFade.OpacityAt(_fadeFrom, _fadeTo, elapsed, _fadeDurationMs);
            if (OpacityFade.FadeComplete(elapsed, _fadeDurationMs))
            {
                Opacity = _fadeTo;
                _fadeRunning = false;
            }
            return;
        }

        if (_brightnessPreview && OpacityFade.IdleElapsed(now, _dimIdleUntil))
        {
            _brightnessPreview = false;
            StartFade(Opacity, OpacityFade.PanelNormal, OpacityFade.FadeInMs);
            return;
        }

        if (!_brightnessPreview && !_fadeRunning && Math.Abs(Opacity - OpacityFade.PanelNormal) < 0.01)
            _fade.Stop();
    }

    private void ResetOpacityImmediate()
    {
        _fade.Stop();
        _fadeRunning = false;
        _brightnessPreview = false;
        _dimIdleUntil = DateTime.MinValue;
        Opacity = OpacityFade.PanelNormal;
    }

    private int MaxScroll(int height)
    {
        int max = _docH - height;
        if (max < 0)
            return 0;
        return max;
    }

    private void DrawBar(Graphics g)
    {
        int x = Width - Px(10);
        int y = _headH + Px(4);
        int h = Height - y - Px(8);
        if (h < Px(20))
            return;
        _barRect = new Rectangle(x, y, Px(6), h);
        FillRound(g, _barRect, Px(3), Track);
        int max = MaxScroll(Height);
        int view = Height - _headH;
        int thumb = view;
        if (_docH > 0)
            thumb = (int)(h * (view / (float)_docH));
        if (thumb < Px(24))
            thumb = Px(24);
        if (thumb > h)
            thumb = h;
        int span = h - thumb;
        int top = y;
        float scrollPos = _scroll;
        if (max > 0 && span > 0)
            top = y + (int)(span * (scrollPos / (float)max));
        _thumbRect = new Rectangle(x, top, Px(6), thumb);
        bool thumbHover = _thumbRect.Contains(PointToClient(Control.MousePosition));
        FillRound(g, _thumbRect, Px(3), thumbHover ? TextMain : Line);
    }

    private static bool Named(string name, string expected)
    {
        return string.Equals(name, expected, StringComparison.OrdinalIgnoreCase);
    }

    private static Color BarColor(string name)
    {
        if (IsInternal(name))
            return InternalInk;
        if (IsPlatform(name))
            return PlatformInk;
        return InstalledInk;
    }

    private static bool IsInternal(string name)
    {
        return Named(name, "System")
            || Named(name, "Memory Compression")
            || Named(name, "MemCompression")
            || Named(name, "Registry")
            || Named(name, "Secure System")
            || Named(name, "svchost")
            || Named(name, "csrss")
            || Named(name, "smss")
            || Named(name, "wininit")
            || Named(name, "winlogon")
            || Named(name, "lsass")
            || Named(name, "services")
            || Named(name, "dwm")
            || Named(name, "fontdrvhost")
            || Named(name, "sihost")
            || Named(name, "ctfmon")
            || Named(name, "Idle")
            || Named(name, "RuntimeBroker")
            || Named(name, "taskhostw")
            || Named(name, "dllhost")
            || Named(name, "spoolsv")
            || Named(name, "WmiPrvSE")
            || Named(name, "MsMpEng")
            || Named(name, "conhost")
            || Named(name, "audiodg");
    }

    private static bool IsPlatform(string name)
    {
        return Named(name, "explorer")
            || Named(name, "msedge")
            || Named(name, "msedgewebview2")
            || Named(name, "Teams")
            || Named(name, "ms-teams")
            || Named(name, "OneDrive")
            || Named(name, "outlook")
            || Named(name, "winword")
            || Named(name, "excel")
            || Named(name, "powerpnt")
            || Named(name, "onenote")
            || Named(name, "CompanyPortal")
            || Named(name, "WinStore.App")
            || Named(name, "SearchHost")
            || Named(name, "ShellExperienceHost")
            || Named(name, "StartMenuExperienceHost")
            || Named(name, "TextInputHost")
            || Named(name, "ApplicationFrameHost")
            || Named(name, "SystemSettings");
    }

    private static bool IsProtected(string name)
    {
        return string.Equals(name, "System", StringComparison.OrdinalIgnoreCase)
            || string.Equals(name, "Memory Compression", StringComparison.OrdinalIgnoreCase)
            || string.Equals(name, "MemCompression", StringComparison.OrdinalIgnoreCase)
            || string.Equals(name, "Registry", StringComparison.OrdinalIgnoreCase)
            || string.Equals(name, "Secure System", StringComparison.OrdinalIgnoreCase)
            || string.Equals(name, "svchost", StringComparison.OrdinalIgnoreCase)
            || string.Equals(name, "csrss", StringComparison.OrdinalIgnoreCase)
            || string.Equals(name, "smss", StringComparison.OrdinalIgnoreCase)
            || string.Equals(name, "wininit", StringComparison.OrdinalIgnoreCase)
            || string.Equals(name, "winlogon", StringComparison.OrdinalIgnoreCase)
            || string.Equals(name, "lsass", StringComparison.OrdinalIgnoreCase)
            || string.Equals(name, "services", StringComparison.OrdinalIgnoreCase)
            || string.Equals(name, "dwm", StringComparison.OrdinalIgnoreCase)
            || string.Equals(name, "fontdrvhost", StringComparison.OrdinalIgnoreCase)
            || string.Equals(name, "Idle", StringComparison.OrdinalIgnoreCase)
            || string.Equals(name, "explorer", StringComparison.OrdinalIgnoreCase)
            || string.Equals(name, "QuickView", StringComparison.OrdinalIgnoreCase)
            || string.Equals(name, "WorkAppsDock", StringComparison.OrdinalIgnoreCase);
    }

    private void TrimBackground()
    {
        HashSet<int> visible = new HashSet<int>();
        EnumWindows(delegate(IntPtr hwnd, IntPtr lParam)
        {
            if (IsWindowVisible(hwnd))
            {
                uint pid;
                GetWindowThreadProcessId(hwnd, out pid);
                if (pid != 0)
                    visible.Add((int)pid);
            }
            return true;
        }, IntPtr.Zero);

        HashSet<string> blocked = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        Process[] all = null;
        try
        {
            all = Process.GetProcesses();
        }
        catch
        {
            return;
        }
        for (int i = 0; i < all.Length; i++)
        {
            try
            {
                if (visible.Contains(all[i].Id) || IsProtected(all[i].ProcessName))
                    blocked.Add(all[i].ProcessName);
            }
            catch
            {
            }
        }
        for (int i = 0; i < all.Length; i++)
        {
            Process proc = all[i];
            try
            {
                string name = proc.ProcessName;
                if (IsProtected(name) || blocked.Contains(name))
                    continue;
                IntPtr handle = OpenProcess(0x0500, false, (uint)proc.Id);
                if (handle == IntPtr.Zero)
                    continue;
                try
                {
                    EmptyWorkingSet(handle);
                }
                finally
                {
                    CloseHandle(handle);
                }
            }
            catch
            {
            }
            finally
            {
                proc.Dispose();
            }
        }
    }

    private DetailMode Toggle(DetailMode mode)
    {
        if (_detail == mode)
            return DetailMode.None;
        return mode;
    }

    private sealed class WheelFilter : IMessageFilter
    {
        private readonly PanelForm _form;

        public WheelFilter(PanelForm form)
        {
            _form = form;
        }

        public bool PreFilterMessage(ref Message m)
        {
            try
            {
                if (m.Msg != 0x020A || !_form.Visible || !_form._shown)
                    return false;
                if (!_form.Bounds.Contains(Cursor.Position))
                    return false;
                long w = m.WParam.ToInt64();
                int delta = (short)((w >> 16) & 0xFFFF);
                Point client = _form.PointToClient(Cursor.Position);
                if (_form.BrightnessStripContains(client))
                {
                    _form.NudgePanelBrightness(delta);
                    return true;
                }
                if (_form.VolumeColumnContains(client))
                {
                    _form.NudgePanelVolume(delta);
                    return true;
                }
                if (_form.MaxScroll(_form.Height) < 1)
                    return false;
                _form.ScrollByWheel(delta);
                return true;
            }
            catch (Exception ex)
            {
                Program.LogCrash(ex);
                return false;
            }
        }
    }
}
