// ============================================================================
// v3 W3：Awake 一次性官方注册全部 219 项。
//
// 取代旧链路里的三段式注册（Awake 空壳 → SetupItems Postfix 删除重建 →
// OnItemsSetup 反射拷贝 + 约 100 个 if 分支补图标）。这里直接构造**完整**
// CustomItemInfo：真实数值、tags、可穿戴槽位、容器、WornSprite、useAction，
// 再用 ItemRegistry.Register(id, info, icon, frequency) 一次进表。
//
// 保留不动的部分及原因：
//  - WeaponTemplateFactory：CUCoreLib 1.1 的 CustomInstantiate.ChooseTemplateId
//    只认识 Gun/Container/Battery/Liquid，食物和钥匙卡会落到 bandage 模板，
//    必须用本 mod 的 prefab 表建模板（docs/REWRITE_PLAN_V3.md 第七节风险 3）。
//  - 掉落频率：仍由 LootTuning.ResolveCategory/ResolveFrequency 计算，
//    避免把 WeaponItemSpec 里的推断 SpawnFrequency 当成真实数值。
//  - WeaponRegistrar 已在 W3 删除；219 项不再存在未迁移批次。
// ============================================================================

using System;
using System.Collections.Generic;
using CUCoreLib.Data;
using CUCoreLib.Registries;
using CUTarkovWeaponMod.Core.Defs;
using CUTarkovWeaponMod.Runtime.Simulation;
using UnityEngine;

namespace CUTarkovWeaponMod.Core;

/// <summary>已迁移物品的一次性注册器。</summary>
public static class WeaponDefinitionRegistrar
{
    public sealed class Result
    {
        public int Items;
        public readonly List<string> Warnings = new();
    }

    /// <summary>
    /// 在 Plugin.Awake 调用（CUCoreLib 由 BepInDependency 保证先加载）。
    /// 幂等：ContentReload 由 CUCoreLib 的 owner scope 负责重放，这里不重复注册。
    /// </summary>
    public static Result RegisterAll()
    {
        var result = new Result();
        _categoryWeightSums = null; // 每轮注册重新取一次分类权重快照
        using (ItemRegistry.BeginOwnerRegistration(WeaponIds.OwnerGuid))
        {
            foreach (var entry in WeaponItemDefs.All)
            {
                try
                {
                    var info = BuildInfo(entry);
                    var icon = entry.Melee is { } meleeDef
                        ? WeaponAssets.GetIconAtPpuAndPivot(entry.IconFile, "icon", meleeDef.Ppu,
                            new Vector2(meleeDef.PivotX, meleeDef.PivotY))
                        : entry.IsLeatherman
                            ? WeaponAssets.GetIconAtPpuAndPivot(entry.IconFile, "icon", LeathermanDef.Ppu, new Vector2(0.5f, 0.5f))
                            : entry.IsRepairKit
                                ? WeaponAssets.GetIconAtPpuAndPivot(entry.IconFile, "icon", RepairKitDef.Ppu, new Vector2(0.5f, 0.5f))
                                : null;
                    icon ??= entry.Gun != null
                        ? Runtime.Presentation.GunVisuals.BaseIcon(entry.Id)
                        : entry.Attachment?.RegisteredIconPpu is { } attachmentPpu
                            ? WeaponAssets.GetIconAtPpuAndPivot(entry.IconFile, "icon", attachmentPpu,
                                new Vector2(entry.Attachment.SpawnPivotX, entry.Attachment.SpawnPivotY))
                            : entry.PoweredWearable != null
                                ? WeaponAssets.GetIconAtPpu(entry.IconFile, "icon", 8.5f)
                                : WeaponAssets.ResolveWorldPpu(entry) is { } worldPpu
                                    ? WeaponAssets.GetIconAtPpu(entry.IconFile, "world", worldPpu)
                                    : WeaponAssets.GetIcon(entry.IconFile);
                    info.Icon = icon;

                    // 背包沿用旧 RegisterWithCUCoreLib：同一张 PNG，普通 6 PPU、穿戴 7 PPU。
                    // 不能用 WeaponAssets 的归一化 PPU（12~13）当穿戴图，否则身上背包放大近 2 倍。
                    if (entry.Backpack != null)
                    {
                        var worn = WeaponAssets.GetIconAtPpu(entry.IconFile, "worn", 7f);
                        if (worn != null)
                        {
                            info.WornSprite = worn;
                            info.WornSpriteOffset = Vector2.zero;
                        }
                    }
                    else if (entry.WearableDef != null)
                    {
                        ApplyWearableVisuals(entry.WearableDef, info);
                    }
                    else if (entry.Attachment is { } attachment)
                    {
                        var attachmentIcon = WeaponAssets.GetIconAtPpuAndPivot(attachment.IconFile, "icon",
                            attachment.RegisteredIconPpu ?? attachment.SpawnIconPpu,
                            new Vector2(attachment.SpawnPivotX, attachment.SpawnPivotY));
                        if (attachmentIcon != null) info.WornSprite = attachmentIcon;
                    }
                    else if (entry.PoweredWearable is { } powered)
                    {
                        var worn = WeaponAssets.GetIconAtPpu(powered.IconFile, "worn", 8.5f);
                        if (worn != null) info.WornSprite = worn;
                    }

                    info.category = LootTuningCategory(entry.Id, info.category);
                    var frequency = ResolveFrequency(entry.Id, info.category);

                    if (WeaponExecution.IsClientOnly)
                    {
                        // 客机不写掉落频率（主机权威），但仍注册图标与名称供同步物品显示。
                        ItemRegistry.Register(entry.Id, info, icon);
                    }
                    else if (!Framework.LootTuning.TryRegisterWithFrequency(entry.Id, info, icon, frequency))
                    {
                        ItemRegistry.Register(entry.Id, info, icon);
                    }

                    WeaponLocalization.CaptureInfo(entry.Id, info);
                    ApplyLocalization(entry.Id, info);
                    WeaponLocalization.RegisterSafe(entry.Id, info);
                    result.Items++;
                }
                catch (Exception ex)
                {
                    result.Warnings.Add($"item '{entry.Id}': {ex.Message}");
                    WeaponLog.Warn($"[WeaponDefinitionRegistrar] item '{entry.Id}' failed: {ex}");
                    WeaponDiagnostics.AddIssue($"[WeaponDefinitionRegistrar] item '{entry.Id}': {ex.Message}");
                }
            }
        }

        WeaponLog.Info($"[WeaponDefinitionRegistrar] registered {result.Items}/{WeaponItemDefs.All.Count} items " +
                       $"(food={FoodDefs.All.Length}, backpack={BackpackDefs.All.Length}, wearable={ArmoredRigDefs.All.Length + WearableDefs.All.Length + ChestRigDefs.All.Length}, plate={ArmorPlateDefs.All.Length}, " +
                       $"ammo={MagazineDefs.All.Length + AmmoRoundDefs.All.Length + AmmoBoxDefs.All.Length}, guns={GunDefs.All.Length}, attachments={AttachmentDefs.All.Count}, powered={PoweredWearableDefs.All.Length}), " +
                       $"warnings={result.Warnings.Count}");
        return result;
    }

    private static CustomItemInfo BuildInfo(WeaponItemDefs.Entry entry)
    {
        var info = new CustomItemInfo
        {
            ID = entry.Id,
            fullName = entry.Id,
            description = "",
            category = "custom",
            slotRotation = 0f,
            usable = false,
            usableOnLimb = false,
            usableWithLMB = false,
            destroyAtZeroCondition = true,
            capacity = 0f,
            autoFill = false,
            defaultContents = null,
            rotSpeed = 0f,
        };

        if (entry.Food is { } food)
        {
            info.fullName = food.DisplayName;
            info.category = "food";
            info.weight = food.Weight;
            info.value = food.Value;
            info.rec = new Recognition(food.Recognition);
            info.decayMinutes = food.DecayMinutes;
            info.scaleWeightWithCondition = food.ScaleWeightWithCondition;
            info.usable = true;
            info.useAction = (body, item) => FoodUse.Apply(food, body, item);
        }
        else if (entry.Backpack is { } pack)
        {
            info.fullName = WeaponLocalization.Tr(pack.Id + ".name");
            info.description = WeaponLocalization.Tr(pack.Id + ".desc");
            info.weight = pack.Weight;
            info.value = pack.Value;
            info.rec = new Recognition(pack.Recognition);
            info.tags = "rippable";
            info.wearable = true;
            info.wearSlotId = BackpackDef.SlotId;
            info.desiredWearLimb = BackpackDef.WearLimb;
            info.wearableVisualOffset = BackpackDef.VisualOffset;
            info.wearableIsolation = BackpackDef.Isolation;
            info.wearableHitDurabilityLossMultiplier = BackpackDef.HitDurabilityLossMultiplier;
            if (pack.RegisterDecay)
            {
                info.rotSpeed = pack.RotSpeed;
                info.decayMinutes = pack.DecayMinutes;
                info.decayInfo = BackpackDef.DecayFlags;
            }

            if (pack.Capacity > 0f)
            {
                info.Container = new ContainerProperties
                {
                    Capacity = pack.Capacity,
                    MaxWeightPerItem = pack.MaxWeightPerItem > 0f ? pack.MaxWeightPerItem : 3f,
                    EncumbranceReduction = pack.EncumbranceMultiplier,
                };
            }
        }
        else if (entry.WearableDef is { } wearable)
        {
            ApplyWearable(wearable, info);
        }
        else if (entry.ArmorPlate is { } plate)
        {
            ApplyArmorPlate(plate, info);
        }
        else if (entry.Magazine is { } mag)
        {
            ApplyMagazine(mag, info);
        }
        else if (entry.AmmoRound is { } round)
        {
            ApplyAmmoRound(round, info);
        }
        else if (entry.AmmoBox is { } box)
        {
            ApplyAmmoBox(box, info);
        }
        else if (entry.Gun is { } gun)
        {
            ApplyGun(gun, info);
        }
        else if (entry.Attachment is { } attachment)
        {
            info.fullName = WeaponLocalization.TrItem(attachment.Id, ".name");
            info.description = WeaponLocalization.TrItem(attachment.Id, ".desc");
            info.category = "utility";
            info.weight = attachment.Weight;
            info.value = attachment.Value;
            info.rec = new Recognition(attachment.Recognition);
            info.tags = attachment.RegisteredTags;
            info.destroyAtZeroCondition = attachment.DestroyAtZeroCondition;
            info.autoAttack = false;
            if (attachment.SmallBattery)
                info.Battery = new BatteryProperties { Preset = BatteryItem.BatteryPreset.Small, SpawnWithBattery = true };
        }
        else if (entry.PoweredWearable is { } powered)
        {
            info.fullName = WeaponLocalization.Tr(powered.Id + ".name");
            info.description = WeaponLocalization.Tr(powered.Id + ".desc");
            info.category = "custom";
            info.weight = powered.Weight;
            info.value = powered.Value;
            info.rec = new Recognition(powered.Recognition);
            info.wearable = true;
            info.desiredWearLimb = "Head";
            info.wearSlotId = powered.Slot;
            info.wearableVisualOffset = powered.VisualOffset;
            info.wearableArmor = 0f;
            info.wearableHitDurabilityLossMultiplier = 0f;
            info.wearableIsolation = 0f;
            info.destroyAtZeroCondition = false;
            info.Battery = new BatteryProperties
            {
                Preset = powered.MediumBattery ? BatteryItem.BatteryPreset.Medium : BatteryItem.BatteryPreset.Small,
                SpawnWithBattery = true,
            };
        }
        else if (entry.Melee is { } melee)
        {
            ApplyMelee(melee, info);
        }
        else if (entry.IsLeatherman)
        {
            ApplyLeatherman(info);
        }
        else if (entry.IsRepairKit)
        {
            ApplyRepairKit(info);
        }
        else if (entry.Keycard is { } card)
        {
            info.fullName = Framework.WModLoc.Tr(card.Id + ".name", card.FallbackName);
            info.description = Framework.WModLoc.Tr(card.Id + ".desc", card.FallbackDescription);
            info.weight = KeycardDef.Weight;
            info.value = KeycardDef.Value;
            info.rec = new Recognition(KeycardDef.Recognition);
            info.tags = "keycard";
            info.untradeable = true;
            info.autoAttack = false;
        }

        // 所有批次都必须调 SetTags()：v1.0.2 的 HasTag 依赖 actualTags，
        // 漏调会造成 [HasTag] actualTags is null 刷屏（医疗双端日志 ×646）。
        // TK Fast MT 仿原版 bikehelmet，旧实现刻意不调。
        if (entry.WearableDef is not { SkipSetTags: true }) info.SetTags();
        return info;
    }

    /// <summary>
    /// 护具注册字段：category / 槽位 / 减伤 / 保温 / 受击倍率 / 衰减 / 容器。
    /// 与旧 EnsureRegisteredInItemTable 逐条对应；tags 一律为空字符串（旧值）。
    /// </summary>
    private static void ApplyWearable(WearableDef def, CustomItemInfo info)
    {
        info.category = def.Category;
        info.fullName = WeaponLocalization.Tr(def.Id + ".name");
        info.description = WeaponLocalization.Tr(def.Id + ".desc");
        info.weight = def.Weight;
        info.value = def.Value;
        info.rec = new Recognition(def.Recognition);
        info.tags = "";
        info.wearable = true;
        info.wearSlotId = def.WearSlotId;
        info.desiredWearLimb = def.DesiredWearLimb;
        info.wearableVisualOffset = def.VisualOffset;
        info.wearableArmor = def.Armor;
        info.wearableIsolation = def.Isolation;
        info.destroyAtZeroCondition = def.DestroyAtZeroCondition;
        if (def.HitDurabilityLossMultiplier is { } hit)
            info.wearableHitDurabilityLossMultiplier = hit;
        if (def.DecayRatePerSecond.HasValue)
        {
            info.rotSpeed = def.RotSpeed;
            info.decayMinutes = def.DecayMinutes;
            info.decayInfo = WearableDef.DecayFlags;
        }

        if (def.ContainerCapacity > 0f)
        {
            info.Container = new ContainerProperties
            {
                Capacity = def.ContainerCapacity,
                MaxWeightPerItem = def.ContainerMaxWeightPerItem > 0f ? def.ContainerMaxWeightPerItem : 3f,
                EncumbranceReduction = def.ContainerEncumbrance,
            };
        }
    }

    /// <summary>
    /// 护具图标：世界图标走 Def 上的显式 IconPpu（弹挂甲/护甲/胸挂 6、头盔与面罩 8.5，
    /// 即 v2.1.0 各 ItemSystem 手写的 PPU）；穿戴图沿用现有 7 PPU（本次不动）。
    /// 多部位贴图与 1x1 透明占位沿用旧语义。
    /// </summary>
    private static void ApplyWearableVisuals(WearableDef def, CustomItemInfo info)
    {
        var worn = WeaponAssets.GetIconAtPpu(def.WornFile, "worn", 7f);
        if (worn != null)
        {
            info.WornSprite = worn;
            info.WornSpriteOffset = new Vector2(def.WornOffsetX, def.WornOffsetY);
        }

        foreach (var kv in def.ExtraWornFiles)
        {
            var sprite = WeaponAssets.GetIconAtPpu(kv.Value, "worn", 7f);
            if (sprite != null) info.MultiWornSprites[kv.Key] = sprite;
        }

        foreach (var kv in def.ExtraWornOffsets)
            info.MultiWornSpriteOffsets[kv.Key] = new Vector2(kv.Value.X, kv.Value.Y);

        foreach (var limb in def.TransparentLimbs)
            info.MultiWornSprites[limb] = WeaponAssets.TransparentLimbPlaceholder;
    }

    /// <summary>插板：配方材料，utility 分类、不衰减、不销毁、无穿戴。</summary>
    private static void ApplyArmorPlate(ArmorPlateDef def, CustomItemInfo info)
    {
        info.category = "utility";
        info.fullName = WeaponLocalization.Tr(def.Id + ".name");
        info.description = WeaponLocalization.Tr(def.Id + ".desc");
        info.weight = def.Weight;
        info.value = def.Value;
        info.rec = new Recognition(ArmorPlateDef.Recognition);
        info.tags = "";
        info.destroyAtZeroCondition = false;
    }

    /// <summary>
    /// 弹匣：数值与 useAction 在 Awake 就完整；category/slotRotation 由
    /// Runtime/Simulation/AmmoTemplateFields 在 SetupItems 时从 riflemagazine 模板补齐。
    /// 这里先给旧 fallback 值，保证 Awake 到 SetupItems 之间也有合法 category。
    /// </summary>
    private static void ApplyMagazine(MagazineDef def, CustomItemInfo info)
    {
        info.fullName = WeaponLocalization.Tr(def.Id + ".name");
        info.description = WeaponLocalization.Tr(def.Id + ".desc");
        info.category = "custom";
        info.slotRotation = -90f;
        info.weight = def.Weight;
        info.value = def.Value;
        info.rec = new Recognition(def.Recognition);
        info.tags = "belttool";
        info.usable = true;
        info.combineable = true;
        info.scaleWeightWithCondition = false;
        info.destroyAtZeroCondition = true;
        info.useAction = UnloadRoundUse;
    }

    private static void ApplyAmmoRound(AmmoRoundDef def, CustomItemInfo info)
    {
        info.fullName = WeaponLocalization.Tr(def.Id + ".name");
        info.description = WeaponLocalization.Tr(def.Id + ".desc");
        info.category = "custom";
        info.slotRotation = -90f;
        info.weight = def.Weight;
        info.value = def.Value;
        info.rec = new Recognition(AmmoRoundDef.Recognition);
        info.tags = "bullet";
        info.usable = true;
        info.combineable = true;
        info.scaleWeightWithCondition = false;
        info.destroyAtZeroCondition = true;
    }

    /// <summary>弹盒：usableWithLMB=true（旧代码独有），useAction 卸一发；重量/价值由容量推算。</summary>
    private static void ApplyAmmoBox(AmmoBoxDef def, CustomItemInfo info)
    {
        info.fullName = Framework.WModLoc.Tr(def.Id + ".name", def.Id);
        info.description = Framework.WModLoc.Tr(def.Id + ".desc", def.Id);
        info.category = "ammo";
        info.slotRotation = 0f;
        info.weight = def.Weight;
        info.value = def.Value;
        info.rec = new Recognition(AmmoBoxDef.Recognition);
        info.usable = true;
        info.usableWithLMB = true;
        info.autoAttack = false;
        info.combineable = true;
        info.scaleWeightWithCondition = false;
        info.destroyAtZeroCondition = true;
        info.useAction = UnloadRoundUse;
    }

    /// <summary>弹匣与弹盒共用的「卸一发」回调（旧 MagUseAction / 弹盒 lambda 内容相同）。</summary>
    private static void UnloadRoundUse(Body body, Item item)
    {
        var ammo = item.GetComponent<AmmoScript>();
        if (ammo != null) ammo.UnloadRound();
    }

    /// <summary>
    /// 枪械：物品表数值 + CUCoreLib 官方 GunProperties。
    /// 模板字段（category/slotRotation/rotSpeed/useAction/combineable）由 GunTemplateFields 补齐；
    /// useAction 这里先留空，SetupItems 时从原版枪复制。
    /// </summary>
    private static void ApplyGun(GunDef def, CustomItemInfo info)
    {
        info.fullName = WeaponLocalization.Tr(def.Id + ".name");
        info.description = WeaponLocalization.Tr(def.Id + ".desc");
        info.category = "utility";
        info.slotRotation = -90f;
        info.weight = def.Weight;
        info.value = def.Value;
        info.rec = new Recognition(def.Recognition);
        info.tags = "cangetwet,gun";
        info.usable = true;
        info.usableOnLimb = false;
        info.usableWithLMB = true;
        info.autoAttack = true;
        info.combineable = true;
        info.scaleWeightWithCondition = false;
        info.destroyAtZeroCondition = def.DestroyAtZeroCondition;

        // 官方 GunProperties：CUCoreLib 在 CreateTemplate / ApplyCustomItemComponents 里应用，
        // 使模板与 CUCoreLib 生成的枪也有正确数值，不只控制台生成的有。
        info.Gun = new GunProperties
        {
            AmmoType = AmmoConfiguration.ParseAmmoType(def.AmmoType),
            FiringMode = def.FiringMode is { } mode ? (GunScript.FiringMode)mode : null,
            FeedType = def.DirectFeed ? GunScript.FeedType.Direct : null,
            MagCapacity = def.MagCapacity,
            KnockBack = def.KnockBack,
            StructureDamage = def.StructureDamage,
            AnimalDamage = def.AnimalDamage,
            Loudness = def.Loudness,
            DesiredGasTime = def.DesiredGasTime,
            ShotsPerFire = def.ShotsPerFire,
            VerticalSpread = def.VerticalSpread,
            ConditionLossPerShot = def.ConditionLossPerShot,
            FireSound = Runtime.Presentation.GunVisuals.FireSound(def.Id),
            CustomRack = Runtime.Presentation.GunVisuals.RackSound(def.Id),
            CustomUnrack = Runtime.Presentation.GunVisuals.UnrackSound(def.Id),
        };
    }

    private static void ApplyMelee(MeleeDef def, CustomItemInfo info)
    {
        info.fullName = WeaponLocalization.Tr(def.Id + ".name");
        info.description = WeaponLocalization.Tr(def.Id + ".desc");
        info.category = "utility";
        info.slotRotation = -90f;
        info.weight = def.Weight;
        info.value = def.Value;
        info.rec = new Recognition(MeleeDef.Recognition);
        info.tags = "tool,cutting,hammering,backflip";
        info.usable = true;
        info.usableOnLimb = false;
        info.usableWithLMB = true;
        info.autoAttack = true;
        info.wearable = false;
        info.combineable = true;
        info.scaleWeightWithCondition = false;
        info.destroyAtZeroCondition = true;
        info.qualities = new List<CraftingQuality>
        {
            new("cutting", def.CuttingQuality),
            new("hammering", def.HammeringQuality),
        };
        info.useAction = (body, item) => Runtime.Simulation.MeleeUse.Apply(def, body, item);
    }

    private static void ApplyLeatherman(CustomItemInfo info)
    {
        info.fullName = WeaponLocalization.Tr(LeathermanDef.Id + ".name");
        info.description = WeaponLocalization.Tr(LeathermanDef.Id + ".desc");
        info.category = "custom";
        info.slotRotation = 0f;
        info.weight = LeathermanDef.Weight;
        info.value = LeathermanDef.Value;
        info.rec = new Recognition(LeathermanDef.Recognition);
        info.tags = "tool";
        info.usable = false;
        info.usableOnLimb = false;
        info.usableWithLMB = false;
        info.autoAttack = false;
        info.wearable = false;
        info.destroyAtZeroCondition = true;
    }

    private static void ApplyRepairKit(CustomItemInfo info)
    {
        info.fullName = WeaponLocalization.Tr(RepairKitDef.Id + ".name");
        info.description = WeaponLocalization.Tr(RepairKitDef.Id + ".desc");
        info.category = "custom";
        info.slotRotation = -90f;
        info.weight = RepairKitDef.Weight;
        info.value = RepairKitDef.Value;
        info.rec = new Recognition(RepairKitDef.Recognition);
        info.tags = "combine";
        info.usable = true;
        info.usableOnLimb = false;
        info.usableWithLMB = false;
        info.autoAttack = false;
        info.combineable = true;
        info.scaleWeightWithCondition = true;
        info.destroyAtZeroCondition = true;
        info.useAction = Runtime.Simulation.RepairKitUse.Apply;
    }

    private static string LootTuningCategory(string id, string registeredCategory) =>
        Framework.LootTuning.ResolveCategory(id, registeredCategory);

    /// <summary>
    /// 各分类的权重汇总。旧实现每注册一项就把 219 条 spec 遍历一遍（启动期 O(n²)，
    /// 约 4.8 万次分类比较）；汇总只依赖 LootTuning 的静态表与 WeaponItemDefs 的静态定义，
    /// 与注册顺序无关，因此在 RegisterAll 开头一次算好、整轮复用。
    /// </summary>
    private static Dictionary<string, float>? _categoryWeightSums;

    private static Dictionary<string, float> CategoryWeightSums()
    {
        if (_categoryWeightSums != null) return _categoryWeightSums;
        var sums = new Dictionary<string, float>(StringComparer.OrdinalIgnoreCase);
        foreach (var spec in WeaponItems.All)
        {
            if (Framework.LootTuning.IsExcluded(spec.Id)) continue;
            float weight = Framework.LootTuning.GetWeight(spec.Id);
            if (weight <= 0f) continue;
            string specCategory = Framework.LootTuning.ResolveCategory(spec.Id, RegisteredCategoryOf(spec.Id));
            sums[specCategory] = sums.TryGetValue(specCategory, out var old) ? old + weight : weight;
        }
        _categoryWeightSums = sums;
        return sums;
    }

    private static float ResolveFrequency(string id, string category)
    {
        if (Framework.LootTuning.IsExcluded(id)) return 0f;
        var weight = Framework.LootTuning.GetWeight(id);
        if (weight <= 0f) return 0f;

        // 与旧 OnItemsSetup 相同：按分类汇总权重，把目标份额摊到每个物品。
        float sum = CategoryWeightSums().TryGetValue(category, out var cached) ? cached : 0f;
        return Framework.LootTuning.ResolveFrequency(id, category, sum);
    }

    /// <summary>
    /// 旧实现用 Item.GlobalItems[id].category 做 ResolveCategory 的输入；
    /// 已迁移物品不再经过 GlobalItems，这里给出等价的注册期 category。
    /// </summary>
    private static string RegisteredCategoryOf(string id)
    {
        if (WeaponItemDefs.TryGet(id, out var entry))
            return entry.Food != null ? "food"
                : entry.WearableDef?.Category
                  ?? (entry.ArmorPlate != null || entry.Attachment != null || entry.Gun != null ? "utility" : "custom");
        return Item.GlobalItems != null && Item.GlobalItems.TryGetValue(id, out var plain) && plain != null
            ? plain.category
            : "custom";
    }

    private static void ApplyLocalization(string id, CustomItemInfo info)
    {
        // 别名 key（前握把 foregrip_*、护木 handguard_*）也在这里解析：
        // 实机 2026-12-11 反馈 rk2 等配件没有名称和介绍，就是因为只查了直接 key。
        var name = WeaponLocalization.TryTrItem(id, ".name");
        var desc = WeaponLocalization.TryTrItem(id, ".desc");
        if (name != null) info.fullName = name;
        if (desc != null) info.description = desc;
    }
}
