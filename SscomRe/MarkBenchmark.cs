using System.Diagnostics;
using System.Drawing;
using System.Text;
using System.Windows.Forms;

namespace SscomRe;

/// <summary>
/// `--bench-mark [chars]`：在真实窗体上测量搜索着色、双击高亮、颜色标记和截断回放的耗时。
/// 只读测量，不改用户配置（ini 备份/恢复，窗口放在屏幕外）。
/// </summary>
internal static class MarkBenchmark
{
    public static int Run(string[] args)
    {
        int chars = 1_000_000;
        foreach (string arg in args)
        {
            if (arg.StartsWith("--", StringComparison.Ordinal)) continue;
            if (arg == "--bench-mark") continue;
            if (int.TryParse(arg, out int value) && value > 0) chars = value;
        }

        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);

        string ini = Path.Combine(AppContext.BaseDirectory, IniDocument.FileName);
        byte[]? backup = File.Exists(ini) ? File.ReadAllBytes(ini) : null;
        try
        {
            using var form = new MainForm
            {
                StartPosition = FormStartPosition.Manual,
                Location = new Point(-24000, -24000),
            };
            form.Show();
            int scale = Math.Max(96, form.DeviceDpi);
            form.Size = new Size(1200 * scale / 96, 720 * scale / 96);
            Application.DoEvents();
            form.PrepareLogBenchmark(hex: false);

            string text = BuildText(chars);
            form.RenderLogForTest(text);
            form.CompletePendingRenderLogForTest();
            Console.WriteLine($"BENCH MARKS chars={form.LogTextLengthForBenchmark} dpi={form.DeviceDpi}");

            double bareTotal = 0, bareMax = 0;
            const int bareAppends = 20;
            for (int i = 0; i < bareAppends; i++)
            {
                double ms = Time(() => form.AppendLogForTest("0123456789ABCDEF0123456789ABCDEF\r\n"));
                bareTotal += ms;
                bareMax = Math.Max(bareMax, ms);
            }
            Console.WriteLine($"append_bare avg_ms={bareTotal / bareAppends:0.0} max_ms={bareMax:0.0}");

            // 搜索：第 1 次纯着色，之后每次 = 清除旧命中 + 重新着色 + 跳转。
            for (int i = 0; i < 3; i++)
            {
                double paint = Time(() => form.SearchForTest("0123"));
                double clear = Time(() => form.ClearSearchForTest());
                Console.WriteLine($"search{i + 1}_paint_ms={paint:0.0} search{i + 1}_clear_ms={clear:0.0} marks={form.SearchMarkCountForTest}");
            }

            // Enter 跳转：不改搜索框文字，走命中缓存，只移动选区并补涂可见范围。
            form.SearchForTest("0123");
            double navTotal = 0, navMax = 0;
            const int navs = 5;
            for (int i = 0; i < navs; i++)
            {
                double ms = Time(() => form.SearchNextForTest(true));
                navTotal += ms;
                navMax = Math.Max(navMax, ms);
            }
            Console.WriteLine($"enter_nav avg_ms={navTotal / navs:0.0} max_ms={navMax:0.0}");
            // 滚动维护：视口先跳远（不触发维护），再量一次增量补涂的成本。
            form.ScrollRecvToForTest(form.LogTextLengthForBenchmark / 2);
            double scrollMs = Time(() => form.MaintainMarksForTest());
            Console.WriteLine($"scroll_maintain_ms={scrollMs:0.0}");
            form.ClearSearchForTest();

            // 双击高亮：选中末尾一处文字（模拟用户正在看最新日志），再单击清除。
            for (int i = 0; i < 3; i++)
            {
                form.RecvBackColorAtForTest(Math.Max(0, form.LogTextLengthForBenchmark - 200), 4);
                double paint = Time(() => form.HighlightDoubleClickForTest());
                double clear = Time(() => form.ClickAwayFromHighlightForTest());
                Console.WriteLine($"doubleclick{i + 1}_paint_ms={paint:0.0} doubleclick{i + 1}_clear_ms={clear:0.0}");
            }

            // 标记全部 / 清除标记。
            for (int i = 0; i < 3; i++)
            {
                form.RecvBackColorAtForTest(10, 3);     // 首行的 "ABC"
                double mark = Time(() => form.ApplyStyleMarkForTest(true, 0));
                double clear = Time(() => form.ClearStyleMarksForTest());
                Console.WriteLine($"markall{i + 1}_ms={mark:0.0} markclear{i + 1}_ms={clear:0.0}");
            }

            // 带标记时持续追加：模拟标记后串口仍在收数据。
            form.RecvBackColorAtForTest(10, 3);
            form.ApplyStyleMarkForTest(true, 0);
            double appendTotal = 0, appendMax = 0;
            const int appends = 20;
            for (int i = 0; i < appends; i++)
            {
                double ms = Time(() => form.AppendLogForTest("0123456789ABCDEF0123456789ABCDEF\r\n"));
                appendTotal += ms;
                appendMax = Math.Max(appendMax, ms);
            }
            Console.WriteLine($"append_with_marks avg_ms={appendTotal / appends:0.0} max_ms={appendMax:0.0}");

            // 整屏重画 + 标记回放（截断/换主题走这条路），对比无标记基线。
            double replay = Time(() =>
            {
                form.RenderLogForTest(text);
                form.CompletePendingRenderLogForTest();
            });
            form.ClearStyleMarksForTest();
            double bare = Time(() =>
            {
                form.RenderLogForTest(text);
                form.CompletePendingRenderLogForTest();
            });
            Console.WriteLine($"render_replay_marks_ms={replay:0.0} render_bare_ms={bare:0.0}");
            return 0;
        }
        finally
        {
            try
            {
                if (backup is null) File.Delete(ini);
                else File.WriteAllBytes(ini, backup);
            }
            catch
            {
                // 测试收尾失败不改变退出码
            }
        }
    }

    private static double Time(Action action)
    {
        var watch = Stopwatch.StartNew();
        action();
        watch.Stop();
        return watch.Elapsed.TotalMilliseconds;
    }

    private static string BuildText(int chars)
    {
        const string line = "0123456789ABCDEF0123456789ABCDEF0123456789ABCDEF0123456789ABCDEF\r\n";
        var sb = new StringBuilder(chars + line.Length);
        while (sb.Length < chars) sb.Append(line);
        return sb.ToString();
    }
}