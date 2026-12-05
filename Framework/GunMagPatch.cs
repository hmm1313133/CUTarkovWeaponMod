using CUTarkovWeaponMod.Core;
using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using BepInEx;
using HarmonyLib;
using UnityEngine;

namespace CUTarkovWeaponMod.Framework;

// v3 W2 第三批：12 个弹匣的 *ItemSystem / *Marker 类已迁到 Core/Defs/AmmoDefs.cs +
// Runtime/Simulation/AmmoConfiguration，本文件只保留装匣 / 卸弹逻辑。
// GunToMagMap 的弹匣 id 改为字面量（弹匣类已删除），枪 id 仍引用枪械 ItemSystem（W2 第四批处理）。

public static class GunLoadMagPatch
{
    /// <summary>枪ID → 允许的弹匣ID 列表（支持一把枪多个弹匣）；卸载补丁复用同一份，避免两处各自维护</summary>
    internal static readonly Dictionary<string, string[]> GunToMagMap = new(StringComparer.OrdinalIgnoreCase)
    {
        { AXMCItemSystem.ItemKey, new[] { "axmc_mag" } },
        { DVL10ItemSystem.ItemKey, new[] { "dvl10_mag" } },
        { AKMItemSystem.ItemKey, new[] { "akm_mag", "x47mag" } },
        { DeagleItemSystem.ItemKey, new[] { "deagle_mag" } },
        { Glock17ItemSystem.ItemKey, new[] { "glock17_mag", "bigstick_mag", "g50_mag" } },
        { M4A1ItemSystem.ItemKey, new[] { "m4a1_mag", "mag560" } },
        { P90ItemSystem.ItemKey, new[] { "p90_mag" } },
        { UMP45ItemSystem.ItemKey, new[] { "ump45_mag" } },
        { RPDItemSystem.ItemKey, new[] { "rpd_mag" } },
        { USPItemSystem.ItemKey, new[] { "usp_mag" } },
        { VSSItemSystem.ItemKey, new[] { "vss_mag" } },
        { AA12ItemSystem.ItemKey, new[] { "aa12_mag" } },
        { SKSItemSystem.ItemKey, new[] { "sks_a5_mag" } },
    };

    /// <summary>
    /// 取该枪的默认弹匣 ID（GunToMagMap 列表第一项）；未登记返回 null。
    /// 世界生成的枪只设 hasMag 时用它补 currentMagId，
    /// 否则 GunMagPatch.GetMagCapacity 返回 0 → HHS-1 查弹匣显示"空"、弹匣瞄准惩罚不生效。
    /// </summary>
    public static string? GetDefaultMagId(string gunId)
        => !string.IsNullOrEmpty(gunId)
           && GunToMagMap.TryGetValue(gunId, out var mags)
           && mags.Length > 0
            ? mags[0]
            : null;

    /// <summary>自定义枪ID → magin音效文件名的映射</summary>
    private static readonly Dictionary<string, (string fileName, string gunDir)> MagInSoundMap = new(StringComparer.OrdinalIgnoreCase)
    {
        { AXMCItemSystem.ItemKey, ("axmc_magin", "ax") },
        { DVL10ItemSystem.ItemKey, ("dvl10_magin", "dvl10") },
        { AKMItemSystem.ItemKey, ("akm_magin", "akm") },
        { DeagleItemSystem.ItemKey, ("deagle_magin", "deagle") },
        { Glock17ItemSystem.ItemKey, ("glock_magin", "glock") },
        { M4A1ItemSystem.ItemKey, ("m4_magin", "m4") },
        { P90ItemSystem.ItemKey, ("p90_magin", "p90") },
        { UMP45ItemSystem.ItemKey, ("ump_magin", "ump45") },
        { RPDItemSystem.ItemKey, ("rpd_magin", "rpd") },
        { USPItemSystem.ItemKey, ("usp_magin", "usp") },
        { VSSItemSystem.ItemKey, ("vss_magin", "vss") },
        { AA12ItemSystem.ItemKey, ("aa12_magin", "aa12") },
        { SKSItemSystem.ItemKey, ("akm_magin", "akm") },   // SKS 装卸弹匣音效复用 AKM
    };

    [HarmonyPrefix]
    public static bool Prefix(GunScript __instance, AmmoScript ammo)
    {
        var item = __instance.GetComponent<Item>();
        if (item == null) return true; // 让原方法处理

        var gunId = item.id;

        // === 口径检查：单发子弹 (Round) ===
        // 阻止错误口径的子弹装入枪膛或直供弹仓
        // 例如：556round 不能装入 AXMC (.338 LM) 或 SKS (7.62x39)
        if (ammo.itemType == AmmoScript.AmmoItemType.Round)
        {
            var roundItem = ammo.GetComponent<Item>();
            var roundId = roundItem?.id ?? "";

            if (!CaliberRegistry.IsCaliberAllowed(gunId, roundId))
            {
                Plugin.Log.LogInfo($"[GunMagPatch] Blocked round '{roundId}' for gun '{gunId}' (caliber mismatch).");
                return false;
            }
        }

        // === 弹匣处理 (AXMC/DVL-10) ===
        if (GunToMagMap.ContainsKey(gunId))
        {

        // 如果弹匣物品是 Magazine 类型，检查是否匹配允许的弹匣ID列表
        if (ammo.itemType == AmmoScript.AmmoItemType.Magazine)
        {
            var ammoItem = ammo.GetComponent<Item>();
            var allowedMags = GunToMagMap[gunId];

            // 只允许列表内的弹匣装入
            if (ammoItem == null || Array.IndexOf(allowedMags, ammoItem.id) < 0)
            {
                Plugin.Log.LogInfo($"[GunMagPatch] Blocked wrong magazine '{ammoItem?.id ?? "null"}' for gun '{gunId}', allowed [{string.Join(",", allowedMags)}].");
                return false;
            }

            // SKS 特定守卫：SKS 仍装有 10 发弹仓改件时，禁止装入 SKS-A5 弹匣
            // （必须先卸下弹仓改件，枪才会变 Mag 模式，才能装弹匣）
            if (gunId == SKSItemSystem.ItemKey
                && SuppressorSystem.IsAttachmentInstalled(item, "sks_integral_mag"))
            {
                Plugin.Log.LogInfo($"[GunMagPatch] Blocked loading mag into SKS: 10-round integral mag still installed.");
                return false;
            }

            // 对应弹匣可以装 — 执行自定义装弹匣逻辑（替代原方法）
            // GunToMagMap 中的枪必然是弹匣供弹，不额外检查 feedType
            // （AA-12 基于 shotgun prefab，原生 feedType=Direct，需跳过此检查）
            if (!__instance.hasMag)
            {
                if (WeaponExecution.IsMultiplayer && !WeaponExecution.IsHost && !WeaponExecution.IsServer)
                {
                    WeaponMpSync.RequestLoadMagazine(item, ammoItem);
                    return false;
                }
                __instance.hasMag = true;
                __instance.magCapacity = ammo.maxRounds;
                __instance.roundsInMag = Mathf.Clamp(ammo.rounds, 0, ammo.maxRounds);

                // 记录当前弹匣ID（多弹匣：卸载时生成正确弹匣）
                var holder = __instance.GetComponent<GunAttachmentHolder>();
                if (holder == null)
                    holder = __instance.gameObject.AddComponent<GunAttachmentHolder>();
                holder.currentMagId = ammoItem.id;
                AimSystem.InvalidateAimTimeCache(__instance.GetComponent<Item>());
                SuppressorSystem.UpdateMagVisual(__instance.GetComponent<Item>());

                // SKS 装上弹匣：切换为 SKS-A5 弹匣贴图
                if (gunId == SKSItemSystem.ItemKey)
                    SKSItemSystem.UpdateSksVisual(item);

                // 播放自定义 magin 音效
                if (MagInSoundMap.TryGetValue(gunId, out var soundInfo))
                {
                    var clip = GunMagSoundHelper.TryLoadSound(soundInfo.fileName, soundInfo.gunDir);
                    if (clip != null)
                        Sound.Play(clip, __instance.transform.position, false);
                    else
                        Sound.Play("gunloadmag", __instance.transform.position);
                }
                else
                {
                    Sound.Play("gunloadmag", __instance.transform.position);
                }
                // 多人客户端：销毁弹匣前先清掉 KrokMP 的本地槽位快照。
                // 否则"弹匣从槽位移出/被销毁"会被 KrokMP 误判为"丢到地上"，
                // 服务器会把镜像弹匣丢在地上 → 枪里一梭子 + 地上多一个同样的弹匣。
                // （该函数内部自带 MP 判断：单机 / 主机调用是空操作）

                UnityEngine.Object.Destroy(ammo.gameObject);

                Plugin.Log.LogInfo($"[GunMagPatch] Loaded magazine '{ammoItem.id}' into gun '{gunId}', rounds={ammo.rounds}.");

                // 多人同步：currentMagId 是自定义字段，KrokMP 不会同步，必须显式上报/广播。
                if (WeaponExecution.IsMultiplayer)
                    WeaponMpSync.SyncMagState(item);
            }

            return false; // 跳过原方法
        }
        }

        // Round（口径已检查）或原版枪：放行原版逻辑
        return true;
    }

    /// <summary>
    /// 获取枪械的自定义装弹匣音效（供 HHS-1 检查弹匣等复用）。
    /// 无自定义音效返回 null（调用方回退原版 gunloadmag）。
    /// </summary>
    public static AudioClip? GetMagInSound(Item gunItem)
    {
        if (gunItem == null) return null;
        if (MagInSoundMap.TryGetValue(gunItem.id, out var soundInfo))
            return GunMagSoundHelper.TryLoadSound(soundInfo.fileName, soundInfo.gunDir);
        return null;
    }
}

/// <summary>
/// 拦截 GunScript.UnloadMag — 为自定义枪生成对应弹匣 + 播放自定义音效。
/// 原版逻辑硬编码 AmmoTypeToMagazine(Rifle) → "riflemagazine" (30发)。
/// </summary>
[HarmonyPatch(typeof(GunScript), nameof(GunScript.UnloadMag))]
public static class GunUnloadMagPatch
{
    /// <summary>
    /// 枪ID → 允许的弹匣ID 列表：直接复用 GunLoadMagPatch 的那一份，
    /// 避免两份完全相同的表各自维护（新增弹匣时曾漏改其中一份 → 格洛克加长弹匣口径映射缺失）。
    /// </summary>
    private static Dictionary<string, string[]> GunToMagMap => GunLoadMagPatch.GunToMagMap;

    /// <summary>自定义枪ID → magout音效文件名的映射</summary>
    private static readonly Dictionary<string, (string fileName, string gunDir)> MagOutSoundMap = new(StringComparer.OrdinalIgnoreCase)
    {
        { AXMCItemSystem.ItemKey, ("axmc_magout", "ax") },
        { DVL10ItemSystem.ItemKey, ("dvl10_magout", "dvl10") },
        { AKMItemSystem.ItemKey, ("akm_magout", "akm") },
        { DeagleItemSystem.ItemKey, ("deagle_magout", "deagle") },
        { Glock17ItemSystem.ItemKey, ("glock_magout", "glock") },
        { M4A1ItemSystem.ItemKey, ("m4_magout", "m4") },
        { P90ItemSystem.ItemKey, ("p90_magout", "p90") },
        { UMP45ItemSystem.ItemKey, ("ump_magout", "ump45") },
        { RPDItemSystem.ItemKey, ("rpd_magout", "rpd") },
        { USPItemSystem.ItemKey, ("usp_magout", "usp") },
        { VSSItemSystem.ItemKey, ("vss_magout", "vss") },
        { AA12ItemSystem.ItemKey, ("aa12_magout", "aa12") },
        { SKSItemSystem.ItemKey, ("akm_magout", "akm") },   // SKS 装卸弹匣音效复用 AKM
    };

    [HarmonyPrefix]
    public static bool Prefix(GunScript __instance)
    {
        if (!__instance.hasMag || __instance.feedType == GunScript.FeedType.Direct)
            return true; // 让原方法处理

        var item = __instance.GetComponent<Item>();
        if (item == null) return true;

        // 如果不是自定义枪，让原方法处理
        if (!GunToMagMap.ContainsKey(item.id))
            return true;

        if (WeaponExecution.IsMultiplayer && !WeaponExecution.IsHost && !WeaponExecution.IsServer)
        {
            if (!WeaponMpSync.RequestEjectMagazine(item))
                Plugin.Log.LogWarning($"[GunMagPatch] Failed to request magazine eject for '{item.id}'.");
            return false;
        }

        // 播放自定义 magout 音效
        if (MagOutSoundMap.TryGetValue(item.id, out var soundInfo))
        {
            var clip = GunMagSoundHelper.TryLoadSound(soundInfo.fileName, soundInfo.gunDir);
            if (clip != null)
                Sound.Play(clip, __instance.transform.position, true);
            else
                Sound.Play("gununloadmag", __instance.transform.position);
        }
        else
        {
            Sound.Play("gununloadmag", __instance.transform.position);
        }

        __instance.hasMag = false;

        // 生成当前装的弹匣（多弹匣：读 holder.currentMagId，无则用默认）
        var holder = __instance.GetComponent<GunAttachmentHolder>();
        var magId = (holder != null && !string.IsNullOrEmpty(holder.currentMagId))
            ? holder.currentMagId
            : GunToMagMap[item.id][0];
        if (holder != null)
        {
            holder.currentMagId = "";
        }

        AimSystem.InvalidateAimTimeCache(__instance.GetComponent<Item>());
        // 客机本地生成弹匣没有 SyncInfo，会掉地变成错误物品；交给主机权威生成。
        if (WeaponExecution.IsMultiplayer && !WeaponExecution.IsHost && !WeaponExecution.IsServer)
        {
            Plugin.Log.LogInfo($"[GunMagPatch] Client skipped local magazine spawn for '{magId}' (server-authoritative).");
        }
        else
        {
            SpawnCustomMagazine(__instance, magId, __instance.roundsInMag);
        }
        SuppressorSystem.UpdateMagVisual(__instance.GetComponent<Item>());

        // SKS 卸下弹匣：切换为无弹匣贴图（sks_magout.png）
        if (item.id == SKSItemSystem.ItemKey)
            SKSItemSystem.UpdateSksVisual(item);

        var ejectedRounds = __instance.roundsInMag;
        __instance.roundsInMag = 0;

        Plugin.Log.LogInfo($"[GunMagPatch] Unloaded custom magazine '{magId}' from gun '{item.id}', rounds={ejectedRounds}.");

        // 多人同步：清空 currentMagId / hasMag / roundsInMag。
        if (WeaponExecution.IsMultiplayer)
            WeaponMpSync.SyncMagState(item);

        return false; // 跳过原方法
    }

    /// <summary>
    /// 生成自定义弹匣物品到枪附近，自动拾取。
    /// </summary>
    internal static void SpawnCustomMagazine(GunScript gun, string magId, int rounds)
    {
        try
        {
            var body = gun.body;
            if (body == null && !WeaponExecution.IsMultiplayer)
            {
                Plugin.Log.LogWarning($"[GunMagPatch] No body found for magazine spawn.");
                return;
            }

            if (WeaponExecution.IsMultiplayer)
            {
                if (!WeaponExecution.IsHost && !WeaponExecution.IsServer) return;
                var networkGo = Utils.Create(magId, gun.transform.position, 0f);
                var networkAmmo = networkGo != null ? networkGo.GetComponent<AmmoScript>() : null;
                if (networkAmmo != null) networkAmmo.rounds = Mathf.Clamp(rounds, 0, networkAmmo.maxRounds);
                if (networkGo != null) networkGo.AddComponent<FreshItemDrop>();
                return;
            }

            // 基于原版 riflemagazine prefab 创建弹匣实例
            // （缺失时按回退链换用 smallmagazine；两者都缺才放弃，避免弹匣静默消失）
            var prefab = VanillaPrefabFallback.Load("riflemagazine", out var usedMagPrefabId);
            if (prefab == null)
            {
                Plugin.Log.LogWarning($"[GunMagPatch] riflemagazine prefab not found, cannot spawn '{magId}'.");
                return;
            }

            var go = UnityEngine.Object.Instantiate(prefab);
            var newItem = go.GetComponent<Item>();
            if (newItem == null)
            {
                UnityEngine.Object.Destroy(go);
                return;
            }

            // 配置自定义弹匣
            var request = new WeaponGrantRequest(magId, magId, 1, "MagUnload", usedMagPrefabId);
            // v3 W2：弹匣配置统一走数据定义。
            Runtime.Simulation.ItemDefinitionConfiguration.TryConfigure(newItem, magId);

            // 修正弹匣中的子弹数量为退弹时的数量
            var ammo = newItem.GetComponent<AmmoScript>();
            if (ammo != null)
                ammo.rounds = rounds;

            // 放到枪附近
            go.transform.position = gun.transform.position;

            // KrokMP 主机权威架构下 AutoPickUpItem 会将弹匣送入主机背包。
            // 改为世界掉落，让 KrokMP 正常同步，玩家手动拾取。
            if (WeaponExecution.IsMultiplayer)
            {
                go.AddComponent<FreshItemDrop>();
                Plugin.Log.LogInfo($"[GunMagPatch] Spawned custom mag '{magId}' as world drop (KrokMP, rounds={rounds}).");
            }
            else
            {
                go.AddComponent<FreshItemDrop>();
                body!.AutoPickUpItem(newItem);
                Plugin.Log.LogInfo($"[GunMagPatch] Spawned custom mag '{magId}' via AutoPickUpItem (rounds={rounds}).");
            }

            Plugin.Log.LogInfo($"[GunMagPatch] Spawned custom magazine '{magId}' with {rounds} rounds.");
        }
        catch (Exception ex)
        {
            Plugin.Log.LogError($"[GunMagPatch] Failed to spawn custom magazine '{magId}': {ex}");
        }
    }

    /// <summary>
    /// 获取枪械的自定义卸弹匣音效（供 HHS-1 检查弹匣等复用）。
    /// 无自定义音效返回 null（调用方回退原版 gununloadmag）。
    /// </summary>
    public static AudioClip? GetMagOutSound(Item gunItem)
    {
        if (gunItem == null) return null;
        if (MagOutSoundMap.TryGetValue(gunItem.id, out var soundInfo))
            return GunMagSoundHelper.TryLoadSound(soundInfo.fileName, soundInfo.gunDir);
        return null;
    }

    /// <summary>
    /// 获取枪械当前弹匣的容量。
    /// 通过 holder.currentMagId 对应的弹匣物品系统 MaxRounds 读取。
    /// 无弹匣返回 0。
    /// </summary>
    public static int GetMagCapacity(Item gunItem)
    {
        if (gunItem == null) return 0;

        // Direct 模式（弹仓供弹，如 SKS 10发弹仓）：返回枪械弹仓容量
        var gunScript = gunItem.GetComponent<GunScript>();
        if (gunScript != null && gunScript.feedType == GunScript.FeedType.Direct)
            return Mathf.Max(0, gunScript.magCapacity);

        var holder = gunItem.GetComponent<GunAttachmentHolder>();
        if (holder == null || string.IsNullOrEmpty(holder.currentMagId)) return 0;

        var magId = holder.currentMagId;
        // v3 W2：弹容量从数据定义取，不再逐个引用弹匣类。
        return Core.Defs.AmmoBoxLookup.TryGetMagCapacity(magId, out var capacity) ? capacity : 0;
    }

}

/// <summary>
/// 弹匣悬停描述补丁。
/// </summary>











/// <summary>
/// 弹匣音效加载辅助类。
/// </summary>
public static class GunMagSoundHelper
{
    private static readonly Dictionary<string, AudioClip> _cachedSounds = new();

    public static AudioClip? TryLoadSound(string fileName, string gunDir)
    {
        var key = $"{gunDir}/{fileName}";
        if (_cachedSounds.TryGetValue(key, out var cached))
            return cached;

        try
        {
            var assemblyDir = Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location) ?? Paths.PluginPath;
            var soundPath = Path.Combine(assemblyDir, "Framework", "Assets", "guns", gunDir, $"{fileName}.wav");
            if (File.Exists(soundPath))
            {
                var clip = LoadWavSync(soundPath);
                if (clip != null)
                {
                    _cachedSounds[key] = clip;
                    return clip;
                }
            }
        }
        catch (Exception ex)
        {
            Plugin.Log.LogWarning($"[GunMagSound] Failed to load sound '{fileName}': {ex.Message}");
        }

        return null;
    }

    private static AudioClip? LoadWavSync(string path)
    {
        return AudioClipCache.Get(path);
    }
}
