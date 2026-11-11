using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace SscomRe;

/// <summary>接收日志用富文本框：深色背景、隐藏原生边框、跟随主题的原生滚动条。</summary>
internal sealed class ThemeRichTextBox : RichTextBox
{
    private const int EM_SETUNDOLIMIT = 0x400 + 82;   // WM_USER + 82
    private const int EM_GETOLEINTERFACE = 0x400 + 60;
    private const int TomSuspend = -9999995;
    private const int TomResume = -9999994;
    private const int WM_VSCROLL = 0x0115;
    private const int WM_MOUSEWHEEL = 0x020A;
    private const int WM_KEYUP = 0x0101;

    private static readonly Guid IidTextDocument = new("8CC497C0-A1DF-11CE-8098-00AA0047BE5D");
    private static readonly Guid IidTextDocumentAlt = new("8CC497C0-A1DF-11CE-8098-00AA0047BE5A");

    private ITextDocument? _tom;
    private bool _tomFailed;
    private int _undoSuspend;

    /// <summary>用户滚动视口（滚轮/滚动条/翻页键）后触发，供标记层增量补涂。</summary>
    internal event EventHandler? ViewChanged;

    /// <summary>全文比窗口长时，滚轮交给外面的行滚动条，不再在这一小段里打转。</summary>
    internal bool Virtualized;

    internal event EventHandler<int>? WheelLines;

    public ThemeRichTextBox()
    {
        BorderStyle = BorderStyle.None;
        BackColor = Theme.Log;
        ForeColor = Theme.Text;
        DetectUrls = false;
        HideSelection = false;
        WordWrap = true;
        ScrollBars = RichTextBoxScrollBars.Vertical;
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        Theme.TryDarkNative(Handle);
        // 接收仍会追加。撤销只留有限步，供显示栏里的删除、粘贴和手工修改使用。
        SendMessage(Handle, EM_SETUNDOLIMIT, (IntPtr)40, IntPtr.Zero);
    }

    protected override void OnHandleDestroyed(EventArgs e)
    {
        ReleaseTom();
        base.OnHandleDestroyed(e);
    }

    /// <summary>暂停把后续改动记入撤销。可嵌套。程序追加和涂色要包在这里，手改不要包。</summary>
    internal void SuspendUndo()
    {
        if (!IsHandleCreated) return;
        if (_undoSuspend == 0 && !SetUndoMode(TomSuspend)) return;
        _undoSuspend++;
    }

    internal void ResumeUndo()
    {
        if (_undoSuspend == 0) return;
        _undoSuspend--;
        if (_undoSuspend == 0) SetUndoMode(TomResume);
    }

    private bool SetUndoMode(int mode)
    {
        ITextDocument? doc = Tom();
        if (doc is null) return false;
        return doc.Undo(mode, IntPtr.Zero) >= 0;
    }

    private ITextDocument? Tom()
    {
        if (_tomFailed) return null;
        if (_tom is not null) return _tom;
        if (!IsHandleCreated) return null;

        IntPtr ole = IntPtr.Zero;
        if (SendMessage(Handle, EM_GETOLEINTERFACE, IntPtr.Zero, ref ole) == IntPtr.Zero || ole == IntPtr.Zero)
        {
            _tomFailed = true;
            return null;
        }
        try
        {
            if (!TryTom(ole, IidTextDocument) && !TryTom(ole, IidTextDocumentAlt))
                _tomFailed = true;
        }
        finally
        {
            Marshal.Release(ole);
        }
        return _tom;
    }

    private bool TryTom(IntPtr ole, Guid iid)
    {
        int hr = Marshal.QueryInterface(ole, ref iid, out IntPtr docPtr);
        if (hr < 0 || docPtr == IntPtr.Zero) return false;
        try
        {
            _tom = (ITextDocument)Marshal.GetTypedObjectForIUnknown(docPtr, typeof(ITextDocument));
            return true;
        }
        finally
        {
            Marshal.Release(docPtr);
        }
    }

    private void ReleaseTom()
    {
        if (_tom is null) return;
        Marshal.ReleaseComObject(_tom);
        _tom = null;
        _tomFailed = false;
        _undoSuspend = 0;
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == WM_MOUSEWHEEL && Virtualized)
        {
            int delta = (short)((m.WParam.ToInt64() >> 16) & 0xffff);
            int lines = delta > 0 ? -3 : delta < 0 ? 3 : 0;
            if (lines != 0) WheelLines?.Invoke(this, lines);
            return;
        }
        base.WndProc(ref m);
        switch (m.Msg)
        {
            case WM_VSCROLL:
            case WM_MOUSEWHEEL:
                ViewChanged?.Invoke(this, EventArgs.Empty);
                break;
            case WM_KEYUP:
                int key = (int)m.WParam;
                if (key is >= 0x21 and <= 0x28)   // PgUp/PgDn/End/Home/方向键
                    ViewChanged?.Invoke(this, EventArgs.Empty);
                break;
        }
    }

    [DllImport("user32.dll")]
    private static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);

    [DllImport("user32.dll")]
    private static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, ref IntPtr lParam);

    /// <summary>
    /// ITextDocument 虚表。前面 4 个是 IDispatch，再跳到 Undo。只调用 Undo，其余槽位不会被碰到。
    /// </summary>
    [ComImport]
    [Guid("8CC497C0-A1DF-11CE-8098-00AA0047BE5D")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface ITextDocument
    {
        void Skip00();
        void Skip01();
        void Skip02();
        void Skip03();
        void Skip04();
        void Skip05();
        void Skip06();
        void Skip07();
        void Skip08();
        void Skip09();
        void Skip10();
        void Skip11();
        void Skip12();
        void Skip13();
        void Skip14();
        void Skip15();
        void Skip16();
        void Skip17();
        void Skip18();

        [PreserveSig]
        int Undo(int count, IntPtr actual);
    }
}
