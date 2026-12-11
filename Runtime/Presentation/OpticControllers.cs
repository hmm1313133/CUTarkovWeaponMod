using System;
using System.Globalization;
using CUTarkovWeaponMod.Core.Defs;
using CUTarkovWeaponMod.Framework;
using UnityEngine;

namespace CUTarkovWeaponMod.Runtime.Presentation;

/// <summary>W3：六个旧倍镜共用的表现控制器；倍率、档位、过渡时长来自定义表。</summary>
public sealed class AttachmentOpticController : MonoBehaviour
{
    private AttachmentDef? _definition;
    private Item? _gunItem;
    private int _mode;
    private float _lastAppliedZoom;

    // 定义缺失时恒为 false。_mode > 0 只可能出现在 Attach 成功之后（此时 _definition 非空），
    // 两种结合顺序在可达状态下等价，这里按意图补括号。
    public bool IsZoomed => _definition != null && (_definition.ZoomFactors.Length == 1 || _mode > 0);
    public int Mode => _mode;
    public string ItemId => _definition?.Id ?? "";
    public float ZoomFactor => _definition == null ? 1f : _definition.ZoomFactors[Math.Min(_mode, _definition.ZoomFactors.Length - 1)];

    public static AttachmentOpticController Attach(Item gunItem, string attachmentId)
    {
        var ctrl = gunItem.GetComponent<AttachmentOpticController>();
        if (ctrl == null) ctrl = gunItem.gameObject.AddComponent<AttachmentOpticController>();
        ctrl._gunItem = gunItem;
        AttachmentDefs.TryGet(attachmentId, out ctrl._definition);
        ctrl._mode = 0;
        return ctrl;
    }

    private void Awake() => _gunItem ??= GetComponent<Item>();

    private void OnDisable()
    {
        if (_lastAppliedZoom == 0f) return;
        if (PlayerCamera.main != null) PlayerCamera.main.zoomTime = 0f;
        _lastAppliedZoom = 0f;
    }

    private void Update()
    {
        if (_gunItem == null || _definition == null) return;
        bool held = IsHeldByPlayer();
        if (held && _definition.ZoomFactors.Length > 1 && Input.GetKeyDown(ScopeZoomKeybindPatch.CurrentKey))
            _mode = (_mode + 1) % _definition.ZoomFactors.Length;
        float target = held && IsZoomed ? _definition.ZoomTransitionTime : 0f;
        if (PlayerCamera.main == null) return;

        // 原版 PlayerCamera.HandleVariables 每帧 zoomTime -= Time.unscaledDeltaTime。
        // 只在目标变化时写一次，几帧后就被衰减回 0（实机 2026-12-11：主机切倍率后立刻被拉回），
        // 所以放大期间必须每帧重申；关闭时仍只在变化时写一次，避免覆盖原版 autozoomgoggles 的 zoomTime。
        if (target > 0f)
        {
            PlayerCamera.main.zoomTime = target;
            _lastAppliedZoom = target;
            return;
        }

        if (Mathf.Approximately(target, _lastAppliedZoom)) return;
        PlayerCamera.main.zoomTime = target;
        _lastAppliedZoom = target;
    }

    /// <summary>当前档位的标称倍率标签（1x / 2x / 3x / 4x / 6x / 8x），来自定义表，不随强度系数变化。</summary>
    public string GetModeLabel()
    {
        var nominals = _definition?.ZoomNominals;
        if (nominals == null || nominals.Length == 0) return "1x";
        int index = Math.Min(_mode, nominals.Length - 1);
        return nominals[index].ToString("0.##", CultureInfo.InvariantCulture) + "x";
    }

    private bool IsHeldByPlayer()
    {
        var body = PlayerCamera.main?.body;
        return body != null && body.GetItem(body.handSlot) == _gunItem;
    }
}
