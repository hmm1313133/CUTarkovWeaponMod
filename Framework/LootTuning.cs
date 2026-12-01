using System;
using System.Collections.Generic;
using UnityEngine;

namespace CUTarkovWeaponMod.Framework;

/// <summary>
/// 战利池调参：把"叠加掉落"改为"参与原版战利池抽取"，并保留下调前的分组权重。
///
/// 机制：CUCoreLib 的 <c>ItemRegistry.Register</c> 按
/// <c>CustomItemInfo.FractionalSpawnFrequency</c> 把物品注入 <see cref="ItemLootPool"/>：
/// 每个世代按小数概率决定注入几个条目。箱子 / 尸体 / 空投 / 商人 都由 CUCoreLib 统一走池抽取，
/// 自定义 id 也能安全实例化。
///
/// 权重：沿用调参前 <c>CustomSpawnPatch</c> 的分组权重（枪 74 权重、护甲三组、头盔、背包、夜视），
/// 因此"格洛克多于 AXMC、PACA 多于 6B43"的手感不变；只是总量从"每个容器额外 0~8 件"
/// 变成"池中占固定份额"，每个容器仍只出 1 件。
/// </summary>
public static class LootTuning
{
    /// <summary>各分类目标份额：模组物品在池中占的比例（第 9 项可调）。</summary>
    private static readonly Dictionary<string, float> TargetShare = new(StringComparer.OrdinalIgnoreCase)
    {
        { "utility",   0.15f },  // 枪 / 近战 / 夜视 / 面罩 / 耳机
        { "custom",    0.12f },  // 护甲 / 头盔 / 插板
        { "container", 0.12f },  // 背包
        { "food",      0.12f },
        { "medical",   0.00f },
        { "tool",      0.00f },
        { "drug",      0.00f },
    };

    /// <summary>原版各分类条目数（反编译 Item.cs 统计，用于把份额换算成条目数）。</summary>
    private static readonly Dictionary<string, int> VanillaCount = new(StringComparer.OrdinalIgnoreCase)
    {
        { "utility", 50 }, { "custom", 101 }, { "container", 17 }, { "food", 25 },
        { "medical", 28 }, { "tool", 22 }, { "drug", 22 }, { "water", 13 },
    };

    private static readonly HashSet<string> Backpacks = new(StringComparer.OrdinalIgnoreCase)
    {
        "lk3f", "readypack", "scavpack", "daypack", "berkut",
        "mysteryranch2day", "partizan", "pilgrim", "ssoattack2", "6sh118", "6lbt2670",
    };

    private static readonly HashSet<string> Food = new(StringComparer.OrdinalIgnoreCase)
    {
        "crackers", "croutons", "slickers", "tarker", "alyonka",
        "sugar", "iskra", "mre", "peas", "noodles", "cookednoodles",
    };

    private static readonly HashSet<string> NvgAndHeadsets = new(StringComparer.OrdinalIgnoreCase)
    {
        "pvs14", "pvs31a", "gpnvg18", "t7", "tep300", "proflextac",
    };

    private static readonly HashSet<string> Melee = new(StringComparer.OrdinalIgnoreCase)
    {
        "redrebel", "m2sword",
    };

    /// <summary>不参与战利池：配方 / 控制台 / 地堡 / 尸体钥匙卡专属。</summary>
    private static readonly HashSet<string> Excluded = new(StringComparer.OrdinalIgnoreCase)
    {
        "338ucw", "76251bpz", "76239sp", "12g85", "50copper",
        "45fmj", "919pso", "55645fmj", "5728sb193", "939sp5",
        "box_338ucw", "box_76251bpz", "box_50copper", "box_12g85", "box_76239sp",
        "box_55645fmj", "box_939sp5", "box_45fmj", "box_919pso", "box_5728sb193",
        "weaponroom_keycard", "bluearea_keycard", "redarea_keycard",
        "leatherman", "weaponrepairkit",
        "vss", "pvs31a",
        "cookednoodles", // 仅合成获取，与 VanillaBlockPatch.HiddenFromLootPoolIds 对齐；不进 food 池
    };

    /// <summary>
    /// 旧的世界掉落权重（已把"分组概率"折算进去，组内归一）。
    /// 直接复用调参前 CustomSpawnPatch 的数值，保证相对稀有度不变。
    /// </summary>
    private static readonly Dictionary<string, float> LegacyWeight = BuildLegacyWeights();

    private static Dictionary<string, float> BuildLegacyWeights()
    {
        var w = new Dictionary<string, float>(StringComparer.OrdinalIgnoreCase);

        void AddGroup(float groupProbability, (string id, float weight)[] items)
        {
            float sum = 0f;
            foreach (var it in items) sum += it.weight;
            if (sum <= 0f) return;
            foreach (var it in items)
            {
                if (it.weight <= 0f) continue;
                float value = groupProbability * (it.weight / sum);
                w[it.id] = w.TryGetValue(it.id, out var old) ? old + value : value;
            }
        }

        // 枪械（原容器 5%，权重表 74）
        AddGroup(0.05f, new[]
        {
            (Glock17ItemSystem.ItemKey, 10f), (USPItemSystem.ItemKey, 10f),
            (MP133ItemSystem.ItemKey, 8f), (SKSItemSystem.ItemKey, 7f),
            (UMP45ItemSystem.ItemKey, 7f), (DeagleItemSystem.ItemKey, 7f),
            (MP153ItemSystem.ItemKey, 6f), (DVL10ItemSystem.ItemKey, 5f),
            (P90ItemSystem.ItemKey, 4f), (AKMItemSystem.ItemKey, 3f),
            (M4A1ItemSystem.ItemKey, 3f), (RPDItemSystem.ItemKey, 2f),
            (AXMCItemSystem.ItemKey, 1f), (AA12ItemSystem.ItemKey, 1f),
        });

        // 近战（原容器 10%，40% 冰镐 / 60% M-2）
        AddGroup(0.10f, new[]
        {
            (RedRebelItemSystem.ItemKey, 0.4f), (M2SwordItemSystem.ItemKey, 0.6f),
        });

        // 护甲（原容器 5%：弹挂 40% / 防弹衣 35% / 弹挂甲 25%，组内沿用原权重）
        AddGroup(0.05f * 0.40f, new[]
        {
            (IDEAItemSystem.ItemKey, 5f), (BankRobberItemSystem.ItemKey, 4f),
            (Type56ItemSystem.ItemKey, 4f), (WTChestRigItemSystem.ItemKey, 4f),
            (UmkaItemSystem.ItemKey, 3f), (CommandoItemSystem.ItemKey, 3f),
            (LBCRItemSystem.ItemKey, 2f), (BlackRockItemSystem.ItemKey, 1f),
        });
        AddGroup(0.05f * 0.35f, new[]
        {
            (PACAItemSystem.ItemKey, 8f), (MFUNItemSystem.ItemKey, 7f),
            (DRDItemSystem.ItemKey, 7f), (ThorItemSystem.ItemKey, 6f),
            (TrooperItemSystem.ItemKey, 6f), (SixB13ItemSystem.ItemKey, 6f),
            (HPCItemSystem.ItemKey, 5f), (GzhelKItemSystem.ItemKey, 5f),
            (HGridItemSystem.ItemKey, 4f), (SlickItemSystem.ItemKey, 3f),
            (RedutT5ItemSystem.ItemKey, 3f), (SixB43ItemSystem.ItemKey, 2f),
        });
        AddGroup(0.05f * 0.25f, new[]
        {
            (SixB516ItemSystem.ItemKey, 7f), (MBSSItemSystem.ItemKey, 6f),
            (TV115ItemSystem.ItemKey, 6f), (SPPCV2ItemSystem.ItemKey, 6f),
            (TV110ItemSystem.ItemKey, 5f), (MK4AItemSystem.ItemKey, 5f),
            (SixB45ItemSystem.ItemKey, 3f), (SiegeRItemSystem.ItemKey, 3f),
            (AVSTEItemSystem.ItemKey, 2f), (TTSKItemSystem.ItemKey, 2f),
            (LV119ItemSystem.ItemKey, 2f),
        });

        // 头盔（原容器 5%）
        AddGroup(0.05f, new[]
        {
            (Ssh68ItemSystem.ItemKey, 8f), (B47ItemSystem.ItemKey, 6f),
            (CalmanItemSystem.ItemKey, 5f), (ExfilItemSystem.ItemKey, 3f),
            (UlachItemSystem.ItemKey, 3f), (RysTItemSystem.ItemKey, 2f),
            (FastMtItemSystem.ItemKey, 3f),
        });

        // 背包（原容器 3%）
        AddGroup(0.03f, new[]
        {
            (LK3FItemSystem.ItemKey, 5f), (ReadyPackItemSystem.ItemKey, 4f),
            (ScavPackItemSystem.ItemKey, 4f), (DayPackItemSystem.ItemKey, 3f),
            (BerkutItemSystem.ItemKey, 3f), (MysteryRanch2DayItemSystem.ItemKey, 3f),
            (PartizanItemSystem.ItemKey, 2f), (PilgrimItemSystem.ItemKey, 2f),
            (SsoAttack2ItemSystem.ItemKey, 2f), (LBT2670ItemSystem.ItemKey, 1f),
            (SH118ItemSystem.ItemKey, 1f),
        });

        // 夜视 / 面罩（原容器 2%，权重表 190）
        AddGroup(0.02f, new[]
        {
            (Pvs14ItemSystem.ItemKey, 70f), (FastVisorItemSystem.ItemKey, 40f),
            (Gpnvg18ItemSystem.ItemKey, 30f), (FastVisor2ItemSystem.ItemKey, 30f),
            (T7ThermalItemSystem.ItemKey, 20f),
        });

        // 战术耳机（原崩溃舱 1% / 0.5%，量级很小）
        AddGroup(0.01f, new[]
        {
            (Tep300ItemSystem.ItemKey, 2f), (ProFlexItemSystem.ItemKey, 1f),
        });

        // 食物：原版池内均匀；以 Excluded 为准，隐藏项（cookednoodles）权重置 0，
        // 避免它仍占 1/11 份额却因 IsExcluded 被剔除、白白稀释其余 10 种食物约 9%。
        foreach (var id in Food)
            w[id] = IsExcluded(id) ? 0f : 1f;

        return w;
    }

    /// <summary>是否完全不进战利池。</summary>
    public static bool IsExcluded(string itemId)
        => !string.IsNullOrEmpty(itemId) && Excluded.Contains(itemId);

    /// <summary>该物品的旧世界掉落权重（0 = 不进池）。</summary>
    public static float GetWeight(string itemId)
        => !string.IsNullOrEmpty(itemId) && LegacyWeight.TryGetValue(itemId, out var w) ? w : 0f;

    /// <summary>分类的条目预算：目标份额反算成"该分类下模组条目总数"。</summary>
    public static float GetCategoryBudget(string category)
    {
        int vanilla = VanillaCount.TryGetValue(category, out var v) ? v : 30;
        float share = TargetShare.TryGetValue(category, out var s) ? s : 0f;
        if (share <= 0f) return 0f;
        return vanilla * share / Mathf.Max(0.01f, 1f - share);
    }

    /// <summary>
    /// 按旧权重把分类预算分摊到单个物品（= 每世代注入条目数）。
    /// </summary>
    public static float ResolveFrequency(string itemId, string category, float categoryWeightSum)
    {
        if (IsExcluded(itemId)) return 0f;
        if (categoryWeightSum <= 0f) return 0f;

        float weight = GetWeight(itemId);
        if (weight <= 0f) return 0f;

        float budget = GetCategoryBudget(category);
        if (budget <= 0f) return 0f;

        float entries = budget * (weight / categoryWeightSum);
        return Mathf.Clamp(entries, 0f, 2f);
    }

    /// <summary>分类归属；克隆自 bruisekit 的护甲/面罩等改归 custom。</summary>
    public static string ResolveCategory(string itemId, string fallback)
    {
        if (string.IsNullOrEmpty(itemId)) return fallback;

        if (Backpacks.Contains(itemId)) return "container";
        if (Food.Contains(itemId)) return "food";
        if (NvgAndHeadsets.Contains(itemId)) return "utility";
        if (Melee.Contains(itemId)) return "utility";

        foreach (var partId in WeaponCacheBunker.WeaponPartIds)
            if (string.Equals(partId, itemId, StringComparison.OrdinalIgnoreCase))
                return "utility";

        foreach (var gunId in WeaponCacheBunker.WeaponGunIds)
            if (string.Equals(gunId, itemId, StringComparison.OrdinalIgnoreCase))
                return "utility";

        if (string.Equals(fallback, "medical", StringComparison.OrdinalIgnoreCase))
            return "custom";

        return fallback;
    }

    /// <summary>
    /// 把目标频率写入 CustomItemInfo。编译期引用是 CUCoreLibRef 旧桩（只有 int SpawnFrequency），
    /// 运行时用反射设置 FractionalSpawnFrequency；旧版无该字段则回退整数频率。
    /// 回退失败时 PoolInjectionAvailable=false，物品会重新从池里隐藏。
    /// </summary>
    public static bool PoolInjectionAvailable { get; private set; }

    // CUCoreLib 1.2 把 FractionalSpawnFrequency 从 public 改成了 internal，
    // 因此这里必须带 NonPublic；否则会静默回退到整数频率（<0.5 时变成 0 条目）。
    private static readonly System.Reflection.FieldInfo? FractionalFreqField =
        typeof(CUCoreLib.Data.CustomItemInfo).GetField("FractionalSpawnFrequency",
            System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic |
            System.Reflection.BindingFlags.Instance);

    private static readonly System.Reflection.FieldInfo? IntFreqField =
        typeof(CUCoreLib.Data.CustomItemInfo).GetField("SpawnFrequency",
            System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic |
            System.Reflection.BindingFlags.Instance);

    private static bool _modeLogged;
    internal static string InjectionMode { get; private set; } = "unknown";

    private static void NoteMode(string mode)
    {
        InjectionMode = mode;
        if (_modeLogged) return;
        _modeLogged = true;
        try { Plugin.Log.LogInfo($"[Loot] spawn frequency path: {mode}"); }
        catch (Exception ex)
        {
            // 禁止空 catch，失败必须留痕。
            Plugin.Log?.LogDebug($"[LootTuning] NoteMode ignored: {ex.Message}");
        }
    }

    /// <summary>
    /// CUCoreLib 1.2 的公开重载：Register(string, ItemInfo, Sprite, float)。
    /// 内部会把频率写进 FractionalSpawnFrequency 与 SpawnFrequency，并让池按池随机取整，
    /// 因此不需要任何反射即可恢复分数频率。
    /// </summary>
    private static readonly System.Reflection.MethodInfo? RegisterWithFloatMethod = FindRegisterWithFloat();

    private static System.Reflection.MethodInfo? FindRegisterWithFloat()
    {
        try
        {
            foreach (var m in typeof(CUCoreLib.Registries.ItemRegistry).GetMethods(
                         System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static))
            {
                if (m.Name != "Register") continue;
                var ps = m.GetParameters();
                if (ps.Length == 4 &&
                    ps[0].ParameterType == typeof(string) &&
                    ps[1].ParameterType == typeof(ItemInfo) &&
                    ps[2].ParameterType == typeof(Sprite) &&
                    ps[3].ParameterType == typeof(float))
                    return m;
            }
        }
        catch (Exception ex)
        {
            // 禁止空 catch，失败必须留痕。
            Plugin.Log?.LogDebug($"[LootTuning] FindRegisterWithFloat ignored: {ex.Message}");
        }
        return null;
    }

    /// <summary>优先用公开 float 重载完成注册；旧版没有该重载时返回 false，由调用方走反射回退。</summary>
    public static bool TryRegisterWithFrequency(
        string itemId, CUCoreLib.Data.CustomItemInfo info, Sprite? icon, float frequency)
    {
        if (RegisterWithFloatMethod == null || info == null) return false;
        try
        {
            RegisterWithFloatMethod.Invoke(null, new object?[] { itemId, info, icon, frequency });
            PoolInjectionAvailable = true;
            NoteMode("fractional-api");
            return true;
        }
        catch
        {
            return false;
        }
    }

    public static bool TrySetSpawnFrequency(CUCoreLib.Data.CustomItemInfo info, float frequency)
    {
        if (info == null) return false;

        try
        {
            if (FractionalFreqField != null)
            {
                FractionalFreqField.SetValue(info, frequency);
                PoolInjectionAvailable = true;
                NoteMode("reflection-fractional");
                return true;
            }

            if (IntFreqField != null)
            {
                // 概率 roll 保留小数语义：旧 >=0.5?1:0 把 <0.5 的频率（如 aa12 0.000676）全压成 0，
                // 导致 DropPool 注入 0 条，且 PoolInjectionAvailable 仍为 true 使隐藏兜底/告警都不触发。
                IntFreqField.SetValue(info, frequency > 0f && UnityEngine.Random.value < frequency ? 1 : 0);
                PoolInjectionAvailable = true;
                NoteMode("int-fallback");
                return true;
            }
        }
        catch (Exception ex)
        {
            // 禁止空 catch，失败必须留痕。
            Plugin.Log?.LogDebug($"[LootTuning] TrySetSpawnFrequency ignored: {ex.Message}");
        }

        PoolInjectionAvailable = false;
        return false;
    }
}
