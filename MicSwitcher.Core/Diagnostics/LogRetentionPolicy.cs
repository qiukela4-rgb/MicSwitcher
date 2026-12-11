namespace MicSwitcher.Core.Diagnostics;

/// <summary>诊断日志轮转策略：纯函数，只做尺寸判断与轮转文件名计算，不触碰文件。</summary>
public static class LogRetentionPolicy
{
    public const long DefaultMaxBytes = 2_000_000;

    /// <summary>日志是否达到轮转阈值。负数长度按 0，非法上限回落默认值。</summary>
    public static bool ShouldRotate(long currentLengthBytes, long maxBytes = 2_000_000)
    {
        if (currentLengthBytes < 0) currentLengthBytes = 0;
        if (maxBytes <= 0) maxBytes = DefaultMaxBytes;
        return currentLengthBytes >= maxBytes;
    }

    /// <summary>轮转后的历史文件名：在原路径后追加 .1（只保留一份历史）。</summary>
    public static string RotatedPath(string logPath) => logPath + ".1";
}