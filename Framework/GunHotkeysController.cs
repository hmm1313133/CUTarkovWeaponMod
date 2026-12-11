using UnityEngine;

namespace CUTarkovWeaponMod.Framework;

/// <summary>
/// 枪械快捷键控制器（仅"检视弹药"）。
///
/// 拉栓 / 卸弹匣 / 保险已交还原版：只有 marksman（charType == 1）能使用
/// `marksmanrack` / `marksmanunload`，由 `PlayerCamera.Update` 直接调用 `GunRack` / `GunEjectMag`。
/// 本模组只保留"检视弹药"（默认 C）——复用 HHS-1 的检查弹匣 UI，纯信息展示。
/// </summary>
public static class GunHotkeysController
{
    public static void Tick()
    {
        var body = PlayerCamera.main?.body;
        if (body == null) return;

        // 改枪面板打开时不响应
        if (GunsmithPanel.IsOpen) return;

        var gunItem = body.GetItem(body.handSlot);
        if (gunItem == null) return;
        if (gunItem.GetComponent<GunScript>() == null) return;

        if (Input.GetKeyDown(GunHotkeysKeybindPatch.CheckAmmoKey))
        {
            Hhs1ZoomUiPatch.OnCheckMagClicked(PlayerCamera.main!);
        }
    }
}
