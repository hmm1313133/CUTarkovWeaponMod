using System;
using CUTarkovWeaponMod.Core;
using CUTarkovWeaponMod.Core.Defs;

namespace CUTarkovWeaponMod.Runtime.Simulation;

/// <summary>
/// 弹药类的「克隆原版 ItemInfo」字段补齐。
///
/// 旧实现：SetupItems Postfix 里 CloneItemInfo(source)，category / slotRotation 来自
/// 原版 riflemagazine / 556round / 12gauge / boxof12gauge 模板，fallback 用 custom/-90。
/// 新实现：Awake 已经注册完整数值，这里在 Item.SetupItems（原版表已建好）之后，
/// 把同一对象（CUCoreLib 注入的 CustomItemInfo）的模板字段补齐，等价于旧克隆。
/// </summary>
public static class AmmoTemplateFields
{
    public static void Apply()
    {
        if (Item.GlobalItems == null) return;

        foreach (var entry in WeaponItemDefs.All)
        {
            if (entry.Magazine == null && entry.AmmoRound == null && entry.AmmoBox == null) continue;
            try
            {
                if (!Item.GlobalItems.TryGetValue(entry.Id, out var info) || info == null) continue;

                var templateId = entry.Magazine?.TemplateId ?? entry.AmmoRound?.TemplateId ?? AmmoBoxDef.TemplateId;
                if (!string.IsNullOrEmpty(templateId) &&
                    Item.GlobalItems.TryGetValue(templateId, out var source) && source != null)
                {
                    info.category = source.category;
                    info.slotRotation = source.slotRotation;
                    if (entry.AmmoBox != null)
                    {
                        // 弹盒旧代码额外克隆 rotSpeed 与 tags。
                        info.rotSpeed = source.rotSpeed;
                        info.tags = source.tags;
                        info.SetTags();
                    }
                }
                else
                {
                    // 旧 CreateFallbackItemInfo / 弹盒 fallback 分支。
                    info.category = entry.AmmoBox != null ? "ammo" : "custom";
                    info.slotRotation = entry.AmmoBox != null ? 0f : -90f;
                }
            }
            catch (Exception ex)
            {
                WeaponLog.Warn($"[AmmoTemplateFields] '{entry.Id}' failed: {ex.Message}");
            }
        }
    }
}
