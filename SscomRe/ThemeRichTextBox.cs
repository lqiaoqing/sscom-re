using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace SscomRe;

/// <summary>接收日志用富文本框：深色背景、隐藏原生边框、跟随主题的原生滚动条。</summary>
internal sealed class ThemeRichTextBox : RichTextBox
{
    private const int EM_SETUNDOLIMIT = 0x400 + 82;   // WM_USER + 82
    private const int WM_VSCROLL = 0x0115;
    private const int WM_MOUSEWHEEL = 0x020A;
    private const int WM_KEYUP = 0x0101;

    /// <summary>用户滚动视口（滚轮/滚动条/翻页键）后触发，供标记层增量补涂。</summary>
    internal event EventHandler? ViewChanged;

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

    protected override void WndProc(ref Message m)
    {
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
}
