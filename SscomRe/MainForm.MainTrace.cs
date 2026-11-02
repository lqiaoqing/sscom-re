namespace SscomRe;

public sealed partial class MainForm
{
    private readonly MainTraceParser _mainTrace = new();
    private MainTraceWindow? _mainTraceWindow;
    private ToolStripMenuItem? _mainTraceItem;
    private bool _mainTraceEnabled;
    private ThemeButton? _traceShortcut;
    private ThemeButton? _traceShortcutClose;
    private Panel? _traceSlot;
    private bool _traceClosing;

    private void ToggleMainTraceWindow()
    {
        if (_mainTraceWindow is { IsDisposed: false })
        {
            if (!_mainTraceWindow.Visible)
                _mainTraceWindow.Show(this);
            _mainTraceWindow.Activate();
            if (_mainTraceItem is not null) _mainTraceItem.Checked = true;
            return;
        }

        _mainTraceEnabled = true;
        _mainTrace.BeginSession();
        _mainTraceWindow = new MainTraceWindow(() => _mainTrace.Snapshot(), MainTraceSourceLabel);
        _mainTraceWindow.VisibleChanged += (_, _) => UpdateTraceShortcut();
        _mainTraceWindow.FormClosing += (_, _) => _traceClosing = true;
        _mainTraceWindow.FormClosed += (_, _) =>
        {
            _traceClosing = false;
            _mainTraceEnabled = false;
            _mainTrace.Reset();
            if (_mainTraceItem is not null) _mainTraceItem.Checked = false;
            _mainTraceWindow = null;
            UpdateTraceShortcut();
        };
        if (_mainTraceItem is not null) _mainTraceItem.Checked = true;
        _mainTraceWindow.Show(this);
        PlaceMainTraceWindow();
    }

    private void PlaceMainTraceWindow()
    {
        if (_mainTraceWindow is null) return;
        Rectangle area = Screen.FromControl(this).WorkingArea;
        int x = Right - _mainTraceWindow.Width - 28;
        int y = Top + (MainMenuStrip?.Height ?? 0) + 48;
        if (x < area.Left) x = area.Left + 16;
        if (y < area.Top) y = area.Top + 16;
        if (x + _mainTraceWindow.Width > area.Right)
            x = Math.Max(area.Left, area.Right - _mainTraceWindow.Width - 16);
        if (y + _mainTraceWindow.Height > area.Bottom)
            y = Math.Max(area.Top, area.Bottom - _mainTraceWindow.Height - 16);
        _mainTraceWindow.Location = new Point(x, y);
    }

    private void RestoreMainTraceWindow()
    {
        if (_mainTraceWindow is not { IsDisposed: false }) return;
        if (!_mainTraceWindow.Visible)
            _mainTraceWindow.Show(this);
        _mainTraceWindow.Activate();
        if (_mainTraceItem is not null) _mainTraceItem.Checked = true;
    }

    private void UpdateTraceShortcut()
    {
        if (_traceShortcut is null || _traceSlot is null) return;
        bool alive = !_traceClosing && _mainTraceWindow is { IsDisposed: false };
        bool stowed = alive && !_mainTraceWindow!.Visible;
        // 位子在会话期间一直留着，收起和打开只换按钮，不改这一栏的宽度。
        if (_traceSlot.Visible != alive) _traceSlot.Visible = alive;
        if (_traceShortcut.Visible != stowed) _traceShortcut.Visible = stowed;
        if (_traceShortcutClose is not null && _traceShortcutClose.Visible != stowed)
            _traceShortcutClose.Visible = stowed;
    }

    private string MainTraceSourceLabel()
    {
        if (_netMode == NetMode.Serial)
        {
            string port = _port.OpenedPortName;
            if (port.Length == 0) port = SelectedSerialPortName();
            if (port.Length == 0) port = "COM";
            string baud = _baudCombo.Text.Trim();
            return port + (baud.Length > 0 ? " · " + baud : "") + " · Main Trace";
        }
        return "网络 · " + _netMode + " · Main Trace";
    }

    internal void OpenMainTraceForTest() => ToggleMainTraceWindow();
    internal void StowMainTraceForTest() => _mainTraceWindow?.Hide();
    internal bool MainTraceDockVisibleForTest => _traceShortcut is { Visible: true };
    internal void CloseMainTraceForTest() => _mainTraceWindow?.Close();
    internal bool MainTraceOpenForTest => _mainTraceWindow is { IsDisposed: false, Visible: true };
    internal string MainTraceTitleForTest => _mainTraceWindow?.Text ?? "";
    internal string MainTraceSummaryForTest => _mainTraceWindow?.SummaryForTest ?? "";
    internal bool MainTracePausedForTest => _mainTraceWindow?.PausedForTest ?? false;
    internal void ToggleMainTracePauseForTest() => _mainTraceWindow?.TogglePauseForTest();
    internal void MainTraceShowDownForTest() => _mainTraceWindow?.ShowDownForTest();
    internal void MainTraceShowUpForTest() => _mainTraceWindow?.ShowUpForTest();
    internal void MainTraceCycleLimitForTest() => _mainTraceWindow?.CycleLimitForTest();
    internal string MainTraceMessageStateForTest => _mainTraceWindow?.MessageStateForTest ?? "";
    internal string MainTraceSourceLabelForTest => MainTraceSourceLabel();
    internal Bitmap? RenderMainTraceForTest() => _mainTraceWindow?.RenderForTest();
    internal Bitmap? RenderMainTracePopupForTest(string kind) =>
        _mainTraceWindow is { } window ? MainTracePopups.RenderForTest(window, kind, window.ViewForTest) : null;
    internal void MainTraceShowDiagnosticForTest() => _mainTraceWindow?.ShowDiagnosticForTest();
    internal void MainTraceToggleCategoryMenuForTest() => _mainTraceWindow?.ToggleCategoryMenuForTest();

    internal void FeedMainTraceForTest(byte[] data)
    {
        _mainTrace.Push(data);
        _mainTraceWindow?.RefreshForTest();
    }

    internal void FeedIncomingForTest(byte[] data)
    {
        _mainTraceEnabled = true;
        HandleIncoming(data);
    }

    internal void RefreshMainTraceForTest() => _mainTraceWindow?.RefreshForTest();

    internal void NoteMainTraceTxForTest(byte[] data)
    {
        _mainTrace.NoteTx(data);
        _mainTraceWindow?.RefreshForTest();
    }

    internal void ResetMainTraceForTest() => _mainTrace.Reset();

    internal string MainTraceParserSummaryForTest
    {
        get
        {
            MainTraceView view = _mainTrace.Snapshot();
            return view.SnapshotCount + "|" + view.Snapshot.MainState + "|" + view.Snapshot.Model;
        }
    }
}
