using CUTarkovWeaponMod.Core;
using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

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
        { "axmc",   "338lm"   },
        { "dvl10",  "762x51"  },
        { "sks",    "762x39"  },
        { "mp133",  "12g"     },
        { "mp153",  "12g"     },
        { "akm",    "762x39"  },
        { "deagle", "50ae"    },
        { "glock17", "9x19"    },
        { "m4a1",    "556x45"  },
        { "p90",      "5728"    },
        { "ump45",    "45acp"   },
        { "rpd",      "762x39"  },
        { "usp",      "45acp"   },
        { "vss",      "9x39"    },
        { "aa12",     "12g"     },
    };

    // === 弹药 (Round) ItemKey -> 口径 ===
    public static readonly Dictionary<string, string> AmmoCalibers = new(StringComparer.OrdinalIgnoreCase)
    {
        { "338ucw",    "338lm"   },
        { "76251bpz",  "762x51"  },
        { "76239sp",   "762x39"  },
        { "12g85",     "12g"     },
        { "50copper",  "50ae"    },
        { "45fmj",     "45acp"   },
        { "919pso",    "9x19"    },
        { "55645fmj",  "556x45"  },
        { "5728sb193", "5728"    },
        { "939sp5",    "9x39"    },
    };

    // === 自定义弹匣 ItemKey -> 对应弹药 (Round) ItemKey ===
    public static readonly Dictionary<string, string> MagToAmmoMap = new(StringComparer.OrdinalIgnoreCase)
    {
        { "axmc_mag",  "338ucw"   },
        { "dvl10_mag", "76251bpz" },
        { "akm_mag",   "76239sp"  },
        { "x47mag",   "76239sp"  },
        { "deagle_mag", "50copper" },
        { "glock17_mag", "919pso" },
    // 格洛克加长弹匣（33 发 / 50 发弹鼓）：同为 9x19，必须登记，
    // 否则 AmmoLoadRoundPatch 会放行 vanilla 的"仅查 ammoType=Pistol"逻辑 →
    // 可以把 .45 ACP / .50 AE 压进 9x19 弹匣；退弹时也会走原版硬编码 9mmround（被封禁）而拿不到子弹。
    { "bigstick_mag", "919pso" },
    { "g50_mag", "919pso" },
        { "m4a1_mag",   "55645fmj" },
        { "mag560", "55645fmj" },
        { "p90_mag",     "5728sb193" },
        { "ump45_mag",   "45fmj" },
        { "rpd_mag",     "76239sp" },
        { "usp_mag",      "45fmj" },
        { "vss_mag",      "939sp5" },
        { "aa12_mag",     "12g85" },
        { "sks_a5_mag",    "76239sp" },
        // 弹药盒：退弹/装弹时使用正确的自定义弹药
        { "box_338ucw",     "338ucw" },
        { "box_76251bpz",   "76251bpz" },
        { "box_50copper",   "50copper" },
        { "box_12g85",      "12g85" },
        { "box_76239sp",    "76239sp" },
        { "box_55645fmj",   "55645fmj" },
        { "box_939sp5",     "939sp5" },
        { "box_45fmj",      "45fmj" },
        { "box_919pso",     "919pso" },
        { "box_5728sb193",  "5728sb193" },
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
        if (Core.Defs.AmmoBoxLookup.IsAmmoBox(magItem.id) && __instance.itemType != AmmoScript.AmmoItemType.Magazine)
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
            // 表现只在本机操作者机器上播放：远端玩家的退弹在主机上重放时不得出声。
            bool localOperator = WeaponExecution.ShouldApplyUseEffect(PlayerCamera.main?.body!, magItem);
            if (!WeaponExecution.IsHost && !WeaponExecution.IsServer)
            {
                // 客户端：不本地扣弹、不本地造物（主机权威），只在本机操作者机器上播表现。
                if (localOperator) Sound.Play("gunloadshell", __instance.transform.position);
                return false;
            }
            if (__instance.rounds <= 0) return false;
            var dropped = Utils.Create(expectedAmmoId, __instance.transform.position, 0f);
            if (dropped == null) return false;
            __instance.rounds--;
            dropped.AddComponent<FreshItemDrop>();
            if (localOperator) Sound.Play("gunloadshell", __instance.transform.position);
            return false;
        }

        // ===== 多人：过滤 KrokMP 重放的"幽灵退弹" =====
        // KrokMP 会把远程玩家的 useAction 在本机重放（主机执行一次 + 其他客户端再中继一次），
        // 于是"退一发子弹"会被执行多次：子弹 1 发变 3 发、弹匣 rounds 被多扣一次，稳定可复制。
        // 只处理"该弹匣确实在本地玩家身上"的调用；远程重放直接吞掉（主机侧由 ur 消息权威处理）。
        // 单机 / 未装 KrokMP 时 ShouldApplyUseEffect 恒为 true，行为完全不变。
        if (WeaponExecution.IsMultiplayer
            && !WeaponExecution.ShouldApplyUseEffect(PlayerCamera.main?.body!, magItem))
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
            // v3 W2：子弹 prefab 与配置都走数据定义，不再逐个调用 Ammo*ItemSystem。
            var basePrefabId = Core.Defs.AmmoBoxLookup.RoundTemplateId(ammoId);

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
            var request = new WeaponGrantRequest(ammoId, ammoId, 1, "RoundUnload", basePrefabId);

            Runtime.Simulation.ItemDefinitionConfiguration.TryConfigure(newItem, ammoId);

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

        if (Core.Defs.AmmoBoxLookup.IsAmmoBox(magItem.id))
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
            (it1 != null && it1.GetComponent<GunScript>() != null && it2 != null && Core.Defs.AmmoBoxLookup.IsAmmoBox(it2.id)) ||
            (it2 != null && it2.GetComponent<GunScript>() != null && it1 != null && Core.Defs.AmmoBoxLookup.IsAmmoBox(it1.id));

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

        // W4：联机下退膛子弹只由主机生成（客户端本地 Instantiate 没有网络对象）。
        if (WeaponExecution.IsMultiplayer)
        {
            __instance.roundInChamber = (GunScript.RoundInChamber)2; // 让原版跳过退弹段
            if (!WeaponExecution.IsAuthority)
            {
                if (!WeaponMpSync.ReportRackEject(item, customAmmoId, __instance.transform.position))
                    Plugin.Log.LogWarning($"[CaliberPatch] Rack eject report failed for '{item.id}'.");
                return;
            }
            var networkGo = Utils.Create(customAmmoId, __instance.transform.position, 0f);
            if (networkGo != null) networkGo.AddComponent<FreshItemDrop>();
            Plugin.Log.LogInfo($"[CaliberPatch] Server spawned rack-eject round '{customAmmoId}' for '{item.id}'.");
            return;
        }

        // v3 W2：prefab 由弹药定义表决定。
        var basePrefabId = Core.Defs.AmmoBoxLookup.RoundTemplateId(customAmmoId);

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
                var request = new WeaponGrantRequest(customAmmoId, customAmmoId, 1, "RackEject", basePrefabId);

                Runtime.Simulation.ItemDefinitionConfiguration.TryConfigure(newItem, customAmmoId);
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
