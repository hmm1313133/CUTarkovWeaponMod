using System;
using System.Collections.Generic;
using System.Linq;
using CUTarkovWeaponMod.Core.Defs;

namespace CUTarkovWeaponMod.Core;

/// <summary>
/// v3 W2 已迁移物品的**已确认**定义视图。
///
/// 与 <see cref="WeaponItems"/>（脚本扫描出的 219 条 id/prefab/图标清单，含大量推断值）不同，
/// 这里只收纳「已经从 *ItemSystem.cs 方法体里逐字提取并配有核对测试」的物品：
/// W2 第一批 = 食物 11 + 背包 11 + 钥匙卡 3。注册器、生成配置、prefab 映射、图标
/// 都优先读这里；未迁移的物品继续走旧表，保证逐批迁移期间两条链路并存。
/// </summary>
public static class WeaponItemDefs
{
    public sealed class Entry
    {
        public string Id { get; init; } = "";
        public string Prefab { get; init; } = "";
        public string IconFile { get; init; } = "";
        public string[] Tags { get; init; } = Array.Empty<string>();
        public bool Wearable { get; init; }
        public FoodDef? Food { get; init; }
        public BackpackDef? Backpack { get; init; }
        public KeycardDef? Keycard { get; init; }
        public WearableDef? WearableDef { get; init; }
        public ArmorPlateDef? ArmorPlate { get; init; }
        public MagazineDef? Magazine { get; init; }
        public AmmoRoundDef? AmmoRound { get; init; }
        public AmmoBoxDef? AmmoBox { get; init; }
        public GunDef? Gun { get; init; }
        public AttachmentDef? Attachment { get; init; }
        public PoweredWearableDef? PoweredWearable { get; init; }
        public MeleeDef? Melee { get; init; }
        public bool IsLeatherman { get; init; }
        public bool IsRepairKit { get; init; }
    }

    private static readonly List<Entry> _all = new();
    private static readonly Dictionary<string, Entry> _byId = new(StringComparer.OrdinalIgnoreCase);

    public static IReadOnlyList<Entry> All => _all;

    static WeaponItemDefs()
    {
        foreach (var food in FoodDefs.All)
        {
            Add(new Entry
            {
                Id = food.Id,
                IconFile = food.IconFile,
                Prefab = ResolvePrefab(food.Id),
                Tags = Array.Empty<string>(),
                Food = food,
            });
        }

        foreach (var pack in BackpackDefs.All)
        {
            Add(new Entry
            {
                Id = pack.Id,
                IconFile = pack.IconFile,
                Prefab = ResolvePrefab(pack.Id),
                Tags = new[] { "rippable" },
                Wearable = true,
                Backpack = pack,
            });
        }

        foreach (var wearable in ArmoredRigDefs.All.Concat(WearableDefs.All).Concat(ChestRigDefs.All))
        {
            Add(new Entry
            {
                Id = wearable.Id,
                IconFile = wearable.IconFile,
                Prefab = ResolvePrefab(wearable.Id),
                Tags = Array.Empty<string>(),
                Wearable = true,
                WearableDef = wearable,
            });
        }

        foreach (var plate in ArmorPlateDefs.All)
        {
            Add(new Entry
            {
                Id = plate.Id,
                IconFile = plate.IconFile,
                Prefab = ResolvePrefab(plate.Id),
                Tags = Array.Empty<string>(),
                ArmorPlate = plate,
            });
        }

        foreach (var mag in MagazineDefs.All)
        {
            Add(new Entry
            {
                Id = mag.Id, IconFile = mag.IconFile, Prefab = ResolvePrefab(mag.Id),
                Tags = new[] { "belttool" }, Magazine = mag,
            });
        }

        foreach (var round in AmmoRoundDefs.All)
        {
            Add(new Entry
            {
                Id = round.Id, IconFile = round.IconFile, Prefab = ResolvePrefab(round.Id),
                Tags = new[] { "bullet" }, AmmoRound = round,
            });
        }

        foreach (var box in AmmoBoxDefs.All)
        {
            Add(new Entry
            {
                Id = box.Id, IconFile = box.IconFile, Prefab = ResolvePrefab(box.Id),
                Tags = Array.Empty<string>(), AmmoBox = box,
            });
        }

        foreach (var gun in GunDefs.All)
        {
            Add(new Entry
            {
                Id = gun.Id, IconFile = gun.IconFile, Prefab = gun.TemplateId,
                Tags = new[] { "cangetwet", "gun" }, Gun = gun,
            });
        }

        foreach (var attachment in AttachmentDefs.All)
        {
            Add(new Entry
            {
                Id = attachment.Id, IconFile = attachment.IconFile, Prefab = attachment.TemplateId,
                Tags = attachment.RegisteredTags.Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries),
                Attachment = attachment,
            });
        }

        foreach (var powered in PoweredWearableDefs.All)
        {
            Add(new Entry
            {
                Id = powered.Id, IconFile = powered.IconFile, Prefab = "bruisekit",
                Tags = Array.Empty<string>(), Wearable = true, PoweredWearable = powered,
            });
        }

        foreach (var melee in MeleeDefs.All)
        {
            Add(new Entry
            {
                Id = melee.Id, IconFile = melee.IconFile, Prefab = ResolvePrefab(melee.Id),
                Tags = new[] { "tool", "cutting", "hammering", "backflip" }, Melee = melee,
            });
        }

        Add(new Entry
        {
            Id = LeathermanDef.Id, IconFile = LeathermanDef.IconFile, Prefab = ResolvePrefab(LeathermanDef.Id),
            Tags = new[] { "tool" }, IsLeatherman = true,
        });
        Add(new Entry
        {
            Id = RepairKitDef.Id, IconFile = RepairKitDef.IconFile, Prefab = ResolvePrefab(RepairKitDef.Id),
            Tags = new[] { "combine" }, IsRepairKit = true,
        });

        foreach (var card in KeycardDefs.All)
        {
            Add(new Entry
            {
                Id = card.Id,
                IconFile = card.IconFile,
                Prefab = ResolvePrefab(card.Id),
                Tags = new[] { "keycard" },
                Keycard = card,
            });
        }
    }

    private static void Add(Entry entry)
    {
        if (_byId.ContainsKey(entry.Id))
            throw new InvalidOperationException($"[WeaponItemDefs] duplicate migrated id '{entry.Id}'.");
        _all.Add(entry);
        _byId[entry.Id] = entry;
    }

    /// <summary>prefab id 仍来自 219 条清单（Id/Prefab 是代码确证字段，非推断玩法数值）。</summary>
    private static string ResolvePrefab(string id) =>
        WeaponItems.TryGet(id, out var spec) ? spec.Prefab : "";

    public static bool TryGet(string id, out Entry entry) => _byId.TryGetValue(id ?? "", out entry!);

    public static bool IsMigrated(string id) => _byId.ContainsKey(id ?? "");
}
