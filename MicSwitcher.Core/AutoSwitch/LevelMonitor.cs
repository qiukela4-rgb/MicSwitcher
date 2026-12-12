using System.Collections.Concurrent;
using System.Diagnostics;
using MicSwitcher.Core.Audio;

namespace MicSwitcher.Core.AutoSwitch;

/// <summary>自动切换结果通知的事件参数。</summary>
public sealed class AutoSwitchEventArgs : EventArgs
{
    public required AudioDeviceInfo From { get; init; }
    public required AudioDeviceInfo To { get; init; }
    public float WinningLevel { get; init; }
}

/// <summary>
/// 电平探测自动切换引擎。
/// 周期性采样所有麦克风峰值，维护滑动窗口平均电平，
/// 把"窗口内持续有声且最强"的麦克风自动设为默认。
/// 采样热路径只做轻量 id 枚举 + 实测峰值，并按静默/信号自适应调整采样间隔。
/// </summary>
public sealed class LevelMonitor : IDisposable
{
    private readonly AudioDeviceService _audio;
    private readonly DevicePeakReader _peakReader = new();   // 自己开捕获流实测电平（虚拟声卡也能读到）
    private readonly System.Timers.Timer _timer;
    private readonly ConcurrentDictionary<string, Queue<float>> _windows = new();
    private readonly object _switchLock = new();

    // ---- 采样热路径复用缓冲（受 _sampling 门闩保护，单线程使用，避免每轮临时分配） ----
    private readonly List<string> _activeIds = new();
    private readonly Dictionary<string, float> _peaks = new();
    private readonly Dictionary<string, float> _averages = new();
    private readonly List<DeviceLevel> _levels = new();
    // 设备 id→名称缓存（设备变化时低频刷新，供虚拟声卡判定）
    private readonly Dictionary<string, string> _nameCache = new();

    // ---- 可调参数（运行时可改，见 Configure） ----
    private int _baseIntervalMs;           // 用户设定的基础采样间隔（自适应以此为基准）
    private int _idleStreak;               // 连续静默轮数（自适应输入）
    private int _windowSamples;            // 滑动窗口样本数
    private float _silenceThreshold;       // 低于此峰值视为静音
    private int _debounceSamples;          // 新设备需连续达标样本数才切换（防抖）
    private HashSet<string> _excluded = new();   // 被排除的设备，不参与自动切换
    private List<string> _priority = new();      // 设备优先级顺序（默认设备失效时的兜底）
    private bool _preferPhysical = true;         // 都没声音时优先占住真实设备
    private int _sampleSeq;                      // 采样计数（用于周期性输出电平跟踪）
    private int _switchCooldownMs = 5000;        // 两次自动切换之间的最小间隔
    private int _physicalFallbackQuietSamples = 5; // 虚拟→真实回退所需的连续静默轮数
    private float _physicalResumeThreshold = 0.015f; // 虚拟→真实切换所需的最小真实设备窗口平均电平
    private int _quietStreak;                    // 连续静默轮数（用于回退门槛）
    private long _lastSwitchStopwatchTs = -1;    // 上次成功切换的 Stopwatch 时间戳（-1=从未切换）

    private string? _currentWinnerId;
    private string? _pendingId;            // 防抖计数目标
    private int _pendingCount;
    private bool _enabled;
    private bool _disposed;

    /// <summary>0 = 空闲，1 = 采样中。用门闩防止定时器回调重入。</summary>
    private int _sampling;

    /// <summary>成功自动切换默认麦克风时触发（UI 线程外，需自行调度）。</summary>
    public event EventHandler<AutoSwitchEventArgs>? Switched;

    /// <summary>采样发生异常时触发（如设备全部消失）。</summary>
    public event EventHandler<Exception>? Error;

    /// <summary>周期性电平与采样间隔跟踪输出，用于排查“为什么不切换”。</summary>
    public Action<string>? Trace { get; set; }

    public LevelMonitor(
        AudioDeviceService audio,
        int intervalMs = 300,
        int windowSamples = 6,        // 6 × 300ms ≈ 1.8s 窗口
        float silenceThreshold = 0.01f, // 峰值 < 1% 视为静音
        int debounceSamples = 3)      // 连续 3 次采样都达标才切
    {
        _audio = audio;
        _baseIntervalMs = Math.Max(50, intervalMs);
        _windowSamples = Math.Max(1, windowSamples);
        _silenceThreshold = silenceThreshold;
        _debounceSamples = Math.Max(1, debounceSamples);

        _timer = new System.Timers.Timer(_baseIntervalMs) { AutoReset = true };
        _timer.Elapsed += (_, _) => SafeSample();
    }

    /// <summary>是否正在运行自动模式。</summary>
    public bool IsRunning => _enabled;

    /// <summary>切默认设备时是否同步「通信设备」角色。</summary>
    public bool SyncCommunicationRole { get; set; } = true;

    /// <summary>运行时调整灵敏度参数与排除列表（立即生效，不需要重启）。</summary>
    public void Configure(int? intervalMs = null, float? silenceThreshold = null,
        int? debounceSamples = null, IEnumerable<string>? excludedDevices = null,
        IEnumerable<string>? priorityOrder = null, bool? preferPhysicalDevices = null,
        int? switchCooldownMs = null, int? physicalFallbackQuietSamples = null,
        float? physicalResumeThreshold = null)
    {
        if (priorityOrder is not null) _priority = priorityOrder.ToList();
        if (preferPhysicalDevices is { } pf) _preferPhysical = pf;
        if (silenceThreshold is { } t) _silenceThreshold = Math.Clamp(t, 0.0005f, 0.5f);
        if (debounceSamples is { } d)
        {
            _debounceSamples = Math.Max(1, d);
            _pendingId = null;
            _pendingCount = 0;
        }
        if (excludedDevices is not null) _excluded = excludedDevices.ToHashSet();
        if (switchCooldownMs is { } sc) _switchCooldownMs = Math.Clamp(sc, 0, 60000);
        if (physicalFallbackQuietSamples is { } qs) _physicalFallbackQuietSamples = Math.Clamp(qs, 1, 100);
        if (physicalResumeThreshold is { } prt) _physicalResumeThreshold = Math.Clamp(prt, 0.001f, 0.5f);
        if (intervalMs is { } iv && iv > 0)
        {
            _baseIntervalMs = Math.Max(50, iv);
            _idleStreak = 0;
            _timer.Interval = _baseIntervalMs;
        }
    }

    /// <summary>启动自动模式。</summary>
    public void Start()
    {
        if (_disposed) throw new ObjectDisposedException(nameof(LevelMonitor));
        _enabled = true;
        _windows.Clear();
        _nameCache.Clear();
        _idleStreak = 0;
        _timer.Interval = _baseIntervalMs;
        _currentWinnerId = _audio.GetDefaultDeviceId(AudioFlow.Capture);
        _pendingId = null;
        _pendingCount = 0;
        _quietStreak = 0;
        _lastSwitchStopwatchTs = -1;
        _timer.Start();
    }

    /// <summary>停止自动模式（保留当前默认设备不动）。</summary>
    public void Stop()
    {
        _enabled = false;
        _timer.Stop();
        _windows.Clear();
        _nameCache.Clear();
        _idleStreak = 0;
        _pendingId = null;
        _pendingCount = 0;
        _quietStreak = 0;
        _lastSwitchStopwatchTs = -1;
        _peakReader.Sync(Array.Empty<string>());   // 关掉所有实测通道
    }

    private void SafeSample()
    {
        if (!_enabled) return;

        // 设备多或 COM 卡顿时，一次采样可能超过定时器间隔。
        // 不设门闩就会并发进来：窗口被重复累加、同一轮判两次、可能重复调用设默认设备。
        if (Interlocked.CompareExchange(ref _sampling, 1, 0) != 0) return;

        long startTs = Stopwatch.GetTimestamp();
        bool hadSignal = false;
        try
        {
            hadSignal = Sample();
        }
        catch (Exception ex)
        {
            Error?.Invoke(this, ex);
        }
        finally
        {
            long elapsedMs = (long)((Stopwatch.GetTimestamp() - startTs) * 1000.0 / Stopwatch.Frequency);
            ApplyAdaptive(hadSignal, elapsedMs);
            Interlocked.Exchange(ref _sampling, 0);
        }
    }

    /// <summary>按本轮是否有信号与采样耗时，计算下一轮采样间隔并写回定时器。</summary>
    private void ApplyAdaptive(bool hadSignal, long elapsedMs)
    {
        var decision = AdaptiveSamplePolicy.Next(_baseIntervalMs, _idleStreak, hadSignal, elapsedMs);
        _idleStreak = decision.NextIdleStreak;

        int previous = (int)_timer.Interval;
        if (decision.NextIntervalMs != previous)
        {
            _timer.Interval = decision.NextIntervalMs;
            string reason = hadSignal
                ? "检测到信号，恢复基础间隔"
                : $"静默 {decision.NextIdleStreak} 轮降频";
            bool backpressure = elapsedMs > _baseIntervalMs * 0.8;
            Trace?.Invoke($"采样间隔调整: {previous}ms → {decision.NextIntervalMs}ms（{reason}"
                + (backpressure ? "，单轮耗时过长触发背压" : "") + "）");
        }
    }

    /// <summary>执行一轮采样，返回本轮是否检测到有效电平（供自适应策略判断）。</summary>
    private bool Sample()
    {
        // 一次轻量枚举同时拿到活动设备 id 与默认 id，不读取名称/静音/系统峰值。
        var (allIds, defaultId) = _audio.EnumerateDeviceIdsAndDefault(AudioFlow.Capture);
        EnsureNameCache(allIds);

        _activeIds.Clear();
        foreach (var id in allIds)
        {
            if (!_excluded.Contains(id)) _activeIds.Add(id);
        }
        if (_activeIds.Count == 0) return false;

        // 用实测峰值替换系统峰值表（系统表对虚拟声卡恒为 0）。Sync 在集合不变时是廉价空操作。
        _peakReader.Sync(_activeIds);
        _peaks.Clear();
        bool hadSignal = false;
        foreach (var id in _activeIds)
        {
            float peak = _peakReader.GetPeak(id);
            if (peak < 0f) peak = 0f;
            _peaks[id] = peak;
            if (peak >= _silenceThreshold) hadSignal = true;
        }

        // ---- 先处理「当前默认设备已经不存在」的情况 ----
        // 否则会死锁：默认设备被禁用后，剩下的麦克风不是默认设备，
        // 电平可能一直读 0，于是永远等不到“够响”而不会切换，结果整机没输入。
        bool defaultGone = string.IsNullOrEmpty(defaultId) || !_activeIds.Contains(defaultId);
        if (defaultGone)
        {
            RecoverFromMissingDefault();
            return hadSignal;
        }

        // 更新每个设备的滑动窗口，并求窗口平均电平
        _averages.Clear();
        foreach (var id in _activeIds)
        {
            var q = _windows.GetOrAdd(id, _ => new Queue<float>());
            lock (q)
            {
                q.Enqueue(_peaks[id]);
                while (q.Count > _windowSamples) q.Dequeue();
                _averages[id] = q.Average();
            }
        }

        // 设备拔掉后它的滑动窗口再也不会被读到，长期运行（不切模式）会一直堆着，顺手清掉。
        if (_windows.Count > _activeIds.Count)
        {
            foreach (var id in _windows.Keys)
            {
                if (!_activeIds.Contains(id)) _windows.TryRemove(id, out _);
            }
        }

        // 判定交给纯函数：规则与「枚举设备/设默认设备」的副作用分离，判定表可单测。
        // 顺序沿用 _activeIds（即优先级排序后的顺序），平局时靠前者胜，结果确定。
        _levels.Clear();
        foreach (var id in _activeIds) _levels.Add(new DeviceLevel(id, _averages[id]));

        lock (_switchLock)
        {
            var decision = SwitchPolicy.Evaluate(
                _levels, _currentWinnerId, _pendingId, _pendingCount,
                _silenceThreshold, _debounceSamples);

            // 防抖状态按判定结果推进（Silent / SameAsCurrent 会清零，NewCandidate 重新计数）
            _pendingId = decision.PendingId;
            _pendingCount = decision.PendingCount;

            if (++_sampleSeq % 20 == 0)
            {
                Trace?.Invoke("电平跟踪: " + string.Join(", ",
                    _activeIds.Select(id => $"{ShortId(id)}={_averages.GetValueOrDefault(id):0.0000}"))
                    + $" | 阈值={_silenceThreshold:0.0000} 最响={ShortId(decision.BestId)}"
                    + $" 当前={ShortId(_currentWinnerId)} 判定={decision.Reason}");
            }

            if (decision.Reason == DecisionReason.Silent)
            {
                // 累计连续静默轮数：只有连续静默达到门槛才允许虚拟→真实回退
                _quietStreak++;
                // 没人说话：如果现在占的是虚拟声卡，就换到真实设备上待命
                TryPreferPhysical();
                return hadSignal;
            }

            _quietStreak = 0;   // 本轮检测到有效电平，清零连续静默计数

            if (decision.Action != SwitchAction.Switch || decision.BestId is null)
                return hadSignal;   // 无需切换，防抖状态已写回

            // 防抖通过，执行切换；但冷却未到就先不切，避免真实/虚拟麦频繁拉锯
            var bestId = decision.BestId;
            if (!CooldownAllowsSwitch())
            {
                Trace?.Invoke($"切换冷却中，暂不切换（已过 {ElapsedSinceLastSwitchMs()}ms，冷却={_switchCooldownMs}ms）");
                return hadSignal;
            }

            // 虚拟→真实：目标真实设备必须有有效输入，否则保持虚拟（避免只开虚拟麦时被误切）
            if (_currentWinnerId is not null && IsVirtualDevice(_currentWinnerId) && !IsVirtualDevice(bestId))
            {
                float targetAvg = _averages.GetValueOrDefault(bestId);
                if (!SwitchCooldownPolicy.CanResumePhysical(targetAvg, _physicalResumeThreshold))
                {
                    Trace?.Invoke($"真实设备输入不足: {ShortId(bestId)} 窗口平均={targetAvg:0.0000} < 门槛={_physicalResumeThreshold:0.0000}，保持虚拟");
                    return hadSignal;
                }
            }

            try
            {
                AudioDeviceInfo? from = null;
                if (_currentWinnerId is not null && _activeIds.Contains(_currentWinnerId))
                    from = ResolveInfo(_currentWinnerId, _averages.GetValueOrDefault(_currentWinnerId));

                string fromName = from?.FriendlyName
                    ?? (_currentWinnerId is null ? "未知" : ShortId(_currentWinnerId));

                _audio.SetDefaultDevice(bestId, SyncCommunicationRole);
                RecordSwitch();

                var to = ResolveInfo(bestId, _averages.GetValueOrDefault(bestId));
                Trace?.Invoke($"自动切换: {fromName} → {to.FriendlyName}（原因=DebouncePassed，冷却={_switchCooldownMs}ms）");

                _currentWinnerId = bestId;

                if (from is not null)
                {
                    Switched?.Invoke(this, new AutoSwitchEventArgs
                    {
                        From = from,
                        To = to,
                        WinningLevel = _averages.GetValueOrDefault(bestId),
                    });
                }
            }
            catch (Exception ex)
            {
                Error?.Invoke(this, ex);
            }
        }
        return hadSignal;
    }

    /// <summary>日志里只显示设备 id 的前 24 个字符。</summary>
    private static string ShortId(string? id)
        => id is null ? "null" : id[..Math.Min(24, id.Length)];

    /// <summary>
    /// 仅当出现新设备 id 时低频枚举一次名称，填充 id→名称缓存。
    /// 采样热路径据此判定虚拟声卡，避免每轮都读取设备名。
    /// </summary>
    private void EnsureNameCache(IReadOnlyList<string> ids)
    {
        bool needRefresh = _nameCache.Count != ids.Count;
        if (!needRefresh)
        {
            foreach (var id in ids)
            {
                if (!_nameCache.ContainsKey(id)) { needRefresh = true; break; }
            }
        }
        if (!needRefresh) return;

        _nameCache.Clear();
        foreach (var d in _audio.EnumerateDevices(AudioFlow.Capture))
            _nameCache[d.Id] = d.FriendlyName;
    }

    /// <summary>用缓存的设备名判定是否虚拟声卡（热路径不读名称）。</summary>
    private bool IsVirtualDevice(string id)
        => VirtualDeviceDetector.IsVirtual(_nameCache.GetValueOrDefault(id), id);

    /// <summary>
    /// 低频切换路径才解析完整设备信息（取友好名供 UI 通知）。
    /// 采样热路径不读名称；若目标设备已消失则回退为仅含 id 的快照。
    /// </summary>
    private AudioDeviceInfo ResolveInfo(string id, float peak)
    {
        foreach (var d in _audio.EnumerateDevices(AudioFlow.Capture))
        {
            if (d.Id == id) return d with { PeakValue = peak };
        }
        return new AudioDeviceInfo(id, id, AudioFlow.Capture, false, false, peak, DeviceState.Active);
    }

    /// <summary>
    /// 都没声音时，如果当前默认是「虚拟声卡」而又有真实设备可用，
    /// 就把默认切到真实设备上待命（虚拟声卡常静音，不该一直占着）。
    /// </summary>
    private void TryPreferPhysical()
    {
        if (!_preferPhysical) return;
        if (_currentWinnerId is null || !_activeIds.Contains(_currentWinnerId)) return;
        if (!IsVirtualDevice(_currentWinnerId)) return;   // 已经是真实设备，不动
        // 连续静默未达门槛先不动：虚拟声卡短暂出声后立刻回退会造成来回拉锯
        if (!SwitchCooldownPolicy.ShouldFallbackToPhysical(_quietStreak, _physicalFallbackQuietSamples)) return;

        var physicalId = BestPhysical();
        if (physicalId is null || physicalId == _currentWinnerId) return;

        lock (_switchLock)
        {
            if (!_preferPhysical || _currentWinnerId is null || !_activeIds.Contains(_currentWinnerId)) return;
            if (!IsVirtualDevice(_currentWinnerId)) return;
            if (!SwitchCooldownPolicy.ShouldFallbackToPhysical(_quietStreak, _physicalFallbackQuietSamples)) return;
            if (!CooldownAllowsSwitch()) return;

            // 真实设备必须有有效输入才回切，否则只开虚拟麦时会被反复误切回真实麦
            float physicalAvg = _averages.GetValueOrDefault(physicalId);
            if (!SwitchCooldownPolicy.CanResumePhysical(physicalAvg, _physicalResumeThreshold))
            {
                Trace?.Invoke($"真实设备输入不足: {ShortId(physicalId)} 窗口平均={physicalAvg:0.0000} < 门槛={_physicalResumeThreshold:0.0000}，保持虚拟");
                return;
            }

            try
            {
                var from = ResolveInfo(_currentWinnerId, _peaks.GetValueOrDefault(_currentWinnerId));
                _audio.SetDefaultDevice(physicalId, SyncCommunicationRole);
                RecordSwitch();
                var to = ResolveInfo(physicalId, _peaks.GetValueOrDefault(physicalId));
                _currentWinnerId = physicalId;

                Trace?.Invoke($"自动切换: {from.FriendlyName} → {to.FriendlyName}（原因=PreferPhysical，冷却={_switchCooldownMs}ms）");

                Switched?.Invoke(this, new AutoSwitchEventArgs
                {
                    From = from,
                    To = to,
                    WinningLevel = 0f,
                });
            }
            catch (Exception ex)
            {
                Error?.Invoke(this, ex);
            }
        }
    }

    /// <summary>按优先级挑一个真实（非虚拟）设备；没有就返回 null。</summary>
    private string? BestPhysical()
        => RecoveryPolicy.SelectPhysicalBest(BuildCandidates(), _priority);

    /// <summary>把当前活动设备快照转成恢复判定用的候选（虚拟/真实在这里一次性判好）。</summary>
    private List<RecoveryCandidate> BuildCandidates()
    {
        var candidates = new List<RecoveryCandidate>(_activeIds.Count);
        foreach (var id in _activeIds)
        {
            bool isVirtual = IsVirtualDevice(id);
            candidates.Add(new RecoveryCandidate(id, _peaks.GetValueOrDefault(id), isVirtual));
        }
        return candidates;
    }

    /// <summary>默认设备消失时，立刻切到优先级最高的可用设备。</summary>
    private void RecoverFromMissingDefault()
    {
        var targetId = RecoveryPolicy.SelectRecoveryTarget(BuildCandidates(), _priority, _preferPhysical);
        if (targetId is null) return;

        lock (_switchLock)
        {
            try
            {
                // 注意：即使 _currentWinnerId 已经是它，也要真正去设一次默认设备，
                // 否则「默认设备被外部改成已失效的那台」这种情况永远修不回来。
                _audio.SetDefaultDevice(targetId, SyncCommunicationRole);
                RecordSwitch();

                bool changed = targetId != _currentWinnerId;
                var target = ResolveInfo(targetId, _peaks.GetValueOrDefault(targetId));
                string fromName = _currentWinnerId is null
                    ? "未知"
                    : ResolveInfo(_currentWinnerId, _peaks.GetValueOrDefault(_currentWinnerId)).FriendlyName;
                _currentWinnerId = targetId;
                _pendingId = null;
                _pendingCount = 0;
                _quietStreak = 0;

                Trace?.Invoke($"自动切换: {fromName} → {target.FriendlyName}（原因=DefaultMissing，冷却={_switchCooldownMs}ms）");

                if (changed)
                {
                    Switched?.Invoke(this, new AutoSwitchEventArgs
                    {
                        From = target,   // 原默认设备已不可用，用目标设备占位，UI 据此显示“已恢复”
                        To = target,
                        WinningLevel = 0f,
                    });
                }
            }
            catch (Exception ex)
            {
                Error?.Invoke(this, ex);
            }
        }
    }

    /// <summary>返回距上次成功切换已过去的毫秒数；从未切换返回 -1。</summary>
    private long ElapsedSinceLastSwitchMs()
    {
        if (_lastSwitchStopwatchTs < 0) return -1;
        return (long)((Stopwatch.GetTimestamp() - _lastSwitchStopwatchTs) * 1000.0 / Stopwatch.Frequency);
    }

    /// <summary>当前是否已过切换冷却。</summary>
    private bool CooldownAllowsSwitch()
        => SwitchCooldownPolicy.CanSwitch(ElapsedSinceLastSwitchMs(), _switchCooldownMs);

    /// <summary>记录一次成功切换的时间戳（用于冷却计算）。</summary>
    private void RecordSwitch() => _lastSwitchStopwatchTs = Stopwatch.GetTimestamp();

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;

        // 先停采样再释放采集器：否则定时器回调可能正握着 _peakReader 在工作，
        // 释放采集流时与采样线程并发，退出会变慢甚至卡住。
        _timer.Stop();
        _timer.Dispose();
        _windows.Clear();

        _peakReader.Dispose();
    }
}
