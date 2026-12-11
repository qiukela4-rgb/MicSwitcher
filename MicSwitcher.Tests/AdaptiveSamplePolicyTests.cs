using MicSwitcher.Core.AutoSwitch;
using Xunit;

namespace MicSwitcher.Tests;

/// <summary>
/// 自动·按声音模式的采样间隔自适应策略。
/// 静默时逐步降频以省 CPU，有信号时立刻回到基础间隔，
/// 单轮采样过慢时用背压把下一轮拉开，避免采样线程堆积。
/// </summary>
public class AdaptiveSamplePolicyTests
{
    [Fact]
    public void 有信号时恢复到基础间隔并清零空闲计数()
    {
        var d = AdaptiveSamplePolicy.Next(
            baseIntervalMs: 300, idleStreak: 5, hadSignal: true, lastSampleElapsedMs: 10);

        Assert.Equal(300, d.NextIntervalMs);
        Assert.Equal(0, d.NextIdleStreak);
    }

    [Fact]
    public void 静默未满三轮时保持基础间隔()
    {
        var first = AdaptiveSamplePolicy.Next(
            baseIntervalMs: 300, idleStreak: 0, hadSignal: false, lastSampleElapsedMs: 0);
        var second = AdaptiveSamplePolicy.Next(
            baseIntervalMs: 300, idleStreak: 1, hadSignal: false, lastSampleElapsedMs: 0);

        Assert.Equal(300, first.NextIntervalMs);
        Assert.Equal(1, first.NextIdleStreak);
        Assert.Equal(300, second.NextIntervalMs);
        Assert.Equal(2, second.NextIdleStreak);
    }

    [Fact]
    public void 静默第三轮翻倍()
    {
        var d = AdaptiveSamplePolicy.Next(
            baseIntervalMs: 300, idleStreak: 2, hadSignal: false, lastSampleElapsedMs: 0);

        Assert.Equal(3, d.NextIdleStreak);
        Assert.Equal(600, d.NextIntervalMs);
    }

    [Fact]
    public void 静默第十轮四倍()
    {
        var d = AdaptiveSamplePolicy.Next(
            baseIntervalMs: 300, idleStreak: 9, hadSignal: false, lastSampleElapsedMs: 0);

        Assert.Equal(10, d.NextIdleStreak);
        Assert.Equal(1200, d.NextIntervalMs);
    }

    [Fact]
    public void 翻倍结果不超过一千毫秒()
    {
        var d = AdaptiveSamplePolicy.Next(
            baseIntervalMs: 600, idleStreak: 2, hadSignal: false, lastSampleElapsedMs: 0);

        Assert.Equal(1000, d.NextIntervalMs);
    }

    [Fact]
    public void 四倍结果不超过两千毫秒()
    {
        var d = AdaptiveSamplePolicy.Next(
            baseIntervalMs: 600, idleStreak: 9, hadSignal: false, lastSampleElapsedMs: 0);

        Assert.Equal(2000, d.NextIntervalMs);
    }

    [Fact]
    public void 单轮耗时超过基础间隔八成时背压覆盖空闲策略()
    {
        // 300 * 0.8 = 240，300 > 240 触发背压，把下一轮拉到 min(2000, 600) = 600。
        var d = AdaptiveSamplePolicy.Next(
            baseIntervalMs: 300, idleStreak: 0, hadSignal: false, lastSampleElapsedMs: 300);

        Assert.Equal(600, d.NextIntervalMs);
    }

    [Fact]
    public void 背压同样覆盖有信号时的恢复结果()
    {
        var d = AdaptiveSamplePolicy.Next(
            baseIntervalMs: 300, idleStreak: 0, hadSignal: true, lastSampleElapsedMs: 300);

        Assert.Equal(600, d.NextIntervalMs);
        Assert.Equal(0, d.NextIdleStreak);
    }

    [Fact]
    public void 背压不把间隔压到空闲结果以下()
    {
        // 第十轮已是 1200，背压的上限 600 比它小，保留 1200。
        var d = AdaptiveSamplePolicy.Next(
            baseIntervalMs: 300, idleStreak: 9, hadSignal: false, lastSampleElapsedMs: 300);

        Assert.Equal(1200, d.NextIntervalMs);
    }

    [Fact]
    public void 基础间隔下界夹到一百()
    {
        var d = AdaptiveSamplePolicy.Next(
            baseIntervalMs: 50, idleStreak: 0, hadSignal: true, lastSampleElapsedMs: 0);

        Assert.Equal(100, d.NextIntervalMs);
    }

    [Fact]
    public void 基础间隔上界夹到一千()
    {
        var d = AdaptiveSamplePolicy.Next(
            baseIntervalMs: 5000, idleStreak: 0, hadSignal: true, lastSampleElapsedMs: 0);

        Assert.Equal(1000, d.NextIntervalMs);
    }

    [Fact]
    public void 空闲计数为负时按零处理()
    {
        var d = AdaptiveSamplePolicy.Next(
            baseIntervalMs: 300, idleStreak: -5, hadSignal: false, lastSampleElapsedMs: 0);

        Assert.Equal(1, d.NextIdleStreak);
        Assert.Equal(300, d.NextIntervalMs);
    }

    [Fact]
    public void 单轮耗时为负时按零处理不触发背压()
    {
        var d = AdaptiveSamplePolicy.Next(
            baseIntervalMs: 300, idleStreak: 0, hadSignal: false, lastSampleElapsedMs: -100);

        Assert.Equal(300, d.NextIntervalMs);
        Assert.Equal(1, d.NextIdleStreak);
    }

    [Theory]
    [InlineData(100, 0, false, 0)]
    [InlineData(100, 100, false, 100000)]
    [InlineData(1000, 0, false, 100000)]
    [InlineData(1000, 100, false, 100000)]
    public void 结果始终落在合法区间(int baseMs, int idleStreak, bool hadSignal, long elapsed)
    {
        var d = AdaptiveSamplePolicy.Next(baseMs, idleStreak, hadSignal, elapsed);

        Assert.InRange(d.NextIntervalMs, 100, 2000);
    }
}