namespace MicSwitcher.Core.AutoSwitch;

/// <summary>
/// 自动切换的冷却与回退门槛判定（纯函数，无状态、无计时器）。
///
/// 抽成纯函数的原因：真实麦与虚拟麦来回拉锯的根因是「一静音就立刻回退」，
/// 修复后需要同时满足「距上次切换够久」和「连续静默够多轮」两个门槛。
/// 把门槛规则独立出来，才能在不枚举真实音频设备的环境里逐条断言。
/// </summary>
public static class SwitchCooldownPolicy
{
    /// <summary>
    /// 距上次成功切换已过去 <paramref name="elapsedSinceLastSwitchMs"/> 毫秒时，是否已允许下一次切换。
    /// </summary>
    /// <param name="elapsedSinceLastSwitchMs">距上次切换的毫秒数；从未切换传负数。</param>
    /// <param name="cooldownMs">冷却时长（毫秒）；非正数表示不限制。</param>
    public static bool CanSwitch(long elapsedSinceLastSwitchMs, int cooldownMs)
    {
        if (elapsedSinceLastSwitchMs < 0) return true;   // 从未切换过，首切不限
        if (cooldownMs <= 0) return true;                 // 冷却关闭
        return elapsedSinceLastSwitchMs >= cooldownMs;
    }

    /// <summary>
    /// 连续静默 <paramref name="quietStreak"/> 轮后，是否允许从虚拟声卡回退到真实设备。
    /// </summary>
    /// <param name="quietStreak">连续静默轮数；负数按 0 处理。</param>
    /// <param name="requiredQuietSamples">需要的连续静默轮数；小于等于 1 表示首轮即可回退。</param>
    public static bool ShouldFallbackToPhysical(int quietStreak, int requiredQuietSamples)
    {
        if (requiredQuietSamples <= 1) return true;
        if (quietStreak < 0) quietStreak = 0;
        return quietStreak >= requiredQuietSamples;
    }

    /// <summary>
    /// 虚拟→真实切换前，判断真实候选设备的窗口平均电平是否达到接管门槛。
    /// 真实设备没输入时（例如用户只开虚拟麦、真实 USB 麦恒为 0），不应回切真实设备。
    /// </summary>
    /// <param name="candidateAverage">真实候选设备的窗口平均电平；负数按 0 处理。</param>
    /// <param name="resumeThreshold">接管门槛；非正数表示不限制。</param>
    public static bool CanResumePhysical(float candidateAverage, float resumeThreshold)
    {
        if (resumeThreshold <= 0f) return true;        // 门槛关闭
        if (candidateAverage < 0f) candidateAverage = 0f;
        return candidateAverage >= resumeThreshold;
    }
}