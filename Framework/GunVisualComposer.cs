using CUTarkovWeaponMod.Core;
using System;
using System.Collections.Generic;
using System.Reflection;
using CUCoreLib.Helpers;
using UnityEngine;



/// <summary>
/// 枪械配件视觉合成器（方案 A 的无抖动终极实现）。
///
/// 把配件像素在运行时直接 alpha 合成进主枪械贴图，生成一张**新的完整枪械贴图**，
/// 替换 GunScript.normalSprite 等 4 个状态引用。配件与枪械变成同一张图，
/// 任何来源的抖动（帧动画 / transform 旋转）都作用于整张图，物理上不可能不同步。
///
/// 合成时机（一次性，非每帧）：安装/卸下配件、装/卸弹鼓、存档恢复。
/// </summary>
namespace CUTarkovWeaponMod.Framework;

public static class GunVisualComposer
{
    public const string SuppressorLayerName = "hexagonakm";
    public const string HandguardLayerName = "moeakm";

    // 护木相对枪械 transform（pivot 点）的像素偏移（PPI 14）：
    // 用户指定：AKM 中间往右 22px、往上 2px。
    public const float HandguardOffsetPxX = 22f;
    public const float HandguardOffsetPxY = 2f;

    // 枪托位置：枪械最尾部（AKM 左端）。X 负方向=尾部。
    private const float StockOffsetPxX = -13f;
    // CQR47 一体式枪托：相对普通枪托整体偏移。
    // 往右 4px（再往右 2px），向下 3px。
    private const float CqrStockOffsetPxX = 4f;
    private const float CqrStockOffsetPxY = -3f;
    private const float StockOffsetPxY = 0f;

    /// <summary>纹理叠加层（消音器、护木、手电、激光器、枪托等配件）。</summary>
    internal sealed class OverlayLayer
    {
        public Texture2D Texture = null!;
        public int CenterX;   // 配件中心在基础贴图纹理中的 X（像素，相对左下角）
        public int CenterY;   // 配件中心在基础贴图纹理中的 Y（像素，相对左下角，向上为正）
        public float Scale = 1f; // 配件绘制缩放（>1 放大，中心不变）。用于 SKS 等大尺寸枪械贴图上的配件
        // 绘制裁剪（可选）：只绘制贴图 x < CropRightX 的部分（相对贴图坐标，未缩放）。
        // 用于 Tapco 等覆盖范围过大的配件，避免盖住弹匣/弹仓区域。
        public float? CropRightX;
        public bool HasErase; // 是否在绘制前擦除（清透明）下方矩形区域
        public int EraseW;    // 擦除矩形宽（以 center 为中心）
        public int EraseH;    // 擦除矩形高（以 center 为中心）
        // 不对称擦除边界（可选）：若设置 EraseLeftX/RightX/TopY/BotY（绝对值），则优先用它们，
        // 否则回退到以 center 为中心的对称 EraseW/EraseH。
        public float? EraseLeftX;
        public float? EraseRightX;
        public float? EraseTopY;
        public float? EraseBotY;
        // 三角形切除（可选）：擦除区域右侧不再是垂直边界，而是从右上角斜切到右下角，
        // 形成三角形缺口——用于贴合 AKM 后握把轮廓，避免矩形右边界切掉握把。
        // 当 EraseTriangleRight = true 时，右侧斜边从 (EraseRightX, EraseTopY) 到
        // (EraseRightX - EraseTriangleWidth, EraseBotY) 线性收窄。
        public bool EraseTriangleRight;
        public float EraseTriangleWidth;
        // 右边界向下线性扩展（可选）：擦除区域右边界从顶部到底部线性向右扩展
        // EraseRightExpandBottom 像素（顶部不扩展，底部全量扩展）。
        // 用于一体式枪托：下部（握把处）裁切比上部更靠右。
        public float EraseRightExpandBottom;
    }

    /// <summary>
    /// 根据当前配件/弹鼓状态，重新合成枪械的 4 个状态贴图并刷新渲染。
    /// 返回 true 表示已由本合成器处理（贴图与背包图标都已更新），
    /// 调用方无需再调用 <see cref="ApplyStateInventoryIcon"/>。
    /// </summary>
    public static bool Rebuild(Item gunItem)
    {
        if (gunItem == null) return false;
        try
        {
            var gun = gunItem.GetComponent<GunScript>();
            if (gun == null) return false;

            // 配件视觉合成适用于 AKM / SKS / AXMC / 沙鹰（护木/枪托/手电/枪口/瞄准镜等配件）。
            // 其他枪械装弹匣时不应替换为基础贴图。
            bool isAkm = string.Equals(gunItem.id, "akm", StringComparison.OrdinalIgnoreCase);
            bool isSks = string.Equals(gunItem.id, "sks", StringComparison.OrdinalIgnoreCase);
            bool isAxmc = string.Equals(gunItem.id, "axmc", StringComparison.OrdinalIgnoreCase);
            bool isDeagle = string.Equals(gunItem.id, "deagle", StringComparison.OrdinalIgnoreCase);
            bool isDvl10 = string.Equals(gunItem.id, "dvl10", StringComparison.OrdinalIgnoreCase);
            bool isGlock = string.Equals(gunItem.id, "glock17", StringComparison.OrdinalIgnoreCase);
            bool isP90 = string.Equals(gunItem.id, "p90", StringComparison.OrdinalIgnoreCase);
            bool isUmp = string.Equals(gunItem.id, "ump45", StringComparison.OrdinalIgnoreCase);
            if (!isAkm && !isSks && !isAxmc && !isDeagle && !isDvl10 && !isGlock && !isP90 && !isUmp)
                return false;

            var holder = gunItem.GetComponent<GunAttachmentHolder>();

            bool HasAttachment(string id)
                => holder != null && holder.attachmentIds != null && holder.attachmentIds.Contains(id);
            bool isDrum = holder != null && holder.currentMagId.Equals("x47mag", StringComparison.OrdinalIgnoreCase);
            bool hasWt0032 = HasAttachment("wt0032_1");
            bool hasMtu017 = HasAttachment("mtu017");

            // 1. 基础贴图（有弹匣态 / 无弹匣态）
            Sprite? baseWithMag;
            Sprite? baseNoMag;
            if (isSks)
            {
                // SKS：基础贴图按当前供弹方式选择（sks_10 / sks_magout / sks_sksa5），
                // 与 UpdateSksVisual 的判定一致，保证卸弹仓/装弹匣后基础贴图正确。
                baseWithMag = Runtime.Presentation.GunVisuals.SksCurrentBaseIcon(gunItem);
                baseNoMag = baseWithMag;
                // 若已装 UAS，基础贴图用带 UAS 的合成（见下方 UAS 层）
            }
            else if (isAxmc)
            {
                baseWithMag = Runtime.Presentation.GunVisuals.BaseIcon("axmc");
                baseNoMag = baseWithMag;
            }
            else if (isDeagle)
            {
                baseWithMag = Runtime.Presentation.GunVisuals.BaseIcon("deagle");
                baseNoMag = baseWithMag;
            }
            else if (isGlock)
            {
                // 格洛克：基础贴图按当前弹匣选择（原版 glock.png / Big Stick / G 50发弹鼓）
                bool isBigStick = holder != null
                    && holder.currentMagId.Equals("bigstick_mag", StringComparison.OrdinalIgnoreCase);
                bool isG50 = holder != null
                    && holder.currentMagId.Equals("g50_mag", StringComparison.OrdinalIgnoreCase);
                if (isBigStick)
                    baseWithMag = WeaponAssets.GetIconAtPpuAndPivot("guns/glock/glock_bigstick.png", "gun", 27f, new Vector2(0.75f, 0.75f)) ?? Runtime.Presentation.GunVisuals.BaseIcon("glock17");
                else if (isG50)
                    baseWithMag = WeaponAssets.GetIconAtPpuAndPivot("guns/glock/glock_g50.png", "gun", 27f, new Vector2(0.75f, 0.75f)) ?? Runtime.Presentation.GunVisuals.BaseIcon("glock17");
                else
                    baseWithMag = Runtime.Presentation.GunVisuals.BaseIcon("glock17");
                baseNoMag = Runtime.Presentation.GunVisuals.NoMagIcon("glock17") ?? baseWithMag;
            }
            else if (isP90)
            {
                baseWithMag = Runtime.Presentation.GunVisuals.BaseIcon("p90");
                baseNoMag = Runtime.Presentation.GunVisuals.NoMagIcon("p90") ?? baseWithMag;
            }
            else if (isUmp)
            {
                baseWithMag = Runtime.Presentation.GunVisuals.BaseIcon("ump45");
                baseNoMag = Runtime.Presentation.GunVisuals.NoMagIcon("ump45") ?? baseWithMag;
            }
            else if (isDvl10)
            {
                // DVL-10：装消音套件时替换整枪贴图为消音版
                if (HasAttachment("dvl10_silenced"))
                {
                    baseWithMag = Runtime.Presentation.AttachmentVisuals.DvlSilencedGun(false) ?? Runtime.Presentation.GunVisuals.BaseIcon("dvl10");
                    baseNoMag = Runtime.Presentation.AttachmentVisuals.DvlSilencedGun(true) ?? baseWithMag;
                }
                else
                {
                    baseWithMag = Runtime.Presentation.GunVisuals.BaseIcon("dvl10");
                    baseNoMag = baseWithMag;
                }
            }
            else if (isDrum)
            {
                baseWithMag = Runtime.Presentation.GunVisuals.DrumIcon("akm") ?? Runtime.Presentation.GunVisuals.BaseIcon("akm");
                baseNoMag = baseWithMag;
            }
            else
            {
                baseWithMag = Runtime.Presentation.GunVisuals.BaseIcon("akm");
                baseNoMag = Runtime.Presentation.GunVisuals.NoMagIcon("akm") ?? baseWithMag;
            }
            if (baseWithMag == null) return false;

            // 2. 收集配件叠加层：物品与资源来自定义表，绘制顺序保持 v2.1.0。
            var overlays = new List<OverlayLayer>();
            foreach (var id in isUmp ? UmpVisualOrder : GeneralVisualOrder)
            {
                if (!Core.Defs.AttachmentDefs.TryGet(id, out var def) || def.NoOverlay || !HasAttachment(id)) continue;
                var tex = Runtime.Presentation.AttachmentVisuals.Texture(def.Id);
                if (tex == null) continue;
                if (isUmp)
                {
                    switch (def.Visual)
                    {
                        case Core.Defs.AttachmentVisualKind.UmpMuzzle: AddUmpOemLayer(overlays, gun, baseWithMag, tex); break;
                        case Core.Defs.AttachmentVisualKind.Foregrip: AddUmpForegripLayer(overlays, baseWithMag, tex); break;
                        case Core.Defs.AttachmentVisualKind.Tactical: AddUmpTacticalLayer(overlays, baseWithMag, tex); break;
                        case Core.Defs.AttachmentVisualKind.Sight: AddUmpSightLayer(overlays, baseWithMag, tex); break;
                    }
                    continue;
                }
                switch (def.Visual)
                {
                    case Core.Defs.AttachmentVisualKind.SksHandguard:
                        if (isSks && def.Id == "uas_sks") AddUasSksLayer(overlays, baseWithMag);
                        else if (isSks) AddTapcoIntrafuseLayer(overlays, baseWithMag);
                        break;
                    case Core.Defs.AttachmentVisualKind.SksStock: if (isSks) AddSksMcLayer(overlays, baseWithMag); break;
                    case Core.Defs.AttachmentVisualKind.SksDustCover: if (isSks) AddMtu017Layer(overlays, baseWithMag); break;
                    case Core.Defs.AttachmentVisualKind.Suppressor:
                        AddSuppressorLayer(overlays, gun, baseWithMag, tex);
                        break;
                    case Core.Defs.AttachmentVisualKind.Wt0032:
                        if (hasWt0032 && !HasMuzzleDeviceOnWt0032(gunItem)) AddWt0032Layer(overlays, baseWithMag);
                        break;
                    case Core.Defs.AttachmentVisualKind.Muzzle: AddMuzzleLayer(overlays, gun, baseWithMag, tex); break;
                    case Core.Defs.AttachmentVisualKind.GlockSlide: if (isGlock) AddGlockOverlayLayer(overlays, baseWithMag, tex); break;
                    case Core.Defs.AttachmentVisualKind.GlockBase: if (isGlock) AddGlockUm3Layer(overlays, baseWithMag, tex); break;
                    case Core.Defs.AttachmentVisualKind.GlockMuzzle: if (isGlock) AddGlockMuzzleLayer(overlays, gun, baseWithMag, tex); break;
                    case Core.Defs.AttachmentVisualKind.P90Muzzle: if (isP90) AddP90MuzzleLayer(overlays, gun, baseWithMag, tex); break;
                    case Core.Defs.AttachmentVisualKind.Handguard: AddHandguardLayer(overlays, baseWithMag, tex); break;
                    case Core.Defs.AttachmentVisualKind.HexagonHandguard: AddHexagonAkHandguardLayer(overlays, baseWithMag, tex); break;
                    case Core.Defs.AttachmentVisualKind.WasrHandguard: AddWasrLayer(overlays, baseWithMag, tex); break;
                    case Core.Defs.AttachmentVisualKind.Grip: AddGripLayer(overlays, baseWithMag, tex, def.Id == "ags74" ? -2.5f : -2f, def.Id == "ags74" ? -6.5f : -6f); break;
                    case Core.Defs.AttachmentVisualKind.Pdc: AddPdcLayer(overlays, baseWithMag, tex); break;
                    case Core.Defs.AttachmentVisualKind.Sight: AddSightLayer(overlays, baseWithMag, tex, hasMtu017, isDvl10); break;
                    case Core.Defs.AttachmentVisualKind.Tactical: AddTacticalLayer(overlays, baseWithMag, tex, isDvl10, def.Id == "lastac2"); break;
                    case Core.Defs.AttachmentVisualKind.Stock: AddStockLayer(overlays, baseWithMag, tex); break;
                    case Core.Defs.AttachmentVisualKind.Cqr: AddCqr47Layer(overlays, baseWithMag, tex); break;
                    case Core.Defs.AttachmentVisualKind.M4Stock: AddM4StockLayer(overlays, baseWithMag, tex); break;
                    case Core.Defs.AttachmentVisualKind.Foregrip: AddForegripLayer(overlays, baseWithMag, tex); break;
                }
            }

            // 3. 合成两个基础态
            var spriteWithMag = Compose(baseWithMag, overlays);
            var spriteNoMag = baseNoMag != null ? Compose(baseNoMag, overlays) : spriteWithMag;
            if (spriteWithMag == null) return false;

            // SKS 装 UAS 后：手持位置向左下挪（pivot 向右上移动，粗略调整，后期可细调）
            if (isSks && HasAttachment("uas_sks"))
            {
                spriteWithMag = AdjustPivot(spriteWithMag, 0.05f, 0.03f);
                if (spriteNoMag != null)
                    spriteNoMag = AdjustPivot(spriteNoMag, 0.05f, 0.03f);
            }
            // SKS 装 Tapco 后：手持位置往下一些、稍稍往右（pivot 向左上移动）
            // 用户指定 dx=0.05（pivot 往右移 = 手持位置往左调）
            if (isSks && HasAttachment("tapco_intrafuse"))
            {
                spriteWithMag = AdjustPivot(spriteWithMag, 0.05f, -0.02f);
                if (spriteNoMag != null)
                    spriteNoMag = AdjustPivot(spriteNoMag, 0.05f, -0.02f);
            }

            // 4. 销毁旧合成贴图（避免 GPU/托管泄漏）
            DestroyComposedSprites(gun);

            // 5. 先刷新背包预览图标（不写模板！见 SyncTemplateAndInventoryIcon 说明）。
            //    顺序不能反：CUCoreUtils.SetItemSprite → CUCoreLib 的 SetRuntimeIconOverride
            //    → ApplyCustomItemRuntime(visualonly:false) → ApplyGunProperties，会把 GunScript 的
            //    4 个状态贴图重置成裸枪图标（CustomItemInfo.Gun.NormalSprite ?? def.Icon，本 mod 未设置
            //    NormalSprite）；而原版 GunScript.Update 每帧用这 4 个字段写 render.sprite。
            //    所以必须先写图标、再写状态贴图，否则刚合成好的贴图会被 CUCoreLib 当场清掉。
            SyncTemplateAndInventoryIcon(gunItem, spriteWithMag, spriteNoMag);

            // 6. 替换 GunScript 状态贴图（放在图标刷新之后，覆盖 CUCoreLib 的重置）
            gun.normalSprite = spriteWithMag;
            gun.rackedSprite = spriteWithMag;
            gun.normalSpriteNoMag = spriteNoMag;
            gun.rackedSpriteNoMag = spriteNoMag;

            // 7. 立即刷新当前渲染贴图
            var sr = gunItem.GetComponent<SpriteRenderer>();
            if (sr != null)
            {
                sr.sprite = !gun.racked
                    ? (gun.hasMag ? gun.normalSprite : gun.normalSpriteNoMag)
                    : (gun.hasMag ? gun.rackedSprite : gun.rackedSpriteNoMag);
            }

            // 8. 清理旧的子物体叠加视觉（不再使用）
            RemoveChild(gunItem.transform, "SuppressorVisual");
            RemoveChild(gunItem.transform, "HandguardVisual");

            Plugin.Log.LogInfo($"[GunVisual] Rebuilt visual for '{gunItem.id}' (drum={isDrum}, attachments={holder?.attachmentIds.Count ?? 0}).");
            return true;
        }
        catch (Exception ex)
        {
            Plugin.Log.LogWarning($"[GunVisual] Rebuild failed: {ex.Message}");
            return false;
        }
    }

    private static FieldInfo? _templateCacheField;

    private static Dictionary<string, GameObject>? GetTemplateCache()
    {
        _templateCacheField ??= typeof(CustomInstantiate).GetField(
            "_templateCache", BindingFlags.NonPublic | BindingFlags.Static);
        return _templateCacheField?.GetValue(null) as Dictionary<string, GameObject>;
    }

    /// <summary>
    /// 合成贴图更新后的收尾：只刷新**本实例**的背包图标（CUCoreUtils.SetItemSprite）。
    ///
    /// 注意（重要）：这里**绝不能**把合成贴图写进模板（CustomInstantiate._templateCache）。
    /// 模板是 `Object.Instantiate(template)` 的原型，写入实例私有的合成贴图会导致：
    /// 1) 之后新生成的同型号枪械继承"上一个实例的配件外观"；
    /// 2) 该实例下次重建时按 `-composed` 名字判定为"自己的贴图"并销毁 → 模板与其他实例
    ///    引用的贴图被销毁，渲染丢失/MissingReferenceException。
    /// 模板只保留注册时的基础贴图（`ConfigureCustomItem` 设置的 akm.png 等），
    /// 这些基础贴图名字不带 `-composed`，不会被销毁逻辑回收 ✓
    ///
    /// 背包图标必须与世界贴图保持**同一弹匣状态**——空枪用无弹匣贴图，
    /// 装了弹匣/弹鼓才用有弹匣贴图，否则背包里所有枪都会显示成"装了默认弹匣"的样子。
    /// </summary>
    public static void SyncTemplateAndInventoryIcon(Item gunItem, Sprite withMag, Sprite? noMag)
    {
        if (gunItem == null || withMag == null) return;

        var gun = gunItem.GetComponent<GunScript>();
        var stateSprite = (gun != null && !gun.hasMag) ? (noMag ?? withMag) : withMag;

        SetInventoryIcon(gunItem, stateSprite);
    }

    /// <summary>
    /// 按当前弹匣状态给单个枪械实例设置背包图标覆盖。
    /// 用于生成/读档等"尚未触发合成重建"的时机：空枪在背包里应显示无弹匣贴图，
    /// 而不是注册时用的有弹匣基础贴图。
    /// </summary>
    public static void ApplyStateInventoryIcon(Item gunItem)
    {
        if (gunItem == null) return;

        var gun = gunItem.GetComponent<GunScript>();
        if (gun == null) return;

        var sprite = gun.hasMag ? gun.normalSprite : (gun.normalSpriteNoMag ?? gun.normalSprite);
        SetInventoryIcon(gunItem, sprite);
    }

    private static void SetInventoryIcon(Item gunItem, Sprite sprite)
    {
        if (gunItem == null || sprite == null) return;

        try
        {
            CUCoreUtils.SetItemSprite(gunItem, sprite);
        }
        catch (Exception ex)
        {
            Plugin.Log.LogWarning($"[GunVisual] SetItemSprite failed for '{gunItem.id}': {ex.Message}");
        }
    }

    /// <summary>
    /// 销毁我们生成的合成 Sprite 及其独占贴图，避免反复改枪时贴图泄漏。
    /// 名字后缀判定见 <see cref="DestroyOwnedSprite"/>：只有 `-composed`/`-pivot` 的贴图属于本模组生成，
    /// 模板里的基础贴图（akm.png 等）不带这些后缀，因此不会被误销毁。
    /// </summary>
    internal static void DestroyComposedSprites(GunScript gun)
    {
        if (gun == null) return;

        var destroyedTextures = new HashSet<Texture2D>();
        var destroyedSprites = new HashSet<Sprite>();
        DestroyOwnedSprite(gun.normalSprite, destroyedTextures, destroyedSprites);
        DestroyOwnedSprite(gun.rackedSprite, destroyedTextures, destroyedSprites);
        DestroyOwnedSprite(gun.normalSpriteNoMag, destroyedTextures, destroyedSprites);
        DestroyOwnedSprite(gun.rackedSpriteNoMag, destroyedTextures, destroyedSprites);
    }

    private static void RemoveChild(Transform parent, string name)
    {
        var child = parent.Find(name);
        if (child != null) UnityEngine.Object.Destroy(child.gameObject);
    }

    /// <summary>销毁我们生成的合成 Sprite 及其独占贴图，避免反复改枪时贴图泄漏。</summary>
    private static void DestroyOwnedSprite(Sprite? oldSprite, HashSet<Texture2D> destroyedTextures, HashSet<Sprite> destroyedSprites)
    {
        if (oldSprite == null || destroyedSprites.Contains(oldSprite)) return;
        if (!oldSprite.name.EndsWith("-composed", StringComparison.Ordinal)
            && !oldSprite.name.EndsWith("-pivot", StringComparison.Ordinal))
            return;
        destroyedSprites.Add(oldSprite);
        if (oldSprite.texture != null && !destroyedTextures.Contains(oldSprite.texture))
        {
            destroyedTextures.Add(oldSprite.texture);
            UnityEngine.Object.Destroy(oldSprite.texture);
        }
        UnityEngine.Object.Destroy(oldSprite);
    }

    // 旧 Rebuild 的实际绘制顺序；声明顺序不能替代它，因为 Compose 的擦除与叠加有顺序依赖。
    private static readonly string[] UmpVisualOrder =
    {
        "ump_oem", "shift", "se5", "rk0", "rk2", "b25ur1", "cobra", "p2", "afg",
        "lastac2", "klesch2u", "baldrpro", "tbl",
        "mrs", "eotech553", "dp", "acrop1", "hhs1", "specterdr", "monstr2x32", "ta01nsn",
    };

    private static readonly string[] GeneralVisualOrder =
    {
        "uas_sks", "tapco_intrafuse", "sks_mc", "mtu017",
        "hexagonakm", "rotor43762", "hexagon_sks", "wt0032_1",
        "dynacomp", "dtk1", "srvvakm", "dtk4m", "dtkp",
        "vipercut", "ps9", "um3", "g3port", "lw9", "osprey9", "srd9", "p90attenuator",
        "ac858", "hekate_dt338", "tmb338lm", "tsm338lm",
        "moeakm", "hexagonak_hg", "b10mb19", "wasr", "akml", "rk3", "mg47", "ags74", "pdc",
        "mrs", "eotech553", "dp", "acrop1", "hhs1", "specterdr", "monstr2x32", "ta01nsn", "razorhd", "pm2",
        "lastac2", "klesch2u", "baldrpro", "tbl",
        "opforaa47", "kocherga", "zhukovs", "cqr47",
        "vipermod1", "ctr", "ds150fde", "acs", "moefg", "moefde", "moesg",
        "shift", "se5", "rk0", "rk2", "b25ur1", "cobra", "p2", "afg",
    };

    // ===== 配件层构造 =====

    /// <summary>
    /// UAS SKS 套件层：贴图与 SKS 贴图位置完全相同，直接覆盖。
    /// 需擦除 SKS 贴图 x轴45往左的部分（UAS 覆盖整个护木/机匣前段）。
    /// UAS 画布与 SKS 基础贴图（sks_10）同尺寸（158x41），中心固定用 UAS 自身
    /// 高度一半（= sks_10 画布中心）。
    /// 装 SKS-A5 弹匣时基础贴图是 sks_sksa5（高46，比 UAS 高 5px），
    /// 需把 UAS 上移 5px 对齐枪身（否则 UAS 偏下露出木托）。
    /// 注意：不能用 baseSprite.pivot（像素值）作中心，否则 UAS 会左移约 32px。
    /// </summary>
    private static void AddUasSksLayer(List<OverlayLayer> list, Sprite baseSprite)
    {
        var tex = Runtime.Presentation.AttachmentVisuals.Texture("uas_sks");
        if (tex == null) return;

        // UAS 中心固定 = UAS 画布中心（与 sks_10 同尺寸，即枪身基准位置）
        float centerX = tex.width * 0.5f;
        float centerY = tex.height * 0.5f;

        // 装 SKS-A5 弹匣（sks_sksa5 高46 > UAS 高41）：UAS 上移 5px 对齐枪身
        if (baseSprite.texture.height > tex.height)
            centerY += 5f;

        list.Add(new OverlayLayer
        {
            Texture = tex,
            CenterX = (int)centerX,
            CenterY = (int)centerY,
            // 擦除 SKS 贴图 x轴45往左的部分（从 x=0 到 x=45，y 覆盖整个 SKS 高度）
            HasErase = true,
            EraseLeftX = 0f,
            EraseRightX = 45f,
            EraseTopY = baseSprite.texture.height,
            EraseBotY = 0f,
        });
    }

    /// <summary>
    /// Tapco INTRAFUSE SKS 套件层：贴图与 SKS 贴图位置完全相同，直接覆盖。
    /// 需擦除 SKS 贴图枪托/缓冲管区域（x轴0~45，与 UAS 一致）。
    /// Tapco 画布与 SKS 基础贴图同尺寸（158x41），中心对齐基础贴图中心。
    /// 用户指定：贴图往右挪 6 像素（原 9 再往左 3）。
    /// 装 20 发弹匣时基础贴图是 sks_sksa5（高46，比 Tapco 高 5px），
    /// 需把 Tapco 上移 4px 对齐枪身。
    /// </summary>
    private static void AddTapcoIntrafuseLayer(List<OverlayLayer> list, Sprite baseSprite)
    {
        var tex = Runtime.Presentation.AttachmentVisuals.Texture("tapco_intrafuse");
        if (tex == null) return;

        // Tapco 中心对齐基础贴图中心（位置完全相同），贴图往右挪 6 像素
        float centerX = baseSprite.texture.width * 0.5f + 6f;
        float centerY = baseSprite.texture.height * 0.5f;

        // 装 SKS-A5 弹匣（sks_sksa5 高46 > Tapco 高41）：Tapco 上移 4px 对齐枪身
        if (baseSprite.texture.height > tex.height)
            centerY += 4f;

        list.Add(new OverlayLayer
        {
            Texture = tex,
            CenterX = (int)centerX,
            CenterY = (int)centerY,
            // 擦除范围与 UAS 完全一致（x=0~45，y 覆盖整个 SKS 高度），
            // 只擦除枪托/缓冲管区域，弹匣/弹仓区域保留基础贴图状态
            HasErase = true,
            EraseLeftX = 0f,
            EraseRightX = 45f,
            EraseTopY = baseSprite.texture.height,
            EraseBotY = 0f,
        });
    }

    /// <summary>
    /// SKS ATI Monte Carlo 枪托层：贴图位置与 Tapco 相同（直接覆盖枪托区域）。
    /// SKS MC 画布 160x41（比 SKS 158x41 宽 2px），中心对齐基础贴图中心。
    /// 装 20 发弹匣时基础贴图是 sks_sksa5（高46），需上移 4px 对齐枪身。
    /// </summary>
    private static void AddSksMcLayer(List<OverlayLayer> list, Sprite baseSprite)
    {
        var tex = Runtime.Presentation.AttachmentVisuals.Texture("sks_mc");
        if (tex == null) return;

        // SKS MC 中心对齐基础贴图中心（位置与 Tapco 相同），贴图往左 2px（6-2=4）
        float centerX = baseSprite.texture.width * 0.5f + 4f;
        float centerY = baseSprite.texture.height * 0.5f;

        // 装 SKS-A5 弹匣（sks_sksa5 高46 > SKS MC 高41）：上移 4px 对齐枪身
        if (baseSprite.texture.height > tex.height)
            centerY += 4f;

        list.Add(new OverlayLayer
        {
            Texture = tex,
            CenterX = (int)centerX,
            CenterY = (int)centerY,
            // 擦除范围与 Tapco/UAS 一致（x=0~45，y 覆盖整个 SKS 高度）
            HasErase = true,
            EraseLeftX = 0f,
            EraseRightX = 45f,
            EraseTopY = baseSprite.texture.height,
            EraseBotY = 0f,
        });
    }

    /// <summary>
    /// SKS Leapers UTG PRO MTU017 机匣基座层：贴图位置参考 SKS MC 枪托参数。
    /// MTU017 画布 158x41（与 SKS 同尺寸），中心对齐基础贴图中心。
    /// 装 20 发弹匣时基础贴图是 sks_sksa5（高46），需上移 4px 对齐枪身。
    /// </summary>
    private static void AddMtu017Layer(List<OverlayLayer> list, Sprite baseSprite)
    {
        var tex = Runtime.Presentation.AttachmentVisuals.Texture("mtu017");
        if (tex == null) return;

        // MTU017 中心对齐基础贴图中心（位置参考 SKS MC）
        float centerX = baseSprite.texture.width * 0.5f + 4f;
        float centerY = baseSprite.texture.height * 0.5f;

        // 装 SKS-A5 弹匣（sks_sksa5 高46 > MTU017 高41）：上移 3px 对齐枪身（用户指定向下 1px）
        if (baseSprite.texture.height > tex.height)
            centerY += 3f;

        list.Add(new OverlayLayer
        {
            Texture = tex,
            CenterX = (int)centerX,
            CenterY = (int)centerY,
            // 不擦除：MTU017 直接叠加在机匣盖上
            HasErase = false,
        });
    }

    private static void AddSuppressorLayer(List<OverlayLayer> list, GunScript gun, Sprite baseSprite, Texture2D? tex)
    {
        if (tex == null) return;

        float ppi = baseSprite.pixelsPerUnit;
        float pivotX = baseSprite.pivot.x;
        float pivotY = baseSprite.pivot.y;

        float ox = 0f, oy = 0f;
        if (gun != null && gun.barrel != null)
        {
            ox = gun.barrel.localPosition.x * ppi + tex.width * 0.5f - 0.15f * ppi;
            oy = gun.barrel.localPosition.y * ppi - 0.29f * ppi;
        }
        else
        {
            ox = tex.width * 0.5f - 0.15f * ppi;
            oy = -0.29f * ppi;
        }

        // SKS（贴图宽 158）：消音器放大 1.5 倍 + 右移 23px + 上移 1px 对齐膛口装置（用户指定）
        // 注意：oy 减 = 贴图向下（CenterY 减小），故向上 = 减少向下量
        float scale = 1f;
        if (baseSprite.texture.width >= 150f)
        {
            scale = 1.5f;
            ox += 23f;
            oy -= 1f;
            // 装 20 发弹匣（sks_sksa5 高46）：上移 4px 适配（与膛口装置一致）
            if (baseSprite.texture.height > 41f)
                oy += 4f;
        }

        list.Add(new OverlayLayer
        {
            Texture = tex,
            CenterX = (int)(pivotX + ox),
            CenterY = (int)(pivotY + oy),
            Scale = scale,
        });
    }

    /// <summary>
    /// 判断枪上是否已装需要 WT0032-1 的膛口装置（DTK-1 等）。
    /// 装了则 WT0032-1 贴图被目标枪口替换，不叠加显示。
    /// </summary>
    private static bool HasMuzzleDeviceOnWt0032(Item gunItem)
    {
        if (gunItem == null) return false;
        var holder = gunItem.GetComponent<GunAttachmentHolder>();
        if (holder == null || holder.attachmentIds == null) return false;
        foreach (var id in holder.attachmentIds)
            if (SuppressorSystem.IsMuzzleDeviceRequiresWt0032(id))
                return true;
        return false;
    }

    /// <summary>
    /// WT0032-1 螺纹转换器层（SKS 专属）。
    /// 装在枪口处（枪管末端），放大 1.5 倍适配 SKS 大分辨率。
    /// 位置比 DTK-1 膛口装置上移 3px 对齐（用户指定）。
    /// </summary>
    private static void AddWt0032Layer(List<OverlayLayer> list, Sprite baseSprite)
    {
        var tex = Runtime.Presentation.AttachmentVisuals.Texture("wt0032_1");
        if (tex == null) return;
        // 仅 SKS 场景（贴图宽 158）
        if (baseSprite.texture.width < 150f) return;

        float pivotX = baseSprite.pivot.x;
        float pivotY = baseSprite.pivot.y;
        float scale = 1.5f;

        // SKS 枪口位置：pivot 右侧约 100px（SKS 枪口在 x≈148），再右移 23px 与膛口装置一致
        float centerX = pivotX + 100f + 23f;
        // 相比 DTK-1 偏下 3px，上移 1px 对齐（用户指定；centerY 减 = 向下，故向上 = 减少减量）
        float centerY = pivotY + 1f - 1f;
        // 装 20 发弹匣（sks_sksa5 高46）：上移 4px 适配（与膛口装置一致）
        if (baseSprite.texture.height > 41f)
            centerY += 4f;

        list.Add(new OverlayLayer
        {
            Texture = tex,
            CenterX = (int)centerX,
            CenterY = (int)centerY,
            Scale = scale,
        });
    }

    /// <summary>
    /// 膛口制退器层（Dynacomp / DTK-1 共用）。
    /// 位置与消音器相同：枪口（gun.barrel）处。
    /// </summary>
    private static void AddMuzzleLayer(List<OverlayLayer> list, GunScript gun, Sprite baseSprite, Texture2D? tex)
    {
        if (tex == null) return;

        float ppi = baseSprite.pixelsPerUnit;
        float pivotX = baseSprite.pivot.x;
        float pivotY = baseSprite.pivot.y;

        float ox = 0f, oy = 0f;
        if (gun != null && gun.barrel != null)
        {
            ox = gun.barrel.localPosition.x * ppi + tex.width * 0.5f - 0.15f * ppi;
            oy = gun.barrel.localPosition.y * ppi - 0.29f * ppi;
        }
        else
        {
            ox = tex.width * 0.5f - 0.15f * ppi;
            oy = -0.29f * ppi;
        }

        // SKS（贴图宽 158）：膛口装置放大 1.5 倍 + 右移 23px 适配大分辨率
        float scale = 1f;
        if (baseSprite.texture.width >= 150f)
        {
            scale = 1.5f;
            ox += 23f;
            // 装 20 发弹匣（sks_sksa5 高46）：膛口装置上移 4px 适配（与 Tapco 一致）
            if (baseSprite.texture.height > 41f)
                oy += 4f;
        }
        // AXMC（贴图宽 95）：枪口装置往右 17px、往下 1px（用户指定）
        else if (baseSprite.texture.width >= 90f && baseSprite.texture.width < 150f)
        {
            ox += 17f;
            oy -= 1f; // 往下 1px（oy 减 = 向下）
        }

        list.Add(new OverlayLayer
        {
            Texture = tex,
            CenterX = (int)(pivotX + ox),
            CenterY = (int)(pivotY + oy),
            Scale = scale,
        });
    }

    /// <summary>
    /// 格洛克套筒/基座层（Viper Cut / PS9 / UM3）。
    /// 贴图 90x82 与格洛克同尺寸，位置没有偏差，直接覆盖到枪身上无需挪位和擦除。
    /// 中心对齐基础贴图中心，往上 7px、往右 2px（在 5px/1px 基础上再往上 2px、往右 1px）。
    /// </summary>
    private static void AddGlockOverlayLayer(List<OverlayLayer> list, Sprite baseSprite, Texture2D? tex)
    {
        if (tex == null) return;
        float pivotX = baseSprite.pivot.x;
        float pivotY = baseSprite.pivot.y;
        list.Add(new OverlayLayer
        {
            Texture = tex,
            CenterX = (int)(pivotX + 2f),
            CenterY = (int)(pivotY + 7f),
            HasErase = false,
        });
    }

    /// <summary>
    /// 格洛克 UM3 基座层。
    /// 在 AddGlockOverlayLayer 基础上再往右 15px、往左 3px（用户指定）。
    /// </summary>
    private static void AddGlockUm3Layer(List<OverlayLayer> list, Sprite baseSprite, Texture2D? tex)
    {
        if (tex == null) return;
        float pivotX = baseSprite.pivot.x;
        float pivotY = baseSprite.pivot.y;
        list.Add(new OverlayLayer
        {
            Texture = tex,
            CenterX = (int)(pivotX + 2f + 15f - 3f),
            CenterY = (int)(pivotY + 7f),
            HasErase = false,
        });
    }

    /// <summary>
    /// 格洛克枪口配件层（G 3 Port / LW 9 / Osprey 9 / SRD 9）。
    /// 28x13 小贴图，叠加在枪口位置（gun.barrel 处，与消音器/膛口装置同位置逻辑）。
    /// 往上 9px、往右 1px（在 5px/1px 基础上再往上 4px）。
    /// </summary>
    private static void AddGlockMuzzleLayer(List<OverlayLayer> list, GunScript gun, Sprite baseSprite, Texture2D? tex)
    {
        if (tex == null) return;
        float ppi = baseSprite.pixelsPerUnit;
        float pivotX = baseSprite.pivot.x;
        float pivotY = baseSprite.pivot.y;

        float ox = 0f, oy = 0f;
        if (gun != null && gun.barrel != null)
        {
            ox = gun.barrel.localPosition.x * ppi + tex.width * 0.5f - 0.15f * ppi;
            oy = gun.barrel.localPosition.y * ppi - 0.29f * ppi;
        }
        else
        {
            ox = tex.width * 0.5f - 0.15f * ppi;
            oy = -0.29f * ppi;
        }

        ox += 1f; // 往右 1px
        oy += 9f; // 往上 9px

        list.Add(new OverlayLayer
        {
            Texture = tex,
            CenterX = (int)(pivotX + ox),
            CenterY = (int)(pivotY + oy),
        });
    }

    /// <summary>
    /// P90 枪口消音器层（Attenuator）。
    /// 20x4 小贴图，叠加在 P90 枪口位置（gun.barrel 处，与消音器/膛口装置同位置逻辑）。
    /// 往下 6px（在 3px 基础上再往下 3px）。
    /// </summary>
    private static void AddP90MuzzleLayer(List<OverlayLayer> list, GunScript gun, Sprite baseSprite, Texture2D? tex)
    {
        if (tex == null) return;
        float ppi = baseSprite.pixelsPerUnit;
        float pivotX = baseSprite.pivot.x;
        float pivotY = baseSprite.pivot.y;

        float ox = 0f, oy = 0f;
        if (gun != null && gun.barrel != null)
        {
            ox = gun.barrel.localPosition.x * ppi + tex.width * 0.5f - 0.15f * ppi;
            oy = gun.barrel.localPosition.y * ppi - 0.29f * ppi;
        }
        else
        {
            ox = tex.width * 0.5f - 0.15f * ppi;
            oy = -0.29f * ppi;
        }

        oy -= 6f; // 往下 6px

        list.Add(new OverlayLayer
        {
            Texture = tex,
            CenterX = (int)(pivotX + ox),
            CenterY = (int)(pivotY + oy),
        });
    }

    /// <summary>UMP 瞄准镜层。用户给定 UMP 贴图位置：x 23~33, y 14（顶部坐标），中心 (28, 14top) → (28, 26bottom)。</summary>
    private static void AddUmpSightLayer(List<OverlayLayer> list, Sprite baseSprite, Texture2D? tex)
    {
        if (tex == null) return;
        list.Add(new OverlayLayer
        {
            Texture = tex,
            CenterX = 28,
            CenterY = 29,
        });
    }

    /// <summary>UMP 前握把层。用户给定 UMP 贴图位置：x 37~41, y 22（顶部坐标），中心 (39, 22top) → (39, 18bottom)，再往下 3px → (39, 15bottom)；缩放 0.7。</summary>
    private static void AddUmpForegripLayer(List<OverlayLayer> list, Sprite baseSprite, Texture2D? tex)
    {
        if (tex == null) return;
        list.Add(new OverlayLayer
        {
            Texture = tex,
            CenterX = 39,
            CenterY = 17,
            Scale = 0.7f,
        });
    }

    /// <summary>UMP 战术设备层（手电/激光）。用户给定 UMP 贴图位置：x 36~40, y 18（顶部坐标），中心 (38, 18top) → (38, 22bottom)，再往下 3px → (38, 19bottom)。</summary>
    private static void AddUmpTacticalLayer(List<OverlayLayer> list, Sprite baseSprite, Texture2D? tex)
    {
        if (tex == null) return;
        list.Add(new OverlayLayer
        {
            Texture = tex,
            CenterX = 38,
            CenterY = 21,
        });
    }

    /// <summary>
    /// UMP OEM 消音器层。11x4 小贴图，叠加在 UMP 枪口位置（gun.barrel 处）。
    /// 位置为近似值，后续可在游戏内微调。
    /// </summary>
    private static void AddUmpOemLayer(List<OverlayLayer> list, GunScript gun, Sprite baseSprite, Texture2D? tex)
    {
        if (tex == null) return;
        float ppi = baseSprite.pixelsPerUnit;
        float pivotX = baseSprite.pivot.x;
        float pivotY = baseSprite.pivot.y;

        float ox = 0f, oy = 0f;
        if (gun != null && gun.barrel != null)
        {
            ox = gun.barrel.localPosition.x * ppi + tex.width * 0.5f - 0.15f * ppi;
            oy = gun.barrel.localPosition.y * ppi - 0.29f * ppi;
        }
        else
        {
            ox = tex.width * 0.5f - 0.15f * ppi;
            oy = -0.29f * ppi;
        }

        oy -= 3f; // 之前近似位置
        oy += 5f; // 用户指定：往上 5px
        ox -= 30f; // 用户指定：往左 30px
        ox += 6f;  // 用户指定：往右 6px

        list.Add(new OverlayLayer
        {
            Texture = tex,
            CenterX = (int)(pivotX + ox),
            CenterY = (int)(pivotY + oy),
        });
    }

    private static void AddHandguardLayer(List<OverlayLayer> list, Sprite baseSprite, Texture2D tex)
    {

        float pivotX = baseSprite.pivot.x;
        float pivotY = baseSprite.pivot.y;

        list.Add(new OverlayLayer
        {
            Texture = tex,
            CenterX = (int)(pivotX + HandguardOffsetPxX),
            CenterY = (int)(pivotY + HandguardOffsetPxY),
        });
    }

    /// <summary>
    /// Hexagon AK 管状护木层。
    /// 该护木右侧更长（有延伸），左侧位置与原护木（MOE AKM）不变。
    /// moeakm 14px 宽、中心 pivot+22 → 左缘 pivot+15；
    /// hexagonak_hg 29px 宽、左缘同 pivot+15 → 中心 pivot+29。
    /// 垂直位置与 moeakm 相同（pivot+2）。
    /// </summary>
    private static void AddHexagonAkHandguardLayer(List<OverlayLayer> list, Sprite baseSprite, Texture2D tex)
    {

        float pivotX = baseSprite.pivot.x;
        float pivotY = baseSprite.pivot.y;

        // 左缘对齐 moeakm（pivot+15），中心 = 左缘 + 半宽(14.5) ≈ pivot+29.5
        float centerX = pivotX + 15f + tex.width * 0.5f;

        list.Add(new OverlayLayer
        {
            Texture = tex,
            CenterX = (int)centerX,
            CenterY = (int)(pivotY + HandguardOffsetPxY),
        });
    }

    /// <summary>
    /// WASR 木制握把护木层。
    /// 贴图尺寸略大，上方对齐（贴图顶边对齐护木顶边，而非中心对齐）。
    /// </summary>
    private static void AddWasrLayer(List<OverlayLayer> list, Sprite baseSprite, Texture2D tex)
    {

        float pivotX = baseSprite.pivot.x;
        float pivotY = baseSprite.pivot.y;

        // 上方对齐：护木顶边 = pivot + HandguardOffsetPxY + 半高（护木贴图约 8px 高）
        // 贴图中心 Y = 顶边 - 贴图半高
        float topY = pivotY + HandguardOffsetPxY + 4f;
        float centerY = topY - tex.height * 0.5f;

        list.Add(new OverlayLayer
        {
            Texture = tex,
            CenterX = (int)(pivotX + HandguardOffsetPxX),
            CenterY = (int)centerY,
        });
    }

    private static void AddGripLayer(List<OverlayLayer> list, Sprite baseSprite, Texture2D tex,
        float centerOffsetX = -2f, float centerOffsetY = -6f)
    {
        float pivotX = baseSprite.pivot.x;
        float pivotY = baseSprite.pivot.y;

        // 后握把位置：pivot 附近偏左下方（AKM 握把在机匣下方，略靠尾部）
        float centerX = pivotX + centerOffsetX;
        float centerY = pivotY + centerOffsetY;

        list.Add(new OverlayLayer
        {
            Texture = tex,
            CenterX = (int)centerX,
            CenterY = (int)centerY,
            // 只擦除贴图自身画布范围（不放大，避免擦过头）
            HasErase = true,
            EraseLeftX = centerX - tex.width * 0.5f,
            EraseRightX = centerX + tex.width * 0.5f,
            EraseTopY = centerY + tex.height * 0.5f,
            EraseBotY = centerY - tex.height * 0.5f,
        });
    }

    /// <summary>
    /// 前握把（垂直握把）层。
    /// 垂直握把装在护木下方导轨上：位置在护木（pivot+22,+2）下方偏前。
    /// 只擦除贴图自身画布范围，避免擦过头。
    /// </summary>
    private static void AddForegripLayer(List<OverlayLayer> list, Sprite baseSprite, Texture2D? tex)
    {
        if (tex == null) return;
        float pivotX = baseSprite.pivot.x;
        float pivotY = baseSprite.pivot.y;

        // 前握把位置：护木下方（pivot 偏右、偏下）
        // 原 (pivot+22, pivot-7)，整体上移 3px、左移 2px → (pivot+20, pivot-4)，再下移 1px → (pivot+20, pivot-3)
        float centerX = pivotX + 20f;
        float centerY = pivotY - 3f;
        float scale = 1f;

        // SKS（贴图宽 158，Tapco 场景）：前握把放大 1.5 倍，位置适配 Tapco 护木下方
        // 用户指定：往右 33px、往下 6px（相对原位置 pivot+20, pivot-3）
        if (baseSprite.texture.width >= 150f)
        {
            scale = 1.5f;
            centerX = pivotX + 20f + 33f;   // 往右 33px
            centerY = pivotY - 3f - 6f;     // 往下 6px
            // 装 20 发弹匣（sks_sksa5 高46）：前握把上移 4px 适配（与 Tapco 一致）
            if (baseSprite.texture.height > 41f)
                centerY += 4f;
        }

        list.Add(new OverlayLayer
        {
            Texture = tex,
            CenterX = (int)centerX,
            CenterY = (int)centerY,
            Scale = scale,
            // 不擦除护木：前握把直接叠加在护木上
            HasErase = false,
        });
    }

    /// <summary>
    /// PDC 导轨防尘盖层。
    /// 皮卡汀尼导轨条绘制在机匣顶部（覆盖原防尘盖上缘）。
    /// </summary>
    private static void AddPdcLayer(List<OverlayLayer> list, Sprite baseSprite, Texture2D tex)
    {

        float pivotX = baseSprite.pivot.x;
        float pivotY = baseSprite.pivot.y;

        // 机匣顶部：pivot 附近偏右上方（AKM 机匣上缘）
        float centerX = pivotX + 7f; // 左移5px
        float centerY = pivotY + 4f;

        // 擦除区域：只切除原版照门（枪机上方的两个凸起）。
        // 照门在导轨条上方：向上延伸到凸起顶（+6），向下只到贴图底边（-1），
        // 不触碰下方护木。
        list.Add(new OverlayLayer
        {
            Texture = tex,
            CenterX = (int)centerX,
            CenterY = (int)centerY,
            HasErase = true,
            EraseLeftX = centerX - 10f, // 往左少擦4px（原-14）
            EraseRightX = centerX + 8f,  // 右侧也少擦4px（原+12），保护右侧护木
            EraseTopY = centerY + 6f,
            EraseBotY = centerY - 1f,
        });
    }

    private static void AddSightLayer(List<OverlayLayer> list, Sprite baseSprite, Texture2D tex, bool isMtu017, bool isDvl10)
    {
        float pivotX = baseSprite.pivot.x;
        float pivotY = baseSprite.pivot.y;

        // 瞄具位置：PDC 导轨（pivot+7, pivot+4）上方，浮在机匣顶部
        float centerX = pivotX + 7f;
        float centerY = pivotY + 8f;
        float scale = 1f;

        // SKS（贴图宽 158）：瞄具放大 1.5 倍
        if (baseSprite.texture.width >= 150f)
        {
            scale = 1.5f;
            if (isMtu017)
            {
                // MTU017 场景：瞄具位于 MTU017 机匣基座上方（位置参考 MTU017 贴图位置）
                // 所有情况往右 5px（4+5=9）
                centerX += 9f;
                // 原厂无弹匣/弹仓（sks_magout/sks_10 高41）时往下 2px；20发弹匣（高46）保持
                centerY += (baseSprite.texture.height > 41f) ? 8f : 6f;
            }
            else
            {
                // UAS 场景：瞄具往右 48px、往上 4px
                centerX += 48f;
                centerY += 4f;
            }
        }
        // AXMC（贴图宽 95）：瞄具往右 6px、往下 3px（用户指定）
        // DVL（贴图宽 95）：瞄具往下 1px、往左 2px（用户指定）
        // 格洛克（贴图宽 90）：瞄具往上 9px、往右 1px（在 10px/1px 基础上再往下 1px、往右 2px）
        else if (baseSprite.texture.width >= 90f && baseSprite.texture.width < 150f)
        {
            if (isDvl10)
            {
                centerX -= 2f; // 往左 2px
                centerY -= 1f; // 往下 1px
            }
            else if (baseSprite.texture.width < 95f)
            {
                // 格洛克（宽 90）：往上 9px、往右 1px
                centerX += 1f;
                centerY += 9f;
            }
            else
            {
                centerX += 6f;
                centerY -= 3f; // AXMC：往下 3px
            }
        }
        // 沙鹰等手枪（贴图宽 45~90）：瞄具放大 1.1 倍，往右 20px、向上 4px（用户指定：原向下1px再上5px）
        else if (baseSprite.texture.width >= 45f && baseSprite.texture.width < 90f)
        {
            // 仅手枪（沙鹰/USP）应用手枪偏移；AKM/UMP 等长枪保持在导轨上方
            bool isPistolSight = baseSprite.name.StartsWith("deagle-", StringComparison.Ordinal)
                              || baseSprite.name.StartsWith("usp-", StringComparison.Ordinal);
            if (isPistolSight)
            {
                scale = 1.1f;
                centerX += 20f; // 往右 20px
                centerY += 4f;  // 向上 4px（-1 + 5）
            }
        }

        list.Add(new OverlayLayer
        {
            Texture = tex,
            CenterX = (int)centerX,
            CenterY = (int)centerY,
            Scale = scale,
            // SKS 场景不擦除（瞄具直接叠加在枪身上，避免擦掉 UAS/枪身细节）
            HasErase = baseSprite.texture.width < 150f,
            EraseLeftX = centerX - tex.width * 0.5f * scale,
            EraseRightX = centerX + tex.width * 0.5f * scale,
            EraseTopY = centerY + tex.height * 0.5f * scale,
            EraseBotY = centerY - tex.height * 0.5f * scale,
        });
    }

    private static void AddTacticalLayer(List<OverlayLayer> list, Sprite baseSprite, Texture2D tex, bool isDvl10, bool isLasTac)
    {
        float pivotX = baseSprite.pivot.x;
        float pivotY = baseSprite.pivot.y;
        float scale = 1f, ox = 0f, oy = 0f;
        if (baseSprite.texture.width >= 150f) { scale = 1.5f; ox = 40f; }
        else if (isDvl10) { oy = -7f; ox = 12f; }
        else if (baseSprite.texture.width >= 90f && baseSprite.texture.width < 95f)
        {
            ox = isLasTac ? -15f : -10f;
            if (!isLasTac) oy = -4f;
        }
        else if (baseSprite.texture.width >= 95f && baseSprite.texture.width < 150f) { ox = 15f; oy = -4f; }
        else if (baseSprite.texture.width == 80) { }
        else if (baseSprite.texture.width >= 45f && baseSprite.texture.width < 90f) { scale = 1.1f; oy = -7f; }
        list.Add(new OverlayLayer
        {
            Texture = tex, CenterX = (int)(pivotX + HandguardOffsetPxX + ox),
            CenterY = (int)(pivotY + HandguardOffsetPxY + oy), Scale = scale,
        });
    }

    /// <summary>
    /// CQR47 一体式枪托层：擦除范围覆盖【原木质枪托 + 原后握把】两个区域，
    /// 因为一体式设计同时替换两者。
    /// 位置：整体往右偏移（CqrStockOffsetPxX 相对普通枪托 +5px）。
    /// </summary>
    private static void AddCqr47Layer(List<OverlayLayer> list, Sprite baseSprite, Texture2D tex)
    {

        float pivotX = baseSprite.pivot.x;
        float pivotY = baseSprite.pivot.y;
        float centerX = pivotX + StockOffsetPxX + CqrStockOffsetPxX;
        float centerY = pivotY + StockOffsetPxY + CqrStockOffsetPxY;

        // 一体式枪托：擦除范围
        float leftX = -20f;                                          // 左边界
        float rightX = 21f;                                          // 上半右边界（右移5px）
        // 上方与贴图齐平（不超出贴图上缘，避免上半部分被切出露白）
        float topY = centerY + tex.height * 0.5f;
        // 下方延伸裁掉握把（再往下延伸，确保切到握把）
        float botY = centerY - tex.height * 0.5f - 3f - 15f;

        list.Add(new OverlayLayer
        {
            Texture = tex,
            CenterX = (int)centerX,
            CenterY = (int)centerY,
            HasErase = true,
            EraseLeftX = leftX,
            EraseRightX = rightX,
            EraseTopY = topY,
            EraseBotY = botY,
            // 右边界向下线性扩展：底部额外向右 9px（底部右边界 = 21+9 = 30 = 贴图右缘）
            EraseRightExpandBottom = 9f,
        });
    }

    /// <summary>
    /// 枪托通用叠加层（OPFOR AA47 / Kocherga 共用）：
    /// 位置与擦除区域相同（枪械最尾部，镂空擦除向左延伸覆盖原木质枪托）。
    /// </summary>
    private static void AddStockLayer(List<OverlayLayer> list, Sprite baseSprite, Texture2D tex)
    {
        float pivotX = baseSprite.pivot.x;
        float pivotY = baseSprite.pivot.y;
        float centerX = pivotX + StockOffsetPxX;
        float centerY = pivotY + StockOffsetPxY;

        // 擦除范围（不对称 + 右侧三角形切除）：
        // - 左边界延伸到贴图最左端（X=0），覆盖整段原木质枪托
        // - 右边界停在贴图右缘，但从右上角向左下方斜切（三角形缺口），
        //   贴合 AKM 后握把轮廓，避免矩形右边界切掉握把
        float leftX = 0f;                                          // 贴图最左端
        float rightX = centerX + tex.width * 0.5f + 1f;            // 贴图右缘 +1px 余量
        float topY = centerY + tex.height * 0.5f + 2f;
        float botY = centerY - tex.height * 0.5f - 2f;
        float triW = 8f;                                           // 三角形切除宽度（像素）

        list.Add(new OverlayLayer
        {
            Texture = tex,
            CenterX = (int)centerX,
            CenterY = (int)centerY,
            // 镂空枪托：绘制前擦除（清透明）下方区域，防止镂空处漏出原木质枪托
            HasErase = true,
            EraseLeftX = leftX,
            EraseRightX = rightX,
            EraseTopY = topY,
            EraseBotY = botY,
            // 右侧三角形切除：从 (rightX, topY) 斜切到 (rightX - triW, botY)
            EraseTriangleRight = true,
            EraseTriangleWidth = triW,
        });
    }

    /// <summary>
    /// M4 系列后托层（SKS+Tapco 场景）。
    /// M4 后托装在 Tapco 缓冲管末端（枪托位置，pivot 左侧）。
    /// SKS 贴图宽 158，后托放大 1.5 倍适配大分辨率。
    /// 位置：SKS 枪托区域（pivot 左侧约 32px，y 对齐 pivot）。
    /// </summary>
    private static void AddM4StockLayer(List<OverlayLayer> list, Sprite baseSprite, Texture2D? tex)
    {
        if (tex == null) return;
        // 仅 SKS 场景（贴图宽 158）
        if (baseSprite.texture.width < 150f) return;

        float pivotX = baseSprite.pivot.x;
        float pivotY = baseSprite.pivot.y;
        float scale = 1.5f;

        // SKS 枪托区域：pivot 左侧约 32px（SKS 枪托在 x≈0~30，中心约 15）
        // 用户指定：向下 10px、向右 6px（相对原位置），再向上 1px
        float centerX = pivotX - 32f + 6f;
        float centerY = pivotY + 1f - 10f + 1f;
        // 装 20 发弹匣（sks_sksa5 高46）：后托上移 4px 适配（与 Tapco 一致）
        if (baseSprite.texture.height > 41f)
            centerY += 4f;

        list.Add(new OverlayLayer
        {
            Texture = tex,
            CenterX = (int)centerX,
            CenterY = (int)centerY,
            Scale = scale,
            // 擦除贴图自身画布范围（后托覆盖原 Tapco 缓冲管末端）
            HasErase = true,
            EraseLeftX = centerX - tex.width * 0.5f * scale,
            EraseRightX = centerX + tex.width * 0.5f * scale,
            EraseTopY = centerY + tex.height * 0.5f * scale,
            EraseBotY = centerY - tex.height * 0.5f * scale,
        });
    }

    // ===== 合成 =====

    internal static Sprite? Compose(Sprite baseSprite, List<OverlayLayer> overlays)
    {
        var baseTex = baseSprite.texture;
        if (baseTex == null) return null;
        int baseW = baseTex.width, baseH = baseTex.height;
        if (baseW <= 0 || baseH <= 0) return null;

        Color[] basePixels;
        try { basePixels = baseTex.GetPixels(); }
        catch
        {
            Plugin.Log.LogWarning($"[GunVisual] Base texture {baseSprite.name} not readable, skipped.");
            return baseSprite;
        }

        // 1. 计算扩展后的画布边界（配件可能伸出枪械贴图边界，如消音器伸出枪口）
        // 审查结论 #4：绘制按 dw = (int)(aw * layer.Scale) 放大、擦除边界也按 *scale，
        // 这里必须同口径乘 Scale，否则放大层（如 SKS 的 scale=1.5f）边缘被 dx >= newW 裁掉。
        int minX = 0, minY = 0, maxX = baseW, maxY = baseH;
        bool anyLayer = false;
        foreach (var layer in overlays)
        {
            if (layer.Texture == null) continue;
            float effScale = layer.Scale > 0f ? layer.Scale : 1f;   // Scale<=0 按 1f，与绘制循环一致
            int dw = (int)(layer.Texture.width * effScale);
            int dh = (int)(layer.Texture.height * effScale);
            int l = layer.CenterX - dw / 2;
            int b = layer.CenterY - dh / 2;
            int r = layer.CenterX + dw / 2;
            int t = layer.CenterY + dh / 2;
            if (l < minX) minX = l;
            if (b < minY) minY = b;
            if (r > maxX) maxX = r;
            if (t > maxY) maxY = t;
            anyLayer = true;
        }

        if (!anyLayer) return baseSprite;

        int newW = maxX - minX;
        int newH = maxY - minY;
        int offX = -minX;
        int offY = -minY;

        // 2. 新画布（默认透明）
        var pixels = new Color[newW * newH];
        // 记录已被配件层绘制过的像素（用于擦除优先级：擦除只擦原厂基础贴图，
        // 不擦除后加的配件，如加长枪管擦除不应清掉已绘制的护木）。
        var overlayPainted = new bool[newW * newH];

        // 3. 拷贝基础贴图
        for (int y = 0; y < baseH; y++)
        {
            int dy = y + offY;
            for (int x = 0; x < baseW; x++)
            {
                int dx = x + offX;
                pixels[dy * newW + dx] = basePixels[y * baseW + x];
            }
        }

        // 4. 画配件层（alpha 混合）
        foreach (var layer in overlays)
        {
            // 4a. 先擦除（清透明）下方矩形区域——用于镂空配件（如 OPFOR AA47 枪托）
            if (layer.HasErase)
            {
                // 支持不对称擦除边界；否则用对称 EraseW/EraseH（以 center 为中心）
                // 审查结论 #4：擦除边界（显式 EraseLeftX 等在层定义处已按 *scale 计算）与画布/绘制
                // 统一使用同一个有效缩放口径，避免放大层的擦除范围与画布边界不一致。
                float effScale = layer.Scale > 0f ? layer.Scale : 1f;
                float fEl, fEb, fEr, fEt;
                if (layer.EraseLeftX.HasValue)
                {
                    fEl = layer.EraseLeftX.Value;
                    fEr = layer.EraseRightX!.Value;
                    fEb = layer.EraseBotY!.Value;
                    fEt = layer.EraseTopY!.Value;
                }
                else
                {
                    fEl = layer.CenterX - layer.EraseW * effScale / 2f;
                    fEr = layer.CenterX + layer.EraseW * effScale / 2f;
                    fEb = layer.CenterY - layer.EraseH * effScale / 2f;
                    fEt = layer.CenterY + layer.EraseH * effScale / 2f;
                }
                int el = (int)Math.Floor(fEl) + offX;
                int er = (int)Math.Ceiling(fEr) + offX;
                int eb = (int)Math.Floor(fEb) + offY;
                int et = (int)Math.Ceiling(fEt) + offY;
                bool triRight = layer.EraseTriangleRight;
                float triWidth = layer.EraseTriangleWidth;
                float triHeight = fEt - fEb;
                float expandBottom = layer.EraseRightExpandBottom;
                for (int y = eb; y < et; y++)
                {
                    if (y < 0 || y >= newH) continue;
                    // 右侧三角形切除：从顶部到底部，右边界线性左收
                    // 斜边从 (rightX, topY) 到 (rightX - triW, botY)
                    int rowRight = er;
                    if (triRight && triWidth > 0f)
                    {
                        float t = triHeight > 0f
                            ? (float)(y - eb) / triHeight
                            : 0f;
                        // t=0（顶部）→ 不缩；t=1（底部）→ 缩 triWidth
                        rowRight = (int)Math.Floor(fEr + offX - triWidth * t);
                    }
                    // 右边界向下线性扩展：顶部不扩展，底部全量扩展
                    if (expandBottom > 0f && !triRight)
                    {
                        // t 从顶部(0)向底部(1)递增：顶部右边界 = rightX，底部右边界 = rightX + expandBottom
                        float t = triHeight > 0f
                            ? (float)(et - y) / triHeight
                            : 0f;
                        rowRight = (int)Math.Ceiling(fEr + offX + expandBottom * t);
                    }
                    for (int x = el; x < rowRight; x++)
                    {
                        if (x < 0 || x >= newW) continue;
                        int idx = y * newW + x;
                        // 擦除优先级：只擦除原厂基础贴图，不擦除已绘制的后加配件
                        if (overlayPainted[idx]) continue;
                        pixels[idx] = Color.clear;
                    }
                }
            }

            var attTex = layer.Texture;
            if (attTex == null) continue;
            Color[] attPixels;
            try { attPixels = attTex.GetPixels(); }
            catch { continue; }

            int aw = attTex.width, ah = attTex.height;
            float scale = layer.Scale > 0f ? layer.Scale : 1f;
            int dw = (int)(aw * scale), dh = (int)(ah * scale);
            int startX = layer.CenterX + offX - dw / 2;
            int startY = layer.CenterY + offY - dh / 2;

            // 绘制裁剪：只绘制贴图 x < CropRightX 的部分（相对贴图坐标，未缩放）
            int cropSxMax = aw;
            if (layer.CropRightX.HasValue)
            {
                float crop = layer.CropRightX.Value;
                cropSxMax = (int)Math.Ceiling(crop);
                if (cropSxMax < 0) cropSxMax = 0;
                if (cropSxMax > aw) cropSxMax = aw;
            }

            for (int y = 0; y < dh; y++)
            {
                int dy = startY + y;
                if (dy < 0 || dy >= newH) continue;
                // 反向映射源像素（最近邻），实现放大
                int sy = (int)(y / scale);
                if (sy >= ah) sy = ah - 1;
                for (int x = 0; x < dw; x++)
                {
                    int dx = startX + x;
                    if (dx < 0 || dx >= newW) continue;

                    int sx = (int)(x / scale);
                    if (sx >= aw) sx = aw - 1;
                    if (sx >= cropSxMax) continue; // 裁剪：跳过 CropRightX 右侧的像素
                    Color fg = attPixels[sy * aw + sx];
                    float a = fg.a;
                    if (a <= 0.02f) continue;

                    int idx = dy * newW + dx;
                    Color bg = pixels[idx];
                    pixels[idx] = new Color(
                        fg.r * a + bg.r * (1f - a),
                        fg.g * a + bg.g * (1f - a),
                        fg.b * a + bg.b * (1f - a),
                        1f);
                    overlayPainted[idx] = true;
                }
            }
        }

        // 5. 创建新纹理
        var tex = new Texture2D(newW, newH, TextureFormat.RGBA32, false);
        tex.filterMode = FilterMode.Point;
        tex.wrapMode = TextureWrapMode.Clamp;
        tex.SetPixels(pixels);
        tex.Apply();

        // 6. 新 pivot
        var sprite = Sprite.Create(tex,
            new Rect(0, 0, newW, newH),
            new Vector2((baseSprite.pivot.x + offX) / newW, (baseSprite.pivot.y + offY) / newH),
            baseSprite.pixelsPerUnit);
        sprite.name = baseSprite.name + "-composed";
        return sprite;
    }

    /// <summary>
    /// 调整 sprite 的 pivot（手持位置）。pivot 向右上移动 = 手持位置向左下挪。
    /// 返回新 sprite（共享原纹理，仅改 pivot）。
    /// 注意：Sprite.pivot 返回的是【像素值】（相对左下角），而 Sprite.Create 的 pivot
    /// 参数是【归一化(0~1)】。必须先转归一化再加偏移，否则 pivot 会严重越界，
    /// 导致手持位置异常（枪械从手上消失）。
    /// </summary>
    private static Sprite AdjustPivot(Sprite src, float dx, float dy)
    {
        if (src == null) return src!;
        var tex = src.texture;
        if (tex == null) return src;
        float normX = src.pivot.x / tex.width + dx;
        float normY = src.pivot.y / tex.height + dy;
        var sprite = Sprite.Create(tex,
            new Rect(0, 0, tex.width, tex.height),
            new Vector2(normX, normY),
            src.pixelsPerUnit);
        sprite.name = src.name + "-pivot";
        return sprite;
    }
}
