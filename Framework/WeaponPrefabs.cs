using System;
using CUTarkovWeaponMod.Core;
using UnityEngine;

namespace CUTarkovWeaponMod.Framework;

/// <summary>
/// 武器物品的 id → 原版预制体映射与生成入口，全部从单一物品表 <see cref="WeaponItems"/> 派生。
/// v3 W1：取代借用医疗 mod 的 ConsoleSpawnPatch.CustomItemPrefabs / TrySpawnCustomItem，
/// 武器 mod 不再需要医疗 mod 才能运行。
/// </summary>
internal static class WeaponPrefabs
{
    /// <summary>武器物品的原版预制体 id（物品表 Prefab 列）。不是武器物品时返回 false。</summary>
    public static bool TryGetPrefab(string itemId, out string prefabName)
    {
        prefabName = "";
        if (string.IsNullOrEmpty(itemId) || !WeaponItems.TryGet(itemId, out var spec) || string.IsNullOrEmpty(spec.Prefab))
            return false;
        prefabName = spec.Prefab;
        return true;
    }

    public static bool IsWeaponItem(string itemId) => TryGetPrefab(itemId, out _);

    /// <summary>
    /// 在本机玩家旁边生成一个武器物品（调试 / weapontest 用，与医疗 v0.5 TrySpawnCustomItem 的步骤相同：
    /// 加载原版预制体 → 实例化 → 按 id 配置 → 放到玩家右侧 0.5 → 标记为新掉落）。
    /// 不经过 Utils.Create，联机时不会同步。
    /// </summary>
    public static bool TrySpawnNearPlayer(string itemId)
    {
        if (!TryGetPrefab(itemId, out var prefabName)) return false;
        try
        {
            var body = WorldGeneration.world?.body;
            if (body == null)
            {
                Plugin.Log.LogWarning("[WeaponPrefabs] No body found.");
                return false;
            }
            var prefab = Resources.Load<GameObject>(prefabName);
            if (prefab == null)
            {
                Plugin.Log.LogWarning($"[WeaponPrefabs] Prefab '{prefabName}' not found for '{itemId}'.");
                return false;
            }
            var go = UnityEngine.Object.Instantiate(prefab);
            var item = go.GetComponent<Item>();
            if (item == null)
            {
                UnityEngine.Object.Destroy(go);
                return false;
            }
            WeaponItemRegistration.ConfigureWeaponItem(item, new WeaponGrantRequest(itemId, itemId, 1, "ConsoleSpawn", prefabName));
            go.transform.position = body.transform.position + new Vector3(0.5f, 0f, 0f);
            go.AddComponent<FreshItemDrop>();
            Plugin.Log.LogInfo($"[WeaponPrefabs] Spawned '{itemId}' at {go.transform.position}.");
            return true;
        }
        catch (Exception ex)
        {
            Plugin.Log.LogWarning($"[WeaponPrefabs] Failed to spawn '{itemId}': {ex.Message}");
            return false;
        }
    }
}
