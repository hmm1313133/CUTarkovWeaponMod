// 新建：Core 集中常量。移植自医疗 mod Core 各文件散落的硬编码 "cutarkovmedical*" 字符串，
// 统一由本类派生，避免 Core 内出现领域前缀字面量。
using System;

namespace CUTarkovWeaponMod.Core;

/// <summary>武器 mod 的全局标识 / key 前缀 / 联机与会话常量集中地。</summary>
public static class WeaponIds
{
    public const string Prefix = "cutarkovweapon";
    public const string Channel = "cutarkovweapon.sync.v3";
    public const string StatusKey = "cutarkovweapon.effects";
    public const string MoodleKeyPrefix = "cutarkovweapon.";
    public const string ModOptionKeyPrefix = "cutarkovweapon.";
    public const string AssetCacheKeyPrefix = "cutarkovweapon.";
    public const string OwnerGuid = "com.yourname.cu.tarkovweaponmod";

    /// <summary>
    /// 5 个键位选项 id：由 Framework/*KeybindPatch.cs 的 SettingName 与
    /// ModOptionKeybindHelper 共用，作为单一事实来源，避免两处硬编码漂移。
    /// </summary>
    public const string NvgKey = ModOptionKeyPrefix + "nvgkey";
    public const string GunsmithKey = ModOptionKeyPrefix + "gunsmithkey";
    public const string TacticalDeviceKey = ModOptionKeyPrefix + "tacticaldevicekey";
    public const string CheckAmmoKey = ModOptionKeyPrefix + "gunhotkey_checkammo";
    public const string ScopeZoomKey = ModOptionKeyPrefix + "scopezoomkey";

    /// <summary>进程级会话标识（static readonly，全进程唯一），用于 SyncEnvelope 去重。</summary>
    public static readonly string SessionId = Guid.NewGuid().ToString("N");
}
