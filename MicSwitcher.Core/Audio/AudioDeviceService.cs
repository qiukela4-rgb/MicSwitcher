using System.Runtime.InteropServices;
using MicSwitcher.Core.Audio.Native;
using NAudio.CoreAudioApi;

namespace MicSwitcher.Core.Audio;

/// <summary>
/// 音频设备服务：枚举端点、读取状态、设置静音、切换默认设备、读取电平。
/// 线程安全：每个方法内部自建 MMDeviceEnumerator（COM 对象不宜跨线程缓存共享）。
/// </summary>
public sealed class AudioDeviceService
{
    private static DataFlow ToDataFlow(AudioFlow flow) =>
        flow == AudioFlow.Capture ? DataFlow.Capture : DataFlow.Render;

    private static AudioFlow ToAudioFlow(DataFlow flow) =>
        flow == DataFlow.Capture ? AudioFlow.Capture : AudioFlow.Render;

    /// <summary>枚举指定方向的所有活动端点。</summary>
    public IReadOnlyList<AudioDeviceInfo> EnumerateDevices(AudioFlow flow)
    {
        using var enumerator = new MMDeviceEnumerator();
        var dataFlow = ToDataFlow(flow);
        var defaultId = GetDefaultId(enumerator, dataFlow);

        var result = new List<AudioDeviceInfo>();
        // NAudio 2.2.1 的 MMDeviceCollection 未实现 IDisposable，需要手动释放其内部 COM 对象。
        var collection = enumerator.EnumerateAudioEndPoints(dataFlow, NAudio.CoreAudioApi.DeviceState.Active);
        try
        {
            foreach (var dev in collection)
            {
                // 逐个设备隔离：某台设备正在移除、驱动异常时读属性会抛，
                // 不能让它把整张设备列表一起带崩（否则自动切换会直接停摆）。
                try
                {
                    result.Add(Snapshot(dev, flow, defaultId));
                }
                catch
                {
                    // 跳过这台设备，其余照常返回
                }
                finally
                {
                    dev.Dispose();
                }
            }
        }
        finally
        {
            ReleaseCollection(collection);
        }
        return result;
    }

    /// <summary>
    /// 只读地枚举指定方向活动端点的设备 id，不读取名称/静音/电平。
    /// 供周期采样等热路径使用，避免每次刷新都构造完整快照。
    /// </summary>
    public IReadOnlyList<string> EnumerateDeviceIds(AudioFlow flow)
    {
        using var enumerator = new MMDeviceEnumerator();
        return CollectDeviceIds(enumerator, ToDataFlow(flow));
    }

    /// <summary>
    /// 一次枚举同时返回活动端点 id 列表与当前默认设备 id（无默认时为 null）。
    /// </summary>
    public (IReadOnlyList<string> Ids, string? DefaultId) EnumerateDeviceIdsAndDefault(AudioFlow flow)
    {
        using var enumerator = new MMDeviceEnumerator();
        var dataFlow = ToDataFlow(flow);
        var defaultId = GetDefaultId(enumerator, dataFlow);
        var ids = CollectDeviceIds(enumerator, dataFlow);
        return (ids, defaultId);
    }

    /// <summary>取当前默认设备 ID，没有则返回 null。</summary>
    public string? GetDefaultDeviceId(AudioFlow flow)
    {
        using var enumerator = new MMDeviceEnumerator();
        return GetDefaultId(enumerator, ToDataFlow(flow));
    }

    /// <summary>取当前默认设备的快照。</summary>
    public AudioDeviceInfo? GetDefaultDevice(AudioFlow flow)
    {
        using var enumerator = new MMDeviceEnumerator();
        var dataFlow = ToDataFlow(flow);
        var defaultId = GetDefaultId(enumerator, dataFlow);
        if (defaultId is null) return null;

        // NAudio 2.2.1 的 MMDeviceCollection 未实现 IDisposable，需要手动释放其内部 COM 对象。
        var collection = enumerator.EnumerateAudioEndPoints(dataFlow, NAudio.CoreAudioApi.DeviceState.Active);
        try
        {
            foreach (var dev in collection)
            {
                try
                {
                    string id;
                    try { id = dev.ID; }
                    catch { continue; }   // 设备正在移除，跳过

                    if (id != defaultId) continue;

                    try { return Snapshot(dev, flow, id); }
                    catch { return null; }
                }
                finally
                {
                    dev.Dispose();
                }
            }
        }
        finally
        {
            ReleaseCollection(collection);
        }
        return null;
    }

    /// <summary>
    /// 设置默认设备。
    /// </summary>
    /// <param name="deviceId">设备 ID。</param>
    /// <param name="syncCommunicationRole">
    /// true（默认）：同时设置 控制台/多媒体/通信 三个角色，所有应用（含通话软件）跟随。
    /// false：只设 控制台 + 多媒体，不动「通信设备」角色。
    /// </param>
    public void SetDefaultDevice(string deviceId, bool syncCommunicationRole = true)
    {
        if (syncCommunicationRole)
        {
            PolicyConfig.SetDefaultEndpoint(deviceId); // 三个角色全设
        }
        else
        {
            PolicyConfig.SetDefaultEndpoint(deviceId, Native.ERole.eConsole);
            PolicyConfig.SetDefaultEndpoint(deviceId, Native.ERole.eMultimedia);
        }
    }

    /// <summary>设置/取消某设备静音。</summary>
    public void SetMute(string deviceId, bool muted)
    {
        using var enumerator = new MMDeviceEnumerator();
        using var dev = enumerator.GetDevice(deviceId);
        using var session = dev.AudioEndpointVolume;
        session.Mute = muted;
    }

    /// <summary>切换某设备静音状态，返回切换后的状态。</summary>
    public bool ToggleMute(string deviceId)
    {
        using var enumerator = new MMDeviceEnumerator();
        using var dev = enumerator.GetDevice(deviceId);
        using var volume = dev.AudioEndpointVolume;
        volume.Mute = !volume.Mute;
        return volume.Mute;
    }

    /// <summary>读取单个设备当前峰值电平（0.0~1.0，对麦克风即输入音量）。</summary>
    public float ReadPeak(string deviceId)
    {
        using var enumerator = new MMDeviceEnumerator();
        using var dev = enumerator.GetDevice(deviceId);
        // AudioMeterInformation 未实现 IDisposable，不能 using；低频读取，交由 GC 回收。
        var meter = dev.AudioMeterInformation;
        return meter.MasterPeakValue;
    }

    /// <summary>批量读取多个设备的峰值电平（用于电平探测）。</summary>
    public Dictionary<string, float> ReadPeaks(IEnumerable<string> deviceIds)
    {
        using var enumerator = new MMDeviceEnumerator();
        var result = new Dictionary<string, float>();
        foreach (var id in deviceIds)
        {
            try
            {
                using var dev = enumerator.GetDevice(id);
                // AudioMeterInformation 未实现 IDisposable，不能 using；低频读取，交由 GC 回收。
                var meter = dev.AudioMeterInformation;
                result[id] = meter.MasterPeakValue;
            }
            catch (COMException)
            {
                result[id] = 0f; // 设备刚被拔掉等瞬时错误，按静音处理
            }
        }
        return result;
    }

    private static List<string> CollectDeviceIds(MMDeviceEnumerator enumerator, DataFlow dataFlow)
    {
        var ids = new List<string>();
        // NAudio 2.2.1 的 MMDeviceCollection 未实现 IDisposable，需要手动释放其内部 COM 对象。
        var collection = enumerator.EnumerateAudioEndPoints(dataFlow, NAudio.CoreAudioApi.DeviceState.Active);
        try
        {
            foreach (var dev in collection)
            {
                try
                {
                    ids.Add(dev.ID);   // 只取 id，不读取名称/静音/电平
                }
                catch
                {
                    // 跳过正在移除的设备
                }
                finally
                {
                    dev.Dispose();
                }
            }
        }
        finally
        {
            ReleaseCollection(collection);
        }

        // NAudio 2.2.1 的部分 COM 包装（MMDeviceCollection / AudioMeterInformation）没有 Dispose，
        // 只能等 GC 回收 RCW。采样热路径分配很少，Gen0 可能长时间不触发，句柄就会累积；
        // 这里每 200 次枚举（约 60 秒）主动回收一次 Gen0，让 RCW 句柄及时回落。
        if (++_collectIdCount % 200 == 0)
            GC.Collect(0, GCCollectionMode.Forced);

        return ids;
    }

    private static string? GetDefaultId(MMDeviceEnumerator enumerator, DataFlow flow)
    {
        try
        {
            using var dev = enumerator.GetDefaultAudioEndpoint(flow, Role.Multimedia);
            return dev?.ID;
        }
        catch (COMException)
        {
            return null; // 没有任何活动设备时抛异常，这里当作"无默认"
        }
    }

    private static readonly System.Reflection.FieldInfo? MmDeviceCollectionField =
        typeof(MMDeviceCollection).GetField("mmDeviceCollection",
            System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);

    private static int _collectIdCount;

    /// <summary>
    /// NAudio 2.2.1 的 MMDeviceCollection 未实现 IDisposable，
    /// 手动释放其内部 IMMDeviceCollection COM 对象，避免每轮枚举累积句柄。
    /// </summary>
    private static void ReleaseCollection(MMDeviceCollection collection)
    {
        try
        {
            if (MmDeviceCollectionField?.GetValue(collection) is object com && Marshal.IsComObject(com))
                Marshal.ReleaseComObject(com);
        }
        catch
        {
            // 释放失败不影响枚举结果
        }
    }

    private static AudioDeviceInfo Snapshot(MMDevice dev, AudioFlow flow, string? defaultId)
    {
        // 电平与静音读失败都不该影响设备本身可用性。
        // 不限定 COMException：设备拔除瞬间可能抛别的类型。
        float peak;
        bool muted;
        // AudioMeterInformation 未实现 IDisposable，不能 using；快照低频读取，交由 GC 回收。
        var meter = dev.AudioMeterInformation;
        try { peak = meter.MasterPeakValue; }
        catch { peak = 0f; }
        using (var volume = dev.AudioEndpointVolume)
        {
            try { muted = volume.Mute; }
            catch { muted = false; }
        }

        return new AudioDeviceInfo(
            Id: dev.ID,
            FriendlyName: dev.FriendlyName,
            Flow: flow,
            IsDefault: dev.ID == defaultId,
            IsMuted: muted,
            PeakValue: peak,
            State: DeviceState.Active);
    }
}
