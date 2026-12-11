using System;
using CUTarkovWeaponMod.Core;
using CUTarkovWeaponMod.Core.Defs;
using UnityEngine;

namespace CUTarkovWeaponMod.Runtime.Simulation;

/// <summary>
/// 弹匣 / 子弹 / 弹盒的生成配置，取代 37 份逐字复制的 ConfigureSpawnedItem。
/// AmmoScript 字段与旧代码一致：弹匣空装、子弹 1 发、弹盒满盒。
/// 图标不在这里写：弹匣 / 子弹走 WeaponAssets 归一化 PPU（与旧 ResolveIcon 一致，见附录 A），
/// 弹盒走 AmmoBoxDef.IconPpu 的显式 16（v2.1.0 手写值），由 ItemDefinitionConfiguration 统一取世界图标。
/// </summary>
public static class AmmoConfiguration
{
    public static void Apply(WeaponItemDefs.Entry entry, Item item)
    {
        if (item == null) return;
        item.id = entry.Id;
        item.SetCondition(1f);

        var ammo = item.GetComponent<AmmoScript>();
        if (ammo != null)
        {
            if (entry.Magazine is { } mag)
            {
                ammo.itemType = AmmoScript.AmmoItemType.Magazine;
                ammo.ammoType = ParseAmmoType(mag.AmmoType);
                ammo.maxRounds = mag.MaxRounds;
                ammo.rounds = 0; // 空弹匣，世界生成时由 CustomSpawnPatch 随机装弹
            }
            else if (entry.AmmoRound is { } round)
            {
                ammo.itemType = AmmoScript.AmmoItemType.Round;
                ammo.ammoType = ParseAmmoType(round.AmmoType);
                ammo.maxRounds = 1;
                ammo.rounds = 1;
            }
            else if (entry.AmmoBox is { } box)
            {
                ammo.itemType = AmmoScript.AmmoItemType.Magazine;
                ammo.ammoType = ParseAmmoType(box.AmmoType);
                ammo.maxRounds = box.Capacity;
                ammo.rounds = box.Capacity; // 满盒
            }
        }
        else
        {
            WeaponLog.Warn($"[AmmoConfiguration] AmmoScript missing on '{entry.Id}' " +
                           "(template must be riflemagazine/556round/12gauge/boxof12gauge).");
        }
    }

    public static GunScript.AmmoType ParseAmmoType(string id) => id switch
    {
        AmmoTypes.Pistol => GunScript.AmmoType.Pistol,
        AmmoTypes.Shotgun => GunScript.AmmoType.Shotgun,
        _ => GunScript.AmmoType.Rifle,
    };
}
