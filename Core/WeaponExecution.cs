// 移植自 CUTarkovMedicalMod/Core/MedicalExecution.cs（医疗 mod v0.5.0）。
// 改写：类名 WeaponExecution；仍是唯一权威判定，薄封装 CUCoreLib.Networking.MultiplayerApi；
// SessionId 统一取自 WeaponIds；日志/注释去掉医疗措辞。
using System;
using CUCoreLib.Networking;
using UnityEngine;

namespace CUTarkovWeaponMod.Core;

/// <summary>
/// 唯一的执行权威判定。全部基于 CUCoreLib 1.1 的 MultiplayerApi
/// （其 MultiplayerBridge 已内置联机别名表与版本探测），
/// 不再反射联机私有状态属性，也不再依赖两个反射方法解析出的 Ready 标志。
/// </summary>
public static class WeaponExecution
{
    /// <summary>进程级会话标识，用于 SyncEnvelope 去重。</summary>
    public static readonly string SessionId = WeaponIds.SessionId;

    public static bool IsAvailable => MultiplayerApi.IsAvailable;

    public static bool IsRunning => MultiplayerApi.IsAvailable && MultiplayerApi.IsRunning;

    public static bool IsMultiplayer => IsRunning;

    /// <summary>
    /// 是否由本机执行效果。主机/服务器/单机为 true；纯客户端为 false。
    /// 纯客户端的效果由 CUCoreLib StatusRegistry 的主机快照同步过来。
    /// </summary>
    public static bool IsAuthority =>
        !MultiplayerApi.IsAvailable || !MultiplayerApi.IsRunning || MultiplayerApi.IsServer;

    public static bool IsClientOnly =>
        MultiplayerApi.IsAvailable && MultiplayerApi.IsRunning &&
        MultiplayerApi.IsClient && !MultiplayerApi.IsServer;

    public static bool IsHost => MultiplayerApi.IsHost;

    /// <summary>是否专用服务器/监听主机（转发 MultiplayerApi 官方判定）。</summary>
    public static bool IsServer => MultiplayerApi.IsServer;

    /// <summary>
    /// 世界掉落仅由主机/服务器生成（与官方 DropPool 规则一致）。
    /// 语义对齐医疗 mod 原有的 ShouldSpawnLoot 门面：非多人/单机放行；多人时仅主机或服务器放行。
    /// </summary>
    public static bool ShouldSpawnLoot => !IsMultiplayer || IsHost || IsServer;

    /// <summary>
    /// useAction / useLimbAction 的统一守卫：过滤联机 phantom 重放调用，
    /// 保证只有权威端施加效果，避免远程 Body 被附加控制器、物品被双重销毁。
    /// </summary>
    public static bool ShouldApplyUseEffect(Body body, Item item)
    {
        if (body == null || item == null) return false;
        if (!IsAuthority) return false;
        return true;
    }

    public static bool TryGetLocalBody(out Body body) => MultiplayerApi.TryGetLocalBody(out body);
}
