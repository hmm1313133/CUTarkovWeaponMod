## CUTarkovWeaponMod v2.0.0.1

> **安装**：解压覆盖到 `BepInEx/plugins/CUTarkovWeaponMod/`，重启游戏生效（存档兼容，无需新开档）。
> **依赖**：[CUTarkovMedicalMod](https://github.com/hmm1313133/CUTarkovMedicalMod) 与 [CUCoreLib](https://github.com/hmm1313133/CUCoreLib)，两者必须同时安装。

---

### 🐞 修复

**1. M4A1 装加长枪管但不装护木时，扣扳机不再"打出弹道"**

- 现象：枪能打出一发子弹并造成伤害，但弹匣弹药数不减少。
- 原因：原先只在 `GunScript.Fire` 里拦截开火，膛内那发实弹会一直留在膛里；玩家拉栓退弹时，游戏把它当成**实弹**弹出（带初速飞出、可造成撞击伤害），看起来就像"枪还是打出去了"。
- 现在：拦截下移到 `GunScript.Update`，直接吞掉这次扳机 —— **没有扳机声、火光、弹道、后坐、耐久损耗，也不消耗弹药**，同时在枪械 UI 上方提示「**需先安装护木才能开火**」。
- 顺带修复：自伤 / 自杀（`Fire(suicide:true)`）不再被这条规则误拦；拦截日志由"一次连点刷 400+ 行"节流为每秒 1 条。

**2. EXFIL 头盔现在可以安装夜视仪**

- 原因：`NightVisionController` 的头盔兼容白名单漏了 `exfil`，与 PVS-14 / GPNVG-18 / PVS-31A 各自的放行规则取交集后把穿戴拦下了（戴 EXFIL 时夜视仪还会被误判为不兼容而掉落）。
- 现在：白名单集中为 ——
  - 普通夜视仪（PVS-14）：6B47 / Galvion Calman / FAST MT / TK Fast MT / **EXFIL**
  - GPNVG-18 / PVS-31A：Galvion Calman / FAST MT / TK Fast MT / **EXFIL**（仍不兼容 6B47）
- 三款夜视仪的说明文本同步补上"兼容头盔 + 续航"，EXFIL 头盔说明补上"可佩戴 PVS-14 / GPNVG-18 / PVS-31A"。

**3. 夜视仪续航文本修正**

- PVS-14 描述由 6 分钟改为 **10 分钟**（与代码 `1/600` 一致）；GPNVG-18 补上 **6 分钟** 说明。

---

### ⚖️ 调整

**1. 钥匙卡刷新规则**

- 武器室房卡 / Blue Area / Red Area 三种钥匙卡**只在尸体旁刷新，各自独立 1% 判定**（与尸体本身的物品判定互不影响，可以同时出现）。
- 物资箱 / 空投舱 / 空投胶囊**不再刷新钥匙卡**（原为 Blue Area 4.5%、武器室 7%）；Red Area 钥匙卡此前没有世界刷新来源，现在也有了。
- **开局发放**：新开一局时，每位玩家直接获得 **3 张钥匙卡**（武器室 / Blue Area / Red Area 各一张）。读取存档继续游戏、下潜换层都不会补发；多人模式下每位玩家各拿自己那份。

**2. 武器物资箱掉落**

- 大型武器箱改为**必掉 1 把随机枪**（原为 30% 概率），配件仍为 2~4 个。
- 新增**同箱去重**：同一次开箱内不会重复掉落同一件物品（不同箱子之间仍可重复）。

---

### 🔊 其他

- **枪声距离衰减**：只把当前开火枪自己的开火 / 拉栓 / 闭栓音效改为 3D（多人游戏中有距离衰减），不再误伤其他带世界坐标的音效。
- 文档同步：README / ITEMS.md / CHANGELOG.md，并修正若干文档与代码不一致处。

---

### 📊 数值速查

| 项目 | 数值 |
|---|---|
| 尸体钥匙卡 | 武器室 / Blue Area / Red Area **各 1%**（独立判定） |
| 开局钥匙卡 | 每位玩家 **3 张**（三种各一张） |
| 小武器箱 | 1~2 个配件 |
| 大型武器箱 | 2~4 个配件 + **必掉 1 把枪** |
| 武器区地堡数量 | 第 2/3 层各 2 个、第 4 层 3 个（第 1/5 层不刷），一整局共 7 个 |
| 单个地堡期望 | ≈6.75 个配件 + 1 把枪（同箱不重复） |
| 夜视仪续航 | PVS-14 10 分钟 / GPNVG-18 6 分钟 / PVS-31A 16 分钟 |
| M4 加长枪管 | 必须装护木（MOE SL / Viper / KAC RIS 或长枪管专属 SMR Mk.16 / 2-15木制 / LVOA-S）才能开火 |

**完整改动**：[CHANGELOG.md](https://github.com/hmm1313133/CUTarkovWeaponMod/blob/master/CHANGELOG.md)

---

<details>
<summary>English summary</summary>

### Fixes

- **M4A1 extended barrel can no longer fire without a handguard.** The block was moved from `GunScript.Fire` down to `GunScript.Update`, so the trigger is swallowed entirely (no trigger click, muzzle flash, bullet, recoil, durability loss or ammo use) and a HUD hint — "install a handguard first" — is shown. Previously the live round stayed chambered and was ejected as a real bullet when cycling the bolt, which looked like a shot that consumed no magazine ammo. Self-harm/suicide (`Fire(suicide:true)`) is no longer blocked by this rule.
- **EXFIL helmet now accepts night vision.** `exfil` was missing from `NightVisionController`'s helmet whitelist, so wear was rejected even though the NVG item systems already allowed it (and an equipped NVG would be dropped). Whitelists are now: standard NVG (PVS-14) → 6B47 / Calman / FAST MT / TK Fast MT / **EXFIL**; GPNVG-18 & PVS-31A → Calman / FAST MT / TK Fast MT / **EXFIL** (6B47 still unsupported). Item descriptions updated accordingly.
- **NVG battery text fixed**: PVS-14 is 10 minutes (was written as 6), GPNVG-18 now states 6 minutes.

### Changes

- **Keycards**: all three keycards now spawn **only on corpses, 1% each (independent rolls)** — containers/airdrop pods no longer spawn them. Every player additionally receives **3 keycards at the start of a new run** (one of each type; not re-granted when loading a save or descending a layer).
- **Weapon crates**: the large crate now **always drops one random gun** (was 30%), and both crates **never drop the same item twice within a single box**.
- **Gunfire distance falloff**: only the currently firing gun's own sounds are switched to 3D, so other world sounds are left untouched.

</details>
