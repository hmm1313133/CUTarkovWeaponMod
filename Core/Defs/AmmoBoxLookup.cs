using System;
using System.Collections.Generic;
using System.Linq;

namespace CUTarkovWeaponMod.Core.Defs;

/// <summary>弹药相关查询：弹盒判定、子弹模板 id（取代已删除的 AmmoBoxItemSystem / Ammo*ItemSystem）。</summary>
public static class AmmoBoxLookup
{
    private static readonly HashSet<string> BoxIds =
        new(AmmoBoxDefs.All.Select(b => b.Id), StringComparer.OrdinalIgnoreCase);

    private static readonly Dictionary<string, AmmoRoundDef> Rounds =
        AmmoRoundDefs.All.ToDictionary(r => r.Id, StringComparer.OrdinalIgnoreCase);

    /// <summary>是否为弹药盒（旧 AmmoBoxItemSystem.IsAmmoBoxId）。</summary>
    public static bool IsAmmoBox(string id) => !string.IsNullOrEmpty(id) && BoxIds.Contains(id);

    private static readonly Dictionary<string, int> MagCapacities =
        MagazineDefs.All.ToDictionary(m => m.Id, m => m.MaxRounds, StringComparer.OrdinalIgnoreCase);

    /// <summary>SKS 自带弹仓容量（GunScript.MagCapacity，非弹匣物品）。</summary>
    public const int SksBaseCapacity = 10;

    /// <summary>SKS-A5 弹匣容量（SuppressorSystem / WeaponMpSync 的直引用）。</summary>
    public const int SksA5MagCapacity = 20;

    /// <summary>弹匣容量（旧 GunMagPatch.GetMagCapacity 的 17 个 if）。</summary>
    public static bool TryGetMagCapacity(string magId, out int capacity) =>
        MagCapacities.TryGetValue(magId ?? "", out capacity);

    /// <summary>子弹的原版 prefab：12g85 用 12gauge，其余 556round；未知 id 回退 556round。</summary>
    public static string RoundTemplateId(string id) =>
        !string.IsNullOrEmpty(id) && Rounds.TryGetValue(id, out var def) ? def.TemplateId : "556round";
}
