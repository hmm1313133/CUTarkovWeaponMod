using CUTarkovWeaponMod.Core;
using System;
using HarmonyLib;
using UnityEngine;

namespace CUTarkovWeaponMod.Framework;

/// <summary>
/// 正式版守卫（GuardScript）死亡掉落兼容层。
///
/// 正式版 `GuardScript.Die()` 直接：
///   Utils.Create("pistol", ...) / Utils.Create("smallmagazine", ...)
/// 而这两件原版物品被 VanillaBlockPatch 拦截（返回 null）→ 守卫死亡时报空引用、且不掉枪。
///
/// 这里在 Die() 执行期间接管这两个 id：
/// - pistol       → 按权重抽一把模组武器（85% 手枪 / 15% 长枪），返回完整配置后的物件；
/// - smallmagazine → 返回与该枪匹配的模组弹匣。
/// 守卫随后设置的 hasMag / roundsInMag / roundInChamber 会覆盖我们的初始值，属于预期行为。
/// </summary>
[HarmonyPatch(typeof(GuardScript), nameof(GuardScript.Die))]
public static class GuardLoadoutPatch
{
    [HarmonyPrefix]
    private static void Prefix() => GuardLoadout.BeginDie();

    [HarmonyFinalizer]
    private static void Finalizer() => GuardLoadout.EndDie();

    [HarmonyPostfix]
    private static void Postfix(GuardScript __instance) => GuardLoadout.NormalizeDroppedGun(__instance);
}

internal static class GuardLoadout
{
    // 手枪池（守卫掉落的主体）
    private static readonly (string id, int weight)[] PistolPool =
    {
        ("glock17", 45),
        ("usp", 35),
        ("deagle", 20),
    };

    // 长枪池（小概率）
    private static readonly (string id, int weight)[] LongGunPool =
    {
        ("akm", 30),
        ("m4a1", 30),
        ("sks", 20),
        ("p90", 20),
    };

    private const int PistolChancePercent = 85;

    private static int _dieDepth;
    private static string? _lastGunId;

    internal static bool InDie => _dieDepth > 0;

    internal static void BeginDie() => _dieDepth++;

    internal static void EndDie()
    {
        if (_dieDepth > 0) _dieDepth--;
    }

    /// <summary>守卫死亡时替换 "pistol" 的生成。</summary>
    internal static GameObject? SpawnGun(Vector2 pos, float rot)
    {
        // W4（审计 L9）：守卫掉落只由权威端执行。客户端本地 Utils.Create 没有网络对象，
        // 会变成错误物品 / 重复掉落；这里直接不生成，由主机的掉落经 Together 同步回来。
        if (WeaponExecution.IsMultiplayer && !WeaponExecution.IsAuthority)
        {
            Plugin.Log.LogWarning("[GuardDrop] Client skipped guard gun drop (server-authoritative).");
            return null;
        }

        string gunId = PickWeapon();
        _lastGunId = gunId;

        try
        {
            var go = Utils.Create(gunId, pos, rot);
            if (go == null)
            {
                Plugin.Log.LogWarning($"[GuardDrop] Utils.Create('{gunId}') returned null.");
                return null;
            }

            var item = go.GetComponent<Item>();
            if (item != null)
            {
                Configure(item, gunId);

                // 弹匣供弹的枪：写入默认弹匣 id，保证检视/瞄准/换弹按正确容量计算。
                var gun = item.GetComponent<GunScript>();
                if (gun != null && gun.feedType == GunScript.FeedType.Mag)
                {
                    var holder = item.GetComponent<GunAttachmentHolder>()
                                 ?? item.gameObject.AddComponent<GunAttachmentHolder>();
                    var magId = GunLoadMagPatch.GetDefaultMagId(gunId);
                    if (!string.IsNullOrEmpty(magId)) holder.currentMagId = magId!;
                }
            }

            if (go.GetComponent<FreshItemDrop>() == null)
                go.AddComponent<FreshItemDrop>();

            if (Plugin.VerboseLootLog)
                Plugin.Log.LogInfo($"[GuardDrop] Guard died, dropping '{gunId}'.");
            return go;
        }
        catch (Exception ex)
        {
            Plugin.Log.LogWarning($"[GuardDrop] SpawnGun('{gunId}') failed: {ex.Message}");
            return null;
        }
    }

    /// <summary>守卫死亡时替换 "smallmagazine" 的生成。</summary>
    internal static GameObject? SpawnMag(Vector2 pos, float rot)
    {
        if (WeaponExecution.IsMultiplayer && !WeaponExecution.IsAuthority)
        {
            Plugin.Log.LogWarning("[GuardDrop] Client skipped guard magazine drop (server-authoritative).");
            return null;
        }

        string magId = (!string.IsNullOrEmpty(_lastGunId)
                            ? GunLoadMagPatch.GetDefaultMagId(_lastGunId!)
                            : null)
                       ?? "glock17_mag";

        try
        {
            var go = Utils.Create(magId, pos, rot);
            if (go == null) return null;

            var item = go.GetComponent<Item>();
            if (item != null) Configure(item, magId);

            if (go.GetComponent<FreshItemDrop>() == null)
                go.AddComponent<FreshItemDrop>();

            if (Plugin.VerboseLootLog)
                Plugin.Log.LogInfo($"[GuardDrop] Guard dropped magazine '{magId}'.");
            return go;
        }
        catch (Exception ex)
        {
            Plugin.Log.LogWarning($"[GuardDrop] SpawnMag('{magId}') failed: {ex.Message}");
            return null;
        }
    }

    /// <summary>守卫写完 GunScript 字段后，修正"没有弹匣却仍带 currentMagId"的不一致。</summary>
    internal static void NormalizeDroppedGun(GuardScript guard)
    {
        try
        {
            if (guard == null || guard.gunSpawn == null) return;

            var item = guard.gunSpawn.GetComponentInChildren<Item>();
            if (item == null) return;

            var gun = item.GetComponent<GunScript>();
            var holder = item.GetComponent<GunAttachmentHolder>();
            if (gun == null || holder == null) return;

            if (!gun.hasMag)
            {
                holder.currentMagId = "";
                holder.attachmentIds?.Clear();
            }
        }
        catch (Exception ex)
        {
            // 掉落物的状态修正失败不影响守卫流程。
            // 禁止空 catch，失败必须留痕。
            Plugin.Log?.LogDebug($"[GuardLoadout] NormalizeDroppedGun ignored: {ex.Message}");
        }
    }

    private static void Configure(Item item, string itemId)
    {
        if (!WeaponPrefabs.TryGetPrefab(itemId, out var prefabName))
            return;

        var request = new WeaponGrantRequest(itemId, itemId, 1, "GuardDrop", prefabName);
        if (!WeaponItemRegistration.ConfigureWeaponItem(item, request))
        {
            item.id = request.ItemKey;
            item.SetCondition(1f);
        }
    }

    private static string PickWeapon()
    {
        bool pistol = UnityEngine.Random.Range(0, 100) < PistolChancePercent;
        return PickWeighted(pistol ? PistolPool : LongGunPool);
    }

    private static string PickWeighted((string id, int weight)[] table)
    {
        int total = 0;
        foreach (var (_, w) in table) total += w;

        int roll = UnityEngine.Random.Range(1, total + 1);
        int acc = 0;
        foreach (var (id, w) in table)
        {
            acc += w;
            if (roll <= acc) return id;
        }
        return table[0].id;
    }
}
