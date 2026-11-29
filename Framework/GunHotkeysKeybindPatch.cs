using CUTarkovWeaponMod.Core;
using System;
using CUCoreLib.Data;
using CUCoreLib.Registries;
using HarmonyLib;
using UnityEngine;

namespace CUTarkovWeaponMod.Framework;

/// <summary>
/// 枪械快捷键注册（仅保留"检视弹药"）。
///
/// 正式版设计：`PlayerCamera.GunRack()` / `GunEjectMag()` 只由 `charType == 1`（marksman，SAW-03）
/// 在 `PlayerCamera.Update` 中通过原版 `marksmanrack`（默认 E）/ `marksmanunload`（默认 G）调用；
/// `GunToggleSafety()` 原版没有任何按键入口。
///
/// 因此本模组不再注册拉栓 / 卸弹匣 / 保险三个键位（避免给非 marksman 角色额外能力，
/// 也避免与原版 E/G 重复）。只保留"检视弹药"——纯信息展示，不改变战斗平衡，默认 C。
/// </summary>
public static class GunHotkeysKeybindPatch
{
    public const string CheckAmmoSettingName = WeaponIds.CheckAmmoKey;

    /// <summary>当前检查弹药键位（默认 C）。</summary>
    public static KeyCode CheckAmmoKey => GetKey(CheckAmmoSettingName, KeyCode.C);

    private static KeyCode GetKey(string name, KeyCode fallback)
    {
        if (Settings.settings == null) return fallback;
        foreach (var s in Settings.settings)
        {
            if (s is SettingKeybind kb && kb.name == name)
                return kb.value;
        }
        return fallback;
    }

    private static bool _registered;

    [HarmonyPatch(typeof(Settings), nameof(Settings.EnsureLoaded))]
    [HarmonyPostfix]
    public static void EnsureLoaded_Postfix()
    {
        TryRegister();
    }

    public static void Tick()
    {
        if (!_registered)
            TryRegister();
    }

    private static void TryRegister()
    {
        if (_registered) return;

        try
        {
            // 仅当 SettingKeybind 真正写入 Settings.settings 才算成功；失败保持 _registered=false，
            // 让 Plugin.Update 的每帧 Tick() 继续重试（Awake 时 Settings 未就绪不再导致改键永久丢失）。
            bool ok = ModOptionKeybindHelper.RegisterKeybind(
                CheckAmmoSettingName,
                "Check Ammo",
                "Check the ammo count of the held gun.",
                KeyCode.C,
                value => { });

            if (!ok) return;
            _registered = true;
            ModOptionLocaleInjector.Inject();
            Plugin.Log.LogInfo("[GunHotkeys] Registered 'Check Ammo' (default C); rack/unload/safety follow vanilla marksman bindings.");
        }
        catch (Exception ex)
        {
            Plugin.Log.LogWarning($"[GunHotkeys] Registration failed: {ex.Message}");
        }
    }
}
