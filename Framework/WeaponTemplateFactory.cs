using CUTarkovWeaponMod.Core;
using System;
using System.Collections.Generic;
using CUCoreLib.Helpers;
using CUTarkovMedicalMod.Framework;
using HarmonyLib;
using UnityEngine;

namespace CUTarkovWeaponMod.Framework;

[HarmonyPatch]
internal static class WeaponTemplateFactory
{
    private static readonly Dictionary<string, GameObject> Templates = new(StringComparer.OrdinalIgnoreCase);
    private static GameObject? _root;

    private static IEnumerable<System.Reflection.MethodBase> TargetMethods()
    {
        yield return AccessTools.Method(typeof(CustomInstantiate), nameof(CustomInstantiate.GetOrCreateTemplate));
        yield return AccessTools.Method(typeof(CustomInstantiate), nameof(CustomInstantiate.ResolvePrefab));
    }

    internal static void Invalidate()
    {
        foreach (var template in Templates.Values)
            if (template != null) UnityEngine.Object.Destroy(template);
        Templates.Clear();
    }

    private static bool Prefix(string id, ref GameObject __result)
    {
        if (string.IsNullOrEmpty(id) || !WeaponItemRegistration.IsWeaponItem(id)) return true;
        if (Templates.TryGetValue(id, out var existing) && existing != null)
        {
            __result = existing;
            return false;
        }
        if (!ConsoleSpawnPatch.CustomItemPrefabs.TryGetValue(id, out var prefabId)) return true;
        var prefab = VanillaPrefabFallback.Load(prefabId, out var usedId);
        if (prefab == null) throw new InvalidOperationException($"Weapon base prefab unavailable: {id}/{prefabId}");
        if (_root == null)
        {
            _root = new GameObject("CUTarkovWeaponTemplates");
            _root.SetActive(false);
            UnityEngine.Object.DontDestroyOnLoad(_root);
        }
        bool previousSetup = CustomSpawnPatch.InTemplateSetup;
        CustomSpawnPatch.InTemplateSetup = true;
        GameObject? template = null;
        try
        {
            template = UnityEngine.Object.Instantiate(prefab, _root.transform, false);
            template.SetActive(false);
            template.name = id;
            var item = template.GetComponent<Item>();
            if (item == null) throw new InvalidOperationException($"Weapon template has no Item: {id}");
            item.id = id;
            // 新版事实：v1.0.2 的 Item.Stats 是计算属性 => GetItem(id)，没有 <Stats>k__BackingField，
            // 原反射写入恒为 no-op（对应医疗 CHANGELOG_v0.5.0.md:31 删除同名反射）。
            WeaponItemRegistration.ConfigureWeaponItem(item, new WeaponGrantRequest(id, id, 1, "TemplateSetup", usedId));
            if (template.GetComponent<GunScript>() != null && template.GetComponent<GunAttachmentHolder>() == null)
                template.AddComponent<GunAttachmentHolder>();
            Templates[id] = template;
            __result = template;
            return false;
        }
        catch
        {
            if (template != null) UnityEngine.Object.Destroy(template);
            throw;
        }
        finally
        {
            CustomSpawnPatch.InTemplateSetup = previousSetup;
        }
    }
}
