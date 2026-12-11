using CUTarkovWeaponMod.Core;
using System;
using System.Linq;
using CUCoreLib.Saving;
using CUTarkovWeaponMod.Framework;
using CUTarkovWeaponMod.Runtime.Presentation;
using Newtonsoft.Json.Linq;

namespace CUTarkovWeaponMod.Integration;

/// <summary>
/// CUCoreLib IItemSaveProvider for weapon items（存档 key：cutarkovweapon.item.v3）。
///
/// 只覆盖**玩家身上**的物品（手持槽 / 穿戴 / 身上容器内容）——这是 CUCoreLib item provider 的
/// 枚举范围（SaveCoordinator.BuildItemEntries）。原版 SaveSystem 本身也只存身上的物品：
/// 地上的枪、物资箱内容不写进存档，读档时 WorldGeneration 会重新随机生成整张世界，
/// 因此本 mod 不注册世界存档 provider（见 docs/REWRITE_PLAN_V3.md 的 W5 小节）。
///
/// 保存/恢复武器运行时状态（v3 schema 全量写入，读档整体覆盖）：
/// - AmmoScript.rounds（弹匣内子弹数）
/// - GunScript.hasMag / roundsInMag / feedType / magCapacity（枪内弹匣状态）
/// - GunAttachmentHolder.currentMagId / attachmentIds / noBatteryAttachments
/// - 战术灯与激光设备电量（LAS/TAC 2、Klesch-2U、Baldr Pro、TBL）
///
/// 空值也落盘：v2.1 的增量写法在「配件已全部拆下」时不写 attachments，Restore 也不清空，
/// 读档后拆掉的配件会凭空回来（审计 R22）。新 key 的 schema 改为全量，读档整体覆盖。
/// 旧 key cutarkovweapon.runtime 不再注册，旧档只会得到 CUCoreLib 的一条 unknown provider 警告。
///
/// Restore 阶段还会调用 ConfigureWeaponItem 设置 GunScript 字段（射速、伤害、枪管位置等），
/// 因为 CUCoreLib CreateTemplate 只创建基础预制体克隆，不配置武器特有字段。
/// </summary>
public sealed class WeaponItemSaveProvider : IItemSaveProvider
{
    /// <summary>弹匣容量上限（与 WeaponMpSync.MaxAllowedMagCapacity 对齐）。</summary>
    private const int MaxMagCapacity = 150;

    /// <summary>当前存档格式版本；Restore 对未知 version 仅记 debug 日志（禁止静默忽略入参）。</summary>
    public int GetVersion() => 1;

    public JToken Capture(Item item, string itemKey)
    {
        if (item == null || string.IsNullOrEmpty(item.id)) return null!;
        if (!WeaponItemRegistration.IsWeaponItem(item.id)) return null!;

        var data = new JObject();

        // 弹匣子弹数
        var ammo = item.GetComponent<AmmoScript>();
        if (ammo != null)
            data["ammo"] = ammo.rounds;

        // 枪内弹匣状态
        var gun = item.GetComponent<GunScript>();
        if (gun != null)
        {
            data["hasMag"] = gun.hasMag;
            data["roundsInMag"] = gun.roundsInMag;
            data["feedType"] = (int)gun.feedType;
            data["magCapacity"] = gun.magCapacity;
        }

        // 以下全部按「全量写入」处理：空值也落盘，Restore 才能整体覆盖（审计 R22）。
        var holder = item.GetComponent<GunAttachmentHolder>();

        data["currentMagId"] = holder != null && !string.IsNullOrEmpty(holder.currentMagId)
            ? holder.currentMagId
            : string.Empty;

        var attachments = new JArray();
        if (holder != null)
            foreach (var id in holder.attachmentIds)
                if (!string.IsNullOrEmpty(id)) attachments.Add(id);
        data["attachments"] = attachments;

        var noBattery = new JArray();
        if (holder != null)
            foreach (var id in holder.noBatteryAttachments)
                if (!string.IsNullOrEmpty(id)) noBattery.Add(id);
        data["noBattery"] = noBattery;

        // MRS / EOTech 553 / HHS-1 不消耗电量（无电量字段，见 GunAttachmentHolder 注释）。
        data["lasTacCharge"] = holder != null ? holder.lasTacCharge : 1f;
        data["kleschCharge"] = holder != null ? holder.kleschCharge : 1f;
        data["baldrCharge"] = holder != null ? holder.baldrCharge : 1f;
        data["tblCharge"] = holder != null ? holder.tblCharge : 1f;

        return data;
    }

    public void Restore(Item item, string itemKey, JToken payload, int version, SaveRestoreContext context)
    {
        if (item == null || payload is not JObject obj) return;
        if (string.IsNullOrEmpty(item.id) || !WeaponItemRegistration.IsWeaponItem(item.id)) return;

        // GetVersion() 恒为 1；未知 version 只记 debug 日志，不静默忽略。
        if (version != 1)
            Plugin.Log.LogDebug(
                $"[WeaponSave] Unknown payload version {version} for '{item.id}' (expected 1); restoring with current schema.");

        // 保存 condition（由游戏从存档数据设置，ConfigureCustomItem 可能覆盖）
        var savedCondition = item.condition;

        // 调用 ConfigureWeaponItem 设置 GunScript/AmmoScript/sprite 等
        // CUCoreLib CreateTemplate 只创建基础预制体克隆（rifle/pistol/shotgun），
        // 不配置武器特有字段（射速、伤害、枪管位置、弹匣兼容性等）。
        try
        {
            // 依赖收敛：直接调自带配置器，不再反射医疗 mod 的 ConfigureCustomItem。
            var request = new WeaponGrantRequest(item.id, item.id, 1, "SaveLoad");
            if (!WeaponItemRegistration.ConfigureWeaponItem(item, request))
            {
                item.id = request.ItemKey;
                item.SetCondition(1f);
            }
        }
        catch (Exception ex)
        {
            Plugin.Log.LogWarning(
                $"[WeaponSave] reconfigure failed for '{item.id}': {ex.Message}");
        }

        // 恢复 condition（ConfigureCustomItem 可能将其设为 1.0）
        item.condition = savedCondition;

        // 恢复弹匣子弹数
        var ammoToken = obj["ammo"];
        if (ammoToken != null)
        {
            var ammo = item.GetComponent<AmmoScript>();
            if (ammo != null)
                ammo.rounds = Math.Max(0, Math.Min(ammoToken.Value<int>(), ammo.maxRounds));
        }

        var holder = item.GetComponent<GunAttachmentHolder>();
        if (holder == null) holder = item.gameObject.AddComponent<GunAttachmentHolder>();

        // 恢复枪内弹匣状态
        var hasMagToken = obj["hasMag"];
        var roundsToken = obj["roundsInMag"];
        var feedTypeToken = obj["feedType"];
        var magCapacityToken = obj["magCapacity"];
        if (hasMagToken != null || roundsToken != null || feedTypeToken != null || magCapacityToken != null)
        {
            var gun = item.GetComponent<GunScript>();
            if (gun != null)
            {
                // feedType / magCapacity 必须先恢复：SKS 装 SKS-A5 弹匣后 magCapacity=30，
                // 若先按默认 10 夹取 roundsInMag 会丢 20 发。
                if (feedTypeToken != null)
                {
                    int ft = feedTypeToken.Value<int>();
                    gun.feedType = ft == (int)GunScript.FeedType.Direct
                        ? GunScript.FeedType.Direct
                        : GunScript.FeedType.Mag;
                }
                if (magCapacityToken != null)
                {
                    gun.magCapacity = Math.Max(0, Math.Min(magCapacityToken.Value<int>(), MaxMagCapacity));
                }

                if (hasMagToken != null) gun.hasMag = hasMagToken.Value<bool>();

                var savedMagId = obj["currentMagId"]?.Value<string>();
                if (gun.hasMag && !string.IsNullOrEmpty(savedMagId))
                {
                    holder.currentMagId = savedMagId!;
                    int actualCapacity = GunUnloadMagPatch.GetMagCapacity(item);
                    if (actualCapacity > 0) gun.magCapacity = actualCapacity;
                }

                if (roundsToken != null)
                {
                    gun.roundsInMag = Math.Max(0, Math.Min(roundsToken.Value<int>(), gun.magCapacity));
                }
                else if (gun.roundsInMag > gun.magCapacity)
                {
                    // 防御：payload 缺 roundsInMag 时至少保证不越界。
                    gun.roundsInMag = gun.magCapacity;
                }
            }
        }

        // 当前弹匣 ID：全量覆盖（存档里为空即清空，避免读档残留上一把匣型）
        var currentMagToken = obj["currentMagId"];
        if (currentMagToken != null)
            holder.currentMagId = currentMagToken.Value<string>() ?? string.Empty;

        // 配件状态（安装顺序列表）：全量覆盖，空数组 = 读档后没有任何配件
        var attachmentsToken = obj["attachments"];
        if (attachmentsToken is JArray attachments)
        {
            holder.attachmentIds = attachments
                .Where(t => t.Type == JTokenType.String)
                .Select(t => t.Value<string>()!)
                .Where(s => !string.IsNullOrEmpty(s))
                .ToList();
        }

        // 无电池配件标记（战术灯卸下时不凭空补电池）：全量覆盖
        var noBatteryToken = obj["noBattery"];
        if (noBatteryToken is JArray noBatteryArr)
        {
            holder.noBatteryAttachments.Clear();
            foreach (var tok in noBatteryArr.OfType<JValue>())
            {
                var id = tok.Value<string>();
                if (!string.IsNullOrEmpty(id)) holder.noBatteryAttachments.Add(id!);
            }
        }

        // 设备电量：全量覆盖；存档里有对应配件时确保控制器挂载（但不强制激活灯）
        var lasTacToken = obj["lasTacCharge"];
        if (lasTacToken != null)
        {
            holder.lasTacCharge = lasTacToken.Value<float>();
            if (holder.attachmentIds.Contains("lastac2"))
                LasTac2Controller.Attach(item, holder.lasTacCharge);
        }
        var kleschToken = obj["kleschCharge"];
        if (kleschToken != null)
        {
            holder.kleschCharge = kleschToken.Value<float>();
            if (holder.attachmentIds.Contains("klesch2u"))
                Klesch2UController.Attach(item);
        }
        var baldrToken = obj["baldrCharge"];
        if (baldrToken != null)
        {
            holder.baldrCharge = baldrToken.Value<float>();
            if (holder.attachmentIds.Contains("baldrpro"))
                BaldrProController.Attach(item);
        }
        var tblToken = obj["tblCharge"];
        if (tblToken != null)
        {
            holder.tblCharge = tblToken.Value<float>();
            if (holder.attachmentIds.Contains("tbl"))
                TblController.Attach(item);
        }

        // 变倍瞄具（HHS-1 / SpecterDR / Monstr 2x32）：恢复时挂上倍率控制器（无供电机制）
        foreach (var id in holder.attachmentIds)
            if (Core.Defs.AttachmentDefs.HasZoom(id))
                Runtime.Presentation.AttachmentOpticController.Attach(item, id);

        // 恢复配件后同步枪械视觉（消音器 / 护木 / 弹鼓都会影响同一张合成贴图）。
        // 三个 Update*Visual 现在都只是 RebuildVisual 的同义入口，调用一次即可。
        SuppressorSystem.UpdateSuppressorVisual(item);
        AimSystem.InvalidateAimTimeCache(item);
    }
}
