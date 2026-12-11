using System;
using CUTarkovWeaponMod.Core;
using CUTarkovWeaponMod.Core.Defs;
using UnityEngine;

namespace CUTarkovWeaponMod.Runtime.Simulation;

/// <summary>
/// 食物使用回调：把 11 份逐字复制的 useAction 收敛成一份数据驱动实现。
/// 写入顺序与旧代码一致（Eat → thirst → happiness → sicknessAmount → 音效 → condition），
/// 数值全部来自 <see cref="FoodDef"/>，不在此处新增任何平衡性改动。
///
/// 权威守卫沿用 v2.1.0 的 WeaponExecution.ShouldApplyUseEffect；回调角色细分
/// （单机 / 施救者预测 / 主机权威 / 旁观重放）属于 W4，本批不提前改行为。
/// </summary>
public static class FoodUse
{
    public static void Apply(FoodDef def, Body body, Item item)
    {
        if (!WeaponExecution.ShouldApplyUseEffect(body, item)) return;
        if (def.RequirePositiveCondition && item.condition <= 0f) return;

        body.Eat(def.Nutrition, def.EatWeight);
        if (def.ThirstDelta != 0f) body.thirst += def.ThirstDelta;
        if (def.HappinessDelta != 0f) body.happiness += def.HappinessDelta;
        if (def.SicknessDelta != 0f) body.sicknessAmount += def.SicknessDelta;
        Sound.Play(def.SoundId, body.transform.position);

        switch (def.Consume)
        {
            case FoodConsumeKind.DestroyImmediately:
                UnityEngine.Object.Destroy(item.gameObject);
                break;
            case FoodConsumeKind.ConditionThenDestroy:
                item.condition -= def.ConditionCost;
                if (item.condition <= 0f)
                {
                    item.condition = 0f;
                    UnityEngine.Object.Destroy(item.gameObject);
                }
                break;
            case FoodConsumeKind.ConditionOnly:
                item.condition -= def.ConditionCost;
                break;
        }
    }
}
