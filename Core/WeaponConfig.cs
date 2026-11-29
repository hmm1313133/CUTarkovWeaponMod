// 移植自 CUTarkovMedicalMod/Core/MedicalConfig.cs（医疗 mod v0.5.0）。
// 改写：5 个医疗/噩梦选项替换为武器 mod 实际需要的 5 项；删除 Framework.NightmareSystem.Enabled 回调
// （Core 零反向依赖）；保留 Config.Bind → ModOptionsRegistry.Register 双写机制；
// key 前缀全部改从 WeaponIds.ModOptionKeyPrefix 派生。
using System;
using BepInEx.Configuration;
using CUCoreLib.Registries;
using CUCoreLib.Data;

namespace CUTarkovWeaponMod.Core;

/// <summary>
/// 配置：BepInEx ConfigEntry 单一来源，并一次性注册到 CUCoreLib 的
/// ModOptionsRegistry（官方负责设置菜单、本地化、存档与联机同步），
/// 不再自己 patch Settings.EnsureLoaded / DefaultSettings / Locale.GetOther。
/// </summary>
public sealed class WeaponConfig
{
    private const string Category = "CUTarkovWeaponMod";

    public ConfigEntry<bool> EnableMod { get; }
    public ConfigEntry<bool> DebugLogging { get; }
    public ConfigEntry<bool> WorldLootEnabled { get; }
    public ConfigEntry<float> SpawnFrequencyMultiplier { get; }
    public ConfigEntry<bool> VerboseLootLog { get; }

    /// <summary>
    /// 方案 3 的实机安全开关：是否在 BepInEx Awake 阶段把 219 个 id 提前注册进
    /// CUCoreLib ItemRegistry（消除 "No item icon was found"）。关闭后回到改动前的
    /// 纯 Postfix 注册路径。若实机日志出现枪械 useAction/tags 丢失、掉落频率异常或
    /// 双轨类型冲突，关掉此项即可快速回退，无需重新编译。
    /// </summary>
    public ConfigEntry<bool> EnableOfficialRegistration { get; }

    public WeaponConfig(ConfigFile config)
    {
        EnableMod = config.Bind("General", "EnableMod", true,
            "Master switch for all weapon features.");
        DebugLogging = config.Bind("Debug", "DebugLogging", false,
            "Emit verbose diagnostics for effect activation and sync.");
        WorldLootEnabled = config.Bind("WorldLoot", "Enabled", true,
            "Whether custom weapon items appear in official drop pools.");
        SpawnFrequencyMultiplier = config.Bind("WorldLoot", "SpawnFrequencyMultiplier", 1f,
            "Multiplier applied to every item's spawn frequency (0 = no world spawns).");
        VerboseLootLog = config.Bind("WorldLoot", "VerboseLootLog", false,
            "Log every world-loot spawn decision.");
        EnableOfficialRegistration = config.Bind("Advanced", "EnableOfficialRegistration", true,
            "Register weapon ids into CUCoreLib ItemRegistry during Awake. " +
            "Disable if in-game logs show lost weapon useAction/tags or loot-frequency regressions.");

        RegisterOptions();
    }

    private void RegisterOptions()
    {
        // ModOptionsRegistry.Register 首行是 ContentReloadSession.AssertNotActive
        // （反编译 ModOptionsRegistry.cs:27-29），且单个 option 定义无效不应阻断其余选项。
        // 逐项隔离 + 失败留痕，避免整个 Config 构造失败导致 Settings=null 级联降级。
        TryRegister("enable", () => ModOptionDefinition.Bool(
            WeaponIds.ModOptionKeyPrefix + "enable", "Enable weapon mod", "Master switch.",
            Category, EnableMod.Value, v => EnableMod.Value = v));
        TryRegister("loot", () => ModOptionDefinition.Bool(
            WeaponIds.ModOptionKeyPrefix + "loot", "World loot", "Spawn custom weapon items in the world.",
            Category, WorldLootEnabled.Value, v => WorldLootEnabled.Value = v));
        TryRegister("spawnmult", () => ModOptionDefinition.Float(
            WeaponIds.ModOptionKeyPrefix + "spawnmult", "Spawn frequency",
            "Multiplier for all custom item spawn frequencies.",
            Category, SpawnFrequencyMultiplier.Value, 0f, 5f,
            v => SpawnFrequencyMultiplier.Value = v));
        TryRegister("verboseloot", () => ModOptionDefinition.Bool(
            WeaponIds.ModOptionKeyPrefix + "verboseloot", "Verbose loot log",
            "Log every world-loot spawn decision.",
            Category, VerboseLootLog.Value, v => VerboseLootLog.Value = v));
        TryRegister("debug", () => ModOptionDefinition.Bool(
            WeaponIds.ModOptionKeyPrefix + "debug", "Debug logging", "Verbose effect/sync diagnostics.",
            Category, DebugLogging.Value, v => DebugLogging.Value = v));
        TryRegister("officialreg", () => ModOptionDefinition.Bool(
            WeaponIds.ModOptionKeyPrefix + "officialreg", "Awake official registration",
            "Register weapon ids into CUCoreLib ItemRegistry during Awake (fixes missing icons).",
            Category, EnableOfficialRegistration.Value, v => EnableOfficialRegistration.Value = v));
    }

    private static void TryRegister(string key, Func<ModOptionDefinition> build)
    {
        try { ModOptionsRegistry.Register(build()); }
        catch (Exception ex)
        {
            WeaponLog.Warn($"[WeaponConfig] ModOptionsRegistry.Register('{key}') failed: {ex.Message}");
        }
    }
}
