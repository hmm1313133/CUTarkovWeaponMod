using System;
using CUTarkovWeaponMod.Core;
using UnityEngine;

namespace CUTarkovWeaponMod.Runtime.Presentation;

/// <summary>
/// 移除从原版 pistol prefab 继承的装饰子物体（实机 2026-12-11：Glock17 / USP / Deagle 都带着原版红色激光）。
///
/// 根因：这三把模组手枪克隆自原版 pistol prefab，prefab 自带一个纯装饰的激光子物体
///（SpriteRenderer 红色长条，无脚本逻辑）；模组只替换主 SpriteRenderer 的贴图，从未移除它。
/// 旧实现 Framework/GunPrefabCleanup.RemoveInheritedLaser 写了清理逻辑但全库零调用方，
/// v3 W6 按「零引用即旧代码」删除，实机确认问题随之回归——本类把逻辑接回真实配置路径。
///
/// 判定（保守，宁可漏删也不误删）：
///   1. 只看子物体，item.transform 本身不动；
///   2. 必须带 SpriteRenderer，且除 Transform / SpriteRenderer 外没有其它组件
///      （粒子、灯、激光线、任何脚本一律保留）；
///   3. 其 sprite 必须与主 SpriteRenderer 的 sprite 不同（模组手枪主贴图已被替换，继承来的装饰必然不同）；
///   4. 名字不在保留名单里（枪口火焰 / 抛壳等原版表现，以及本 mod 自己挂的设备节点）。
/// 每个带 SpriteRenderer 的子物体都记一条日志（删 / 留 + 原因），下一轮实机可直接从日志确认。
/// </summary>
public static class InheritedLaserCleanup
{
    /// <summary>本 mod 自己挂到枪上的节点名（都不含 SpriteRenderer，这里只是兜底）。</summary>
    private static readonly string[] OwnNodeNames =
    {
        "BaldrProLight", "BaldrProLaser", "Klesch2ULight", "TblLaser", "LasTac2Light",
    };

    /// <summary>名字命中即保留：原版枪口火焰 / 抛壳 / 粒子等表现节点。</summary>
    private static readonly string[] KeepNameKeywords =
    {
        "muzzle", "flash", "particle", "smoke", "spark", "shell", "casing", "eject",
    };

    /// <summary>返回被移除的子物体数量。</summary>
    public static int Remove(Item item)
    {
        if (item == null) return 0;

        int removed = 0;
        try
        {
            var mainSr = item.GetComponent<SpriteRenderer>();
            var mainSprite = mainSr != null ? mainSr.sprite : null;

            var nodes = item.GetComponentsInChildren<Transform>(true);
            foreach (var node in nodes)
            {
                if (node == null || node == item.transform) continue;

                var sr = node.GetComponent<SpriteRenderer>();
                if (sr == null) continue; // 非贴图节点（粒子 / 灯 / 激光线）不动

                string nodeName = node.name ?? "";

                if (Array.IndexOf(OwnNodeNames, nodeName) >= 0)
                {
                    WeaponLog.Info($"[LaserCleanup] '{item.id}' keep '{nodeName}' (mod device node).");
                    continue;
                }

                if (MatchesAny(nodeName, KeepNameKeywords))
                {
                    WeaponLog.Info($"[LaserCleanup] '{item.id}' keep '{nodeName}' (name matches a vanilla effect keyword).");
                    continue;
                }

                if (!IsDecorationOnly(node))
                {
                    WeaponLog.Info($"[LaserCleanup] '{item.id}' keep '{nodeName}' (has components beyond Transform/SpriteRenderer).");
                    continue;
                }

                var sprite = sr.sprite;
                if (sprite == null || mainSprite == null || sprite == mainSprite)
                {
                    WeaponLog.Info($"[LaserCleanup] '{item.id}' keep '{nodeName}' (sprite same as main or missing).");
                    continue;
                }

                WeaponLog.Info($"[LaserCleanup] '{item.id}' removing inherited decoration '{nodeName}' (sprite='{sprite.name}').");
                // 配置流程（模板预创建 / 读档恢复 / Item.Start）都不是渲染回调，可安全立即销毁；
                // 延迟销毁会让紧接着克隆出来的实例再次带上激光。
                UnityEngine.Object.DestroyImmediate(node.gameObject);
                removed++;
            }
        }
        catch (Exception ex)
        {
            WeaponLog.Warn($"[LaserCleanup] '{item.id}' failed: {ex.Message}");
        }

        return removed;
    }

    private static bool IsDecorationOnly(Transform node)
    {
        foreach (var comp in node.GetComponents<Component>())
        {
            if (comp == null) continue;
            if (comp is Transform || comp is SpriteRenderer) continue;
            return false;
        }
        return true;
    }

    private static bool MatchesAny(string name, string[] keywords)
    {
        foreach (var kw in keywords)
            if (name.IndexOf(kw, StringComparison.OrdinalIgnoreCase) >= 0) return true;
        return false;
    }
}