namespace MicSwitcher.Core.AutoSwitch;

/// <summary>一次采样间隔自适应的决策结果。</summary>
/// <param name="NextIntervalMs">下一轮采样间隔（毫秒），保证落在 100–2000。</param>
/// <param name="NextIdleStreak">累计到本轮的连续静默轮数。</param>
public readonly record struct SamplingDecision(int NextIntervalMs, int NextIdleStreak);

/// <summary>
/// 采样间隔自适应策略（纯函数，无副作用）。
/// 静默时按轮数逐步拉长采样间隔，检测到信号立即恢复基础间隔；
/// 单轮采样耗时超过基础间隔 80% 时强制背压放大间隔，避免采样线程堆积。
/// </summary>
public static class AdaptiveSamplePolicy
{
    private const int MinIntervalMs = 100;
    private const int MaxIntervalMs = 2000;
    private const int SlowIntervalCapMs = 1000;
    private const int VerySlowIntervalCapMs = 2000;
    private const int BackpressureCapMs = 2000;

    public static SamplingDecision Next(
        int baseIntervalMs, int idleStreak, bool hadSignal, long lastSampleElapsedMs)
    {
        int baseIv = Math.Clamp(baseIntervalMs, MinIntervalMs, 1000);
        if (idleStreak < 0) idleStreak = 0;
        if (lastSampleElapsedMs < 0) lastSampleElapsedMs = 0;

        int next;
        int nextIdle;
        if (hadSignal)
        {
            next = baseIv;
            nextIdle = 0;
        }
        else
        {
            nextIdle = idleStreak + 1;
            if (nextIdle >= 10)
                next = Math.Min(VerySlowIntervalCapMs, baseIv * 4);
            else if (nextIdle >= 3)
                next = Math.Min(SlowIntervalCapMs, baseIv * 2);
            else
                next = baseIv;
        }

        // 背压覆盖空闲策略：单轮耗时过长说明采样线程已跟不上，强制拉长间隔。
        if (lastSampleElapsedMs > baseIv * 0.8)
        {
            int backpressure = Math.Min(BackpressureCapMs, baseIv * 2);
            if (backpressure > next) next = backpressure;
        }

        next = Math.Clamp(next, MinIntervalMs, MaxIntervalMs);
        return new SamplingDecision(next, nextIdle);
    }
}