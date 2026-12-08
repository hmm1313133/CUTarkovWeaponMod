using UnityEngine;

namespace CUTarkovWeaponMod.Framework;

/// <summary>
/// W4：地堡交互的主机权威执行 / 客户端重放入口（审计 L9）。
///
/// 掉落物品只由权威端创建（Utils.Create 会走 Together 同步）；客户端只把交互作为请求发给主机，
/// 收到主机广播后在本机标记为已处理并让建筑销毁，不重复掉落。
/// </summary>
internal static class BunkerUseAuthority
{
    private const float SearchRadius = 1.5f;

    /// <summary>主机：按类型找到组件并权威执行。返回是否找到并执行。</summary>
    internal static bool TryExecute(Vector2 pos, string kind)
    {
        foreach (var hit in Physics2D.OverlapCircleAll(pos, SearchRadius))
        {
            if (hit == null) continue;
            switch (kind)
            {
                case "smu06":
                    if (hit.TryGetComponent<SMU06BagDrop>(out var bag)) { bag.ExecuteAuthoritative(false); return true; }
                    break;
                case "equipmentcrate":
                    if (hit.TryGetComponent<EquipmentCrateDrop>(out var crate)) { crate.ExecuteAuthoritative(false); return true; }
                    break;
                case "ammocrate":
                    if (hit.TryGetComponent<AmmoCrateDrop>(out var ammo)) { ammo.ExecuteAuthoritative(false); return true; }
                    break;
            }
        }
        return false;
    }

    /// <summary>客户端：主机已执行，标记为已处理并让建筑在本机销毁（不掉落）。</summary>
    internal static void MarkHandledAndDestroy(Vector2 pos, string kind)
    {
        foreach (var hit in Physics2D.OverlapCircleAll(pos, SearchRadius))
        {
            if (hit == null) continue;
            bool matched = kind switch
            {
                "smu06" => MarkSmu06(hit),
                "equipmentcrate" => MarkEquipmentCrate(hit),
                "ammocrate" => MarkAmmoCrate(hit),
                _ => false,
            };
            if (!matched) continue;

            var building = hit.GetComponent<BuildingEntity>();
            if (building != null && building.health > 0f) building.health = 0f;
            return;
        }
        Plugin.Log.LogWarning($"[BunkerUse] Replay found no component '{kind}' near {pos}.");
    }

    private static bool MarkSmu06(Collider2D hit)
    {
        if (!hit.TryGetComponent<SMU06BagDrop>(out var bag)) return false;
        bag.MarkHandled();
        return true;
    }

    private static bool MarkEquipmentCrate(Collider2D hit)
    {
        if (!hit.TryGetComponent<EquipmentCrateDrop>(out var crate)) return false;
        crate.MarkHandled();
        return true;
    }

    private static bool MarkAmmoCrate(Collider2D hit)
    {
        if (!hit.TryGetComponent<AmmoCrateDrop>(out var crate)) return false;
        crate.MarkHandled();
        return true;
    }
}
