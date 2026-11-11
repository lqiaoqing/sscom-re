using System.Text;

namespace SscomRe;

/// <summary>一行日志。Text 不含换行；Start 是它在整篇里的字符起点，换行算 1。</summary>
public readonly record struct LogLine(string Text, int Start);

/// <summary>
/// 接收日志的按行存储。字符位置与接收框的 Text 一致：CRLF 和单独的 CR 都折成一个 \n。
/// 半行可以跨多次追加接上。屏幕仍由富文本框整篇绘制，查找、保存和以后的视口绘制读这一份。
/// </summary>
public sealed class LogDocument
{
    private readonly List<LogLine> _closed = new();
    private readonly StringBuilder _open = new();
    private int _openStart;
    private int _length;
    private string? _cached;

    public int Length => _length;

    /// <summary>空文档是 0 行。以换行结尾时，最后一行是换行后面的空行。</summary>
    public int LineCount => _length == 0 ? 0 : _closed.Count + 1;

    public string Text => _cached ??= Build();

    public void Clear()
    {
        _closed.Clear();
        _open.Clear();
        _openStart = 0;
        _length = 0;
        _cached = null;
    }

    public void Replace(string? text)
    {
        Clear();
        Append(text);
    }

    /// <summary>替换 [start, start+length)。给显示栏里的手改用，窗口只拿着其中一段时不能整篇覆盖。</summary>
    public void ReplaceRange(int start, int length, string? text)
    {
        string all = Text;
        if (start < 0) start = 0;
        if (start > all.Length) start = all.Length;
        if (length < 0) length = 0;
        if (start + length > all.Length) length = all.Length - start;
        Replace(all.Substring(0, start) + (text ?? "") + all.Substring(start + length));
    }

    public void Append(string? text)
    {
        if (text is not { Length: > 0 } chunk) return;
        int i = 0;
        while (i < chunk.Length)
        {
            char c = chunk[i];
            if (c == '\r' || c == '\n')
            {
                i++;
                if (c == '\r' && i < chunk.Length && chunk[i] == '\n') i++;
                _closed.Add(new LogLine(_open.ToString(), _openStart));
                _open.Clear();
                _length++;
                _openStart = _length;
                continue;
            }

            int start = i;
            while (i < chunk.Length && chunk[i] != '\r' && chunk[i] != '\n') i++;
            _open.Append(chunk, start, i - start);
            _length += i - start;
        }
        _cached = null;
    }

    public LogLine GetLine(int index)
    {
        if (index < 0 || index >= LineCount) throw new ArgumentOutOfRangeException(nameof(index));
        if (index < _closed.Count) return _closed[index];
        return new LogLine(_open.ToString(), _openStart);
    }

    /// <summary>字符下标所在的行。换行符算在它结束的那一行；下标等于长度时返回最后一行。空文档返回 -1。</summary>
    public int LineAt(int index)
    {
        if (_length == 0 || index < 0 || index > _length) return -1;
        if (index == _length) return LineCount - 1;
        if (index >= _openStart) return _closed.Count;

        int lo = 0;
        int hi = _closed.Count - 1;
        int found = 0;
        while (lo <= hi)
        {
            int mid = (lo + hi) >> 1;
            if (_closed[mid].Start <= index)
            {
                found = mid;
                lo = mid + 1;
            }
            else
            {
                hi = mid - 1;
            }
        }
        return found;
    }

    /// <summary>按字符下标取一段，不把整篇拼出来。换行写成 \n。</summary>
    public string Slice(int start, int count)
    {
        if (count <= 0 || _length == 0 || start >= _length) return "";
        if (start < 0)
        {
            count += start;
            start = 0;
            if (count <= 0) return "";
        }
        if (start + (long)count > _length) count = _length - start;

        var sb = new StringBuilder(count);
        int index = start;
        int left = count;
        while (left > 0 && index < _length)
        {
            if (index >= _openStart)
            {
                int local = index - _openStart;
                int take = Math.Min(left, _open.Length - local);
                if (take <= 0) break;
                sb.Append(_open.ToString(local, take));
                break;
            }

            int line = LineAt(index);
            if (line < 0 || line >= _closed.Count) break;
            LogLine ln = _closed[line];
            int contentEnd = ln.Start + ln.Text.Length;
            if (index < contentEnd)
            {
                int take = Math.Min(left, contentEnd - index);
                sb.Append(ln.Text, index - ln.Start, take);
                index += take;
                left -= take;
                continue;
            }

            sb.Append('\n');
            index++;
            left--;
        }
        return sb.ToString();
    }

    private string Build()
    {
        if (_length == 0) return "";
        var sb = new StringBuilder(_length);
        foreach (LogLine line in _closed)
        {
            sb.Append(line.Text);
            sb.Append('\n');
        }
        sb.Append(_open);
        return sb.ToString();
    }
}
