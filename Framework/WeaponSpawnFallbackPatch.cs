using System;
using System.Collections.Generic;
using CUTarkovWeaponMod.Core;
using HarmonyLib;
using UnityEngine;

namespace CUTarkovWeaponMod.Framework;

/// <summary>
/// Utils.Create 的后备：CUCoreLib 的 Prefix 没有创建出武器物品时（例如客机 ItemRegistry 未就绪），
/// 从物品表里的原版预制体实例化并配置。
/// v3 W1：原来由医疗 mod 的 UtilsCreateFallbackPatch 顺带处理（武器 id 被写进医疗 mod 的字典），
/// 武器 mod 不再依赖医疗 mod 后由这里自己提供，逻辑与医疗 v0.5 一致。
/// </summary>
[HarmonyPatch(typeof(Utils), nameof(Utils.Create), typeof(string), typeof(Vector2), typeof(float))]
internal static class WeaponSpawnFallbackPatch
{
    [HarmonyPostfix]
    [HarmonyPriority(Priority.Low)]
    private static void Postfix(string id, Vector2 pos, float rot, ref GameObject __result)
    {
        if (__result != null || string.IsNullOrEmpty(id)) return;
        if (!WeaponPrefabs.TryGetPrefab(id, out var prefabName)) return;
        try
        {
            var prefab = Resources.Load<GameObject>(prefabName);
            if (prefab == null)
            {
                Plugin.Log.LogWarning($"[WeaponSpawnFallback] Base prefab '{prefabName}' not found for '{id}'.");
                return;
            }
            var go = UnityEngine.Object.Instantiate(prefab, pos, Quaternion.Euler(0f, 0f, rot));
            var item = go.GetComponent<Item>();
            if (item != null)
                WeaponItemRegistration.ConfigureWeaponItem(item, new WeaponGrantRequest(id, id, 1, "ConsoleSpawn", prefabName));
            go.SetActive(true);
            __result = go;
            Plugin.Log.LogInfo($"[WeaponSpawnFallback] Created '{id}' from prefab '{prefabName}'.");
        }
        catch (Exception ex)
        {
            Plugin.Log.LogWarning($"[WeaponSpawnFallback] Failed for '{id}': {ex.Message}");
        }
    }
}

/// <summary>
/// 把 219 个武器物品 id 加进控制台 spawn 命令的自动补全（CUCoreLib 已注入 ItemRegistry 物品，这里是补充）。
/// v3 W1：原来由医疗 mod 的 ConsoleRegisterSpawnEntitiesPatch 顺带处理。
/// </summary>
[HarmonyPatch(typeof(ConsoleScript), nameof(ConsoleScript.RegisterSpawnEntities))]
internal static class WeaponConsoleAutofillPatch
{
    [HarmonyPostfix]
    private static void Postfix(ConsoleScript __instance)
    {
        try
        {
            if (AccessTools.Field(typeof(ConsoleScript), "Commands")?.GetValue(__instance) is not List<Command> commands) return;
            Command? spawn = null;
            foreach (var cmd in commands)
                if (string.Equals(cmd.name, "spawn", StringComparison.OrdinalIgnoreCase)) { spawn = cmd; break; }
            if (spawn == null) return;

            spawn.argAutofill ??= new Dictionary<int, List<string>>();
            if (!spawn.argAutofill.TryGetValue(0, out var candidates))
                spawn.argAutofill[0] = candidates = new List<string>();
            int added = 0;
            foreach (var id in WeaponItems.Ids)
                if (!candidates.Contains(id)) { candidates.Add(id); added++; }
            Plugin.Log.LogInfo($"[WeaponConsole] Added {added} weapon items to spawn autofill.");
        }
        catch (Exception ex)
        {
            Plugin.Log.LogWarning($"[WeaponConsole] RegisterSpawnEntities postfix failed: {ex.Message}");
        }
    }
}
