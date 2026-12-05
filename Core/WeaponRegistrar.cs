// ============================================================================
// 方案 3：owner scope 幂等重放 —— 只把 219 个 id 提前放进 ItemRegistry.RegisteredItems，
// 不迁移玩法数值；WeaponItemSpec 里的推断/默认值（Tags / Weight / Value / Recognition /
// Wearable / SpawnFrequency / ItemKind）绝不能在这里当成已确认的玩法数值上线。
//
// 背景（docs/REGISTRATION_TIMING_AUDIT.md §2/§4）：
//   - 现状 219 个 id 只在 Item.SetupItems 的 Postfix（OnItemsSetup）才进 RegisteredItems，
//     任何更早的 ItemRegistry.TryGetIcon(id) 都会走 "No item icon was found" 告警路径；
//   - 本类在 Plugin.Awake 提前注册，使 id 在主菜单/客户端早于 world gen 的查询之前进表；
//   - 真正的玩法数值仍由 SetupItems Postfix 里 Item.GlobalItems 的真实 ItemInfo 供给，
//     OnItemsSetup 的反射拷贝 / I18n 直写 / LootTuning / 模板注入 / 地堡注册全部保持原样，
//     这里只补一个「差集跳过重复注册」守卫（见 Integration/WeaponCUCoreLibMode.cs）。
//
// 只使用 ITEM_SPEC_AUDIT.md §4 里代码确证的 Id / Prefab / IconFile / SystemTypeName：
//   - Id          -> CustomItemInfo.ID 与 Register 的 id 参数；
//   - IconFile    -> WeaponAssets.GetIcon(...) 取图标（null 时仍注册，让 id 进表）；
//   - Prefab / SystemTypeName -> CustomItemInfo 没有对应字段（api.txt:5386-5415 / ItemInfo.cs），
//     由既有 ConsoleSpawnPatch.CustomItemPrefabs 与 WeaponTemplateFactory 链消费，此处不写入。
//
// 频率走公开重载 Register(string, ItemInfo, Sprite, float)，用
// WeaponLootMath.ResolveSpawnFrequency(spec.SpawnFrequency, 1f) 收敛 NaN/Inf 为 0。
// 每个 Register 逐项 try/catch：CUCoreLib 的 TryRun 是空 catch，注册期异常会被完全吞掉。
// ============================================================================

using System;
using System.Collections.Generic;
using CUCoreLib.Data;
using CUCoreLib.Registries;

namespace CUTarkovWeaponMod.Core;

/// <summary>WeaponRegistrar.RegisterAll() 的结果汇总。</summary>
public sealed class WeaponRegistrationResult
{
    private readonly List<string> _failures = new();

    public int Attempted { get; internal set; }
    public int Succeeded { get; internal set; }
    public int Failed { get; internal set; }
    public IReadOnlyList<string> Failures => _failures;

    internal void AddFailure(string message) => _failures.Add(message);
}

/// <summary>
/// Awake 阶段的官方注册器：用 owner scope 把 id 提前进表，全部字段留 CustomItemInfo 默认。
/// </summary>
public static class WeaponRegistrar
{
    private static bool _installed;
    private static WeaponRegistrationResult? _lastResult;

    /// <summary>
    /// 幂等：重复调用直接返回上次结果；ContentReload 重放由 SetupItems Postfix 的差集兜底，
    /// 不在这里重复注册。
    /// </summary>
    public static WeaponRegistrationResult RegisterAll()
    {
        if (_installed && _lastResult != null) return _lastResult;

        var result = new WeaponRegistrationResult();
        _lastResult = result;
        _installed = true;

        // BeginOwnerRegistration 返回 IDisposable（api.txt:583 / ItemRegistry.cs:399-402）。
        // 必须用 using 成对释放，否则 activeOwnerId 会永久停在武器 mod 的 GUID，
        // 污染其它 mod 的注册归属并破坏 ContentReload 的 ClearOwnerEntries/RestoreOwnerEntries。
        try
        {
            using (ItemRegistry.BeginOwnerRegistration(WeaponIds.OwnerGuid))
            {
                foreach (var spec in WeaponItems.All)
                {
                    // v3 W2：已迁移批次由 WeaponDefinitionRegistrar 在 Awake 一次注册完整
                    // CustomItemInfo（真实数值 + 图标 + 频率），这里不能再注册空壳覆盖它。
                    if (WeaponItemDefs.IsMigrated(spec.Id)) continue;
                    result.Attempted++;
                    try
                    {
                        var icon = WeaponAssets.GetIcon(spec.IconFile);
                        if (icon == null)
                        {
                            // 图标为 null 仍要注册（让 id 进表）；图标链路已有旧白名单兜底。
                            WeaponLog.Warn(
                                $"[WeaponRegistrar] icon is null for '{spec.Id}' (IconFile='{spec.IconFile}'); " +
                                "registering id anyway, legacy icon whitelist remains as fallback.");
                        }

                        // 最小 CustomItemInfo：只写 Id。
                        // Tags / Weight / Value / Recognition / Wearable / SpawnFrequency / ItemKind
                        // 是推断/默认值，绝不写进这里当玩法数值；留 CustomItemInfo 默认，
                        // 由 OnItemsSetup 继续用 Item.GlobalItems 里的真实 ItemInfo 供给。
                        // SpriteScale = 1f 由 CustomItemInfo 的字段默认值提供
                        // （CUCoreLib 1.1 反编译 CustomItemInfo.cs:51 = 1f）。医疗 v0.5.0
                        // 曾把非 1 值写进该字段导致物品整体放大 2.5~3.25 倍，且本仓库静态规则
                        // 全库禁止 SpriteScale 赋值，因此这里刻意不写、只依赖默认 1f。
                        var info = new CustomItemInfo
                        {
                            ID = spec.Id,
                        };

                        // Awake 阶段只让 id 进 RegisteredItems，绝不把 spec.SpawnFrequency
                        // （ITEM_SPEC_AUDIT §4 判定 219 条全为派生/默认推断值）写进运行时掉落池。
                        // 传 0f 作中性占位；真实频率由 OnItemsSetup 的 LootTuning.ResolveFrequency
                        // 在 Postfix 重新 Register 时覆盖。这样推断数值不进入任何运行时结构。
                        const float neutralFrequency = 0f;
                        ItemRegistry.Register(spec.Id, info, icon, neutralFrequency);
                        result.Succeeded++;
                    }
                    catch (Exception ex)
                    {
                        result.Failed++;
                        var message =
                            $"[WeaponRegistrar] register '{spec.Id}' failed: {ex.GetType().Name}: {ex.Message}";
                        result.AddFailure(message);
                        WeaponLog.Warn(message);
                        WeaponDiagnostics.AddIssue(message);
                    }
                }
            }
        }
        catch (Exception ex)
        {
            // owner scope 建立/释放或遍历本身的异常也必须留痕，绝不静默。
            var message =
                $"[WeaponRegistrar] owner scope failed: {ex.GetType().Name}: {ex.Message}";
            WeaponLog.Warn(message);
            WeaponDiagnostics.AddIssue(message);
        }

        return result;
    }
}
