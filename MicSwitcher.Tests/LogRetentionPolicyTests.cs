using MicSwitcher.Core.Diagnostics;
using Xunit;

namespace MicSwitcher.Tests;

/// <summary>
/// 诊断日志的按大小轮转规则：超过上限就轮转一次，只保留一份历史。
/// </summary>
public class LogRetentionPolicyTests
{
    [Fact]
    public void 超过默认阈值时轮转()
    {
        Assert.True(LogRetentionPolicy.ShouldRotate(2_000_001));
    }

    [Fact]
    public void 恰好达到默认阈值时轮转()
    {
        Assert.True(LogRetentionPolicy.ShouldRotate(2_000_000));
    }

    [Fact]
    public void 未达默认阈值时不轮转()
    {
        Assert.False(LogRetentionPolicy.ShouldRotate(1_999_999));
    }

    [Fact]
    public void 自定义阈值按传入值判断()
    {
        Assert.True(LogRetentionPolicy.ShouldRotate(500, 500));
        Assert.False(LogRetentionPolicy.ShouldRotate(499, 500));
    }

    [Fact]
    public void 当前长度负数时按零处理不轮转()
    {
        Assert.False(LogRetentionPolicy.ShouldRotate(-1));
        Assert.False(LogRetentionPolicy.ShouldRotate(-1, 500));
    }

    [Fact]
    public void 上限非正时回退到默认阈值()
    {
        // maxBytes <= 0 都按 2,000,000 处理。
        Assert.True(LogRetentionPolicy.ShouldRotate(2_000_000, 0));
        Assert.False(LogRetentionPolicy.ShouldRotate(1_000_000, 0));
        Assert.False(LogRetentionPolicy.ShouldRotate(1_000_000, -5));
    }

    [Fact]
    public void 轮转路径在原名后追加点一后缀()
    {
        Assert.Equal("tray-diag.log.1", LogRetentionPolicy.RotatedPath("tray-diag.log"));
    }

    [Fact]
    public void 轮转路径保留原目录与文件名()
    {
        Assert.Equal(@"C:\logs\app.log.1", LogRetentionPolicy.RotatedPath(@"C:\logs\app.log"));
    }
}