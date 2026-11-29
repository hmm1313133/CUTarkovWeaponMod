using CUTarkovWeaponMod.Core;
using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

using CUTarkovMedicalMod.Framework;

namespace CUTarkovWeaponMod.Framework;

/// <summary>
/// 口径注册表 - 管理枪械与弹药的口径映射，实现口径细分检查。
///
/// 原版 GunScript.LoadMag 只检查 ammoType (Rifle/Shotgun/Pistol)，
/// 导致所有 Rifle 弹药可以互相混用（556能装进338的枪）。
/// 本注册表为自定义枪和弹药建立口径映射，阻止不匹配的装弹操作。
/// </summary>
public static class CaliberRegistry
{
    // === 枪 ItemKey -> 口径 ===
    public static readonly Dictionary<string, string> GunCalibers = new(StringComparer.OrdinalIgnoreCase)
    {
        { AXMCItemSystem.ItemKey,   "338lm"   },
        { DVL10ItemSystem.ItemKey,  "762x51"  },
        { SKSItemSystem.ItemKey,    "762x39"  },
        { MP133ItemSystem.ItemKey,  "12g"     },
        { MP153ItemSystem.ItemKey,  "12g"     },
        { AKMItemSystem.ItemKey,    "762x39"  },
        { DeagleItemSystem.ItemKey, "50ae"    },
        { Glock17ItemSystem.ItemKey, "9x19"    },
        { M4A1ItemSystem.ItemKey,    "556x45"  },
        { P90ItemSystem.ItemKey,      "5728"    },
        { UMP45ItemSystem.ItemKey,    "45acp"   },
        { RPDItemSystem.ItemKey,      "762x39"  },
        { USPItemSystem.ItemKey,      "45acp"   },
        { VSSItemSystem.ItemKey,      "9x39"    },
        { AA12ItemSystem.ItemKey,     "12g"     },
    };

    // === 弹药 (Round) ItemKey -> 口径 ===
    public static readonly Dictionary<string, string> AmmoCalibers = new(StringComparer.OrdinalIgnoreCase)
    {
        { Ammo338UCWItemSystem.ItemKey,    "338lm"   },
        { Ammo76251BPZItemSystem.ItemKey,  "762x51"  },
        { Ammo76239SPItemSystem.ItemKey,   "762x39"  },
        { Ammo12g85ItemSystem.ItemKey,     "12g"     },
        { Ammo50CopperItemSystem.ItemKey,  "50ae"    },
        { Ammo45FMJItemSystem.ItemKey,     "45acp"   },
        { Ammo919PSOItemSystem.ItemKey,    "9x19"    },
        { Ammo55645FMJItemSystem.ItemKey,  "556x45"  },
        { Ammo5728SB193ItemSystem.ItemKey, "5728"    },
        { Ammo939SP5ItemSystem.ItemKey,    "9x39"    },
    };

    // === 自定义弹匣 ItemKey -> 对应弹药 (Round) ItemKey ===
    public static readonly Dictionary<string, string> MagToAmmoMap = new(StringComparer.OrdinalIgnoreCase)
    {
        { AXMCMagItemSystem.ItemKey,  Ammo338UCWItemSystem.ItemKey   },
        { DVL10MagItemSystem.ItemKey, Ammo76251BPZItemSystem.ItemKey },
        { AKMMagItemSystem.ItemKey,   Ammo76239SPItemSystem.ItemKey  },
        { X47MagItemSystem.ItemKey,   Ammo76239SPItemSystem.ItemKey  },
        { DeagleMagItemSystem.ItemKey, Ammo50CopperItemSystem.ItemKey },
        { Glock17MagItemSystem.ItemKey, Ammo919PSOItemSystem.ItemKey },
    // 格洛克加长弹匣（33 发 / 50 发弹鼓）：同为 9x19，必须登记，
    // 否则 AmmoLoadRoundPatch 会放行 vanilla 的"仅查 ammoType=Pistol"逻辑 →
    // 可以把 .45 ACP / .50 AE 压进 9x19 弹匣；退弹时也会走原版硬编码 9mmround（被封禁）而拿不到子弹。
    { GlockBigStickMagItemSystem.ItemKey, Ammo919PSOItemSystem.ItemKey },
    { GlockG50MagItemSystem.ItemKey, Ammo919PSOItemSystem.ItemKey },
        { M4A1MagItemSystem.ItemKey,   Ammo55645FMJItemSystem.ItemKey },
        { M4A1Mag560ItemSystem.ItemKey, Ammo55645FMJItemSystem.ItemKey },
        { P90MagItemSystem.ItemKey,     Ammo5728SB193ItemSystem.ItemKey },
        { UMP45MagItemSystem.ItemKey,   Ammo45FMJItemSystem.ItemKey },
        { RPDMagItemSystem.ItemKey,     Ammo76239SPItemSystem.ItemKey },
        { USPMagItemSystem.ItemKey,      Ammo45FMJItemSystem.ItemKey },
        { VSSMagItemSystem.ItemKey,      Ammo939SP5ItemSystem.ItemKey },
        { AA12MagItemSystem.ItemKey,     Ammo12g85ItemSystem.ItemKey },
        { SksA5MagItemSystem.ItemKey,    Ammo76239SPItemSystem.ItemKey },
        // 弹药盒：退弹/装弹时使用正确的自定义弹药
        { "box_338ucw",     Ammo338UCWItemSystem.ItemKey },
        { "box_76251bpz",   Ammo76251BPZItemSystem.ItemKey },
        { "box_50copper",   Ammo50CopperItemSystem.ItemKey },
        { "box_12g85",      Ammo12g85ItemSystem.ItemKey },
        { "box_76239sp",    Ammo76239SPItemSystem.ItemKey },
        { "box_55645fmj",   Ammo55645FMJItemSystem.ItemKey },
        { "box_939sp5",     Ammo939SP5ItemSystem.ItemKey },
        { "box_45fmj",      Ammo45FMJItemSystem.ItemKey },
        { "box_919pso",     Ammo919PSOItemSystem.ItemKey },
        { "box_5728sb193",  Ammo5728SB193ItemSystem.ItemKey },
    };

    /// <summary>
    /// 检查弹药是否可以装入枪械（基于口径）。
    /// 规则：
    /// - 自定义枪只接受口径匹配的自定义弹药
    /// - 自定义弹药只装入口径匹配的自定义枪
    /// - 原版枪 + 原版弹药：放行原版逻辑
    /// </summary>
    public static bool IsCaliberAllowed(string gunId, string ammoId)
    {
        var gunCaliber = GetGunCaliber(gunId);
        var ammoCaliber = GetAmmoCaliber(ammoId);

        // 两者都是自定义：口径必须匹配
        if (gunCaliber != null && ammoCaliber != null)
            return gunCaliber == ammoCaliber;

        // 自定义枪 + 原版弹药：阻止
        if (gunCaliber != null)
            return false;

        // 原版枪 + 自定义弹药：阻止
        if (ammoCaliber != null)
            return false;

        // 两者都是原版：放行
        return true;
    }

    public static string? GetGunCaliber(string gunId)
        => GunCalibers.TryGetValue(gunId, out var c) ? c : null;

    public static string? GetAmmoCaliber(string ammoId)
        => AmmoCalibers.TryGetValue(ammoId, out var c) ? c : null;

    /// <summary>
    /// 获取自定义弹匣对应的弹药 ItemKey，非自定义弹匣返回 null。
    /// </summary>
    public static string? GetAmmoForMag(string magId)
        => MagToAmmoMap.TryGetValue(magId, out var ammoId) ? ammoId : null;
}

// ===== AmmoScript.LoadRound 补丁 =====

/// <summary>
/// 拦截 AmmoScript.LoadRound - 阻止错误口径的子弹装入自定义弹匣。
/// 原版逻辑只检查 ammo.ammoType == ammoType，导致556子弹可以装入AXMC弹匣。
/// </summary>
[HarmonyPatch(typeof(AmmoScript), nameof(AmmoScript.LoadRound))]
public static class AmmoLoadRoundPatch
{
    [HarmonyPrefix]
    public static bool Prefix(AmmoScript __instance, AmmoScript ammo)
    {
        if (ammo == null) return true;

        var magItem = __instance.GetComponent<Item>();
        if (magItem == null) return true;

        // 非自定义弹匣/弹药盒，放行原版逻辑
        var expectedAmmoId = CaliberRegistry.GetAmmoForMag(magItem.id);
        if (expectedAmmoId == null) return true;

        // 自定义弹匣/弹药盒：检查子弹口径
        var roundItem = ammo.GetComponent<Item>();
        var roundId = roundItem?.id ?? "";

        if (!string.Equals(roundId, expectedAmmoId, StringComparison.OrdinalIgnoreCase))
        {
            Plugin.Log.LogInfo($"[CaliberPatch] Blocked round '{roundId}' from magazine '{magItem.id}' (expected '{expectedAmmoId}').");
            return false;
        }

        // 弹药盒兼容：旧存档里的弹药盒 itemType 仍为 Round，
        // 原版 LoadRound 只接受 target=Magazine，会直接跳过。
        // 这里手动完成装弹，让旧弹药盒也能把子弹装回去。
        if (AmmoBoxItemSystem.IsAmmoBoxId(magItem.id) && __instance.itemType != AmmoScript.AmmoItemType.Magazine)
        {
            if (ammo.itemType != AmmoScript.AmmoItemType.Round) return false;
            if (ammo.ammoType != __instance.ammoType) return false;
            if (__instance.rounds >= __instance.maxRounds) return false;

            __instance.rounds++;
            Sound.Play("gunloadshell", __instance.transform.position);
            UnityEngine.Object.Destroy(ammo.gameObject);
            Plugin.Log.LogInfo($"[CaliberPatch] Loaded round '{roundId}' into ammo box '{magItem.id}' (manual, target itemType={__instance.itemType}).");
            return false;
        }

        return true; // 口径匹配，放行原版逻辑
    }
}

// ===== AmmoScript.UnloadRound 补丁 =====

/// <summary>
/// 拦截 AmmoScript.UnloadRound - 从自定义弹匣退弹时生成正确的自定义子弹。
/// 原版逻辑硬编码 AmmoTypeToItem(Rifle) = "556round"，导致从AXMC弹匣退弹得到556子弹。
/// </summary>
[HarmonyPatch(typeof(AmmoScript), nameof(AmmoScript.UnloadRound))]
public static class AmmoUnloadRoundPatch
{
    [HarmonyPrefix]
    public static bool Prefix(AmmoScript __instance)
    {
        var magItem = __instance.GetComponent<Item>();
        if (magItem == null) return true;

        // 非自定义弹匣，放行原版逻辑
        var expectedAmmoId = CaliberRegistry.GetAmmoForMag(magItem.id);
        if (expectedAmmoId == null) return true;

        if (WeaponExecution.IsAvailable && WeaponExecution.IsMultiplayer)
        {
            if (!WeaponExecution.IsHost && !WeaponExecution.IsServer) return false;
            if (__instance.rounds <= 0) return false;
            var dropped = Utils.Create(expectedAmmoId, __instance.transform.position, 0f);
            if (dropped == null) return false;
            __instance.rounds--;
            dropped.AddComponent<FreshItemDrop>();
            Sound.Play("gunloadshell", __instance.transform.position);
            return false;
        }

        // ===== 多人：过滤 KrokMP 重放的"幽灵退弹" =====
        // KrokMP 会把远程玩家的 useAction 在本机重放（主机执行一次 + 其他客户端再中继一次），
        // 于是"退一发子弹"会被执行多次：子弹 1 发变 3 发、弹匣 rounds 被多扣一次，稳定可复制。
        // 只处理"该弹匣确实在本地玩家身上"的调用；远程重放直接吞掉（主机侧由 ur 消息权威处理）。
        // 单机 / 未装 KrokMP 时 ShouldApplyUseEffect 恒为 true，行为完全不变。
        if (WeaponExecution.IsMultiplayer
            && !WeaponExecution.ShouldApplyUseEffect(PlayerCamera.main?.body, magItem))
        {
            return false;
        }

        // 自定义弹匣：手动退弹生成正确子弹
        if (__instance.rounds > 0)
        {
            var body = PlayerCamera.main?.body;
            if (body != null)
            {
                // 主机或专用服务器（IsServer=true/IsHost=false）都是权威端，不能只认 IsHost（High）。
                if (WeaponExecution.IsMultiplayer && (WeaponExecution.IsHost || WeaponExecution.IsServer))
                {
                    // 主机/服务器：Utils.Create 走 CUCoreLib ItemRegistry + KrokMP 自动同步到客户端
                    var go = Utils.Create(expectedAmmoId, __instance.transform.position, 0f);
                    if (go != null) go.AddComponent<FreshItemDrop>();
                }
                // 纯客户端（IsMultiplayer && !IsHost && !IsServer）才上报；专用服务器不应被误判为客户端（High）。
                else if (WeaponExecution.IsMultiplayer && !WeaponExecution.IsHost && !WeaponExecution.IsServer)
                {
                    // 纯客户端：不本地创建（Instantiate 不同步会与服务器创建的重复），
                    // 上报服务器：服务器更新弹匣 rounds + Utils.Create 子弹同步回来。
                    // 上报失败（弹匣无网络 syncId / 通道不可用）时退回单机行为，避免子弹丢失。
                    bool reported = WeaponMpSync.ReportUnloadRound(magItem, __instance.rounds - 1,
                        expectedAmmoId, __instance.transform.position);
                    if (!reported)
                        SpawnCustomRound(expectedAmmoId, __instance.transform.position, body);
                }
                else
                {
                    SpawnCustomRound(expectedAmmoId, __instance.transform.position, body);
                }
                Sound.Play("gunloadshell", __instance.transform.position);
            }
            __instance.rounds--; // 主机=权威扣减；客户端=本地预测（服务器同步回来时一致）
        }

        return false; // 跳过原版方法
    }

    /// <summary>
    /// 生成自定义子弹物品。
    /// 单机模式：AutoPickUpItem 直接送入玩家背包。
    /// KrokMP 模式：FreshItemDrop 世界掉落（主机权威架构下 AutoPickUpItem 会将子弹送入主机背包）。
    /// </summary>
    private static void SpawnCustomRound(string ammoId, Vector3 position, Body body)
    {
        try
        {
            // 确定基础预制体
            var basePrefabId = ammoId switch
            {
                _ when ammoId == Ammo338UCWItemSystem.ItemKey    => Ammo338UCWItemSystem.BaseGameItemId,
                _ when ammoId == Ammo76251BPZItemSystem.ItemKey  => Ammo76251BPZItemSystem.BaseGameItemId,
                _ when ammoId == Ammo76239SPItemSystem.ItemKey   => Ammo76239SPItemSystem.BaseGameItemId,
                _ when ammoId == Ammo12g85ItemSystem.ItemKey     => Ammo12g85ItemSystem.BaseGameItemId,
                _ when ammoId == Ammo50CopperItemSystem.ItemKey  => Ammo50CopperItemSystem.BaseGameItemId,
                _ when ammoId == Ammo45FMJItemSystem.ItemKey     => Ammo45FMJItemSystem.BaseGameItemId,
                _ when ammoId == Ammo919PSOItemSystem.ItemKey    => Ammo919PSOItemSystem.BaseGameItemId,
                _ when ammoId == Ammo55645FMJItemSystem.ItemKey  => Ammo55645FMJItemSystem.BaseGameItemId,
                _ when ammoId == Ammo5728SB193ItemSystem.ItemKey => Ammo5728SB193ItemSystem.BaseGameItemId,
                _ when ammoId == Ammo939SP5ItemSystem.ItemKey    => Ammo939SP5ItemSystem.BaseGameItemId,
                _ => "556round",
            };

            var prefab = Resources.Load<GameObject>(basePrefabId);
            if (prefab == null)
            {
                Plugin.Log.LogWarning($"[CaliberPatch] Prefab '{basePrefabId}' not found for round '{ammoId}'.");
                return;
            }

            var go = UnityEngine.Object.Instantiate(prefab, position, Quaternion.identity);
            var newItem = go.GetComponent<Item>();
            if (newItem == null)
            {
                UnityEngine.Object.Destroy(go);
                return;
            }

            // 配置为自定义子弹
            var request = new MedicalGrantRequest(ammoId, ammoId, 1, "RoundUnload", basePrefabId);

            if (ammoId == Ammo338UCWItemSystem.ItemKey)
                Ammo338UCWItemSystem.ConfigureSpawnedItem(newItem, request);
            else if (ammoId == Ammo76251BPZItemSystem.ItemKey)
                Ammo76251BPZItemSystem.ConfigureSpawnedItem(newItem, request);
            else if (ammoId == Ammo76239SPItemSystem.ItemKey)
                Ammo76239SPItemSystem.ConfigureSpawnedItem(newItem, request);
            else if (ammoId == Ammo12g85ItemSystem.ItemKey)
                Ammo12g85ItemSystem.ConfigureSpawnedItem(newItem, request);
            else if (ammoId == Ammo50CopperItemSystem.ItemKey)
                Ammo50CopperItemSystem.ConfigureSpawnedItem(newItem, request);
            else if (ammoId == Ammo45FMJItemSystem.ItemKey)
                Ammo45FMJItemSystem.ConfigureSpawnedItem(newItem, request);
            else if (ammoId == Ammo919PSOItemSystem.ItemKey)
                Ammo919PSOItemSystem.ConfigureSpawnedItem(newItem, request);
            else if (ammoId == Ammo55645FMJItemSystem.ItemKey)
                Ammo55645FMJItemSystem.ConfigureSpawnedItem(newItem, request);
            else if (ammoId == Ammo5728SB193ItemSystem.ItemKey)
                Ammo5728SB193ItemSystem.ConfigureSpawnedItem(newItem, request);
            else if (ammoId == Ammo939SP5ItemSystem.ItemKey)
                Ammo939SP5ItemSystem.ConfigureSpawnedItem(newItem, request);

            // KrokMP 主机权威架构下，卸弹动作在主机执行，
            // AutoPickUpItem 会将子弹送入主机背包。
            // 改为世界掉落，让 KrokMP 正常同步，客户端手动拾取。
            if (WeaponExecution.IsMultiplayer)
            {
                go.AddComponent<FreshItemDrop>();
                Plugin.Log.LogInfo($"[CaliberPatch] Spawned custom round '{ammoId}' as world drop (KrokMP mode).");
            }
            else
            {
                body.AutoPickUpItem(newItem);
                Plugin.Log.LogInfo($"[CaliberPatch] Spawned custom round '{ammoId}' via AutoPickUpItem.");
            }
        }
        catch (Exception ex)
        {
            Plugin.Log.LogError($"[CaliberPatch] Failed to spawn custom round '{ammoId}': {ex}");
        }
    }
}

// ===== GunScript.LoadMag 弹药盒拦截补丁 =====

/// <summary>
/// 拦截 GunScript.LoadMag - 禁止将弹药盒插入枪械。
/// 弹药盒 itemType=Magazine（用于装/退弹和悬停显示剩余弹药），
/// 但它不是可插枪的弹匣，直接在入口处拦截。
/// </summary>
[HarmonyPatch(typeof(GunScript), nameof(GunScript.LoadMag))]
public static class GunLoadMagAmmoBoxBlockPatch
{
    [HarmonyPrefix]
    public static bool Prefix(GunScript __instance, AmmoScript ammo)
    {
        if (ammo == null) return true;
        var magItem = ammo.GetComponent<Item>();
        if (magItem == null) return true;

        if (AmmoBoxItemSystem.IsAmmoBoxId(magItem.id))
        {
            Plugin.Log.LogInfo($"[CaliberPatch] Blocked ammo box '{magItem.id}' from being inserted into a gun.");
            return false;
        }

        return true;
    }
}

// ===== Body.CanCombine 弹药盒拦截补丁 =====

/// <summary>
/// 拦截 Body.CanCombine - 枪 + 弹药盒不显示为可合并。
/// 与 GunLoadMagAmmoBoxBlockPatch 配合，让弹药盒成为"插不到枪上的弹匣"。
/// </summary>
[HarmonyPatch(typeof(Body), nameof(Body.CanCombine))]
public static class CanCombineAmmoBoxPatch
{
    [HarmonyPostfix]
    public static void Postfix(Item it1, Item it2, ref bool __result)
    {
        if (!__result) return;

        bool gunAndBox =
            (it1 != null && it1.GetComponent<GunScript>() != null && it2 != null && AmmoBoxItemSystem.IsAmmoBoxId(it2.id)) ||
            (it2 != null && it2.GetComponent<GunScript>() != null && it1 != null && AmmoBoxItemSystem.IsAmmoBoxId(it1.id));

        if (gunAndBox)
            __result = false;
    }
}

// ===== GunScript.Update 拉栓退膛补丁 =====


/// <summary>
/// 拦截 GunScript.Update - 拉栓退膛时弹出正确的自定义子弹。
/// 原版逻辑在拉栓时调用 AmmoScript.AmmoTypeToItem(ammoType) 获取预制体名，
/// 对 Rifle 类型硬编码返回 "556round"，导致从自定义枪拉栓退弹得到原版556子弹。
///
/// 策略：在 Prefix 中检测拉栓转换（!lastRacked && racked）且膛内有活弹时，
/// 提前弹出正确的自定义子弹并设 roundInChamber=Empty，让原版逻辑跳过退弹段。
/// </summary>
[HarmonyPatch(typeof(GunScript), nameof(GunScript.Update))]
public static class GunRackEjectPatch
{
    [HarmonyPrefix]
    public static void Prefix(GunScript __instance)
    {
        // 仅处理拉栓转换：lastRacked=false, racked=true
        if (__instance.lastRacked || !__instance.racked)
            return;

        // 仅有活弹时需要处理（0=Loaded, 1=Fired弹壳, 2=Empty）
        if ((int)__instance.roundInChamber != 0)
            return;

        // 检查是否为自定义枪
        var item = __instance.GetComponent<Item>();
        if (item == null) return;

        var caliber = CaliberRegistry.GetGunCaliber(item.id);
        if (caliber == null) return;

        // 查找该口径对应的自定义弹药
        string? customAmmoId = null;
        foreach (var kvp in CaliberRegistry.AmmoCalibers)
        {
            if (kvp.Value == caliber)
            {
                customAmmoId = kvp.Key;
                break;
            }
        }
        if (customAmmoId == null) return;

        // 确定基础预制体
        var basePrefabId = customAmmoId switch
        {
            _ when customAmmoId == Ammo338UCWItemSystem.ItemKey   => Ammo338UCWItemSystem.BaseGameItemId,
            _ when customAmmoId == Ammo76251BPZItemSystem.ItemKey => Ammo76251BPZItemSystem.BaseGameItemId,
            _ when customAmmoId == Ammo76239SPItemSystem.ItemKey  => Ammo76239SPItemSystem.BaseGameItemId,
            _ when customAmmoId == Ammo12g85ItemSystem.ItemKey    => Ammo12g85ItemSystem.BaseGameItemId,
            _ when customAmmoId == Ammo50CopperItemSystem.ItemKey => Ammo50CopperItemSystem.BaseGameItemId,
            _ when customAmmoId == Ammo45FMJItemSystem.ItemKey    => Ammo45FMJItemSystem.BaseGameItemId,
            _ when customAmmoId == Ammo919PSOItemSystem.ItemKey   => Ammo919PSOItemSystem.BaseGameItemId,
            _ when customAmmoId == Ammo55645FMJItemSystem.ItemKey => Ammo55645FMJItemSystem.BaseGameItemId,
            _ when customAmmoId == Ammo5728SB193ItemSystem.ItemKey => Ammo5728SB193ItemSystem.BaseGameItemId,
            _ when customAmmoId == Ammo939SP5ItemSystem.ItemKey    => Ammo939SP5ItemSystem.BaseGameItemId,
            _ => "556round",
        };

        try
        {
            var prefab = Resources.Load<GameObject>(basePrefabId);
            if (prefab == null)
            {
                Plugin.Log.LogWarning($"[CaliberPatch] Prefab '{basePrefabId}' not found for rack eject.");
                return;
            }

            var pos = __instance.transform.position;
            var rot = __instance.transform.rotation;
            var go = UnityEngine.Object.Instantiate(prefab, pos, rot);

            // 配置为自定义子弹
            var newItem = go.GetComponent<Item>();
            if (newItem != null)
            {
                var request = new MedicalGrantRequest(customAmmoId, customAmmoId, 1, "RackEject", basePrefabId);

                if (customAmmoId == Ammo338UCWItemSystem.ItemKey)
                    Ammo338UCWItemSystem.ConfigureSpawnedItem(newItem, request);
                else if (customAmmoId == Ammo76251BPZItemSystem.ItemKey)
                    Ammo76251BPZItemSystem.ConfigureSpawnedItem(newItem, request);
                else if (customAmmoId == Ammo76239SPItemSystem.ItemKey)
                    Ammo76239SPItemSystem.ConfigureSpawnedItem(newItem, request);
                else if (customAmmoId == Ammo12g85ItemSystem.ItemKey)
                    Ammo12g85ItemSystem.ConfigureSpawnedItem(newItem, request);
                else if (customAmmoId == Ammo50CopperItemSystem.ItemKey)
                    Ammo50CopperItemSystem.ConfigureSpawnedItem(newItem, request);
                else if (customAmmoId == Ammo45FMJItemSystem.ItemKey)
                    Ammo45FMJItemSystem.ConfigureSpawnedItem(newItem, request);
                else if (customAmmoId == Ammo919PSOItemSystem.ItemKey)
                    Ammo919PSOItemSystem.ConfigureSpawnedItem(newItem, request);
                else if (customAmmoId == Ammo55645FMJItemSystem.ItemKey)
                    Ammo55645FMJItemSystem.ConfigureSpawnedItem(newItem, request);
                else if (customAmmoId == Ammo5728SB193ItemSystem.ItemKey)
                    Ammo5728SB193ItemSystem.ConfigureSpawnedItem(newItem, request);
                else if (customAmmoId == Ammo939SP5ItemSystem.ItemKey)
                    Ammo939SP5ItemSystem.ConfigureSpawnedItem(newItem, request);
            }

            // 向上弹出（与原版一致：transform.up * 12）
            var rb = go.GetComponent<Rigidbody2D>();
            if (rb != null)
                rb.velocity = (Vector2)(__instance.transform.up * 12f);

            Plugin.Log.LogInfo($"[CaliberPatch] Ejected custom round '{customAmmoId}' from chamber rack.");
        }
        catch (Exception ex)
        {
            Plugin.Log.LogError($"[CaliberPatch] Failed to eject custom round '{customAmmoId}': {ex}");
        }

        // 设为 Empty(2) 让原版跳过退弹段
        __instance.roundInChamber = (GunScript.RoundInChamber)2;
    }
}
