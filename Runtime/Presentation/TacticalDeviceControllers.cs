using System;
using CUTarkovWeaponMod.Framework;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace CUTarkovWeaponMod.Runtime.Presentation;

/// <summary>四款战术设备的运行时参数；系数取自旧物品类。</summary>
public static class TacticalDeviceParameters
{
    public const string BaseGameItemId = "flashlight";
    public const string LasTac2ItemKey = "lastac2";
    public const string Klesch2UItemKey = "klesch2u";
    public const string BaldrProItemKey = "baldrpro";
    public const string TblItemKey = "tbl";

    private static bool _lasTacResolved;
    private static bool _kleschResolved;
    private static bool _baldrResolved;

    public static float LasTacHighDrainPerSecond => 1f / 1200f;
    public static float LasTacLowDrainPerSecond => 1f / 2400f;
    public static float KleschDrainPerSecond => 1f / 660f;
    public static float BaldrLaserDrainPerSecond => 1f / 3600f;
    public static float BaldrLightDrainPerSecond => 1f / 2100f;
    public static float BaldrBothDrainPerSecond => 1f / 1800f;
    public static float TblDrainPerSecond => 1f / 4800f;

    public static float LasTacHighIntensity { get; private set; } = 0.7f;
    public static float LasTacHighRadius { get; private set; } = 2f;
    public static float LasTacLowIntensity { get; private set; } = 0.49f;
    public static float LasTacLowRadius { get; private set; } = 1.4f;
    public static float LasTacOuterAngle { get; private set; } = 60f;
    public static float KleschIntensity { get; private set; } = 1.4f;
    public static float KleschRadius { get; private set; } = 4f;
    public static float KleschOuterAngle { get; private set; } = 60f;
    public static float BaldrIntensity { get; private set; } = 0.98f;
    public static float BaldrRadius { get; private set; } = 2.8f;
    public static float BaldrOuterAngle { get; private set; } = 60f;

    public const float BaldrLaserRange = 14f;
    public const float TblLaserRange = 14f;
    public const float TblLaserWidth = 0.09f;

    public static void ResolveLasTac2()
    {
        if (_lasTacResolved) return;
        _lasTacResolved = true;
        Framework.TacticalLightHelper.EnsureVanillaParamsResolved();
        LasTacHighIntensity = Framework.TacticalLightHelper.VanillaIntensity * 0.5f;
        LasTacHighRadius = Framework.TacticalLightHelper.VanillaRadius * 0.5f;
        LasTacLowIntensity = Framework.TacticalLightHelper.VanillaIntensity * 0.35f;
        LasTacLowRadius = Framework.TacticalLightHelper.VanillaRadius * 0.35f;
        LasTacOuterAngle = Framework.TacticalLightHelper.VanillaAngle;
        Plugin.Log.LogInfo($"[LAS/TAC 2] Vanilla → high(50%)={LasTacHighIntensity:F2}/{LasTacHighRadius:F2}, low(35%)={LasTacLowIntensity:F2}/{LasTacLowRadius:F2}.");
    }

    public static void ResolveKlesch2U()
    {
        if (_kleschResolved) return;
        _kleschResolved = true;
        Framework.TacticalLightHelper.EnsureVanillaParamsResolved();
        KleschIntensity = Framework.TacticalLightHelper.VanillaIntensity;
        KleschRadius = Framework.TacticalLightHelper.VanillaRadius;
        KleschOuterAngle = Framework.TacticalLightHelper.VanillaAngle;
        Plugin.Log.LogInfo($"[Klesch-2U] Vanilla (100%) → int={KleschIntensity:F2} r={KleschRadius:F2} angle={KleschOuterAngle:F1}.");
    }

    public static void ResolveBaldrPro()
    {
        if (_baldrResolved) return;
        _baldrResolved = true;
        Framework.TacticalLightHelper.EnsureVanillaParamsResolved();
        BaldrIntensity = Framework.TacticalLightHelper.VanillaIntensity * 0.7f;
        BaldrRadius = Framework.TacticalLightHelper.VanillaRadius * 0.7f;
        BaldrOuterAngle = Framework.TacticalLightHelper.VanillaAngle;
        Plugin.Log.LogInfo($"[Baldr Pro] Vanilla (70%) → int={BaldrIntensity:F2} r={BaldrRadius:F2} angle={BaldrOuterAngle:F1}.");
    }
}

/// <summary>
/// Klesch-2U 战术手电控制器（挂在枪上）。单照明模式：关/开。
/// 电量存于 GunAttachmentHolder.kleschCharge；枪丢地/放背仍发光耗电。
/// </summary>
public sealed class Klesch2UController : MonoBehaviour
{
    private const string LightObjectName = "Klesch2ULight";

    private Item? _gunItem;
    private GameObject? _lightObj;
    private Light2D? _light;
    private bool _on;

    public bool IsOn => _light != null && _light.enabled;

    public static Klesch2UController Attach(Item gunItem)
    {
        if (gunItem == null) return null!;
        var ctrl = gunItem.gameObject.GetComponent<Klesch2UController>();
        if (ctrl != null)
        {
            // 已存在：保留当前开关状态，不重置。
            ctrl._gunItem = gunItem;
            return ctrl;
        }

        ctrl = gunItem.gameObject.AddComponent<Klesch2UController>();
        ctrl._gunItem = gunItem;
        ctrl._on = false;
        return ctrl;
    }

    /// <summary>当前开关状态（供全量状态同步读取）。</summary>
    public int NetworkState => _on ? 1 : 0;

    /// <summary>从多人同步消息设置开关状态。</summary>
    public void SetNetworkOn(bool on)
    {
        _on = on;
    }

    private void Awake()
    {
        TacticalDeviceParameters.ResolveKlesch2U();
        if (_gunItem == null) _gunItem = GetComponent<Item>();
    }

    private void OnDestroy() => DestroyLight();

    private void Update()
    {
        if (_gunItem == null) return;

        bool held = IsHeldByPlayer();
        // 战术设备键：仅当玩家手持此枪时切换（避免多把带灯的枪同时切换）
        if (held && Input.GetKeyDown(TacticalDeviceKeybindPatch.CurrentKey))
        {
            _on = !_on;
            Plugin.Log.LogInfo($"[Klesch-2U] {( _on ? "ON" : "OFF" )}.");
            if (_gunItem != null)
                WeaponMpSync.SyncTacticalState(_gunItem, TacticalDeviceParameters.Klesch2UItemKey, _on ? 1 : 0);
        }

        UpdateLight();
    }

    private bool IsHeldByPlayer()
    {
        var body = PlayerCamera.main?.body;
        if (body == null || _gunItem == null) return false;
        return body.GetItem(body.handSlot) == _gunItem;
    }

    private void UpdateLight()
    {
        var holder = _gunItem != null ? _gunItem.GetComponent<GunAttachmentHolder>() : null;
        if (holder == null) { ApplyLight(false); return; }

        bool wantLit = _on && holder.kleschCharge > 0f;
        if (wantLit)
        {
            holder.kleschCharge -= TacticalDeviceParameters.KleschDrainPerSecond * Time.deltaTime;
            if (holder.kleschCharge <= 0f)
            {
                holder.kleschCharge = 0f;
                _on = false;
                wantLit = false;
                Plugin.Log.LogInfo("[Klesch-2U] Battery depleted, turned off.");
            }
            ApplyLight(true);
        }
        else
        {
            ApplyLight(false);
        }
    }

    private void ApplyLight(bool lit)
    {
        if (lit)
        {
            EnsureLight();
            if (_light != null)
            {
                _light.enabled = true;
                _light.intensity = TacticalDeviceParameters.KleschIntensity;
                _light.pointLightOuterRadius = TacticalDeviceParameters.KleschRadius;
                _light.pointLightOuterAngle = TacticalDeviceParameters.KleschOuterAngle;
            }
        }
        else if (_light != null)
        {
            _light.enabled = false;
        }
    }

    private void EnsureLight()
    {
        if (_lightObj != null && _light != null) return;
        if (_gunItem == null) return;

        // 克隆原版 flashlight prefab 的 Light2D，保证 URP 渲染器配置一致
        Light2D? newLight = null;
        try
        {
            var prefab = Resources.Load<GameObject>(TacticalDeviceParameters.BaseGameItemId);
            var prefabLight = prefab != null ? prefab.GetComponentInChildren<Light2D>() : null;
            if (prefabLight != null)
            {
                var go = UnityEngine.Object.Instantiate(prefabLight.gameObject, _gunItem.transform);
                go.name = LightObjectName;
                foreach (var comp in go.GetComponents<Component>())
                {
                    if (comp is Transform || comp is Light2D) continue;
                    UnityEngine.Object.Destroy(comp);
                }
                go.transform.localPosition = GetLightLocalPos();
                go.transform.localRotation = Quaternion.Euler(0f, 0f, -90f);
                newLight = go.GetComponent<Light2D>();
                newLight.color = new Color(1f, 0.97f, 0.85f, 1f);
                newLight.enabled = false;
            }
        }
        catch (Exception ex)
        {
            Plugin.Log.LogWarning($"[Klesch-2U] Clone light failed: {ex.Message}");
        }

        if (newLight == null)
        {
            var go = new GameObject(LightObjectName);
            go.transform.SetParent(_gunItem.transform, false);
            go.transform.localPosition = GetLightLocalPos();
            go.transform.localRotation = Quaternion.Euler(0f, 0f, -90f);
            newLight = go.AddComponent<Light2D>();
            newLight.lightType = Light2D.LightType.Point;
            newLight.color = new Color(1f, 0.97f, 0.85f, 1f);
            newLight.pointLightOuterAngle = 60f;
            newLight.falloffIntensity = 0.5f;
            newLight.enabled = false;
        }

        _lightObj = newLight.gameObject;
        _light = newLight;
    }

    private void DestroyLight()
    {
        if (_lightObj != null)
        {
            UnityEngine.Object.Destroy(_lightObj);
            _lightObj = null;
            _light = null;
        }
    }

    /// <summary>
    /// 光照起点（相对枪 transform 的 world 单位，PPI 14）。
    /// 基准 = AKM 护木位置（往右 22px、往上 2px）。
    /// SKS（贴图宽 158）时手电贴图往右移，光照起点也往右 13px。
    /// </summary>
    private Vector3 GetLightLocalPos()
    {
        float x = 22f / 14f;
        float y = 2f / 14f;
        if (_gunItem != null)
        {
            if (string.Equals(_gunItem.id, "sks", StringComparison.OrdinalIgnoreCase))
                x += 13f / 14f;
            else if (string.Equals(_gunItem.id, "axmc", StringComparison.OrdinalIgnoreCase))
            {
                // AXMC：灯光往右 15px、往下 4px（PPI 13.2）
                x += 15f / 13.2f;
                y -= 4f / 13.2f;
            }
            else if (string.Equals(_gunItem.id, "dvl10", StringComparison.OrdinalIgnoreCase))
            {
                // DVL：灯光往右 15px、往下 6px（PPI 13.2）
                x += 15f / 13.2f;
                y -= 6f / 13.2f;
            }
            else if (string.Equals(_gunItem.id, "deagle", StringComparison.OrdinalIgnoreCase))
            {
                // 沙鹰等手枪：光源向左 1px、向下 4px（PPI 14）
                x -= 1f / 14f;
                y -= 4f / 14f;
            }
        }
        return new Vector3(x, y, 0f);
    }

    /// <summary>关闭并销毁灯（卸下时调用）。</summary>
    public void Shutdown()
    {
        _on = false;
        DestroyLight();
    }
}

/// <summary>
/// TBL 蓝色激光控制器（挂在枪上）。单模式：关/开。
/// 电量存于 GunAttachmentHolder.tblCharge；枪丢地/放背仍发射耗电。
/// </summary>
public sealed class TblController : MonoBehaviour
{
    private const string LaserObjectName = "TblLaser";

    private Item? _gunItem;
    private GameObject? _laserObj;
    private LineRenderer? _laserLine;
    private bool _on;

    public bool IsOn => _laserLine != null && _laserLine.gameObject.activeSelf;

    public static TblController Attach(Item gunItem)
    {
        if (gunItem == null) return null!;
        var ctrl = gunItem.gameObject.GetComponent<TblController>();
        if (ctrl != null)
        {
            // 已存在：保留当前开关状态，不重置。
            ctrl._gunItem = gunItem;
            return ctrl;
        }

        ctrl = gunItem.gameObject.AddComponent<TblController>();
        ctrl._gunItem = gunItem;
        ctrl._on = false;
        return ctrl;
    }

    /// <summary>当前开关状态（供全量状态同步读取）。</summary>
    public int NetworkState => _on ? 1 : 0;

    /// <summary>从多人同步消息设置开关状态。</summary>
    public void SetNetworkOn(bool on)
    {
        _on = on;
    }

    private void Awake()
    {
        if (_gunItem == null) _gunItem = GetComponent<Item>();
    }

    private void OnDestroy() => DestroyLaser();

    private void Update()
    {
        if (_gunItem == null) return;

        bool held = IsHeldByPlayer();
        // 战术设备键：仅当玩家手持此枪时切换档位
        if (held && Input.GetKeyDown(TacticalDeviceKeybindPatch.CurrentKey))
        {
            _on = !_on;
            Plugin.Log.LogInfo($"[TBL] {( _on ? "ON" : "OFF" )}.");
            if (_gunItem != null)
                WeaponMpSync.SyncTacticalState(_gunItem, TacticalDeviceParameters.TblItemKey, _on ? 1 : 0);
        }

        UpdateLaser();
    }

    private bool IsHeldByPlayer()
    {
        var body = PlayerCamera.main?.body;
        if (body == null || _gunItem == null) return false;
        return body.GetItem(body.handSlot) == _gunItem;
    }

    private void UpdateLaser()
    {
        var holder = _gunItem != null ? _gunItem.GetComponent<GunAttachmentHolder>() : null;
        if (holder == null) { ApplyLaser(false); return; }

        bool wantLit = _on && holder.tblCharge > 0f;
        if (wantLit)
        {
            holder.tblCharge -= TacticalDeviceParameters.TblDrainPerSecond * Time.deltaTime;
            if (holder.tblCharge <= 0f)
            {
                holder.tblCharge = 0f;
                _on = false;
                wantLit = false;
                Plugin.Log.LogInfo("[TBL] Battery depleted, turned off.");
            }
            ApplyLaser(true);
        }
        else
        {
            ApplyLaser(false);
        }
    }

    private void ApplyLaser(bool lit)
    {
        if (!lit)
        {
            if (_laserObj != null) _laserObj.SetActive(false);
            return;
        }
        EnsureLaser();
        if (_laserObj == null || _laserLine == null || _gunItem == null) return;

        // 发射位置：与其它战术设备一致（AKM 中间往右 22px、往上 2px，PPI14）
        Vector2 start = _gunItem.transform.TransformPoint(GetLightLocalPos());

        // 方向：手持时游戏用 body.isRight 决定朝向（GunScript.Fire 中 num = body.isRight ? 1 : -1，
        // 枪械 transform.right 始终朝右，转身朝左靠 body.isRight=false 反向）。
        // 丢下/放背时枪是独立物体，激光应朝枪械自身朝向（transform.right），不受玩家朝向影响。
        // 多人下不能只判断“本地玩家手持”：别人手上的枪要用枪所属的 Body 判断朝向，
        // 否则会按本地玩家面向决定方向，导致激光反向。
        var ownerBody = _gunItem != null ? _gunItem.GetComponentInParent<Body>() : null;
        Vector2 dir;
        if (ownerBody != null)
        {
            bool isRight = ownerBody.isRight;
            dir = (Vector2)_gunItem!.transform.right * (isRight ? 1f : -1f);
        }
        else
        {
            dir = (Vector2)_gunItem!.transform.right;
        }

        float len = TacticalDeviceParameters.TblLaserRange;

        // 射线截断在障碍物：仅手持时执行。
        // 丢下时若仍做截断，激光起点（枪身）会立即命中地面 → hit.distance 极小 → 缩成"一个点"。
        if (IsHeldByPlayer())
        {
            var hit = Physics2D.Raycast(start, dir, len);
            if (hit.collider != null) len = Mathf.Max(0.5f, hit.distance);
        }

        _laserObj.SetActive(true);
        _laserLine.SetPosition(0, start);
        _laserLine.SetPosition(1, start + dir * len);
        var sr = _gunItem.GetComponent<SpriteRenderer>();
        _laserLine.sortingOrder = (sr != null ? sr.sortingOrder : 0) + 2;
    }

    private void EnsureLaser()
    {
        if (_laserObj != null && _laserLine != null) return;
        if (_gunItem == null) return;

        var go = new GameObject(LaserObjectName);
        go.transform.SetParent(_gunItem.transform, false);
        var line = go.AddComponent<LineRenderer>();
        line.positionCount = 2;
        line.useWorldSpace = true;
        line.startWidth = TacticalDeviceParameters.TblLaserWidth;
        line.endWidth = TacticalDeviceParameters.TblLaserWidth;
        // 蓝色激光：枪口端亮蓝，远端渐隐
        line.startColor = new Color(0.12f, 0.5f, 1f, 1f);
        line.endColor = new Color(0.12f, 0.5f, 1f, 0f);
        line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        line.receiveShadows = false;
        line.numCapVertices = 4;
        line.numCornerVertices = 0;
        line.loop = false;

        // 材质：优先克隆游戏 Special/PickupLine prefab 的 LineRenderer 材质（URP 已验证），失败回退 Sprites/Default
        Material? mat = null;
        try
        {
            var pickup = Resources.Load<GameObject>("Special/PickupLine");
            var pickupLine = pickup != null ? pickup.GetComponent<LineRenderer>() : null;
            if (pickupLine != null && pickupLine.sharedMaterial != null)
                mat = UnityEngine.Object.Instantiate(pickupLine.sharedMaterial);
        }
        catch (Exception ex) { Plugin.Log.LogWarning($"[TBL] PickupLine material: {ex.Message}"); }

        if (mat == null)
        {
            var shader = Shader.Find("Sprites/Default");
            if (shader != null) mat = new Material(shader);
        }
        if (mat != null) line.sharedMaterial = mat;

        _laserObj = go;
        _laserLine = line;
    }

    private void DestroyLaser()
    {
        if (_laserObj != null)
        {
            UnityEngine.Object.Destroy(_laserObj);
            _laserObj = null;
            _laserLine = null;
        }
    }

    /// <summary>
    /// 激光起点（相对枪 transform 的 world 单位，PPI 14）。
    /// 基准 = AKM 护木位置（往右 22px、往上 2px）。
    /// SKS（贴图宽 158）时手电贴图往右移，激光起点也往右 13px。
    /// </summary>
    private Vector3 GetLightLocalPos()
    {
        float x = 22f / 14f;
        float y = 2f / 14f;
        if (_gunItem != null)
        {
            if (string.Equals(_gunItem.id, "sks", StringComparison.OrdinalIgnoreCase))
                x += 13f / 14f;
            else if (string.Equals(_gunItem.id, "axmc", StringComparison.OrdinalIgnoreCase))
            {
                // AXMC：灯光往右 15px、往下 4px（PPI 13.2）
                x += 15f / 13.2f;
                y -= 4f / 13.2f;
            }
            else if (string.Equals(_gunItem.id, "dvl10", StringComparison.OrdinalIgnoreCase))
            {
                // DVL：灯光往右 15px、往下 6px（PPI 13.2）
                x += 15f / 13.2f;
                y -= 6f / 13.2f;
            }
            else if (string.Equals(_gunItem.id, "deagle", StringComparison.OrdinalIgnoreCase))
            {
                // 沙鹰等手枪：光源向左 1px、向下 4px（PPI 14）
                x -= 1f / 14f;
                y -= 4f / 14f;
            }
        }
        return new Vector3(x, y, 0f);
    }

    /// <summary>关闭并销毁激光（卸下时调用）。</summary>
    public void Shutdown()
    {
        _on = false;
        DestroyLaser();
    }
}
