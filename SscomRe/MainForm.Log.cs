using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows.Forms;

namespace SscomRe;

/// <summary>接收日志的分色追加、整屏重画、停止显示、搜索和复制。</summary>
public sealed partial class MainForm
{
    /// <summary>逻辑日志。字符位置与接收框 Text 一致；屏幕仍整篇绘制。</summary>
    private readonly LogDocument _logDoc = new();
    private int _viewStart;
    private int _viewLength;
    private bool _suppressDocRecord;
    private bool _keepDocOnRender;
    private bool _fittingWindow;
    private int _pendingViewStart = -1;
    private VScrollBar? _logScroll;
    private bool _logScrollUpdating;

    private const int WM_SETREDRAW = 0x000B;
    private const int RenderChunkChars = 64 * 1024;
    private const int MaxSearchMarks = 8000;
    private readonly List<(int Index, int Length, int Back)> _searchMarks = new();
    private readonly List<string> _searchHistory = new();
    private readonly List<(int Index, int Length, int Previous, int Applied)> _styleMarks = new();
    private readonly List<(string Text, bool All, int Index, int Length, int Style)> _styleOps = new();
    private const int MaxSearchHistory = 15;
    private bool _smartHighlight;
    private string _smartQuery = "";
    private bool _reapplySearchAfterRender;
    private string _reapplySmartQuery = "";
    private bool _scrollLatestScheduled;

    // 搜索命中全量缓存；上色只画视口附近，滚动时增量维护，避免一次涂几千处把界面冻住。
    private readonly List<(int Index, int Length)> _searchHits = new();
    private string _searchHitsQuery = "";
    private bool _searchHitsCase, _searchHitsWord, _searchHitsRegex;
    private bool _searchHitsValid;
    private int _searchHitsScanEnd;
    private readonly List<(int Index, int Length, int Style)> _styleRanges = new();
    private bool _styleRangesDirty;
    private bool _markPaintBusy;
    private bool _markMaintenanceScheduled;
    private int _searchPaintStart = -1, _searchPaintEnd = -1;
    private int _searchPaintHitCount = -1;
    private int _stylePaintStart = -1, _stylePaintEnd = -1;
    private int _stylePaintRangeCount = -1;
    private int _programmaticTextChanges;

    // 整屏重画按块异步进行：单块 RTF 插入只有几十毫秒，避免 1M 字符一次重建把界面冻住。
    private int _renderToken;
    private bool _renderBusy;
    private string? _renderText;
    private int _renderOffset;
    private int _renderSelStart;
    private int _renderSelLen;
    private Point _renderScroll;
    private bool _renderClear = true;

    // 停止显示：窗口保持不动，新内容先记在这里。截断发生过则 _displayHoldBase 是保留下来的整屏。
    private bool _displayPaused;
    private bool _displayHoldTruncated;
    private string? _displayHoldBase;
    private readonly StringBuilder _displayHold = new();

    private void AppendFormatted(string text)
    {
        // 行表记下全文。窗口超长时只把末尾画进去；自动滚动关掉且已经超长，则先不画，免得把正在看的旧行冲掉。
        bool record = !_suppressDocRecord;
        if (record) _logDoc.Append(text);
        if (record && _autoScrollBox is { Checked: false } && _logDoc.Length > LogWindow.BudgetChars)
        {
            UpdateLogScrollBar();
            return;
        }
        AppendFormattedPaint(text);
        if (record && !_fittingWindow) FitLogWindow();
    }

    private void AppendFormattedPaint(string text)
    {
        List<LogFormatter.Line> lines = LogFormatter.Parse(text, _hexDisplayBox.Checked);
        Color defaultColor = _recvBox.ForeColor;
        Color defaultBack = _recvBox.BackColor;
        var palette = CurrentLogPalette();

        // 纯数据批次（无时间戳、收发标记、HEX 着色）不值得构造 RTF：
        // AppendText 走 EM_REPLACESEL 纯文本路径，高频接收时省掉整段 RTF 解析。
        bool plain = true;
        foreach (LogFormatter.Line line in lines)
        {
            if (line.Tx) { plain = false; break; }
            foreach (LogFormatter.Span span in line.Spans)
            {
                if (span.Kind is not (LogFormatter.Kind.Data or LogFormatter.Kind.Newline))
                {
                    plain = false;
                    break;
                }
            }
            if (!plain) break;
        }
        // 规则启用时先做一次整批预筛；常见纯数据无命中就不必逐行跑规则。
        if (plain && !_logHighlighter.HasAnyMatch(text))
        {
            AppendPlainBatch(text, defaultColor, defaultBack);
            return;
        }

        var styledLines = new List<StyledLogLine>(lines.Count);
        bool anyHighlight = false;
        foreach (LogFormatter.Line line in lines)
        {
            StyledLogLine styled = _logHighlighter.Style(line, palette);
            styledLines.Add(styled);
            if (styled.Matched) anyHighlight = true;
        }
        if (plain && !anyHighlight)
        {
            AppendPlainBatch(text, defaultColor, defaultBack);
            return;
        }
        var colors = new List<Color>();
        int ColorIndex(Color c)
        {
            int i = colors.IndexOf(c);
            if (i >= 0) return i + 1;
            colors.Add(c);
            return colors.Count;
        }

        int defaultCf = ColorIndex(defaultColor);
        int defaultHl = ColorIndex(defaultBack);

        // 一次构造整批 RTF，再用 SelectedRtf 单次插入；逐段 SelectionColor/AppendText 在长日志上是 O(n²)。
        var body = new StringBuilder(Math.Max(64, text.Length * 2));
        bool first = true;
        foreach (StyledLogLine line in styledLines)
        {
            if (!first)
            {
                body.Append(@"{\cf").Append(defaultCf)
                    .Append(@"\highlight").Append(defaultHl).Append(@"\line}");
            }
            first = false;

            foreach (StyledLogRun run in line.Runs)
            {
                body.Append(@"{\cf").Append(ColorIndex(run.Fore))
                    .Append(@"\highlight").Append(ColorIndex(run.Back)).Append(' ');
                LogExport.AppendRtfText(body, run.Text);
                body.Append('}');
            }
        }

        var rtf = new StringBuilder(body.Length + 256);
        rtf.Append(@"{\rtf1\ansi\deff0{\fonttbl{\f0\fnil\fcharset")
            .Append(Math.Max(0, (int)_recvBox.Font.GdiCharSet)).Append(' ')
            .Append(LogExport.RtfFontName(_recvBox.Font.Name)).Append(@";}}");
        rtf.Append(@"{\colortbl ;");
        foreach (Color c in colors)
        {
            rtf.Append(@"\red").Append(c.R)
                .Append(@"\green").Append(c.G)
                .Append(@"\blue").Append(c.B).Append(';');
        }
        rtf.Append(@"}\viewkind4\uc1\pard\f0\fs")
            .Append(Math.Max(1, (int)Math.Round(_recvBox.Font.SizeInPoints * 2))).Append(' ');
        rtf.Append(body).Append('}');

        _recvBox.SelectionStart = _recvBox.TextLength;
        _recvBox.SelectionLength = 0;
        MutateRecv(() =>
        {
            _recvBox.SelectedRtf = rtf.ToString();
            _recvBox.SelectionStart = _recvBox.TextLength;
            _recvBox.SelectionLength = 0;
            _recvBox.SelectionColor = defaultColor;
            _recvBox.SelectionBackColor = defaultBack;
        });
    }

    private void AppendPlainBatch(string text, Color fore, Color back)
    {
        MutateRecv(() =>
        {
            _recvBox.AppendText(text);
            _recvBox.SelectionStart = _recvBox.TextLength;
            _recvBox.SelectionLength = 0;
            _recvBox.SelectionColor = fore;
            _recvBox.SelectionBackColor = back;
        });
    }

    /// <summary>程序改接收框：不记入撤销，也不算用户编辑。手改不要走这里。</summary>
    private void MutateRecv(Action action)
    {
        _programmaticTextChanges++;
        _recvBox.SuspendUndo();
        try { action(); }
        finally
        {
            _recvBox.ResumeUndo();
            _programmaticTextChanges--;
        }
    }

    private LogHighlightPalette CurrentLogPalette() => new(
        _recvBox.ForeColor, _recvBox.BackColor, Theme.Dim, Theme.Accent, Theme.StatusSend,
        Theme.Accent, Theme.TxWash);

    /// <summary>
    /// 整屏重画：清空后按 64K 字符一块、每块一次 BeginInvoke 追加。
    /// 单块 RTF 插入只有几十毫秒，既保留分色又不会像一次插入 1M 字符那样把界面冻住。
    /// </summary>
    private void RenderLogFromText(string text) => BeginPaintLog(text, clear: true);

    /// <summary>把大段积压追加到现有日志上，不先清空。重绘先关掉，补完一次画出。</summary>
    private void AppendLogChunked(string text) => BeginPaintLog(text, clear: false);

    private void BeginPaintLog(string text, bool clear)
    {
        if (clear && !_keepDocOnRender && text.Length > LogWindow.BudgetChars)
        {
            _logDoc.Replace(text);
            (int start, int length) = LogWindow.Tail(_logDoc, LogWindow.BudgetChars);
            _suppressDocRecord = true;
            _keepDocOnRender = true;
            _pendingViewStart = start;
            BeginPaintLog(_logDoc.Slice(start, length), clear: true);
            return;
        }
        if (!_recvBox.IsHandleCreated)
        {
            MutateRecv(() =>
            {
                if (clear) _recvBox.Text = text;
                else _recvBox.AppendText(text);
            });
            if (!_keepDocOnRender)
            {
                if (clear) _logDoc.Replace(text);
                else if (!_suppressDocRecord) _logDoc.Append(text);
            }
            else _keepDocOnRender = false;
            _viewStart = _pendingViewStart >= 0 ? _pendingViewStart : 0;
            _pendingViewStart = -1;
            _viewLength = _recvBox.TextLength;
            _suppressDocRecord = false;
            return;
        }
        _renderSelStart = _recvBox.SelectionStart;
        _renderSelLen = _recvBox.SelectionLength;
        _renderScroll = GetRecvScroll();
        _reapplySmartQuery = _smartHighlight ? _smartQuery : "";
        _reapplySearchAfterRender = _reapplySmartQuery.Length == 0
            && (_searchMarks.Count > 0 || _searchHitsValid) && _searchBox is { TextLength: > 0 };
        ClearSearchHighlight();
        _styleMarks.Clear();
        _styleRangesDirty = true;

        CancelRenderLog();                     // 先结束上一轮未完成的重画，恢复重绘
        int token = _renderToken;
        _renderText = text;
        _renderOffset = 0;
        _renderClear = clear;

        SendMessage(_recvBox.Handle, WM_SETREDRAW, IntPtr.Zero, IntPtr.Zero);
        if (clear)
        {
            MutateRecv(() => _recvBox.Clear());
            if (!_keepDocOnRender) _logDoc.Clear();
            else _keepDocOnRender = false;
        }
        if (string.IsNullOrEmpty(text))
        {
            FinishRenderLog();
            return;
        }
        _renderBusy = true;
        BeginInvoke(new Action(() => RenderLogChunk(token)));
    }

    private void RenderLogChunk(int token)
    {
        if (!RenderLogChunkOnce(token)) return;
        BeginInvoke(new Action(() => RenderLogChunk(token)));
    }

    /// <summary>处理一块；返回 true 表示还有下一块。同步收尾和异步分块共用这段。</summary>
    private bool RenderLogChunkOnce(int token)
    {
        if (!_renderBusy || token != _renderToken || IsDisposed || !_recvBox.IsHandleCreated) return false;
        string? text = _renderText;
        if (text is null)
        {
            FinishRenderLog();
            return false;
        }
        int end = NextRenderChunkEnd(text, _renderOffset);
        string chunk = text.Substring(_renderOffset, end - _renderOffset);
        _renderOffset = end;
        try
        {
            AppendFormatted(chunk);
        }
        catch
        {
            // 这段已经记进行表，画失败时按接收框里实际留下的文本收回。
            if (_recvBox.IsHandleCreated && _viewStart == 0) _logDoc.Replace(_recvBox.Text);
            CancelRenderLog();
            throw;
        }
        if (_renderOffset < text.Length) return true;
        FinishRenderLog();
        return false;
    }

    /// <summary>保存/复制/搜索前调用：把剩余分块在当前 UI 事件内画完，避免读到半屏日志。</summary>
    private void CompletePendingRenderLog()
    {
        if (!_renderBusy) return;
        int token = _renderToken;
        while (_renderBusy && token == _renderToken)
        {
            if (!RenderLogChunkOnce(token)) break;
        }
    }

    /// <summary>优先在换行处切块；单行过长（HEX 连续输出）时按字符数切，代理对不劈开。</summary>
    private static int NextRenderChunkEnd(string text, int start)
    {
        int limit = Math.Min(text.Length, start + RenderChunkChars);
        if (limit >= text.Length) return text.Length;
        int cut = text.LastIndexOf('\n', limit - 1, limit - start);
        if (cut >= start) return cut + 1;
        if (char.IsHighSurrogate(text[limit - 1]) && limit < text.Length) limit++;
        return limit;
    }

    private void FinishRenderLog()
    {
        _renderText = null;
        _renderOffset = 0;
        _renderBusy = false;
        if (_recvBox.IsHandleCreated && !IsDisposed)
        {
            SendMessage(_recvBox.Handle, WM_SETREDRAW, (IntPtr)1, IntPtr.Zero);
            _recvBox.Invalidate();
        }
        if (IsDisposed || !IsHandleCreated) return;

        if (_pendingViewStart >= 0)
        {
            _viewStart = _pendingViewStart;
            _pendingViewStart = -1;
        }
        else if (_logDoc.Length <= LogWindow.BudgetChars)
            _viewStart = 0;
        _viewLength = _recvBox.TextLength;
        _suppressDocRecord = false;
        UpdateLogScrollBar();
        if (_autoScrollBox.Checked)
        {
            EnsureRecvAtLatest();
        }
        else
        {
            int start = Math.Min(_renderSelStart, _recvBox.TextLength);
            int len = Math.Min(_renderSelLen, Math.Max(0, _recvBox.TextLength - start));
            _recvBox.Select(start, len);
            SetRecvScroll(_renderScroll);
        }
        // 重画期间接收线程可能积压了新数据，画完继续排一次刷新。
        bool pending;
        lock (_displayLock)
            pending = _pendingDisplay.Length > 0 || _pendingReplace is not null;
        if (pending) StartDisplayFlush();
        ReapplySearchAfterRender();
    }

    private void ReapplySearchAfterRender()
    {
        ReplayStyleMarks();
        if (_reapplySmartQuery.Length > 0)
        {
            string query = _reapplySmartQuery;
            _reapplySmartQuery = "";
            _reapplySearchAfterRender = false;
            HighlightLiteral(query, StringComparison.OrdinalIgnoreCase);
            return;
        }
        if (!_reapplySearchAfterRender) return;
        _reapplySearchAfterRender = false;
        if (_searchBox is { TextLength: > 0 }) SearchNext(true, advance: false);
    }

    /// <summary>取消未完成的整屏重画并恢复重绘；清屏/切换前调用。</summary>
    private void CancelRenderLog()
    {
        _renderToken++;
        _renderText = null;
        _renderOffset = 0;
        if (!_renderBusy) return;
        _renderBusy = false;
        if (IsDisposed || !_recvBox.IsHandleCreated) return;
        SendMessage(_recvBox.Handle, WM_SETREDRAW, (IntPtr)1, IntPtr.Zero);
        _recvBox.Invalidate();
    }

    private void ScrollRecvToLatest()
    {
        if (_recvBox is null || !_recvBox.IsHandleCreated) return;
        _recvBox.SelectionStart = _recvBox.TextLength;
        _recvBox.SelectionLength = 0;
        _recvBox.ScrollToCaret();
    }

    /// <summary>已显示最后一行时不再重复 ScrollToCaret，避免高频接收时白做一次全文档定位。</summary>
    private void EnsureRecvAtLatest()
    {
        if (!RecvAtBottom()) ScrollRecvToLatest();
    }

    /// <summary>尺寸/DPI/激活变化后等一次布局完成，再保证视图在末尾。</summary>
    private void ScheduleScrollRecvToLatest()
    {
        if (_autoScrollBox is null || !_autoScrollBox.Checked ||
            _scrollLatestScheduled || !IsHandleCreated || IsDisposed) return;
        _scrollLatestScheduled = true;
        BeginInvoke(new Action(() =>
        {
            _scrollLatestScheduled = false;
            if (!IsDisposed && _autoScrollBox.Checked) EnsureRecvAtLatest();
        }));
    }

    /// <summary>主题/字体/颜色变化时重画当前可见日志（含发送回显和本地输入）。</summary>
    private void RenderLogAll()
    {
        RenderLogFromText(_recvBox.Text);
    }

    /// <summary>切换 HEX/文本显示时，从对应累积缓冲整屏重画。</summary>
    private void RenderLogBuffer()
    {
        // 累积里已经有停止期间收到的数据。先丢掉未上屏队列，避免重画结束后再追加一次。
        DiscardUnpainted();
        RenderLogFromText(_hexDisplayBox.Checked ? _receive.HexText : _receive.TextAccum);
    }

    private void ToggleDisplayPause()
    {
        if (_displayPaused) ResumeDisplay();
        else PauseDisplay();
    }

    private void PauseDisplay()
    {
        _displayPaused = true;
        SyncDisplayPauseButton();
        ShowToast("已暂停显示，串口仍在接收");
    }

    private void ResumeDisplay()
    {
        string folded = FoldQueueIntoHold();
        if (folded.Length > 0)
            NoteHtml(folded);
        bool truncated = _displayHoldTruncated;
        string held = truncated
            ? (_displayHoldBase ?? "") + _displayHold.ToString()
            : _displayHold.ToString();
        _displayHoldTruncated = false;
        _displayHoldBase = null;
        _displayHold.Clear();

        bool queueHeld = false;
        lock (_displayLock)
        {
            // 折叠之后、放开闸门之前又到的段，接在积压末尾。截断则整屏以新快照为准。
            string tail = _pendingDisplay.ToString();
            string? tailReplace = _pendingReplace;
            _pendingDisplay.Clear();
            _pendingReplace = null;
            if (tailReplace is not null)
            {
                truncated = true;
                held = tailReplace + tail;
            }
            else if (tail.Length > 0)
            {
                held += tail;
            }
            _displayPaused = false;
            if (_renderBusy && held.Length > 0)
            {
                if (tail.Length > 0)
                    NoteHtml(tail);
                _htmlSkip += held.Length;
                if (truncated)
                {
                    _pendingReplace = held;
                    _pendingDisplay.Clear();
                }
                else
                {
                    _pendingDisplay.Append(held);
                }
                _drainScheduled = true;
                queueHeld = true;
            }
        }
        if (queueHeld) StartDisplayFlush();
        SyncDisplayPauseButton();
        if (!queueHeld && held.Length > 0)
        {
            if (truncated)
                RenderLogFromText(held);
            else if (held.Length > RenderChunkChars)
                AppendLogChunked(held);
            else
                AppendRecv(held, recordHtml: false);
        }
        if (truncated)
            ShowToast("暂停期间数据超过显示缓冲上限，已补上保留的内容");
        else if (held.Length > 0)
            ShowToast("已补上暂停期间的内容");
        else
            ShowToast("已继续显示");
    }

    /// <summary>两种文字宽度取较大值后固定，避免切换时把所在行和菜单栏重新排一遍。</summary>
    private void LockPauseButtonWidth()
    {
        if (_pauseButton is null) return;
        string keep = _pauseButton.Text;
        _pauseButton.AutoSize = true;
        _pauseButton.Text = "暂停显示";
        Size pause = _pauseButton.GetPreferredSize(Size.Empty);
        _pauseButton.Text = "继续显示";
        Size resume = _pauseButton.GetPreferredSize(Size.Empty);
        _pauseButton.AutoSize = false;
        _pauseButton.Size = new Size(Math.Max(pause.Width, resume.Width), Math.Max(pause.Height, resume.Height));
        _pauseButton.Text = keep;
    }

    private void SyncDisplayPauseButton()
    {
        if (_pauseButton is null) return;
        _pauseButton.Text = _displayPaused ? "继续显示" : "暂停显示";
        _pauseButton.Kind = _displayPaused ? ThemeButton.ButtonKind.Outline : ThemeButton.ButtonKind.Default;
        _rowTip.SetToolTip(_pauseButton, _displayPaused
            ? "把暂停期间收到的内容补到窗口里。"
            : "窗口停止刷新。接收、计数和写文件都继续，再点一次把刚才的内容补上。");
        _pauseButton.Invalidate();
    }

    /// <summary>接收队列里还没画的段，并入停止显示的积压。截断快照会换掉之前积压的增量。</summary>
    private void AbsorbDisplayHold(string text, string? replace, bool recordHtml = false)
    {
        if (recordHtml && text.Length > 0)
            NoteHtml(text);
        if (replace is not null)
        {
            _displayHoldTruncated = true;
            _displayHoldBase = replace;
            _displayHold.Clear();
        }
        if (text.Length > 0)
            _displayHold.Append(text);
    }

    private string FoldQueueIntoHold()
    {
        TakePending(out string text, out string? replace);
        if (text.Length > 0 || replace is not null)
            AbsorbDisplayHold(text, replace);
        return text;
    }

    private void DiscardUnpainted()
    {
        lock (_displayLock)
        {
            _pendingDisplay.Clear();
            _pendingReplace = null;
            _drainScheduled = false;
        }
        _displayTimer.Stop();
        _displayHoldTruncated = false;
        _displayHoldBase = null;
        _displayHold.Clear();
    }

    /// <summary>
    /// 窗口里能看到的，加上停止显示还没画上的。发生过截断时，冻结的旧画面已经不算数。
    /// </summary>
    private string LogicalWindowText()
    {
        CompletePendingRenderLog();
        if (_displayPaused) FoldQueueIntoHold();
        string raw = _displayPaused && _displayHoldTruncated
            ? (_displayHoldBase ?? "") + _displayHold.ToString()
            : _logDoc.Text + (_displayPaused ? _displayHold.ToString() : "");
        return raw.Replace("\r\n", "\n").Replace('\r', '\n').Replace("\n", "\r\n");
    }

    private void SearchNext(bool forward) => SearchNext(forward, advance: true);

    private void SearchNext(bool forward, bool advance)
    {
        if (_searchBox is null) return;
        string query = _searchBox.Text;
        if (query.Length == 0)
        {
            ClearSearchHighlight();
            SetSearchCount("");
            SetSearchStatus("");
            HideToast();
            return;
        }
        RememberSearch(query);
        CompletePendingRenderLog();
        if (_displayPaused) FoldQueueIntoHold();
        bool hidden = _displayPaused && (_displayHold.Length > 0 || _displayHoldTruncated);
        if (!EnsureSearchHits(query, out string error))
        {
            ClearSearchHighlight();
            SetSearchCount("");
            SetSearchStatus(error);
            ShowToast(error, ToastTone.Warning);
            return;
        }
        List<(int Index, int Length)> hits = _searchHits;
        if (hits.Count == 0)
        {
            ClearSearchHighlight();
            SetSearchCount("0");
            SetSearchStatus("计数：0" + (hidden ? "　未显示的内容不在搜索范围内" : ""));
            string shown = query.Length > 24 ? query.Substring(0, 24) + "…" : query;
            ShowToast("未找到「" + shown + "」" + (hidden ? "。未显示的内容不在搜索范围内" : ""), ToastTone.Warning);
            return;
        }

        int origin = _recvBox.SelectionStart + _viewStart;
        int originLen = _recvBox.SelectionLength;
        int pick = -1;
        bool wrapped = false;
        if (forward)
        {
            int from = advance ? origin + Math.Max(originLen, 1) : origin;
            for (int i = 0; i < hits.Count; i++)
                if (hits[i].Index >= from) { pick = i; break; }
            if (pick < 0)
            {
                if (_searchWrapBox is { Checked: false })
                {
                    SetSearchCount(hits.Count + "/" + hits.Count);
                    SetSearchStatus("计数：" + hits.Count + " / " + hits.Count + "　已到末尾");
                    ShowToast("已到末尾", ToastTone.Info);
                    return;
                }
                pick = 0;
                wrapped = advance && from > 0;
            }
        }
        else
        {
            int before = advance ? origin : origin + Math.Max(originLen, 0);
            for (int i = hits.Count - 1; i >= 0; i--)
                if (hits[i].Index < before) { pick = i; break; }
            if (pick < 0)
            {
                if (_searchWrapBox is { Checked: false })
                {
                    SetSearchCount("1/" + hits.Count);
                    SetSearchStatus("计数：1 / " + hits.Count + "　已到开头");
                    ShowToast("已到开头", ToastTone.Info);
                    return;
                }
                pick = hits.Count - 1;
                wrapped = advance && origin > 0;
            }
        }

        if (_smartHighlight)
        {
            _smartHighlight = false;
            _smartQuery = "";
            ClearSearchHighlight();
        }
        (int curIndex, int curSpan) = hits[pick];
        _searchStart = curIndex;
        _searchLength = curSpan;
        if (_recvBox.IsHandleCreated)
        {
            RevealDocIndex(curIndex);
            int local = curIndex - _viewStart;
            if (local < 0) local = 0;
            _recvBox.Select(local, curSpan);
            _recvBox.ScrollToCaret();
        }
        MaintainPaintedMarks();
        SetSearchCount((pick + 1) + "/" + hits.Count);
        string status = "计数：" + (pick + 1) + " / " + hits.Count;
        if (wrapped) status += forward ? "　从开头继续" : "　从末尾继续";
        SetSearchStatus(status);
        HideToast();
    }

    private void InvalidateSearchHits()
    {
        _searchHitsValid = false;
        _searchHits.Clear();
        _searchHitsQuery = "";
        _searchHitsScanEnd = 0;
        _searchPaintStart = -1;
        _searchPaintEnd = -1;
    }

    /// <summary>
    /// 命中列表缓存：关键字和规则没变时复用；文本只在尾部追加时增量补扫新到的一段。
    /// 整篇读 Text 和全文扫描只在首次搜索、换关键字或文本被重画/编辑后发生。
    /// </summary>
    private bool EnsureSearchHits(string query, out string error)
    {
        error = "";
        bool matchCase = _searchCaseBox is { Checked: true };
        bool whole = _searchWordBox is { Checked: true };
        bool regex = _searchRegex;
        int length = _logDoc.Length;
        if (_searchHitsValid && _searchHitsQuery == query &&
            _searchHitsCase == matchCase && _searchHitsWord == whole && _searchHitsRegex == regex)
        {
            if (length == _searchHitsScanEnd) return true;
            if (length > _searchHitsScanEnd && !regex)
            {
                int from = Math.Max(0, _searchHitsScanEnd - query.Length + 1);
                int readStart = from > 0 ? from - 1 : 0;
                string tail = _logDoc.Slice(readStart, length - readStart);
                StringComparison comparison = matchCase ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase;
                int at = from - readStart;
                while (at <= tail.Length - query.Length)
                {
                    int found = tail.IndexOf(query, at, comparison);
                    if (found < 0) break;
                    if (!whole || IsWholeWord(tail, found, query.Length))
                        _searchHits.Add((readStart + found, query.Length));
                    at = found + Math.Max(1, query.Length);
                }
                _searchHitsScanEnd = length;
                return true;
            }
            // 正则增量不可靠、文本变短（撤销/截断）：整篇重扫。
        }
        string text = _logDoc.Text;
        if (!TryCollectMatches(text, query, out List<(int Index, int Length)> hits, out error))
        {
            InvalidateSearchHits();
            return false;
        }
        _searchHits.Clear();
        _searchHits.AddRange(hits);
        _searchHitsQuery = query;
        _searchHitsCase = matchCase;
        _searchHitsWord = whole;
        _searchHitsRegex = regex;
        _searchHitsScanEnd = length;
        _searchHitsValid = true;
        return true;
    }

    private bool TryCollectMatches(string text, string query, out List<(int Index, int Length)> hits, out string error)
    {
        hits = new List<(int, int)>();
        error = "";
        bool matchCase = _searchCaseBox is { Checked: true };
        bool whole = _searchWordBox is { Checked: true };
        if (_searchRegex)
        {
            RegexOptions options = matchCase ? RegexOptions.None : RegexOptions.IgnoreCase;
            MatchCollection matches;
            try
            {
                matches = Regex.Matches(text, query, options);
            }
            catch (ArgumentException ex)
            {
                error = "正则无效：" + ex.Message;
                return false;
            }
            foreach (Match match in matches)
            {
                if (match.Length == 0) continue;
                if (whole && !IsWholeWord(text, match.Index, match.Length)) continue;
                hits.Add((match.Index, match.Length));
            }
            return true;
        }

        StringComparison comparison = matchCase ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase;
        int from = 0;
        while (from <= text.Length - query.Length)
        {
            int found = text.IndexOf(query, from, comparison);
            if (found < 0) break;
            if (!whole || IsWholeWord(text, found, query.Length))
                hits.Add((found, query.Length));
            from = found + Math.Max(1, query.Length);
        }
        return true;
    }

    private static bool IsWholeWord(string text, int index, int length)
    {
        if (index > 0 && IsWordChar(text[index - 1])) return false;
        int after = index + length;
        return after >= text.Length || !IsWordChar(text[after]);
    }

    private static bool IsWordChar(char value) => char.IsLetterOrDigit(value) || value == '_';

    private void SetSearchCount(string text)
    {
        if (_searchCount is null) return;
        _searchCount.Text = text;
    }

    private void SetSearchStatus(string text)
    {
        if (_searchStatus is null) return;
        _searchStatus.Text = text;
    }

    private void ResearchFromHere()
    {
        if (_searchBox is null || _searchBox.TextLength == 0) return;
        SearchNext(true, advance: false);
    }

    private void RememberSearch(string query)
    {
        if (query.Length == 0) return;
        _searchHistory.RemoveAll(item => string.Equals(item, query, StringComparison.Ordinal));
        _searchHistory.Insert(0, query);
        if (_searchHistory.Count > MaxSearchHistory)
            _searchHistory.RemoveRange(MaxSearchHistory, _searchHistory.Count - MaxSearchHistory);
        if (!_loading) ScheduleAutoSave();
    }

    private void LoadSearchHistory(string packed)
    {
        _searchHistory.Clear();
        if (string.IsNullOrEmpty(packed)) return;
        foreach (string line in packed.Split('\n'))
        {
            if (line.Length == 0) continue;
            _searchHistory.Add(line);
            if (_searchHistory.Count >= MaxSearchHistory) break;
        }
    }

    private void UseSearchHistory(string query)
    {
        if (_searchBox is null || query.Length == 0) return;
        _searchBox.Text = query;
        _searchBox.Focus();
        _searchBox.SelectAll();
        SearchNext(true, advance: false);
    }

    private void FocusSearchWithSelection()
    {
        if (_searchBox is null) return;
        string selected = SelectedSearchText();
        if (selected.Length > 0) _searchBox.Text = selected;
        _searchBox.Focus();
        _searchBox.SelectAll();
    }

    private string SelectedSearchText()
    {
        if (_recvBox is null || _recvBox.SelectionLength <= 0) return "";
        string selected = _recvBox.SelectedText;
        int cut = selected.IndexOfAny(new[] { '\r', '\n' });
        if (cut >= 0) selected = selected.Substring(0, cut);
        if (selected.Length > 500) selected = selected.Substring(0, 500);
        return selected;
    }

    private void HighlightDoubleClicked()
    {
        string word = SelectedSearchText();
        if (word.Length == 0 || word.Trim().Length == 0) return;
        HighlightLiteral(word, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// 双击高亮只处理当前看得见的一段。取文本用 EM_GETTEXTRANGE 只取这一段，
    /// 不整篇读 Text；滚动刷新时若把整篇命中都改一遍，界面会卡住。
    /// </summary>
    private void HighlightLiteral(string query, StringComparison comparison)
    {
        if (_recvBox is null || query.Length == 0) return;
        int length = _recvBox.TextLength;
        (int start, int end) = VisibleTextSpan(length);
        if (end <= start) return;
        string text = GetRecvTextRange(start, end - start);
        var hits = new List<(int Index, int Length)>();
        int from = 0;
        const int maxVisibleMarks = 80;
        while (from <= text.Length - query.Length && hits.Count < maxVisibleMarks)
        {
            int found = text.IndexOf(query, from, comparison);
            if (found < 0) break;
            hits.Add((start + found, query.Length));
            from = found + Math.Max(1, query.Length);
        }
        if (hits.Count == 0) return;
        int current = 0;
        int sel = _recvBox.SelectionStart;
        for (int i = 0; i < hits.Count; i++)
            if (hits[i].Index == sel) { current = i; break; }
        _smartHighlight = true;
        _smartQuery = query;
        PaintLiteralMarks(hits, current);
    }

    private const int EM_GETFIRSTVISIBLELINE = 0x00CE;
    private const int EM_LINEINDEX = 0x00BB;

    /// <summary>当前视口上下各一屏。不用按坐标反查字符，那会把整篇日志排一遍。</summary>
    private (int Start, int End) VisibleTextSpan(int length)
    {
        if (_recvBox is null || !_recvBox.IsHandleCreated || length <= 0) return (0, length);
        int firstLine = (int)SendMessage(_recvBox.Handle, EM_GETFIRSTVISIBLELINE, IntPtr.Zero, IntPtr.Zero);
        if (firstLine < 0) firstLine = 0;
        int lines = Math.Max(8, _recvBox.ClientSize.Height / Math.Max(1, _recvBox.Font.Height) + 1);
        int start = (int)SendMessage(_recvBox.Handle, EM_LINEINDEX, (IntPtr)Math.Max(0, firstLine - lines), IntPtr.Zero);
        int end = (int)SendMessage(_recvBox.Handle, EM_LINEINDEX, (IntPtr)(firstLine + lines), IntPtr.Zero);
        if (start < 0) start = 0;
        if (end < 0) end = length;
        end = Math.Min(length, Math.Max(end, start));
        int sel = _recvBox.SelectionStart;
        int selEnd = Math.Min(length, sel + Math.Max(0, _recvBox.SelectionLength));
        if (sel >= 0 && sel < start) start = sel;
        if (selEnd > end) end = selEnd;
        return (start, end);
    }

    private void CancelSmartHighlight()
    {
        if (!_smartHighlight) return;
        _smartHighlight = false;
        _smartQuery = "";
        _reapplySmartQuery = "";
        ClearSearchHighlight();
    }

    /// <summary>双击高亮层：命中本来就只有可见的几十处，一次涂完，保持视口不动。</summary>
    private void PaintLiteralMarks(List<(int Index, int Length)> hits, int current)
    {
        ClearSearchHighlight();
        if (hits.Count == 0 || _recvBox is null) return;
        bool redraw = _recvBox.IsHandleCreated;
        Point scroll = redraw ? GetRecvScroll() : Point.Empty;
        int saveStart = _recvBox.SelectionStart;
        int saveLength = _recvBox.SelectionLength;
        if (redraw) SendMessage(_recvBox.Handle, WM_SETREDRAW, IntPtr.Zero, IntPtr.Zero);
        _markPaintBusy = true;
        try
        {
            int length = _recvBox.TextLength;
            foreach ((int index, int span) in hits)
            {
                if (index < 0 || span <= 0 || index + span > length) continue;
                int back = GetRecvRangeBack(index, span);
                SetRecvRangeBack(index, span, Theme.SearchHighlight.ToArgb());
                _searchMarks.Add((index, span, back));
            }
            (int curIndex, int curSpan) = hits[Math.Max(0, Math.Min(current, hits.Count - 1))];
            if (curIndex >= 0 && curSpan > 0 && curIndex + curSpan <= length)
            {
                _searchStart = curIndex;
                _searchLength = curSpan;
                _recvBox.Select(curIndex, curSpan);
            }
            else
            {
                _recvBox.Select(Math.Min(saveStart, length), Math.Min(saveLength, Math.Max(0, length - saveStart)));
            }
        }
        finally
        {
            _markPaintBusy = false;
            if (redraw) ShowRecvAgain(scroll);
        }
    }

    /// <summary>视口上下各一屏的上色维护范围；不含选区扩展，避免选中远处文本时整篇涂色。</summary>
    private (int Start, int End) PaintSpan()
    {
        int length = _recvBox.TextLength;
        if (!_recvBox.IsHandleCreated || length <= 0) return (0, length);
        int firstLine = (int)SendMessage(_recvBox.Handle, EM_GETFIRSTVISIBLELINE, IntPtr.Zero, IntPtr.Zero);
        if (firstLine < 0) firstLine = 0;
        int lines = Math.Max(8, _recvBox.ClientSize.Height / Math.Max(1, _recvBox.Font.Height) + 1);
        int start = (int)SendMessage(_recvBox.Handle, EM_LINEINDEX, (IntPtr)Math.Max(0, firstLine - lines), IntPtr.Zero);
        int end = (int)SendMessage(_recvBox.Handle, EM_LINEINDEX, (IntPtr)(firstLine + lines * 2), IntPtr.Zero);
        if (start < 0) start = 0;
        if (end < 0) end = length;
        end = Math.Min(length, Math.Max(end, start));
        return (start, end);
    }

    private void ScheduleMarkMaintenance()
    {
        if (_markMaintenanceScheduled || _markPaintBusy || !IsHandleCreated || IsDisposed) return;
        if (_searchMarks.Count == 0 && _styleMarks.Count == 0 && !_searchHitsValid && _styleRanges.Count == 0) return;
        _markMaintenanceScheduled = true;
        BeginInvoke(new Action(() =>
        {
            _markMaintenanceScheduled = false;
            if (!IsDisposed && _recvBox.IsHandleCreated) MaintainPaintedMarks();
        }));
    }

    private void MaintainPaintedMarks()
    {
        if (_markPaintBusy || _recvBox is null || !_recvBox.IsHandleCreated) return;
        _markPaintBusy = true;
        try
        {
            MaintainSearchPaint();
            MaintainStylePaint();
        }
        finally { _markPaintBusy = false; }
    }

    /// <summary>
    /// 搜索上色只覆盖视口附近：移出范围的恢复原色，移入范围的补涂。
    /// 涂色集合始终有界，滚动一次只动几十到几百处，而不是整篇几千处。
    /// </summary>
    private void MaintainSearchPaint()
    {
        if (_smartHighlight) return;             // 双击层本来就有界，单击/Esc 才清
        if (_recvBox is null || !_recvBox.IsHandleCreated) return;
        if (_searchMarks.Count == 0 && (!_searchHitsValid || _searchHits.Count == 0)) return;
        (int boxStart, int boxEnd) = PaintSpan();
        int start = boxStart + _viewStart;
        int end = boxEnd + _viewStart;
        if (start == _searchPaintStart && end == _searchPaintEnd &&
            _searchMarks.Count > 0 && _searchHits.Count == _searchPaintHitCount) return;
        _searchPaintStart = start;
        _searchPaintEnd = end;
        _searchPaintHitCount = _searchHits.Count;

        var keep = new List<(int Index, int Length, int Back)>();
        var restored = new List<(int Index, int Length, int Back)>();
        foreach (var mark in _searchMarks)
        {
            if (mark.Index + mark.Length <= start || mark.Index >= end) restored.Add(mark);
            else keep.Add(mark);
        }
        int lo = _searchHitsValid ? FirstHitAtOrAfter(start) : _searchHits.Count;
        var incoming = new List<(int Index, int Length)>();
        for (int i = lo; i < _searchHits.Count && _searchHits[i].Index < end; i++)
            incoming.Add(_searchHits[i]);
        if (restored.Count == 0 && incoming.Count == 0) return;

        bool redraw = _recvBox.IsHandleCreated;
        Point scroll = redraw ? GetRecvScroll() : Point.Empty;
        int saveStart = _recvBox.SelectionStart;
        int saveLength = _recvBox.SelectionLength;
        if (redraw) SendMessage(_recvBox.Handle, WM_SETREDRAW, IntPtr.Zero, IntPtr.Zero);
        try
        {
            int length = _recvBox.TextLength;
            foreach ((int index, int span, int back) in restored)
            {
                if (!TryBoxRange(index, span, out int boxAt)) continue;
                SetRecvRangeBack(boxAt, span, back);
            }
            // 恢复搜索底色可能盖回颜色标记之下的旧色，把相交的已涂标记补回去。
            if (_styleMarks.Count > 0)
            {
                var restoredRanges = new List<(int Index, int Length)>(restored.Count);
                foreach ((int ri, int rl, int _) in restored) restoredRanges.Add((ri, rl));
                RepaintStyleOver(restoredRanges);
            }
            var merged = new List<(int Index, int Length, int Back)>(keep.Count + incoming.Count);
            int k = 0;
            foreach ((int index, int span) in incoming)
            {
                while (k < keep.Count && keep[k].Index < index) merged.Add(keep[k++]);
                if (k < keep.Count && keep[k].Index == index && keep[k].Length == span)
                {
                    merged.Add(keep[k++]);
                    continue;
                }
                if (!TryBoxRange(index, span, out int boxAt)) continue;
                int back = GetRecvRangeBack(boxAt, span);
                SetRecvRangeBack(boxAt, span, Theme.SearchHighlight.ToArgb());
                merged.Add((index, span, back));
            }
            while (k < keep.Count) merged.Add(keep[k++]);
            _searchMarks.Clear();
            _searchMarks.AddRange(merged);
            int selStart = Math.Min(saveStart, length);
            _recvBox.Select(selStart, Math.Min(saveLength, Math.Max(0, length - selStart)));
        }
        finally
        {
            if (redraw) ShowRecvAgain(scroll);
        }
    }

    private int FirstHitAtOrAfter(int index)
    {
        int lo = 0, hi = _searchHits.Count;
        while (lo < hi)
        {
            int mid = (lo + hi) / 2;
            if (_searchHits[mid].Index < index) lo = mid + 1;
            else hi = mid;
        }
        if (lo > 0 && _searchHits[lo - 1].Index + _searchHits[lo - 1].Length > index) lo--;
        return lo;
    }

    /// <summary>颜色标记同样只涂视口附近；范围列表来自 _styleOps，重画/编辑后重算。</summary>
    private void MaintainStylePaint()
    {
        if (_recvBox is null || !_recvBox.IsHandleCreated) return;
        if (_styleRangesDirty) RebuildStyleRanges();
        if (_styleMarks.Count == 0 && _styleRanges.Count == 0) return;
        (int boxStart, int boxEnd) = PaintSpan();
        int start = boxStart + _viewStart;
        int end = boxEnd + _viewStart;
        if (start == _stylePaintStart && end == _stylePaintEnd &&
            _styleMarks.Count > 0 && _styleRanges.Count == _stylePaintRangeCount) return;
        _stylePaintStart = start;
        _stylePaintEnd = end;
        _stylePaintRangeCount = _styleRanges.Count;

        var keep = new List<(int Index, int Length, int Previous, int Applied)>();
        var outside = new List<(int Index, int Length, int Previous, int Applied)>();
        foreach (var mark in _styleMarks)
        {
            if (mark.Index + mark.Length <= start || mark.Index >= end) outside.Add(mark);
            else keep.Add(mark);
        }
        int lo = FirstStyleRangeAtOrAfter(start);
        var incoming = new List<(int Index, int Length, int Style)>();
        for (int i = lo; i < _styleRanges.Count && _styleRanges[i].Index < end; i++)
            incoming.Add(_styleRanges[i]);
        if (outside.Count == 0 && incoming.Count == 0) return;

        bool redraw = _recvBox.IsHandleCreated;
        Point scroll = redraw ? GetRecvScroll() : Point.Empty;
        int saveStart = _recvBox.SelectionStart;
        int saveLength = _recvBox.SelectionLength;
        if (redraw) SendMessage(_recvBox.Handle, WM_SETREDRAW, IntPtr.Zero, IntPtr.Zero);
        try
        {
            // 反序恢复，叠色时后涂的先还原。
            for (int i = outside.Count - 1; i >= 0; i--)
            {
                (int index, int span, int previous, int applied) = outside[i];
                if (!TryBoxRange(index, span, out int boxAt)) continue;
                SetRecvRangeBack(boxAt, span, RestoreBackColor(previous, applied));
            }
            var merged = new List<(int Index, int Length, int Previous, int Applied)>(keep.Count + incoming.Count);
            int k = 0;
            foreach ((int index, int span, int style) in incoming)
            {
                while (k < keep.Count && keep[k].Index < index) merged.Add(keep[k++]);
                if (k < keep.Count && keep[k].Index == index && keep[k].Length == span)
                {
                    int color = StyleMarkColor(style).ToArgb();
                    if (keep[k].Applied == color)
                    {
                        merged.Add(keep[k++]);
                        continue;
                    }
                    // 同范围换色：保留最初的原色，直接盖新色。
                    if (TryBoxRange(index, span, out int boxAt))
                    {
                        SetRecvRangeBack(boxAt, span, color);
                        merged.Add((index, span, keep[k].Previous, color));
                    }
                    k++;
                    continue;
                }
                if (!TryBoxRange(index, span, out int at)) continue;
                int newColor = StyleMarkColor(style).ToArgb();
                int previous = GetRecvRangeBack(at, span);
                SetRecvRangeBack(at, span, newColor);
                merged.Add((index, span, previous, newColor));
            }
            while (k < keep.Count) merged.Add(keep[k++]);
            _styleMarks.Clear();
            _styleMarks.AddRange(merged);
            int shown = _recvBox.TextLength;
            int selStart = Math.Min(saveStart, shown);
            _recvBox.Select(selStart, Math.Min(saveLength, Math.Max(0, shown - selStart)));
        }
        finally
        {
            if (redraw) ShowRecvAgain(scroll);
        }
    }

    private int FirstStyleRangeAtOrAfter(int index)
    {
        int lo = 0, hi = _styleRanges.Count;
        while (lo < hi)
        {
            int mid = (lo + hi) / 2;
            if (_styleRanges[mid].Index < index) lo = mid + 1;
            else hi = mid;
        }
        if (lo > 0 && _styleRanges[lo - 1].Index + _styleRanges[lo - 1].Length > index) lo--;
        return lo;
    }

    private int RestoreBackColor(int previous, int applied)
    {
        Color restore = Color.FromArgb(previous);
        if (restore.A == 0 || restore.ToArgb() == applied || IsMarkColor(restore))
            return _recvBox.BackColor.ToArgb();
        return previous;
    }

    /// <summary>搜索底色恢复后，把落在这些范围里的已涂颜色标记重新盖上。</summary>
    private void RepaintStyleOver(List<(int Index, int Length)> ranges)
    {
        if (_suspendStyleRepaint || ranges.Count == 0 || _styleMarks.Count == 0) return;
        int length = _recvBox.TextLength;
        foreach ((int at, int span, int _, int applied) in _styleMarks)
        {
            if (at < 0 || span <= 0 || at + span > length) continue;
            bool overlaps = false;
            foreach ((int ri, int rl) in ranges)
            {
                if (ri < at + span && ri + rl > at) { overlaps = true; break; }
            }
            if (overlaps) SetRecvRangeBack(at, span, applied);
        }
    }

    /// <summary>
    /// 关掉重绘后连续改选区，RichEdit 只 Invalidate 会留下一块空白。
    /// 双击保持原位时不要同步重画整篇，否则滚动刷新会卡一下。
    /// </summary>
    private void ShowRecvAgain(Point scroll, bool immediate = false)
    {
        if (_recvBox is null || !_recvBox.IsHandleCreated) return;
        SendMessage(_recvBox.Handle, WM_SETREDRAW, (IntPtr)1, IntPtr.Zero);
        SetRecvScroll(scroll);
        if (!immediate)
        {
            _recvBox.Invalidate();
            return;
        }
        RedrawWindow(_recvBox.Handle, IntPtr.Zero, IntPtr.Zero,
            RDW_INVALIDATE | RDW_ERASE | RDW_UPDATENOW | RDW_ALLCHILDREN);
    }

    private const uint RDW_INVALIDATE = 0x0001;
    private const uint RDW_ERASE = 0x0004;
    private const uint RDW_UPDATENOW = 0x0100;
    private const uint RDW_ALLCHILDREN = 0x0080;

    [DllImport("user32.dll")]
    private static extern bool RedrawWindow(IntPtr hWnd, IntPtr lprcUpdate, IntPtr hrgnUpdate, uint flags);

    private const int EM_EXSETSEL = 0x0400 + 55;
    private const int EM_GETCHARFORMAT = 0x0400 + 58;
    private const int EM_SETCHARFORMAT = 0x0400 + 68;
    private const int EM_GETTEXTRANGE = 0x0400 + 75;
    private const int SCF_SELECTION = 1;
    private const uint CFM_BACKCOLOR = 0x04000000;
    private const uint CFE_AUTOBACKCOLOR = 0x04000000;

    [StructLayout(LayoutKind.Sequential)]
    private struct CHARRANGE
    {
        public int cpMin;
        public int cpMax;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct CHARFORMAT2
    {
        public uint cbSize;
        public uint dwMask;
        public uint dwEffects;
        public int yHeight;
        public int yOffset;
        public int crTextColor;
        public byte bCharSet;
        public byte bPitchAndFamily;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string szFaceName;
        public ushort wWeight;
        public short sSpacing;
        public int crBackColor;
        public uint lcid;
        public uint dwReserved;
        public short sStyle;
        public ushort wKerning;
        public byte bUnderlineType;
        public byte bAnimation;
        public byte bRevAuthor;
        public byte bReserved1;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct TEXTRANGE
    {
        public CHARRANGE chrg;
        public IntPtr text;
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, ref CHARRANGE cr);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, ref CHARFORMAT2 cf);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, ref TEXTRANGE tr);

    /// <summary>直发 EM_EXSETSEL/EM_GETCHARFORMAT，绕开 WinForms 属性开销；涂几千处时差距明显。</summary>
    private int GetRecvRangeBack(int index, int length)
    {
        _programmaticTextChanges++;
        try
        {
            var cr = new CHARRANGE { cpMin = index, cpMax = index + length };
            SendMessage(_recvBox.Handle, EM_EXSETSEL, IntPtr.Zero, ref cr);
            var cf = new CHARFORMAT2 { cbSize = (uint)Marshal.SizeOf(typeof(CHARFORMAT2)), szFaceName = "" };
            SendMessage(_recvBox.Handle, EM_GETCHARFORMAT, (IntPtr)SCF_SELECTION, ref cf);
            // 与 WinForms SelectionBackColor 同口径：自动底色读作控件底色。
            if ((cf.dwEffects & CFE_AUTOBACKCOLOR) != 0) return _recvBox.BackColor.ToArgb();
            return ColorTranslator.FromWin32(cf.crBackColor).ToArgb();
        }
        finally { _programmaticTextChanges--; }
    }

    private void SetRecvRangeBack(int index, int length, int argb)
    {
        // EM_SETCHARFORMAT 也会触发 TextChanged；不算用户编辑，否则命中缓存会被自己的涂色失效。
        MutateRecv(() =>
        {
            var cr = new CHARRANGE { cpMin = index, cpMax = index + length };
            SendMessage(_recvBox.Handle, EM_EXSETSEL, IntPtr.Zero, ref cr);
            var cf = new CHARFORMAT2
            {
                cbSize = (uint)Marshal.SizeOf(typeof(CHARFORMAT2)),
                dwMask = CFM_BACKCOLOR,
                crBackColor = ColorTranslator.ToWin32(Color.FromArgb(argb)),
                szFaceName = "",
            };
            SendMessage(_recvBox.Handle, EM_SETCHARFORMAT, (IntPtr)SCF_SELECTION, ref cf);
        });
    }

    private string GetRecvTextRange(int start, int length)
    {
        if (length <= 0 || !_recvBox.IsHandleCreated) return "";
        IntPtr buffer = Marshal.AllocHGlobal((length + 1) * sizeof(char));
        try
        {
            var tr = new TEXTRANGE
            {
                chrg = new CHARRANGE { cpMin = start, cpMax = start + length },
                text = buffer,
            };
            SendMessage(_recvBox.Handle, EM_GETTEXTRANGE, IntPtr.Zero, ref tr);
            return Marshal.PtrToStringUni(buffer) ?? "";
        }
        finally { Marshal.FreeHGlobal(buffer); }
    }

    /// <summary>用户在显示栏里敲字/撤销/粘贴：命中缓存和标记范围不再可靠，下次搜索整篇重扫。</summary>
    private void OnRecvTextChanged(object? sender, EventArgs e)
    {
        if (_programmaticTextChanges > 0) return;
        // 敲字、粘贴、撤销只改窗口里这一段，按这一段写回行表。
        int replaced = _viewLength > 0 ? _viewLength : _logDoc.Length;
        _logDoc.ReplaceRange(_viewStart, replaced, _recvBox.Text);
        _viewLength = _recvBox.TextLength;
        if (_logDoc.Length <= LogWindow.BudgetChars) _viewStart = 0;
        InvalidateSearchHits();
        _styleRangesDirty = true;
        _stylePaintStart = -1;
        _stylePaintEnd = -1;
    }

    private void ClearSearchHighlight()
    {
        _searchStart = -1;
        _searchLength = 0;
        _searchPaintStart = -1;
        _searchPaintEnd = -1;
        // 清层即弃缓存：否则改关键字/清空搜索后一滚动，维护又会按旧命中涂回去。
        InvalidateSearchHits();
        if (_searchMarks.Count == 0) return;
        if (_recvBox is null)
        {
            _searchMarks.Clear();
            return;
        }
        int saveStart = _recvBox.SelectionStart;
        int saveLength = _recvBox.SelectionLength;
        Point scroll = _recvBox.IsHandleCreated ? GetRecvScroll() : Point.Empty;
        bool redraw = _recvBox.IsHandleCreated;
        if (redraw) SendMessage(_recvBox.Handle, WM_SETREDRAW, IntPtr.Zero, IntPtr.Zero);
        try
        {
            int length = _recvBox.TextLength;
            var restored = new List<(int Index, int Length)>(_searchMarks.Count);
            foreach ((int index, int span, int back) in _searchMarks)
            {
                if (index < 0 || span <= 0 || index + span > length) continue;
                SetRecvRangeBack(index, span, back);
                restored.Add((index, span));
            }
            _searchMarks.Clear();
            RepaintStyleOver(restored);
            int start = Math.Min(saveStart, length);
            int len = Math.Min(saveLength, Math.Max(0, length - start));
            _recvBox.Select(start, len);
        }
        finally
        {
            if (redraw) ShowRecvAgain(scroll);
        }
    }

    private void CopyPlainLog()
    {
        CompletePendingRenderLog();
        string text = _recvBox.SelectionLength > 0 ? _recvBox.SelectedText : _logDoc.Text;
        try
        {
            Clipboard.SetText(LogFormatter.StripMeta(text));
            ShowToast("已复制纯数据");
        }
        catch
        {
            // 剪贴板被占用时忽略
        }
    }

    private static string RateText(double bytes)
    {
        if (bytes >= 1024 * 1024) return (bytes / (1024 * 1024)).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + " MB/s";
        if (bytes >= 1024) return (bytes / 1024).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + " KB/s";
        return ((int)bytes).ToString(System.Globalization.CultureInfo.InvariantCulture) + " B/s";
    }

    private void RateTick()
    {
        if (IsDisposed) return;
        long sent = Interlocked.Read(ref _sentCount);
        long recv = Interlocked.Read(ref _recvCount);
        if (sent < _lastSentSample) _lastSentSample = sent;
        if (recv < _lastRecvSample) _lastRecvSample = recv;
        double seconds = Math.Max(0.1, _rateTimer.Interval / 1000.0);
        double tx = (sent - _lastSentSample) / seconds;
        double rx = (recv - _lastRecvSample) / seconds;
        _lastSentSample = sent;
        _lastRecvSample = recv;

        _rxRateLabel.Text = "RX " + RateText(rx);
        _txRateLabel.Text = "TX " + RateText(tx);
        long used = Math.Min(_receive.Counter, Math.Max(1, _receive.Limit));
        int percent = (int)Math.Round(used * 100.0 / Math.Max(1, _receive.Limit));
        _bufferLabel.Text = "缓冲 " + percent.ToString() + "%";
    }

    private static Color StyleMarkColor(int style)
    {
        bool light = Theme.IsLight;
        return style switch
        {
            0 => light ? Color.FromArgb(127, 219, 218) : Color.FromArgb(26, 107, 106),
            1 => light ? Color.FromArgb(245, 166, 91) : Color.FromArgb(168, 90, 18),
            2 => light ? Color.FromArgb(242, 225, 90) : Color.FromArgb(138, 122, 20),
            3 => light ? Color.FromArgb(201, 160, 245) : Color.FromArgb(106, 74, 154),
            _ => light ? Color.FromArgb(143, 212, 138) : Color.FromArgb(46, 122, 69),
        };
    }

    private void ReplayStyleMarks()
    {
        _styleMarks.Clear();
        _styleRangesDirty = true;
        _stylePaintStart = -1;
        _stylePaintEnd = -1;
        MaintainStylePaint();
    }

    private void ApplyStyleMark(bool all, int style)
    {
        if (_recvBox is null || _recvBox.SelectionLength <= 0) return;
        string selected = SelectedSearchText();
        if (all && selected.Length == 0) return;
        int index = _recvBox.SelectionStart + _viewStart;
        int length = _recvBox.SelectionLength;
        ApplyStyleMark(all, style, all ? selected : _recvBox.SelectedText, index, length, record: true);
    }

    private void ApplyStyleMark(bool all, int style, string needle, int index, int length, bool record)
    {
        if (_recvBox is null) return;
        if (all && needle.Length == 0) return;
        bool exists = all
            ? _logDoc.Text.IndexOf(needle, StringComparison.OrdinalIgnoreCase) >= 0
            : index >= 0 && length > 0 && index + length <= _logDoc.Length;
        bool hadSearch = _searchMarks.Count > 0 && _searchBox is { TextLength: > 0 };
        if (!exists)
        {
            if (hadSearch) SearchNext(true, advance: false);
            return;
        }
        if (hadSearch)
        {
            ClearSearchHighlight();
        }
        if (record) _styleOps.Add((needle, all, index, length, style));
        _styleRangesDirty = true;
        _stylePaintStart = -1;
        _stylePaintEnd = -1;
        MaintainStylePaint();
    }

    /// <summary>从标记操作重算范围列表：一次读文本，逐个操作扫描，排序去重。只涂视口交给维护函数。</summary>
    private void RebuildStyleRanges()
    {
        _styleRangesDirty = false;
        _styleRanges.Clear();
        if (_recvBox is null || _styleOps.Count == 0) return;
        string text = _logDoc.Text;
        foreach ((string needle, bool all, int index, int length, int style) in _styleOps)
        {
            if (!all)
            {
                if (index >= 0 && length > 0 && index + length <= text.Length)
                    _styleRanges.Add((index, length, style));
                continue;
            }
            if (needle.Length == 0) continue;
            int from = 0;
            int added = 0;
            while (from <= text.Length - needle.Length && added < MaxSearchMarks)
            {
                int found = text.IndexOf(needle, from, StringComparison.OrdinalIgnoreCase);
                if (found < 0) break;
                _styleRanges.Add((found, needle.Length, style));
                added++;
                from = found + Math.Max(1, needle.Length);
            }
        }
        _styleRanges.Sort((a, b) => a.Index != b.Index ? a.Index.CompareTo(b.Index) : a.Length.CompareTo(b.Length));
        // 同范围重复标记只留最后一次；部分重叠按涂色顺序叠色，恢复时反序解开。
        for (int i = _styleRanges.Count - 1; i > 0; i--)
        {
            if (_styleRanges[i].Index == _styleRanges[i - 1].Index &&
                _styleRanges[i].Length == _styleRanges[i - 1].Length)
                _styleRanges.RemoveAt(i - 1);
        }
    }

    /// <summary>单击和取消搜索都不能抹掉颜色标记，只有「清除标记」才恢复原来的底色。</summary>
    private void ClearStyleMarks()
    {
        if (_recvBox is null) return;
        _smartHighlight = false;
        _smartQuery = "";
        _reapplySmartQuery = "";
        _suspendStyleRepaint = true;
        ClearSearchHighlight();
        bool redraw = _recvBox.IsHandleCreated;
        int saveStart = _recvBox.SelectionStart;
        int saveLength = _recvBox.SelectionLength;
        Point scroll = redraw ? GetRecvScroll() : Point.Empty;
        if (redraw) SendMessage(_recvBox.Handle, WM_SETREDRAW, IntPtr.Zero, IntPtr.Zero);
        try
        {
            int textLength = _recvBox.TextLength;
            for (int i = _styleMarks.Count - 1; i >= 0; i--)
            {
                (int at, int span, int previous, int applied) = _styleMarks[i];
                if (at < 0 || span <= 0 || at + span > textLength) continue;
                SetRecvRangeBack(at, span, RestoreBackColor(previous, applied));
            }
            _styleMarks.Clear();
            _styleOps.Clear();
            _styleRanges.Clear();
            _styleRangesDirty = false;
            _stylePaintStart = -1;
            _stylePaintEnd = -1;
            _searchMarks.Clear();
            _searchStart = -1;
            _searchLength = 0;
            int start = Math.Min(saveStart, textLength);
            int keep = Math.Min(saveLength, Math.Max(0, textLength - start));
            _recvBox.Select(start, keep);
        }
        finally
        {
            _suspendStyleRepaint = false;
            if (redraw) ShowRecvAgain(scroll, immediate: true);
        }
    }

    private bool _suspendStyleRepaint;

    private static bool IsMarkColor(Color color)
    {
        int argb = color.ToArgb();
        if (argb == Theme.SearchHighlight.ToArgb()) return true;
        for (int style = 0; style < 5; style++)
            if (argb == StyleMarkColor(style).ToArgb()) return true;
        return false;
    }

    private ContextMenuStrip BuildLogContextMenu()
    {
        var menu = new ContextMenuStrip();
        var undo = new ToolStripMenuItem("撤销");
        undo.ShortcutKeyDisplayString = "Ctrl+Z";
        undo.Click += (_, _) =>
        {
            if (_recvBox.CanUndo) _recvBox.Undo();
        };
        var redo = new ToolStripMenuItem("重做");
        redo.ShortcutKeyDisplayString = "Ctrl+Y";
        redo.Click += (_, _) =>
        {
            if (_recvBox.CanRedo) _recvBox.Redo();
        };
        var copy = new ToolStripMenuItem("复制");
        copy.Click += (_, _) =>
        {
            CompletePendingRenderLog();
            _recvBox.Copy();
        };
        var plain = new ToolStripMenuItem("复制纯数据（去掉时间戳和收/发标记）");
        plain.Click += (_, _) => CopyPlainLog();
        var all = new ToolStripMenuItem("全选");
        all.Click += (_, _) =>
        {
            CompletePendingRenderLog();
            _recvBox.SelectAll();
        };
        var clear = new ToolStripMenuItem("清除窗口");
        clear.Click += (_, _) => ClearReceive();
        var markAll = new ToolStripMenuItem("标记全部");
        var markOne = new ToolStripMenuItem("标记此处");
        FillStyleMenu(markAll, true);
        FillStyleMenu(markOne, false);
        var clearMarks = new ToolStripMenuItem("清除标记");
        clearMarks.Click += (_, _) => ClearStyleMarks();
        var rtf = new ToolStripMenuItem("另存为带颜色日志（RTF）...");
        rtf.Click += (_, _) => SaveColoredLogRtf();
        var html = new ToolStripMenuItem("另存为带颜色日志（HTML）...");
        html.Click += (_, _) => SaveColoredLogHtml();
        menu.Items.AddRange(new ToolStripItem[]
        {
            undo, redo, new ToolStripSeparator(),
            copy, plain, new ToolStripSeparator(),
            all, clear, new ToolStripSeparator(),
            markAll, markOne, clearMarks, new ToolStripSeparator(),
            rtf, html,
        });
        menu.Opening += (_, _) =>
        {
            bool selected = _recvBox.SelectionLength > 0;
            undo.Enabled = _recvBox.CanUndo;
            redo.Enabled = _recvBox.CanRedo;
            markAll.Enabled = selected;
            markOne.Enabled = selected;
            clearMarks.Enabled = _styleMarks.Count > 0 || _styleOps.Count > 0
                || _searchMarks.Count > 0 || _smartHighlight;
            FillStyleMenu(markAll, true);
            FillStyleMenu(markOne, false);
        };
        Theme.StyleContextMenu(menu);
        return menu;
    }

    private void FillStyleMenu(ToolStripMenuItem parent, bool all)
    {
        foreach (ToolStripItem old in parent.DropDownItems)
            old.Image?.Dispose();
        parent.DropDownItems.Clear();
        for (int style = 0; style < 5; style++)
        {
            int picked = style;
            var item = new ToolStripMenuItem("格式 " + (style + 1))
            {
                Image = StyleSwatch(StyleMarkColor(style)),
            };
            item.Click += (_, _) => ApplyStyleMark(all, picked);
            parent.DropDownItems.Add(item);
        }
    }

    private static Bitmap StyleSwatch(Color color)
    {
        var bmp = new Bitmap(14, 14);
        using var g = Graphics.FromImage(bmp);
        g.Clear(color);
        using var pen = new Pen(Color.FromArgb(160, 0, 0, 0));
        g.DrawRectangle(pen, 0, 0, 13, 13);
        return bmp;
    }

    private ContextMenuStrip BuildSaveMenu()
    {
        var menu = new ContextMenuStrip();
        var data = new ToolStripMenuItem("保存数据（TXT + DAT，选目录）");
        data.Click += (_, _) => SaveData();
        var rtf = new ToolStripMenuItem("另存为带颜色日志（RTF）...");
        rtf.Click += (_, _) => SaveColoredLogRtf();
        var html = new ToolStripMenuItem("另存为带颜色日志（HTML）...");
        html.Click += (_, _) => SaveColoredLogHtml();
        menu.Items.AddRange(new ToolStripItem[] { data, new ToolStripSeparator(), rtf, html });
        Theme.StyleContextMenu(menu);
        return menu;
    }

    private void ShowSaveMenu(Control anchor)
    {
        _saveMenu.Show(anchor, new Point(0, anchor.Height));
    }

    internal IReadOnlyList<string> SaveMenuTextsForTest =>
        _saveMenu is null
            ? Array.Empty<string>()
            : _saveMenu.Items.OfType<ToolStripMenuItem>().Select(item => item.Text).ToArray();

    private bool TryBoxRange(int docIndex, int span, out int boxIndex)
    {
        boxIndex = docIndex - _viewStart;
        return boxIndex >= 0 && span > 0 && _recvBox is not null && boxIndex + span <= _recvBox.TextLength;
    }

    private void RevealDocIndex(int docIndex)
    {
        if (_recvBox is null) return;
        if (docIndex >= _viewStart && docIndex < _viewStart + _recvBox.TextLength) return;
        (int start, int length) = LogWindow.Cover(_logDoc, docIndex, LogWindow.BudgetChars);
        ShowLogSlice(start, length);
    }

    private void ShowLogSlice(int start, int length)
    {
        string slice = _logDoc.Slice(start, length);
        _suppressDocRecord = true;
        _fittingWindow = true;
        try
        {
            MutateRecv(() => _recvBox.Clear());
            if (slice.Length > 0) AppendFormattedPaint(slice);
        }
        finally
        {
            _suppressDocRecord = false;
            _fittingWindow = false;
        }
        _viewStart = start;
        _viewLength = _recvBox.TextLength;
        UpdateLogScrollBar();
    }

    /// <summary>全文超过一窗时，自动滚动只留末尾。已经在末尾上的颜色保留，只删掉窗口顶部多出来的字。</summary>
    private void FitLogWindow()
    {
        int budget = LogWindow.BudgetChars;
        if (_logDoc.Length <= budget)
        {
            _viewStart = 0;
            _viewLength = _recvBox.TextLength;
            UpdateLogScrollBar();
            return;
        }
        if (_autoScrollBox is { Checked: false })
        {
            UpdateLogScrollBar();
            return;
        }
        (int start, int length) = LogWindow.Tail(_logDoc, budget);
        int drop = start - _viewStart;
        bool boxIsSuffix = _viewStart + _recvBox.TextLength == _logDoc.Length;
        if (drop > 0 && drop < _recvBox.TextLength && boxIsSuffix)
        {
            MutateRecv(() =>
            {
                _recvBox.Select(0, drop);
                _recvBox.SelectedText = "";
            });
            _viewStart = start;
            _viewLength = _recvBox.TextLength;
            EnsureRecvAtLatest();
            UpdateLogScrollBar();
            return;
        }
        if (drop == 0 && _recvBox.TextLength == length)
        {
            _viewStart = start;
            _viewLength = length;
            UpdateLogScrollBar();
            return;
        }
        ShowLogSlice(start, length);
        if (_autoScrollBox is { Checked: true }) EnsureRecvAtLatest();
    }

    private void UpdateLogScrollBar()
    {
        if (_logScroll is null || _recvBox is null) return;
        bool virt = _logDoc.Length > LogWindow.BudgetChars && _logDoc.LineCount > 1;
        _logScroll.Visible = virt;
        _recvBox.ScrollBars = virt ? RichTextBoxScrollBars.None : RichTextBoxScrollBars.Vertical;
        _recvBox.Virtualized = virt;
        if (!virt) return;
        _logScrollUpdating = true;
        try
        {
            int lines = Math.Max(1, _recvBox.ClientSize.Height / Math.Max(1, _recvBox.Font.Height));
            _logScroll.LargeChange = Math.Max(1, lines);
            int max = Math.Max(0, _logDoc.LineCount - 1 + _logScroll.LargeChange - 1);
            _logScroll.Maximum = max;
            int line = _logDoc.LineAt(Math.Min(_viewStart, Math.Max(0, _logDoc.Length - 1)));
            if (line < 0) line = 0;
            int visibleMax = Math.Max(0, max - _logScroll.LargeChange + 1);
            _logScroll.Value = Fx.Clamp(line, 0, visibleMax);
        }
        finally { _logScrollUpdating = false; }
    }

    private void OnLogScroll(object? sender, ScrollEventArgs e)
    {
        if (_logScrollUpdating || _logScroll is null) return;
        MoveLogWindowToLine(e.NewValue);
    }

    private void OnLogWheel(object? sender, int lines)
    {
        if (_logScroll is not { Visible: true }) return;
        int visibleMax = Math.Max(0, _logScroll.Maximum - _logScroll.LargeChange + 1);
        int value = Fx.Clamp(_logScroll.Value + lines, 0, visibleMax);
        if (value == _logScroll.Value) return;
        _logScrollUpdating = true;
        _logScroll.Value = value;
        _logScrollUpdating = false;
        MoveLogWindowToLine(value);
    }

    private void MoveLogWindowToLine(int line)
    {
        if (_logDoc.LineCount == 0) return;
        if (line < 0) line = 0;
        if (line >= _logDoc.LineCount) line = _logDoc.LineCount - 1;
        int start = _logDoc.GetLine(line).Start;
        (int winStart, int winLen) = LogWindow.Cover(_logDoc, start, LogWindow.BudgetChars);
        bool atEnd = winStart + winLen >= _logDoc.Length;
        if (winStart != _viewStart)
            ShowLogSlice(winStart, winLen);
        if (atEnd && _autoScrollBox is { Checked: true })
            EnsureRecvAtLatest();
    }

    // ———————————————————————— 压测钩子（--bench-log） ————————————————————————

    internal void PrepareLogBenchmark(bool hex)
    {
        _displayPaused = false;
        SyncDisplayPauseButton();
        _displayTimer.Stop();
        // 压测要可复现：不受本机 ini 的缓冲上限/时间戳/落文件/HTML 记录影响，也不收真实串口的数据。
        SetDisplayLimitForTest(1_000_000);
        if (_timestampBox.Checked) _timestampBox.Checked = false;
        if (_recvToFileBox.Checked) _recvToFileBox.Checked = false;
        if (_recvHtmlBox.Checked) _recvHtmlBox.Checked = false;
        if (_port.IsOpen) _port.Close();
        ClearReceive();
        HideToast();
        _autoScrollBox.Checked = true;
        if (_hexDisplayBox.Checked != hex) _hexDisplayBox.Checked = hex;
        RefreshRecvSnapshot();
        BenchDecodeMs = 0;
        BenchDrainMs = 0;
        BenchPumpMs = 0;
    }

    internal double BenchDecodeMs;
    internal double BenchDrainMs;
    internal double BenchPumpMs;

    internal double FeedLogChunkForBenchmark(byte[] chunk)
    {
        var watch = Stopwatch.StartNew();
        HandleIncoming(chunk);
        BenchDecodeMs += watch.Elapsed.TotalMilliseconds;

        watch.Restart();
        DrainDisplay();
        double drain = watch.Elapsed.TotalMilliseconds;
        BenchDrainMs += drain;

        watch.Restart();
        Application.DoEvents();
        double pump = watch.Elapsed.TotalMilliseconds;
        BenchPumpMs += pump;
        return drain + pump;
    }

    internal int LogTextLengthForBenchmark => _logDoc.Length;
    internal string LogDocumentTextForTest => _logDoc.Text;
    internal int LogDocumentLengthForTest => _logDoc.Length;
    internal int LogLineCountForTest => _logDoc.LineCount;
    internal bool RecvAtBottomForTest() => RecvAtBottom();
    internal void AppendLogForTest(string text) => AppendRecv(text);
    internal void RenderLogForTest(string text) => RenderLogFromText(text);
    internal void SetHighlightRulesForTest(IEnumerable<LogHighlightRule> rules)
    {
        _highlightRules.Clear();
        foreach (LogHighlightRule rule in rules) _highlightRules.Add(rule);
        _logHighlighter.SetRules(_highlightRules);
    }
    internal bool RenderLogBusyForTest => _renderBusy;
    internal void CompletePendingRenderLogForTest() => CompletePendingRenderLog();
    internal bool AutoScrollEnabledForTest => _autoScrollBox?.Checked == true;
    internal void SetAutoScrollForTest(bool enabled) => _autoScrollBox.Checked = enabled;
    internal bool DisplayPausedForTest => _displayPaused;
    internal void SetDisplayPausedForTest(bool paused)
    {
        if (paused == _displayPaused) return;
        if (paused) PauseDisplay();
        else ResumeDisplay();
    }
    internal void SetDisplayLimitForTest(int limit)
    {
        _displayLimit = limit;
        _receive.Limit = limit;
    }
    internal string LogicalWindowTextForTest() => LogicalWindowText();
    internal void SimulateIncomingForTest(byte[] data)
    {
        bool file = _snapRecvToFile;
        _snapRecvToFile = false;
        try
        {
            HandleIncoming(data);
            DrainDisplay();
        }
        finally
        {
            _snapRecvToFile = file;
        }
    }
    internal void ClearReceiveForTest() => ClearReceive();

    internal bool SearchForTest(string query)
    {
        if (_searchBox is null) return false;
        _searchBox.Text = query;
        SearchNext(true);
        return _toast is { Visible: true };
    }

    internal int SearchMarkCountForTest => _searchMarks.Count;
    internal IReadOnlyList<string> SearchHistoryForTest => _searchHistory;
    internal int StyleMarkCountForTest => _styleMarks.Count;
    internal void ApplyStyleMarkForTest(bool all, int style) => ApplyStyleMark(all, style);
    internal void ClearStyleMarksForTest() => ClearStyleMarks();
    internal void ClickAwayFromHighlightForTest() => CancelSmartHighlight();
    internal int StyleColorForTest(int style) => StyleMarkColor(style).ToArgb();
    internal string SearchBoxTextForTest => _searchBox?.Text ?? "";
    internal void FocusSearchFromSelectionForTest() => FocusSearchWithSelection();
    internal void OpenSearchHistoryForTest() => ToggleSearchHistory();
    internal bool SearchHistoryOpenForTest => _searchHistoryPanel is { Visible: true };
    internal void HighlightDoubleClickForTest() => HighlightDoubleClicked();
    internal void ClearSearchForTest()
    {
        _smartHighlight = false;
        _smartQuery = "";
        ClearSearchHighlight();
    }
    internal Point RecvScrollForTest() => GetRecvScroll();
    internal void SearchNextForTest(bool forward) => SearchNext(forward);
    internal void ScrollRecvToForTest(int index)
    {
        _recvBox.Select(Math.Min(index, _recvBox.TextLength), 0);
        _recvBox.ScrollToCaret();
    }
    internal void ScrollRecvLinesForTest(int lines)
    {
        for (int i = 0; i < lines; i++)
            SendMessage(_recvBox.Handle, 0x0115, (IntPtr)1, IntPtr.Zero);   // WM_VSCROLL / SB_LINEDOWN
    }
    internal void MaintainMarksForTest() => MaintainPaintedMarks();
    internal int RecvBackColorAtForTest(int index, int length)
    {
        _recvBox.Select(index, length);
        return _recvBox.SelectionBackColor.ToArgb();
    }

    internal void HideToastForTest() => HideToast();

    internal string ExportRtfForTest()
    {
        CompletePendingRenderLog();
        return LogExport.ToRtf(_logDoc.Text, _hexDisplayBox.Checked, _logHighlighter, CurrentLogPalette(), _recvBox.Font);
    }

    internal string ExportHtmlForTest()
    {
        CompletePendingRenderLog();
        return LogExport.ToHtml(_logDoc.Text, _hexDisplayBox.Checked, _logHighlighter, CurrentLogPalette(),
            _recvBox.Font, "sscomRe 日志");
    }

    private void SaveColoredLogRtf() => SaveColoredLog(rtf: true);

    private void SaveColoredLogHtml() => SaveColoredLog(rtf: false);

    /// <summary>另存为带颜色日志：按当前显示重新解析并着色，RTF 保真、HTML 便于分享。</summary>
    private void SaveColoredLog(bool rtf)
    {
        CompletePendingRenderLog();                       // 必须是完整窗口内容
        string stamp = SendComposer.FileTimestamp();
        string extension = rtf ? "rtf" : "html";
        using var dlg = new SaveFileDialog
        {
            Filter = rtf ? "RTF 富文本 (*.rtf)|*.rtf" : "HTML 网页 (*.html)|*.html",
            FileName = "SaveWindows" + stamp + "." + extension,
            InitialDirectory = Directory.GetCurrentDirectory(),
            Title = rtf ? "另存为带颜色日志（RTF）" : "另存为带颜色日志（HTML）",
        };
        if (dlg.ShowDialog(this) != DialogResult.OK) return;

        try
        {
            Cursor = Cursors.WaitCursor;
            string text = _logDoc.Text;
            LogHighlightPalette palette = CurrentLogPalette();
            string content = rtf
                ? LogExport.ToRtf(text, _hexDisplayBox.Checked, _logHighlighter, palette, _recvBox.Font)
                : LogExport.ToHtml(text, _hexDisplayBox.Checked, _logHighlighter, palette, _recvBox.Font,
                    "sscomRe 日志 " + stamp);
            File.WriteAllText(dlg.FileName, content, rtf ? Encoding.ASCII : new UTF8Encoding(true));
            ShowToast("已导出 " + Path.GetFileName(dlg.FileName));
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, "保存失败：" + ex.Message, "另存为带颜色日志",
                MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
        finally
        {
            Cursor = Cursors.Default;
        }
    }

    internal void ShowBenchmarkDemo()
    {
        ClearReceive();
        HideToast();
        _displayTimer.Stop();
        AppendFormatted(
            "[12:34:56.789]收←◆Hello 世界\r\n" +
            "[12:34:57.000]发→◇12 FF 00\r\n" +
            "[12:34:57.100]收←◆ERR checksum 校验失败\r\n" +
            "普通数据 ABC 0123");
        _recvBox.SelectionStart = _recvBox.TextLength;
        _recvBox.SelectionLength = 0;
        _recvBox.ScrollToCaret();
    }
}
