using MicSwitcher.Core.AutoSwitch;
using Xunit;

namespace MicSwitcher.Tests;

/// <summary>
/// 切换冷却与虚拟→真实回退门槛的单元测试。
/// 每条对应一个真实故障场景：真实麦与虚拟麦来回拉锯。
/// </summary>
public class SwitchCooldownPolicyTests
{
    // ---------- CanSwitch：切换冷却 ----------

    [Fact]
    public void 从未切换过时允许切换()
    {
        // elapsed 为负表示从未切换
        Assert.True(SwitchCooldownPolicy.CanSwitch(-1, 5000));
    }

    [Fact]
    public void 冷却时长为零或负数时不限制()
    {
        Assert.True(SwitchCooldownPolicy.CanSwitch(0, 0));
        Assert.True(SwitchCooldownPolicy.CanSwitch(10, -100));
    }

    [Fact]
    public void 未到冷却时长时不允许切换()
    {
        Assert.False(SwitchCooldownPolicy.CanSwitch(4999, 5000));
    }

    [Fact]
    public void 恰好达到冷却时长时允许切换()
    {
        Assert.True(SwitchCooldownPolicy.CanSwitch(5000, 5000));
    }

    [Fact]
    public void 超过冷却时长后允许切换()
    {
        Assert.True(SwitchCooldownPolicy.CanSwitch(8000, 5000));
    }

    // ---------- ShouldFallbackToPhysical：连续静默门槛 ----------

    [Fact]
    public void 门槛小于等于一时首轮即可回退()
    {
        Assert.True(SwitchCooldownPolicy.ShouldFallbackToPhysical(0, 1));
        Assert.True(SwitchCooldownPolicy.ShouldFallbackToPhysical(0, 0));
    }

    [Fact]
    public void 连续静默未达门槛时不回退()
    {
        // 默认门槛 5：静默 4 轮还不够
        Assert.False(SwitchCooldownPolicy.ShouldFallbackToPhysical(4, 5));
    }

    [Fact]
    public void 连续静默恰好达到门槛时回退()
    {
        Assert.True(SwitchCooldownPolicy.ShouldFallbackToPhysical(5, 5));
    }

    [Fact]
    public void 连续静默超过门槛时回退()
    {
        Assert.True(SwitchCooldownPolicy.ShouldFallbackToPhysical(9, 5));
    }

    [Fact]
    public void 静默计数为负时按零处理()
    {
        // 负数当作 0：门槛 5 时仍不回退
        Assert.False(SwitchCooldownPolicy.ShouldFallbackToPhysical(-3, 5));
    }
}