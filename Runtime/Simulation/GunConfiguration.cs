using System;
using CUTarkovWeaponMod.Core;
using CUTarkovWeaponMod.Core.Defs;
using CUTarkovWeaponMod.Framework;
using CUTarkovWeaponMod.Runtime.Presentation;
using UnityEngine;

namespace CUTarkovWeaponMod.Runtime.Simulation;

/// <summary>
/// 枪械生成配置：GunScript 数值 + 音效 + 贴图 + 枪管偏移。
/// 数值与 CUCoreLib 官方 ApplyGunProperties 一致，但仍在配置器里写一次：
/// 枪械要在控制台生成、世界掉落、读档恢复等多条路径上工作，不能只依赖模板。
/// </summary>
public static class GunConfiguration
{
    public static void Apply(GunDef def, Item item)
    {
        if (item == null) return;
        item.id = def.Id;
        item.SetCondition(1f);

        var gun = item.GetComponent<GunScript>();
        if (gun != null)
        {
            gun.magCapacity = def.MagCapacity;
            gun.roundsInMag = 0;
            gun.knockBack = def.KnockBack;
            gun.animalDamage = def.AnimalDamage;
            gun.structureDamage = def.StructureDamage;
            gun.loudness = def.Loudness;
            gun.shotsPerFire = def.ShotsPerFire;
            gun.verticalSpread = def.VerticalSpread;
            gun.conditionLossPerShot = def.ConditionLossPerShot;
            gun.desiredGasTime = def.DesiredGasTime;
            if (def.FiringMode is { } mode) gun.firingMode = (GunScript.FiringMode)mode;
            gun.ammoType = AmmoConfiguration.ParseAmmoType(def.AmmoType);
            if (def.DirectFeed) gun.feedType = GunScript.FeedType.Direct;

            var fireSound = GunVisuals.FireSound(def.Id);
            if (fireSound != null) gun.fireSound = fireSound;
            var rackSound = GunVisuals.RackSound(def.Id);
            if (rackSound != null) gun.customRack = rackSound;
            var unrackSound = GunVisuals.UnrackSound(def.Id);
            if (unrackSound != null) gun.customUnrack = unrackSound;

            var icon = GunVisuals.BaseIcon(def.Id);
            var noMagIcon = GunVisuals.NoMagIcon(def.Id);
            if (icon != null)
            {
                gun.normalSprite = icon;
                gun.rackedSprite = icon;
                gun.normalSpriteNoMag = noMagIcon ?? icon;
                gun.rackedSpriteNoMag = noMagIcon ?? icon;

                var sr = item.GetComponent<SpriteRenderer>();
                if (sr != null) sr.sprite = icon;
            }

            // 手枪克隆自原版 pistol prefab，会继承一个纯装饰的红色激光子物体（实机 2026-12-11）。
            if (string.Equals(def.TemplateId, "pistol", StringComparison.OrdinalIgnoreCase))
                InheritedLaserCleanup.Remove(item);

            if (def.BarrelOffsetX is { } barrelX)
            {
                GunBarrelOffset.Apply(item, gun,
                    new Vector3(barrelX, 0f, 0f), new Vector3(def.MuzzleOffsetX, 0f, 0f));
            }

            PreloadSilencedSound(def);

            // 联机：Together 的 TrackerGunScript 在 GunScript.Start 时把 og.shotsPerFire 搬进
            // 自己的缓存并清 0，开火由 Together 的 Postfix 发射。模板预创建 / 读档恢复的枪
            // 在 Start 之后才被二次配置，必须把 tracker 缓存同步过来，否则原版与 tracker
            // 各持一份不同的值（实机：shotsPerFire=0 与双弹道）。
            if (WeaponExecution.IsMultiplayer)
                Runtime.Compat.TogetherGunTracker.HandoffShotsPerFire(gun, def.ShotsPerFire);

            // 临时诊断：确认配置实际写入值与 tracker 缓存是否一致。
            WeaponLog.Info($"[GunConfiguration] '{def.Id}' configured: shotsPerFire={gun.shotsPerFire} " +
                           $"(def={def.ShotsPerFire}) tracker={Runtime.Compat.TogetherGunTracker.ReadTrackedShotsPerFire(gun)?.ToString() ?? "<none>"} " +
                           $"magCapacity={gun.magCapacity} firingMode={gun.firingMode} knockBack={gun.knockBack}");
        }
        else
        {
            WeaponLog.Warn($"[GunConfiguration] GunScript missing on '{def.Id}' (template={def.TemplateId}).");
        }

        if (def.UsesSksAttachmentVisuals) ApplySksDefaults(item);
    }

    /// <summary>SKS：默认自带 10 发弹仓改件，改枪面板左栏显示并可卸下。</summary>
    private static void ApplySksDefaults(Item item)
    {
        var holder = item.GetComponent<GunAttachmentHolder>();
        if (holder == null) holder = item.gameObject.AddComponent<GunAttachmentHolder>();
        if (!holder.attachmentIds.Contains("sks_integral_mag"))
            holder.attachmentIds.Add("sks_integral_mag");
    }

    private static float _nextKnockBackLogTime;

    /// <summary>
    /// 开火前校正后坐力：实例若没走过配置器（模板克隆以外的创建路径 / 联机镜像），
    /// knockBack 可能仍是 prefab 默认值；配件倍率在 FireEffectsPatch 里是「临时改写 + Finalizer 还原」，
    /// 还原失败同样会留下漂移。实机 2026-12-11 反馈「枪械没有后坐力」，
    /// 这里按定义值兜底，并节流记一条 Warn 便于下一局判定真因。
    /// </summary>
    public static void EnsureKnockBack(Item item, GunScript gun)
    {
        if (item == null || gun == null) return;
        if (!WeaponItemDefs.TryGet(item.id, out var entry) || entry.Gun == null) return;

        float expected = entry.Gun.KnockBack;
        if (expected <= 0f) return;
        if (Mathf.Approximately(gun.knockBack, expected)) return;

        if (Time.unscaledTime >= _nextKnockBackLogTime)
        {
            _nextKnockBackLogTime = Time.unscaledTime + 5f;
            WeaponLog.Warn($"[GunConfiguration] '{item.id}' knockBack {gun.knockBack} -> {expected} (runtime repair at fire).");
        }
        gun.knockBack = expected;
    }

    /// <summary>AXMC / AKM 的消音音效预载（旧 ConfigureSpawnedItem 里的附带调用）。</summary>
    private static void PreloadSilencedSound(GunDef def)
    {
        if (def.PreloadSilencedSound == "axmc") SuppressorSystem.TryLoadAxmcSilencedSound();
        else if (def.PreloadSilencedSound == "akm") SuppressorSystem.TryLoadSilencedSound();
    }
}

/// <summary>
/// 枪械模板字段补齐：与弹药同一原因（旧代码克隆原版 ItemInfo）。
/// useAction 必须复制原版枪的回调，否则左键不会设置 triggerPressed
/// （旧 ConfigureNetworkItem 里也有一份兜底复制）。
/// </summary>
public static class GunTemplateFields
{
    public static void Apply()
    {
        if (Item.GlobalItems == null) return;

        foreach (var def in GunDefs.All)
        {
            try
            {
                if (!Item.GlobalItems.TryGetValue(def.Id, out var info) || info == null) continue;
                if (Item.GlobalItems.TryGetValue(def.TemplateId, out var source) && source != null)
                {
                    info.category = source.category;
                    info.slotRotation = source.slotRotation;
                    info.rotSpeed = source.rotSpeed;
                    info.combineable = source.combineable;
                    info.useAction = source.useAction;
                    info.useLimbAction = null;
                }
                else
                {
                    // 旧 CreateFallbackItemInfo。
                    info.category = "utility";
                    info.slotRotation = -90f;
                    info.combineable = true;
                }
            }
            catch (Exception ex)
            {
                WeaponLog.Warn($"[GunTemplateFields] '{def.Id}' failed: {ex.Message}");
            }
        }
    }
}
