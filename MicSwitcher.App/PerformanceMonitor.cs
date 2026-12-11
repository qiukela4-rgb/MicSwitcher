using System;
using System.Diagnostics;
using System.Threading;

namespace MicSwitcher.App;

/// <summary>
/// 周期性采集当前进程的 CPU / 内存 / 句柄 / 线程 / GC 指标并写入诊断日志。
/// 使用线程池定时器在后台触发，回调只做轻量读取，不阻塞 UI 线程。
/// </summary>
internal sealed class PerformanceMonitor : IDisposable
{
    private readonly Action<string> _log;
    private readonly TimeSpan _interval;
    private readonly object _gate = new();

    private System.Threading.Timer? _timer;
    private Process? _process;
    private TimeSpan _lastCpuTime;
    private DateTime _lastSampleUtc;
    private bool _disposed;

    internal PerformanceMonitor(Action<string> log, TimeSpan? interval = null)
    {
        _log = log ?? throw new ArgumentNullException(nameof(log));
        _interval = interval is { } v && v > TimeSpan.Zero ? v : TimeSpan.FromSeconds(60);
    }

    /// <summary>启动周期采集。重复调用幂等。</summary>
    public void Start()
    {
        lock (_gate)
        {
            if (_disposed || _timer != null) return;

            _process = Process.GetCurrentProcess();
            // 记录基准，首次回调即可算出整个间隔内的平均 CPU。
            _lastCpuTime = _process.TotalProcessorTime;
            _lastSampleUtc = DateTime.UtcNow;

            _timer = new System.Threading.Timer(_ => Sample(), null, _interval, _interval);
        }
    }

    private void Sample()
    {
        try
        {
            string? line = null;
            lock (_gate)
            {
                if (_disposed || _process is null) return;

                // Process 的属性有缓存，必须刷新后才能拿到实时的 CPU / 句柄数。
                _process.Refresh();
                var now = DateTime.UtcNow;
                var cpu = _process.TotalProcessorTime;
                double elapsedMs = (now - _lastSampleUtc).TotalMilliseconds;
                double cpuMs = (cpu - _lastCpuTime).TotalMilliseconds;
                _lastCpuTime = cpu;
                _lastSampleUtc = now;

                double cpuPercent = elapsedMs > 0
                    ? cpuMs / (Environment.ProcessorCount * elapsedMs) * 100.0
                    : 0.0;
                if (cpuPercent < 0) cpuPercent = 0;

                long memMb = _process.WorkingSet64 / (1024 * 1024);
                int handles = _process.HandleCount;
                int threads = _process.Threads.Count;
                int gc0 = GC.CollectionCount(0);
                int gc1 = GC.CollectionCount(1);
                int gc2 = GC.CollectionCount(2);

                line = "perf: "
                    + $"cpu={cpuPercent:0.0}% mem={memMb}MB handles={handles} threads={threads} "
                    + $"gc0={gc0} gc1={gc1} gc2={gc2}";
            }

            if (line != null) _log(line);
        }
        catch
        {
            // 采集失败静默跳过本轮，不影响主流程。
        }
    }

    /// <summary>停止采集并释放资源。幂等。</summary>
    public void Dispose()
    {
        lock (_gate)
        {
            if (_disposed) return;
            _disposed = true;
            _timer?.Dispose();
            _timer = null;
            _process?.Dispose();
            _process = null;
        }
    }
}