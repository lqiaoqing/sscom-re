using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace SscomRe;

/// <summary>接收日志用富文本框：深色背景、隐藏原生边框、跟随主题的原生滚动条。</summary>
internal sealed class ThemeRichTextBox : RichTextBox
{
    private const int EM_SETUNDOLIMIT = 0x400 + 82;   // WM_USER + 82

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

    [DllImport("user32.dll")]
    private static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);
}
