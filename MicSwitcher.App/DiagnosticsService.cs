using System;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Windows;
using MicSwitcher.Core.Diagnostics;
using MessageBox = System.Windows.MessageBox;

namespace MicSwitcher.App;

internal static class DiagnosticsService
{
    // 常驻写入器：同一时刻只有一个日志写入者，所有 Log 调用串行化。
    private static readonly object _writeLock = new();
    private static StreamWriter? _writer;
    private static long _currentLength;
    private static string? _logPath;
    private static bool _exitHooked;

    /// <summary>启动时检测进程完整性级别；Low/Untrusted 时提示托盘可能不显示。</summary>
    internal static void CheckIntegrityLevel()
    {
        // ---- 完整性级别检测：进程若是 Low 完整性，托盘图标会被 Windows UIPI 拦掉 ----
        // 典型场景：程序放在被强制打了 Low 标签的目录（如某些沙箱工作区）里运行。
        try
        {
            bool skip = Environment.GetEnvironmentVariable("MICSWITCHER_NO_INTEGRITY_WARN") == "1";
            string level = GetIntegrityLevel(Process.GetCurrentProcess().Handle);
            if (!skip && (level.StartsWith("Low") || level.StartsWith("Untrusted")))
            {
                MessageBox.Show(
                    $"检测到 MicSwitcher 运行在「低完整性级别」（{level}）。\n\n" +
                    "此时 Windows 会阻止本程序向任务栏注册图标，托盘图标不会显示，\n" +
                    "开机自启写注册表也会失败。\n\n" +
                    "解决办法：把程序复制到一个普通目录（如桌面）后再运行。",
                    "MicSwitcher - 完整性级别提示", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }
        catch { /* 检测失败不影响运行 */ }
    }

    /// <summary>记录会话/窗口站/桌面/任务栏窗口等关键信息，用于定位 TryCreate 失败。</summary>
    internal static void LogEnvironment()
    {
        try
        {
            int sessionId = Process.GetCurrentProcess().SessionId;
            Log($"SessionId={sessionId}");

            // 量化「进程创建 → 走到环境探测」的耗时：这段是 CLR 加载 + WPF 程序集
            // 初始化 + JIT，此前日志没有覆盖，是启动卡顿排查的盲区。
            var clrStartup = DateTime.Now - Process.GetCurrentProcess().StartTime;
            Log($"进程创建到环境探测={clrStartup.TotalMilliseconds:0} ms");

            Log("本进程完整性级别=" + GetIntegrityLevel(Process.GetCurrentProcess().Handle));

            IntPtr trayWnd = NativeMethods.FindWindow("Shell_TrayWnd", null);
            Log("Shell_TrayWnd=" + (trayWnd != IntPtr.Zero ? "找到" : "未找到"));
            if (trayWnd != IntPtr.Zero)
            {
                NativeMethods.GetWindowThreadProcessId(trayWnd, out uint trayPid);
                try
                {
                    using var tp = Process.GetProcessById((int)trayPid);
                    Log($"任务栏进程={tp.ProcessName}({trayPid}) 完整性=" + GetIntegrityLevel(tp.Handle));
                }
                catch { }
            }
        }
        catch (Exception ex) { Log("环境探测异常: " + ex.Message); }
    }

    /// <summary>读取进程令牌的完整性级别（Low/Medium/High）。</summary>
    internal static string GetIntegrityLevel(IntPtr processHandle)
    {
        try
        {
            if (!NativeMethods.OpenProcessToken(processHandle, 0x0008, out IntPtr tok)) return "未知";
            try
            {
                NativeMethods.GetTokenInformation(tok, 25, IntPtr.Zero, 0, out uint len);
                IntPtr buf = System.Runtime.InteropServices.Marshal.AllocHGlobal((int)len);
                try
                {
                    if (NativeMethods.GetTokenInformation(tok, 25, buf, len, out _))
                    {
                        var label = System.Runtime.InteropServices.Marshal.PtrToStructure<NativeMethods.TokenMandatoryLabel>(buf);
                        IntPtr sub = NativeMethods.GetSidSubAuthority(label.Label.Sid, 0);
                        uint rid = (uint)System.Runtime.InteropServices.Marshal.ReadInt32(sub);
                        return rid switch
                        {
                            0x0000 => "Untrusted",
                            0x1000 => "Low（低，无法向任务栏注册图标）",
                            0x2000 => "Medium（中，正常）",
                            0x2100 => "MediumPlus",
                            0x3000 => "High（高/管理员）",
                            0x4000 => "System",
                            _ => "0x" + rid.ToString("X")
                        };
                    }
                }
                finally { System.Runtime.InteropServices.Marshal.FreeHGlobal(buf); }
            }
            finally { NativeMethods.CloseHandle(tok); }
        }
        catch { }
        return "未知";
    }

    /// <summary>托盘诊断日志：常驻写入器写入 exe 同目录 tray-diag.log（每次启动覆盖），超过 2MB 轮转为 .1。</summary>
    internal static void Log(string msg)
    {
        try
        {
            var line = $"[{DateTime.Now:HH:mm:ss.fff}] {msg}{Environment.NewLine}";
            lock (_writeLock)
            {
                EnsureWriterLocked();
                if (_writer is null) return;

                // 写入前判断：达到上限先轮转，保证只保留一份历史（.1）。
                if (LogRetentionPolicy.ShouldRotate(_currentLength))
                    RotateLocked();

                if (_writer is null) return;
                _writer.Write(line);
                _currentLength += Encoding.UTF8.GetByteCount(line);
            }
        }
        catch { /* 日志失败不影响运行 */ }
    }

    /// <summary>退出前把缓冲区刷入磁盘。幂等，可在任意时刻调用。</summary>
    internal static void Flush()
    {
        lock (_writeLock)
        {
            try { _writer?.Flush(); } catch { /* 刷盘失败忽略 */ }
        }
    }

    private static void EnsureWriterLocked()
    {
        if (_writer != null) return;

        _logPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "tray-diag.log");
        var stream = new FileStream(_logPath, FileMode.Create, FileAccess.Write, FileShare.Read);
        _writer = new StreamWriter(stream, new UTF8Encoding(false)) { AutoFlush = true };
        _currentLength = 0;

        if (!_exitHooked)
        {
            _exitHooked = true;
            AppDomain.CurrentDomain.ProcessExit += (_, _) => Flush();
        }
    }

    private static void RotateLocked()
    {
        try { _writer?.Flush(); } catch { }
        try { _writer?.Dispose(); } catch { }
        _writer = null;

        try
        {
            if (_logPath != null && File.Exists(_logPath))
                File.Move(_logPath, LogRetentionPolicy.RotatedPath(_logPath), overwrite: true);
        }
        catch { /* 轮转失败不阻断写入 */ }

        _currentLength = 0;
        try
        {
            if (_logPath != null)
            {
                var stream = new FileStream(_logPath, FileMode.Create, FileAccess.Write, FileShare.Read);
                _writer = new StreamWriter(stream, new UTF8Encoding(false)) { AutoFlush = true };
            }
        }
        catch { _writer = null; }
    }
}