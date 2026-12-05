using System;
using System.IO;
using System.Text;
using System.Windows.Forms;

namespace StardewDesktopPet
{
    /// <summary>
    /// 全局错误日志。以前没有任何全局异常处理：一旦某处抛异常，桌宠就无声消失，
    /// 用户和开发者都看不到原因。现在：
    ///   - UI 线程异常（Application.ThreadException）记录后程序继续运行；
    ///   - 致命异常（非 UI 线程 / 无法恢复）记录后提示日志位置再退出；
    ///   - 鼠标键盘钩子回调里的异常单独记录，不会被抛回原生回调导致进程崩溃。
    /// 日志：%APPDATA%\StardewDesktopPet\error.log，超过 256KB 自动截断。
    /// </summary>
    internal static class ErrorLog
    {
        private const int MaxLogBytes = 256 * 1024;
        private const int RepeatWindowMs = 5000;

        private static readonly object Sync = new object();
        private static string _pathOverride;
        private static string _lastSignature;
        private static int _lastTick = int.MinValue;
        private static int _suppressed;

        /// <summary>自检时把日志重定向到临时文件，避免污染用户的真实日志。</summary>
        internal static string PathOverride
        {
            get { return _pathOverride; }
            set { _pathOverride = value; }
        }

        public static string LogPath
        {
            get
            {
                return _pathOverride ?? Path.Combine(PetConfig.GetAppDataDir(), "error.log");
            }
        }

        public static bool HasEntries
        {
            get
            {
                try
                {
                    return File.Exists(LogPath) && new FileInfo(LogPath).Length > 0;
                }
                catch
                {
                    return false;
                }
            }
        }

        // 旧版没有 AssemblyVersion（永远是 0.0.0.0），只能用 exe 生成时间区分版本；
        // 现在虽然已有 0.0.12.0，仍保留生成时间以便区分同版本号的重新构建。
        private static string Build
        {
            get
            {
                try
                {
                    string location = System.Reflection.Assembly.GetExecutingAssembly().Location;
                    if (string.IsNullOrEmpty(location)) return "?";
                    return "built " + File.GetLastWriteTime(location).ToString("yyyy-MM-dd HH:mm");
                }
                catch
                {
                    return "?";
                }
            }
        }

        public static string Describe(Exception ex)
        {
            if (ex == null) return "(no exception object)";
            StringBuilder sb = new StringBuilder();
            sb.Append(ex.GetType().FullName).Append(": ").AppendLine(ex.Message);
            if (!string.IsNullOrEmpty(ex.StackTrace))
            {
                sb.AppendLine(ex.StackTrace.TrimEnd());
            }
            Exception inner = ex.InnerException;
            while (inner != null)
            {
                sb.Append("  ---> ").Append(inner.GetType().FullName).Append(": ").AppendLine(inner.Message);
                inner = inner.InnerException;
            }
            return sb.ToString();
        }

        /// <summary>
        /// 记录一次异常，返回 true 表示真的写入了新的一行。
        /// 5 秒内的「同一处」重复异常只计数不落盘（定时器 20FPS 下若每帧都出错，
        /// 否则 1 秒就会写 20 条），下一条不同记录时补一句「重复了 N 次」。
        /// 任何失败都静默：日志绝不能反过来把程序弄崩。
        /// </summary>
        public static bool Report(string source, Exception ex)
        {
            if (ex == null) return false;
            try
            {
                lock (Sync)
                {
                    string signature = ex.GetType().FullName + "|" + ex.Message + "|" + FirstFrame(ex);
                    int now = Environment.TickCount;
                    int elapsed = now - _lastTick;
                    bool sameRecently = signature == _lastSignature && elapsed >= 0 && elapsed < RepeatWindowMs;
                    if (sameRecently)
                    {
                        _suppressed++;
                        return false;
                    }

                    StringBuilder sb = new StringBuilder();
                    if (HasEntries) sb.AppendLine();
                    sb.Append('[').Append(DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss")).Append("] [")
                      .Append(source).Append("] ").Append(Build);
                    if (_suppressed > 0)
                    {
                        sb.Append(" (+").Append(_suppressed).Append(" repeats of the previous error suppressed)");
                        _suppressed = 0;
                    }
                    sb.AppendLine();
                    sb.AppendLine(Describe(ex));
                    AppendText(sb.ToString());

                    _lastSignature = signature;
                    _lastTick = now;
                    return true;
                }
            }
            catch
            {
                return false;
            }
        }

        private static string FirstFrame(Exception ex)
        {
            if (string.IsNullOrEmpty(ex.StackTrace)) return string.Empty;
            string[] lines = ex.StackTrace.Split('\n');
            return lines.Length > 0 ? lines[0].Trim() : string.Empty;
        }

        private static void AppendText(string text)
        {
            string path = LogPath;
            string dir = Path.GetDirectoryName(path);
            if (!Directory.Exists(dir))
            {
                Directory.CreateDirectory(dir);
            }
            if (File.Exists(path) && new FileInfo(path).Length > MaxLogBytes)
            {
                // 只保留「日志过大」的事实，而不是无限增长。
                File.WriteAllText(path,
                    "[" + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") +
                    "] (log truncated: previous entries discarded after exceeding 256 KB)" +
                    Environment.NewLine, Encoding.UTF8);
            }
            File.AppendAllText(path, text, Encoding.UTF8);
        }

        /// <summary>清空「重复抑制」状态；自检与测试用。</summary>
        internal static void Reset()
        {
            lock (Sync)
            {
                _lastSignature = null;
                _lastTick = int.MinValue;
                _suppressed = 0;
            }
        }

        public static void InstallHandlers()
        {
            // CatchException：UI 线程（含定时器 Tick）上的异常交给 ThreadException，而不是直接杀进程。
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
            Application.ThreadException += delegate(object sender, System.Threading.ThreadExceptionEventArgs e)
            {
                Report("UI", e.Exception);
            };
            AppDomain.CurrentDomain.UnhandledException += delegate(object sender, UnhandledExceptionEventArgs e)
            {
                Exception ex = e.ExceptionObject as Exception;
                bool terminating = e.IsTerminating;
                Report(terminating ? "Fatal" : "Domain", ex);
                if (terminating)
                {
                    try
                    {
                        MessageBox.Show(
                            "桌宠遇到了严重错误，需要退出。\n\n错误信息已保存到：\n" + LogPath,
                            "星露谷桌面宠物", MessageBoxButtons.OK, MessageBoxIcon.Error);
                    }
                    catch
                    {
                        // 提示失败也不能再抛。
                    }
                }
            };
        }
    }
}
