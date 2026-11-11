namespace SscomRe;

/// <summary>
/// 接收框里只放一段日志，不对着整篇。超长时取末尾或某一行附近，并尽量从行首开始。
/// </summary>
public static class LogWindow
{
    /// <summary>窗口里最多放这么多字符。普通日志大约是几屏，比整篇 100K、1M 小一个数量级。</summary>
    public const int BudgetChars = 48_000;

    public static (int Start, int Length) Tail(LogDocument doc, int budget)
    {
        if (budget < 1) budget = 1;
        if (doc.Length <= budget) return (0, doc.Length);
        int start = doc.Length - budget;
        int line = doc.LineAt(Math.Min(start, doc.Length - 1));
        if (line >= 0)
        {
            LogLine ln = doc.GetLine(line);
            if (ln.Text.Length <= budget)
            {
                start = ln.Start;
                while (doc.Length - start > budget && line + 1 < doc.LineCount)
                {
                    line++;
                    start = doc.GetLine(line).Start;
                }
            }
        }
        if (start < 0) start = 0;
        if (doc.Length - start > budget) start = doc.Length - budget;
        return (start, doc.Length - start);
    }

    /// <summary>让 anchor 落在窗口里，前面留大约三分之一，方便往上还能看见几行。</summary>
    public static (int Start, int Length) Cover(LogDocument doc, int anchor, int budget)
    {
        if (budget < 1) budget = 1;
        if (doc.Length == 0) return (0, 0);
        if (doc.Length <= budget) return (0, doc.Length);
        if (anchor < 0) anchor = 0;
        if (anchor > doc.Length) anchor = doc.Length;
        int start = anchor - budget / 3;
        if (start < 0) start = 0;
        int line = doc.LineAt(Math.Min(start, Math.Max(0, doc.Length - 1)));
        if (line >= 0)
        {
            LogLine ln = doc.GetLine(line);
            if (ln.Text.Length <= budget) start = ln.Start;
        }
        if (start + budget > doc.Length) start = Math.Max(0, doc.Length - budget);
        int len = Math.Min(budget, doc.Length - start);
        return (start, len);
    }
}
