// 移植自 CUTarkovMedicalMod/Core/MedicalMoodles.cs（医疗 mod v0.5.0）。
// 改写：类名 WeaponMoodles；Moodle key 前缀改 WeaponIds.MoodleKeyPrefix。
using CUCoreLib.Registries;
using UnityEngine;

namespace CUTarkovWeaponMod.Core;

/// <summary>
/// Buff 图标统一走 CUCoreLib MoodleRegistry（官方 key 去重、holdSeconds 自动过期、
/// 动画图标、状态驱动 moodle），取代反射 MoodleManager 图标集合的整套 hack。
/// </summary>
public static class WeaponMoodles
{
    public static void Show(string key, string name, string description, Sprite? icon,
        float holdSeconds = 1.5f)
    {
        if (icon == null) return;
        MoodleRegistry.AddMoodle(
            intensity: 1,
            icon: icon,
            name: string.IsNullOrEmpty(name) ? key : name,
            description: description ?? "",
            critical: false,
            chippedOnly: false,
            important: true,
            key: WeaponIds.MoodleKeyPrefix + key,
            holdSeconds: holdSeconds);
    }

    public static void ShowWithIconId(string key, string name, string description, string iconId,
        float holdSeconds = 1.5f)
    {
        MoodleRegistry.AddMoodle(
            intensity: 1,
            iconId: iconId,
            name: string.IsNullOrEmpty(name) ? key : name,
            description: description ?? "",
            critical: false,
            chippedOnly: false,
            important: true,
            key: WeaponIds.MoodleKeyPrefix + key,
            holdSeconds: holdSeconds);
    }
}
