# ITEM_SPEC_AUDIT — `WeaponItemSpec.cs` 提取审计报告

- 仓库：`E:\CUTarkovMedicalMod\CUTarkovWeaponMod`（分支 `refactor/v2.1.0-cucorelib1.1`，基线提交 `9f2869d`）
- 生成方式：PowerShell 脚本 `C:\Users\Administrator\AppData\Local\Temp\item_spec_gen.ps1` **只读扫描** `Framework/` 下全部 `.cs`（含 `WeaponItemRegistration.cs`），解析 `WeaponItemIds` 初始化块、`Register()` 内 `CustomItemPrefabs[id] = ...` 赋值、各 `*ItemSystem.cs` 的 `const string` 常量 / `ItemInfo` 字面量 / 图标路径、`LootTuning.cs` 的分组与权重表，再生成 `Core/WeaponItemSpec.cs`。
- 严格写入范围：**仅新增** `Core/WeaponItemSpec.cs` 与 `docs/ITEM_SPEC_AUDIT.md` 两个文件；未修改 `Framework/`、`Integration/`、`Plugin.cs`、`*.csproj`、`tests/`、`Core/` 下已有的 14 个文件。
- 结构/API 风格对齐医疗 mod v0.5.0 的 `Core/MedicalItemSpec.cs`（枚举 + `sealed class ... init` + `static class ... All/ById/Ids/TryGet/IsXxx` + 静态构造 `Add()` 对重复 id fail-fast）。

---

## 1. 总量与「三者差异」说明

| 指标 | 数值 |
| --- | --- |
| `WeaponItemIds` 初始化块解析出的 **id 总数**（去重后） | **219** |
| `Register()` 中 `ConsoleSpawnPatch.CustomItemPrefabs[id] = ...` **赋值条数** | **219** |
| `Framework/*ItemSystem.cs` **文件数** | **174** |
| `Framework/*.cs` 全部文件数 | 242（其中 68 个是 Patch / Controller / Helper，不含 `ItemKey`） |
| 未解析的 `XxxSystem.Member` 引用 | **0** |
| 重复 id（token 解析后） | **0** |
| `ids` 集合 − `prefabs` 集合 | **0**（无 id 缺 prefab） |
| `prefabs` 集合 − `ids` 集合 | **0**（无多余 prefab 赋值的 id） |
| 按 `ItemKind` 分类的条目数合计 | 219（无 `Other`） |

### 差异说明

1. **219 id 与 219 prefab 赋值完全相等、双向差集均为 0。** 这正是本次收敛要消除的问题：`WeaponItemIds` 集合与 `Register()` 里的 `prefabs[...] = ...` 是**手写、逐行对应、彼此独立维护的两份平行清单**；它们目前恰好一一对应，但任何一方新增/删除物品都必须同步改另一处，历史上注释（第 17 行「16 枪械/近战 + 31 护甲/插板 + 10 弹匣 + 9 弹药 = 66 个」）早已与真实 219 条严重不符。新表把二者合并为 `WeaponItemSpec.Id` + `WeaponItemSpec.Prefab` 两个字段。

2. **219 id 与 174 文件不相等（差 45），因为二者度量对象不同：** id 是「物品」，文件是「类定义容器」。
   - 219 条来源 = **209 条 `XxxItemSystem.Member` 引用**（其中 `ArmorPlateItemSystem.CheapPlateKey` / `.AdvancedPlateKey` 两个变体已按 `const string` 解析）+ **10 条字符串字面量**（`"box_338ucw"` … `"box_5728sb193"`）。所有 209 条引用均成功解析（0 未解析），包括 `CheapPlateKey` / `AdvancedPlateKey` / `BaseGameItemId` 等变体。
   - **5 个文件各定义多个 ItemSystem 类**：`AmmoItemSystem.cs`(10 类)、`M4GripItemSystem.cs`(5)、`M4MuzzleItemSystem.cs`(4)、`M4StockItemSystem.cs`(7)、`SKSMagItemSystem.cs`(2)，合计 28 个类集中在 5 个文件里 —— 单个文件可对应多个 id。
   - **10 个 `box_*` 是字面量 id，没有对应的 `ItemKey` 常量、也没有独立文件**；它们统一由 `AmmoBoxItemSystem.cs` 一个类注册（见 §3.1）。
   - **1 个类注册 2 个 id**：`ArmorPlateItemSystem`（`cheapplate` / `advancedplate`）。
   - 部分 `*ItemSystem.cs` 定义的是辅助类（如 `AmmoBoxItemSystem` 本身没有 `ItemKey`，只有 `BaseGameItemId`），或类名与文件名不一致（如 `SixB45ItemSystem` 定义在 `6B45ItemSystem.cs`）。因此 **不存在 id↔文件 1:1 关系**，45 的差值不是「漏提取」。

3. **`*ItemSystem.cs` 数（174）与背景里提到的「174 个文件」一致**，是文件计数；`SystemTypeName` 去重后为 209 个（208 个来自 ref + `AmmoBoxItemSystem`），不是 174。

---

## 2. 每个字段的覆盖率（成功提取 / 总数 / 用默认值的 id 清单）

> 判定口径：`default` / `inferred` / `inferred-kind` / `runtime-interpolated` 计为「用默认值或推断值」，其余计为「成功提取」。
> 默认值：`Prefab=""`、`IconFile=""`、`Tags=Array.Empty<string>()`、`Weight=0.1f`、`Value=10`、`Recognition=8`、`Wearable=false`（按 kind 推断）、`SpawnFrequency=1f`、`SystemTypeName=""`、`Kind=Other`。

| 字段 | 成功提取 / 总数 | 用默认值/推断值 | 默认值 id 清单 |
| --- | --- | --- | --- |
| `Id` | 219 / 219 | 0 | —（来自 `WeaponItemIds` 初始化块，全部解析成功） |
| `Prefab` | **219 / 219** | 0 | —（207 条字面量 + 12 条 `BaseGameItemId` 常量解析，见 §3.4） |
| `IconFile` | 217 / 219 | 2 | `advancedplate`, `cheapplate` |
| `Tags` | 191 / 219 | 28 | `alyonka`, `bankrobber`, `blackrock`, `commando`, `cookednoodles`, `crackers`, `croutons`, `fastvisor`, `fastvisor2`, `gpnvg18`, `idea`, `iskra`, `lbcr`, `mre`, `noodles`, `peas`, `proflextac`, `pvs14`, `pvs31a`, `slickers`, `sugar`, `t7`, `tarker`, `tep300`, `tkfastmt`, `type56`, `umka`, `wtchestrig` |
| `Weight` | 154 / 219 | 65 | `6b13`, `6b43`, `6b45`, `6b47`, `6b516`, `6lbt2670`, `6sh118`, `advancedplate`, `avste`, `bankrobber`, `berkut`, `blackrock`, `box_12g85`, `box_338ucw`, `box_45fmj`, `box_50copper`, `box_55645fmj`, `box_5728sb193`, `box_76239sp`, `box_76251bpz`, `box_919pso`, `box_939sp5`, `calman`, `cheapplate`, `commando`, `daypack`, `drd`, `exfil`, `fastmt`, `gpnvg18`, `gzhel_k`, `hgrid`, `hpc`, `idea`, `lbcr`, `lk3f`, `lv119`, `mbss`, `mfun`, `mk4a`, `mysteryranch2day`, `paca`, `partizan`, `pilgrim`, `pvs14`, `pvs31a`, `readypack`, `redut_t5`, `ryst`, `scavpack`, `sieger`, `slick`, `sppcv2`, `ssh68`, `ssoattack2`, `t7`, `thor`, `trooper`, `ttsk`, `tv110`, `tv115`, `type56`, `ulach`, `umka`, `wtchestrig` |
| `Value` | 154 / 219 | 65 | 与 `Weight` 的 65 个 id **完全相同** |
| `Recognition` | 164 / 219 | 55 | `6b13`, `6b43`, `6b45`, `6b47`, `6b516`, `6lbt2670`, `6sh118`, `advancedplate`, `avste`, `bankrobber`, `berkut`, `blackrock`, `calman`, `cheapplate`, `commando`, `daypack`, `drd`, `exfil`, `fastmt`, `gpnvg18`, `gzhel_k`, `hgrid`, `hpc`, `idea`, `lbcr`, `lk3f`, `lv119`, `mbss`, `mfun`, `mk4a`, `mysteryranch2day`, `paca`, `partizan`, `pilgrim`, `pvs14`, `pvs31a`, `readypack`, `redut_t5`, `ryst`, `scavpack`, `sieger`, `slick`, `sppcv2`, `ssh68`, `ssoattack2`, `t7`, `thor`, `trooper`, `ttsk`, `tv110`, `tv115`, `type56`, `ulach`, `umka`, `wtchestrig`（= `Weight` 默认值集合去掉 10 个 `box_*`） |
| `Wearable` | 140 / 219（代码里 `wearable = true/false`） | 79（按 `ItemKind` 推断） | `12g85`, `338ucw`, `45fmj`, `50copper`, `55645fmj`, `5728sb193`, `76239sp`, `76251bpz`, `919pso`, `939sp5`, `aa12`, `aa12_mag`, `acrop1`, `advancedplate`, `akm`, `akm_mag`, `alyonka`, `axmc`, `axmc_mag`, `baldrpro`, `bigstick_mag`, `box_12g85`, `box_338ucw`, `box_45fmj`, `box_50copper`, `box_55645fmj`, `box_5728sb193`, `box_76239sp`, `box_76251bpz`, `box_919pso`, `box_939sp5`, `cheapplate`, `cookednoodles`, `crackers`, `croutons`, `deagle`, `deagle_mag`, `dp`, `dvl10`, `dvl10_mag`, `eotech553`, `g50_mag`, `glock17`, `glock17_mag`, `hhs1`, `iskra`, `klesch2u`, `m4a1`, `m4a1_mag`, `mag560`, `monstr2x32`, `mp133`, `mp153`, `mre`, `mrs`, `noodles`, `p90`, `p90_mag`, `peas`, `pm2`, `razorhd`, `rpd`, `rpd_mag`, `sks`, `sks_a5_mag`, `slickers`, `specterdr`, `sugar`, `ta01nsn`, `tarker`, `tbl`, `ump45`, `ump45_mag`, `usp`, `usp_mag`, `vss`, `vss_mag`, `weaponrepairkit`, `x47mag` |
| `SpawnFrequency` | 110 / 219（83 `loot` + 27 `excluded`） | 109（默认 1f） | `aa12_mag`, `ac858`, `acrop1`, `acs`, `adarwood`, `advancedplate`, `afg`, `ags74`, `akm_mag`, `akml`, `awlw`, `axmc_grip`, `axmc_mag`, `b10mb19`, `b25ur1`, `baldrpro`, `bigstick_mag`, `cheapplate`, `cobra`, `cqr47`, `ctr`, `deagle_mag`, `dp`, `ds150fde`, `dtk1`, `dtk4m`, `dtkp`, `dvl10_mag`, `dvl10_silenced`, `dynacomp`, `eotech553`, `ergo`, `f1st2pc`, `g3port`, `g50_mag`, `glock17_mag`, `hekate_dt338`, `hexagon_sks`, `hexagonak_hg`, `hexagonakm`, `hhs1`, `kacris`, `klesch2u`, `kocherga`, `kx3`, `lastac2`, `lvoa`, `lw9`, `m4a1_mag`, `m4longbarrel`, `mag560`, `mg47`, `miad`, `moeakm`, `moefde`, `moefg`, `moesg`, `moesl`, `monstr2x32`, `mrs`, `mtu017`, `nt4`, `opforaa47`, `osprey9`, `p2`, `p90_mag`, `p90attenuator`, `pdc`, `pm2`, `ps9`, `razorhd`, `rk0`, `rk2`, `rk3`, `rotor43`, `rotor43762`, `rpd_mag`, `sakerasr556`, `se5`, `shift`, `sks_a5_mag`, `sks_integral_mag`, `sks_mc`, `smrmk16`, `specterdr`, `srd9`, `srvvakm`, `starkarrg`, `ta01nsn`, `tapco_intrafuse`, `tbl`, `td120001`, `tkfastmt`, `tmb338lm`, `tsm338lm`, `uas_sks`, `um3`, `ump_oem`, `ump45_mag`, `usp_mag`, `viper`, `vipercut`, `vipermod1`, `vp09`, `vss_mag`, `wasr`, `wt0032_1`, `x47mag`, `zhukovs` |
| `SystemTypeName` | 209 / 219（来自 `XxxItemSystem.Member` 的 `ref`） | 10（推断） | 10 个 `box_*` 字面量 id（推断为 `AmmoBoxItemSystem`，见 §3.1） |
| `ItemKind` | 0 / 219 | **219（全部为推断值）** | 全部 219 个 id（按文件名 / prefab / `LootTuning` 分组推断，见 §4） |

### 提取来源细分（供核对）

- `Prefab`：`literal=207`、`const-ref=12`。
- `IconFile`：`path-combine=144`（`Path.Combine(assemblyDir,"Framework","Assets",...)` 重建完整路径）、`png-literal=48`（裸图标文件名常量）、`icon-const=14`（`const string IconSubPath = "guns/.../x.png"`）、`box-map=10`（`AmmoBoxItemSystem.BoxIconFiles` 字典）、`png-literal-ambiguous=1`、`runtime-interpolated=2`。
- `Weight` / `Value`：`iteminfo=44`（`new ItemInfo { weight = 2.28f ... }` 字面量）、`const=110`（`weight = Weight` 且 `private const float Weight = ...`）、`default=65`。
- `Recognition`：`iteminfo=55`、`const=109`、`default=55`。
- `Tags`：`iteminfo=191`、`default=28`；其中 **32 个 id 虽判为 iteminfo 但实际是空标签串**，`Tags` 最终为空数组的 id 共 **60 个**（28 默认 + 32 空串）。空数组与默认值在语义上等价，请勿把这 60 个当成「已确认有标签」。
- `Wearable`：`code=140`（文件里出现 `wearable = true/false`）、`inferred-kind=79`。
- `SpawnFrequency`：`loot=83`（`LootTuning.BuildLegacyWeights()` 的 `AddGroup` 归一化权重）、`excluded=27`（`LootTuning.Excluded` 集合，频率 0）、`default=109`。
- `SystemTypeName`：`ref=209`、`inferred=10`。

### 附：`ItemKind` 用默认值/推断值的完整 id 清单（= `WeaponItems.Ids`，共 219 个）

`12g85`, `338ucw`, `45fmj`, `50copper`, `55645fmj`, `5728sb193`, `6b13`, `6b43`, `6b45`, `6b47`, `6b516`, `6lbt2670`, `6sh118`, `76239sp`, `76251bpz`, `919pso`, `939sp5`, `aa12`, `aa12_mag`, `ac858`, `acrop1`, `acs`, `adarwood`, `advancedplate`, `afg`, `ags74`, `akm`, `akm_mag`, `akml`, `alyonka`, `avste`, `awlw`, `axmc`, `axmc_grip`, `axmc_mag`, `b10mb19`, `b25ur1`, `baldrpro`, `bankrobber`, `berkut`, `bigstick_mag`, `blackrock`, `bluearea_keycard`, `box_12g85`, `box_338ucw`, `box_45fmj`, `box_50copper`, `box_55645fmj`, `box_5728sb193`, `box_76239sp`, `box_76251bpz`, `box_919pso`, `box_939sp5`, `calman`, `cheapplate`, `cobra`, `commando`, `cookednoodles`, `cqr47`, `crackers`, `croutons`, `ctr`, `daypack`, `deagle`, `deagle_mag`, `dp`, `drd`, `ds150fde`, `dtk1`, `dtk4m`, `dtkp`, `dvl10`, `dvl10_mag`, `dvl10_silenced`, `dynacomp`, `eotech553`, `ergo`, `exfil`, `f1st2pc`, `fastmt`, `fastvisor`, `fastvisor2`, `g3port`, `g50_mag`, `glock17`, `glock17_mag`, `gpnvg18`, `gzhel_k`, `hekate_dt338`, `hexagon_sks`, `hexagonak_hg`, `hexagonakm`, `hgrid`, `hhs1`, `hpc`, `idea`, `iskra`, `kacris`, `klesch2u`, `kocherga`, `kx3`, `lastac2`, `lbcr`, `leatherman`, `lk3f`, `lv119`, `lvoa`, `lw9`, `m2sword`, `m4a1`, `m4a1_mag`, `m4longbarrel`, `mag560`, `mbss`, `mfun`, `mg47`, `miad`, `mk4a`, `moeakm`, `moefde`, `moefg`, `moesg`, `moesl`, `monstr2x32`, `mp133`, `mp153`, `mre`, `mrs`, `mtu017`, `mysteryranch2day`, `noodles`, `nt4`, `opforaa47`, `osprey9`, `p2`, `p90`, `p90_mag`, `p90attenuator`, `paca`, `partizan`, `pdc`, `peas`, `pilgrim`, `pm2`, `proflextac`, `ps9`, `pvs14`, `pvs31a`, `razorhd`, `readypack`, `redarea_keycard`, `redrebel`, `redut_t5`, `rk0`, `rk2`, `rk3`, `rotor43`, `rotor43762`, `rpd`, `rpd_mag`, `ryst`, `sakerasr556`, `scavpack`, `se5`, `shift`, `sieger`, `sks`, `sks_a5_mag`, `sks_integral_mag`, `sks_mc`, `slick`, `slickers`, `smrmk16`, `specterdr`, `sppcv2`, `srd9`, `srvvakm`, `ssh68`, `ssoattack2`, `starkarrg`, `sugar`, `t7`, `ta01nsn`, `tapco_intrafuse`, `tarker`, `tbl`, `td120001`, `tep300`, `thor`, `tkfastmt`, `tmb338lm`, `trooper`, `tsm338lm`, `ttsk`, `tv110`, `tv115`, `type56`, `uas_sks`, `ulach`, `um3`, `umka`, `ump_oem`, `ump45`, `ump45_mag`, `usp`, `usp_mag`, `viper`, `vipercut`, `vipermod1`, `vp09`, `vss`, `vss_mag`, `wasr`, `weaponrepairkit`, `weaponroom_keycard`, `wt0032_1`, `wtchestrig`, `x47mag`, `zhukovs`

---

## 3. 无法自动判定的 id 清单（逐条说明原因）

### 3.1 `box_*` 字面量 id —— 10 个（同一个类注册多个 id / 无 `ItemKey` 常量）

`box_939sp5`, `box_55645fmj`, `box_76239sp`, `box_5728sb193`, `box_919pso`, `box_45fmj`, `box_12g85`, `box_50copper`, `box_76251bpz`, `box_338ucw`

- 在 `WeaponItemIds` 中是**字符串字面量**（`WeaponItemRegistration.cs:108-110`），不是 `XxxItemSystem.ItemKey`，因此没有可解析的类 token；`SystemTypeName` 只能**推断**为 `AmmoBoxItemSystem`（该类在 `ConfigureWeaponItem` 中以单个 `else if (AmmoBoxItemSystem.IsAmmoBoxRequest(...))` 分支处理全部 10 个 id，见 `WeaponItemRegistration.cs:844`）。
- 图标来自运行时字典 `AmmoBoxItemSystem.cs:56` `BoxIconFiles`，按 `boxId` 查表，不是静态 `Path.Combine` 字面量；本次通过解析该字典还原为 `Framework/Assets/guns/ammobox/<file>`（来源 `box-map`）。
- `Weight` / `Value` 在 `AmmoBoxItemSystem.cs:190,193,218,221` 由 `box.Capacity * box.UnitWeight * 0.7f` / `box.Capacity * box.UnitValue` **运行时计算**（`BoxDef` 数组 `:41-53`），无法从静态字面量还原 → 用安全默认值，且 10 个 id 共享同一段代码区域，无法区分彼此。
- `Tags` 在克隆分支为 `tags = source.tags`（`AmmoBoxItemSystem.cs:194`，来源原版物品）、回退分支为 `tags = "ammo"`（`:222`），属运行时分支，存在歧义。

### 3.2 `ArmorPlateItemSystem` —— 2 个 id 由同一个类注册

`cheapplate`, `advancedplate`

- `WeaponItemRegistration.cs:70-71` 用 `ArmorPlateItemSystem.CheapPlateKey` / `.AdvancedPlateKey` 两个变体常量（`ArmorPlateItemSystem.cs:18-19`）注册；`Register()` 的 prefab 赋值在 `:376-377`。两个 id 共用一个 `SystemTypeName`。
- `Weight` / `Value` 在 `ArmorPlateItemSystem.cs:37-40` 是 `public static float CheapWeight` / `public static int CheapValue` 等**可变静态字段**，且通过 `EnsureRegistered(...)` 的**运行时方法参数**（`:80`）传入 `new ItemInfo`（`:94-95` 写作 `weight = weight, value = value`），不是 `const`，静态扫描无法确证 → 使用默认值 `0.1f / 10`。
- `Recognition` 同理为 `public static int RecognitionMin`（运行时可变）。

### 3.3 图标文件名藏在运行时字符串插值 —— 2 个 id

`cheapplate`, `advancedplate`（与 §3.2 重叠）

- `ArmorPlateItemSystem.cs:134`：`Path.Combine(assemblyDir, "Framework", "Assets", "equipment", $"{iconName}.png")`，文件名由参数 `iconName`（值为 `"cheapplate"` / `"advancedplate"`）在运行时插值拼接。静态扫描只能得到占位符 `{iconName}.png`，**不是真实文件名**，故本次置 `IconFile = ""` 并标记 `runtime-interpolated`。真实文件名应为 `cheapplate.png` / `advancedplate.png`（由 `:49` / `:57` 的 `ApplyIcon(item, "cheapplate")` 推导），但这属于**推断**，未写入表。

### 3.4 `prefab` 值来自 `BaseGameItemId` 常量、指向原版物品 —— 12 个 id

| id | 解析出的 `Prefab` |
| --- | --- |
| `ta01nsn`, `monstr2x32`, `specterdr`, `pm2`, `razorhd`, `hhs1`, `eotech553`, `mrs` | `bruisekit` |
| `lastac2`, `tbl`, `baldrpro`, `klesch2u` | `flashlight` |

- 对应 `WeaponItemRegistration.cs:297-312` 的 `prefabs[XxxItemSystem.ItemKey] = XxxItemSystem.BaseGameItemId;`。这些值不是字符串字面量，而是各 `*ItemSystem.cs` 里的 `public const string BaseGameItemId = "..."`（已解析为实际字符串）。
- **注意**：这些 prefab 指向的是**原版游戏物品 id**（`bruisekit` / `flashlight`），而非模组自定义预制体；接线时要确认目标运行环境里这些原版 id 存在，且「基于原版物品建模」的语义与枪械 `rifle`/`pistol` 等相同处理路径一致。

### 3.5 数值字段（Tags / Weight / Value / Recognition）无法静态提取 —— 主要落在护甲/头盔/背包/夜视/面罩类

`6b13`, `6b43`, `6b45`, `6b47`, `6b516`, `6lbt2670`, `6sh118`, `avste`, `bankrobber`, `berkut`, `blackrock`, `calman`, `commando`, `daypack`, `drd`, `exfil`, `fastmt`, `gpnvg18`, `gzhel_k`, `hgrid`, `hpc`, `idea`, `lbcr`, `lk3f`, `lv119`, `mbss`, `mfun`, `mk4a`, `mysteryranch2day`, `paca`, `partizan`, `pilgrim`, `pvs14`, `pvs31a`, `readypack`, `redut_t5`, `ryst`, `scavpack`, `sieger`, `slick`, `sppcv2`, `ssh68`, `ssoattack2`, `t7`, `thor`, `trooper`, `ttsk`, `tv110`, `tv115`, `type56`, `ulach`, `umka`, `wtchestrig`（另加 `cheapplate` / `advancedplate` 与 10 个 `box_*`）

- 原因：这些物品的 `ItemInfo` 通过 **CUCoreLib `CustomItemInfo` 在运行时注册**（如 `6B45ItemSystem.cs` 的 `RegisterWithCUCoreLib`），或字段值来自 `source.xxx`（克隆原版）/ 静态可变字段 / 方法参数，源码里没有 `weight = 2.28f` 之类的静态字面量或 `const` 可供提取。本次一律使用**安全默认值**，并在此明确标注为推断/默认，**不是已确认事实**。
- `Tags` 另有 28 个 id 完全没有 `tags = "..."` 字面量（见 §2 表格），以及 32 个 id 的 `tags` 为空串；合计 60 个 id 的 `Tags` 是空数组。

### 3.6 `SpawnFrequency` 不在 `LootTuning.cs` 覆盖范围内 —— 109 个 id

- `LootTuning.BuildLegacyWeights()`（`:80-181`）只给枪械、近战、护甲、头盔、背包、夜视、战术耳机、食物分组注入权重；`Excluded`（`:63-72`）标记 27 个不进池的 id。其余 **109 个 id**（绝大多数是配件、弹匣、弹药盒、瞄具、钥匙卡等）在 `LootTuning.cs` 中没有任何静态频率条目。
- 这些 id 用默认值 `1f`（沿用 `MedicalItemSpec.SpawnFrequency` 默认），属**占位/推断值**。
- 即使对覆盖到的 83 个 id，写入的也是 `LootTuning.LegacyWeight` 的**静态输入权重**（`groupProbability × weight/Σweight`），并非运行时 `LootTuning.ResolveFrequency()` 最终算出的 `FractionalSpawnFrequency`（后者依赖 `categoryWeightSum` 与 `GetCategoryBudget()`，只能在运行时求值）。字段注释已写明这一点。

### 3.7 `Wearable` 由 `ItemKind` 推断 —— 79 个 id

- 只有 140 个 id 的文件里出现 `wearable = true/false` 静态字面量；其余 79 个无法判定，按「护甲/插板/头盔/背包/面罩/夜视/耳机/热成像 → true，其它 → false」推断。属**推断值**。

### 3.8 `IconFile` 格式不统一（非「无法判定」，但接线需注意）

- 源数据里图标路径有三种写法：完整 `Framework/Assets/...`（`path-combine` 144 个）、`guns/...` 子路径或裸文件名（`png-literal`/`icon-const` 62 个）、`Framework/Assets/guns/ammobox/...`（`box-map` 10 个）。本表**忠实保留各自原始写法**，未做归一化。部分文件名含空格、中文、`+`（如 `SAKER ASR 556.png`、`2-15木制.png`、`b10m+b19.png`），接线时按字符串直接使用。
- 1 个 id 标记为 `png-literal-ambiguous`（同一类区域出现多个 `.png` 字面量，取了第一个）：接线时建议人工复核。

### 3.9 源数据异常（忠实还原，未擅自修正）

- `AmmoBoxItemSystem.cs:63` 中 `box_55645fmj` 对应的图标为 `"boxof54539fmj.png"`（数字似有笔误，应为 `...55645...`）。本表按源码原样写入 `Framework/Assets/guns/ammobox/boxof54539fmj.png`，**未修正**；下一阶段接线/资源核对时请人工确认。

---

## 4. 明确标注：哪些是推断值 / 派生值 / 默认值，哪些是代码确证

| 字段 | 性质 | 说明 |
| --- | --- | --- |
| `Id` | **代码确证** | 逐条解析 `WeaponItemIds` 初始化块的 `XxxItemSystem.ItemKey` / 变体常量 / 字面量，0 未解析、0 重复 |
| `Prefab` | **代码确证**（其中 12 条为常量解析） | 逐条解析 `CustomItemPrefabs[id] = ...`；12 条 `BaseGameItemId` 已解析成实际字符串，但指向原版物品（§3.4） |
| `SystemTypeName` | **209 条代码确证 + 10 条推断** | 209 条来自 `XxxItemSystem.Member` 的类名（字符串，不用 `Type`）；10 个 `box_*` 推断为 `AmmoBoxItemSystem` |
| `IconFile` | 大部分代码确证，2 条无法判定 | 见 §3.3；格式未归一化（§3.8）；1 条歧义 |
| `Tags` | 部分确证 / 部分默认 | 191 条从 `tags = "..."` 提取，但其中 32 条为空串；60 个 id 最终为空数组（默认等价） |
| `Weight` / `Value` / `Recognition` | 部分确证 / 部分**默认推断** | 154/154/164 条来自 `ItemInfo` 字面量或 `const`；65/65/55 条用默认值（§3.5） |
| `Wearable` | **140 条确证 + 79 条推断** | 79 条按 `ItemKind` 推断（§3.7） |
| `SpawnFrequency` | **全部为派生/默认，非运行时确证值** | 83 条为 `LootTuning.LegacyWeight` 静态输入权重、27 条 `Excluded`→0、109 条默认 1f（§3.6）；均非 `FractionalSpawnFrequency` |
| `ItemKind` | **全部 219 条为推断值** | 从文件名、`Prefab`、`LootTuning` 的 `Backpacks`/`Food`/`NvgAndHeadsets`/`Melee`/分组表推断，**无任何代码里的显式分类常量** |

> 结论：`Id` / `Prefab` / `SystemTypeName`（209/219）是可用于驱动注册链路的**权威数据**；`Tags` / `Weight` / `Value` / `Recognition` / `Wearable` / `SpawnFrequency` / `ItemKind` 含大量安全默认或推断值，**不得当作已确认的玩法数值直接上线**，需要下一阶段逐项与运行时代码核对。

---

## 5. 下一阶段接线清单：仍持有第二份 id 清单的文件（文件:行号）

> 目标：所有下列清单都改为从 `CUTarkovWeaponMod.Core.WeaponItems.All`（或其派生视图）生成，禁止再手写第二份 id。

### 5.1 注册器本体（最优先）

| 位置 | 持有的第二份清单 | 建议派生方式 |
| --- | --- | --- |
| `Framework/WeaponItemRegistration.cs:20-210` | `WeaponItemIds` 集合（219 条 id，主清单） | 删除手写集合，改为 `new HashSet<string>(WeaponItems.Ids, StringComparer.OrdinalIgnoreCase)`；或直接以 `WeaponItems.IsWeaponItem` 取代所有成员判断 |
| `Framework/WeaponItemRegistration.cs:213` | `IsWeaponItem` 基于 `WeaponItemIds` | 改为 `=> WeaponItems.IsWeaponItem(id)` |
| `Framework/WeaponItemRegistration.cs:221-457` | `prefabs[id] = "prefab"` 逐行手写（219 条，与 `WeaponItemIds` 平行） | 改为 `foreach (var s in WeaponItems.All) prefabs[s.Id] = s.Prefab;`（12 条 `BaseGameItemId` 解析值已存于 `s.Prefab`，见 §3.4） |
| `Framework/WeaponItemRegistration.cs:612-1046` | `ConfigureWeaponItem` 的 `if/else if` 分发链（又一份 id→System 对应） | 保留运行时分发（需调用各 System 的 `ConfigureSpawnedItem`），但**集合与顺序由 `WeaponItems.All` 派生**；因 `SystemTypeName` 是字符串，需维护一张 `id → 处理器委托` 的单一映射表，不得再手写 id 列表 |
| `Framework/WeaponItemRegistration.cs:1055-1270` | `WeaponItemRegistryPatch.Postfix()` 的 `EnsureRegisteredInItemTable()` 逐行调用（又一份 id 列表） | 改为遍历 `WeaponItems.All` 按 `SystemTypeName` 调用注册入口；至少用 `WeaponItems.Ids` 做完整性断言（每个 id 都被注册） |
| `Framework/WeaponItemRegistration.cs:463-566` | `ToolSystem.RegisterXxx(...)` 里的配件 id 与前提 id 列表 | 从 `WeaponItems.OfKind(Attachment)` 校验 id 合法性，避免拼错 id |

**消费 `WeaponItemIds` / `IsWeaponItem` 的其它文件**（应统一切到 `WeaponItems`）：
`Framework/I18nRefreshPatch.cs:20`、`Framework/UnifiedHoverPatch.cs:31`、`Framework/JamChancePatch.cs:124`、`Framework/VanillaBlockPatch.cs:137,354,467`、`Framework/WeaponTemplateFactory.cs:31`、`Framework/WeaponItemRegistration.cs:580`。

**消费 `ConsoleSpawnPatch.CustomItemPrefabs` 的文件**（应改读 `WeaponItems.ById[id].Prefab`）：
`Framework/CustomSpawnPatch.cs:456`、`Framework/GuardLoadout.cs:169`、`Framework/RecipeSpawnPatch.cs:110`、`Framework/WeaponTemplateFactory.cs:37`。

### 5.2 掉落 / 战利池

| 位置 | 持有的第二份清单 | 建议派生方式 |
| --- | --- | --- |
| `Framework/LootTuning.cs:40` | `Backpacks` | `WeaponItems.OfKind(Backpack).Select(s => s.Id)` 生成集合 |
| `Framework/LootTuning.cs:46` | `Food` | `WeaponItems.OfKind(Food)` |
| `Framework/LootTuning.cs:52` | `NvgAndHeadsets` | `WeaponItems.OfKind(NightVision/Headset/Thermal)` |
| `Framework/LootTuning.cs:57` | `Melee` | `WeaponItems.OfKind(Melee)` |
| `Framework/LootTuning.cs:63-72` | `Excluded`（27 条 id） | 由 `WeaponItems.All.Where(s => s.SpawnFrequency == 0f)` 派生，或把排除标记提升为 `WeaponItemSpec` 字段 |
| `Framework/LootTuning.cs:78,98-177` | `LegacyWeight` / `AddGroup(...)` 里的 `(XxxItemSystem.ItemKey, weight)` 分组权重表 | id 从 `WeaponItems.OfKind(...)` 派生；权重保留为**唯一**一份表（可迁入 `WeaponItems`/新表），不要再在分组里手写 `XxxItemSystem.ItemKey` |
| `Framework/LootTuning.cs:228,232` | 遍历 `WeaponCacheBunker.WeaponPartIds` / `WeaponGunIds` | 见 5.3 |

### 5.3 枪械配件 / 地堡 / 生成池

| 位置 | 持有的第二份清单 | 建议派生方式 |
| --- | --- | --- |
| `Framework/WeaponCacheBunker.cs:59` | `WeaponPartIds`（配件掉落池显式列表） | `WeaponItems.OfKind(Attachment)` 等派生 |
| `Framework/WeaponCacheBunker.cs:167` | `WeaponGunIds`（枪械掉落池显式列表） | `WeaponItems.OfKind(Firearm)` |
| `Framework/CustomSpawnPatch.cs:42-47` | `PistolIds` / `SksShotgunIds` / `SmgIds` / `RifleIds` / `SniperIds` / `LmgIds` | 按 `WeaponItems.All` 的 `Prefab`/`SystemTypeName` 分组派生 |
| `Framework/CustomSpawnPatch.cs:50` | `MagazineFedGuns` | 同上 |
| `Framework/CustomSpawnPatch.cs:60` | `MeleeIds` | `WeaponItems.OfKind(Melee)` |
| `Framework/CustomSpawnPatch.cs:161` | `CustomMagIds` | `WeaponItems.OfKind(Magazine)` |
| `Framework/AmmoBoxItemSystem.cs:41-53` | `Boxes` 数组（10 个 `box_*` id） | `WeaponItems.OfKind(AmmoBox).Select(s => s.Id)` |
| `Framework/AmmoBoxItemSystem.cs:56-68` | `BoxIconFiles`（id→图标字典） | 改用 `WeaponItems.ById[id].IconFile`（10 个 box id 已写入） |
| `Framework/BlueAreaBunker.cs:35,40` | `MedicalItemIds` / `InjectorItemIds`（医疗 mod id，跨模组） | 属医疗 mod 清单，本表不含；仅登记，接线时与医疗 `MedicalItems` 对齐 |

### 5.4 按 id 索引的配置 / 映射表（均为第二份清单，建议至少做完整性校验）

| 位置 | 内容 |
| --- | --- |
| `Framework/VanillaBlockPatch.cs:46,72,90,109` | `BlockedVanillaIds` / `HiddenFromLootPoolIds` / `FoodItemIds` / `IndividualOverrides` |
| `Framework/RecipeSpritePatch.cs:27,42,60,110,128,135` | `CustomAmmoIds` / `CustomMagIds` / `CustomArmorIds` / `MagIconFileMap` / `ArmorIconFileMap` / `MagIconDirMap` |
| `Framework/SuppressorSystem.cs:264,276,320,357,392,427,455,464,490,515,524,574,723,743` | `TacticalDeviceIds` / `HandguardSlotIds` / `StockSlotIds` / `GripSlotIds` / `MuzzleSlotIds` / `MagSlotIds` / `BarrelSlotIds` / `SlideSlotIds` / `BaseSlotIds` / `DustCoverSlotIds` / `SightSlotIds` / `MagnifiedSightIds` / `ForegripSlotIds` / `AkmOnlySlotIds` |
| `Framework/ToolSystem.cs:21,27,30,33` | `ToolItemIds` / `AttachmentsRequiringLeatherman` / `AttachmentPrerequisites` / `OrPrerequisiteGroups` |
| `Framework/ArmoredRigWearPatch.cs:18` | `ArmoredRigIds` |
| `Framework/NightVisionController.cs:562,568,574` | `FastHelmetIds` / `StandardNvgHelmetIds` / `HighEndNvgHelmetIds` |
| `Framework/CaliberPatch.cs:20,40,55` | `GunCalibers` / `AmmoCalibers` / `MagToAmmoMap` |
| `Framework/GunMagPatch.cs:2520,2550,2704` | `GunToMagMap` / `MagInSoundMap` / `MagOutSoundMap` |
| `Framework/AimSystem.cs:41,61,83,109,197` | `AimTimeMap` / `HipFireSpreadMap` / `AimedSpreadMultMap` / `AttachmentAimTimeDelta` / `MagazineAimTimeDelta` |
| `Framework/VanillaPrefabFallback.cs:27` | `Chains`（id→预制体回退链） |
| `Framework/LocalePatch.cs:24,38` | `AmmoNameKeys` / `AmmoDescKeys`（弹药 id→i18n key） |
| `Framework/UasSksItemSystem.cs:43` | `AllowedSights`（瞄具 id 子集） |
| `Framework/RecipePatch.cs:59`、`Framework/RecipeSpawnPatch.cs:35` | 读取 `HiddenFromLootPoolIds` 做判定 |

**统一接线原则**：
1. `WeaponItemIds` / `IsWeaponItem` → `WeaponItems.Ids` / `WeaponItems.IsWeaponItem` / `WeaponItems.ById` / `WeaponItems.TryGet`。
2. `CustomItemPrefabs` 的填充 → `foreach (var s in WeaponItems.All) prefabs[s.Id] = s.Prefab;`。
3. 任何以 id 为键的集合/映射（掉落池、槽位、i18n、图标、校准、前提关系）→ 用 `WeaponItems.OfKind(kind)` / `WeaponItems.Groups` / `WeaponItems.All.Where(...)` 派生，并用 `WeaponItems.TryGet(id, out _)` 做 id 合法性断言，杜绝拼错 id。
4. 静态构造的 `Add()` 已对重复 id fail-fast（`InvalidOperationException("Duplicate weapon item id ...")`），新增物品只需在本表加一行。

---

## 6. 编译验证

按任务给定的环境初始化后执行：

```powershell
$d = Join-Path $env:LOCALAPPDATA 'Microsoft\dotnet'; $env:DOTNET_ROOT=$d; $env:PATH="$d;$env:PATH"; $env:DOTNET_NOLOGO='1'
dotnet build E:\CUTarkovMedicalMod\CUTarkovWeaponMod\CUTarkovWeaponMod.csproj -c Release -p:BepInExDir=E:/CUTarkovMedicalMod/.build_sandbox/BepInEx '-clp:ErrorsOnly;Summary'
```

| 验证 | 结果 |
| --- | --- |
| **任务原样命令（最终状态，无任何覆盖）** | **Build succeeded — 0 Error(s)**（279 个既有 Warning，`-clp:ErrorsOnly` 下仅显示摘要）✅ |
| **独立 Link 编译**：临时 `net48` / `LangVersion=latest` / `Nullable=enable` 工程，仅 Link `Core/WeaponItemSpec.cs` + `Core/Net48Polyfills.cs` | **Build succeeded — 0 Warning(s), 0 Error(s)** |
| **隔离验证**：用临时 `Directory.Build.targets`（放在仓库外）排除 `tests/**/*.cs` 后整仓 Release 构建 | **Build succeeded — 0 Error(s)** |

**构建过程中出现过的 1 个 Error 及其归属（已解决）**：会话中途执行原样命令时曾报 `tests\CUTarkovWeaponMod.Tests\Program.cs(2,25): error CS0234: The type or namespace name 'Tests' does not exist in the namespace 'CUTarkovWeaponMod'`。原因是 `tests/` 是会话开始后由其它 agent 并发新增的**未跟踪目录**，主 `CUTarkovWeaponMod.csproj` 当时尚未排除它，SDK 默认 `**/*.cs` glob 把测试工程的 `Program.cs` 收进了主插件编译。该错误**与 `Core/WeaponItemSpec.cs` 无关**（独立 Link 编译 0 错误；排除 `tests/**/*.cs` 后整仓 0 错误；原样构建的 error 列表里没有一条指向本表）。按严格写入范围，本次**未修改 `*.csproj` 与 `tests/`**；已通过 `send_message` 通知主代理，主代理随后在主 csproj 增加了 `<Compile Remove="tests/**/*.cs" />`，因此**最终原样命令已恢复 0 Error**。该 csproj 变更属主代理的职责范围，不计入本任务写入范围。

**测试工程 Link 编译注意**：`WeaponItemSpec` 使用 `init` 访问器，net48 下依赖 `Core/Net48Polyfills.cs` 提供的 `System.Runtime.CompilerServices.IsExternalInit`。测试工程 Link 本文件时需一并 Link `Net48Polyfills.cs`（或自带同签名 polyfill）；除此之外本文件只 `using System` / `System.Collections.Generic` / `System.Linq`，不引用 Unity / 游戏程序集 / CUCoreLib / BepInEx / `Framework` 任何类型，`SystemTypeName` 为字符串。

---

## 7. 交付物

| 文件 | 说明 |
| --- | --- |
| `Core/WeaponItemSpec.cs` | 单一物品表：`WeaponItemKind` 枚举、`WeaponItemSpec`（init 属性）、`WeaponItems`（`All` / `ById` / `Ids` / `TryGet` / `IsWeaponItem` / `ByKind` / `OfKind` / `Groups` / `KindCounts`），静态构造重复 id fail-fast；219 条 `Add(...)`；顶部注释声明「由脚本从 Framework 提取，单一事实来源；后续注册器从此表派生，禁止再手写第二份 id 列表」 |
| `docs/ITEM_SPEC_AUDIT.md` | 本报告 |

本次任务自身**未创建/未修改任何其它仓库文件**。（注：交付时 `git status` 另显示 `M CHANGELOG.md`、`M CUTarkovWeaponMod.csproj`、`?? tests/`，均为主代理/其它 agent 在本会话期间并发改动，不属于本任务的写入范围。）

---

## 8. IconFile 规范化与图标链路收敛

> 本轮（图标解析链路阶段）只改三处：`Core/WeaponItemSpec.cs` 的 `IconFile` 字段**值**、`Integration/WeaponCUCoreLibMode.cs`（`ResolveIcon()` 优先路径 + `using` + 两处日志）、以及本报告本节（追加）。`Plugin.cs`、`tests/`、`*.csproj`、`Framework/`、`Core/` 下其它文件，以及 `OnItemsSetup()` 注册主循环、115 段 `else if` / `TryLoadIconPublic()` 白名单、`LootTuning` 调用、反射拷贝 `CustomItemInfo`、模板注入、地堡注册**全部未动**（属下一阶段注册时机工作，不抢跑）。

### 8.1 规范化前后三种格式的数量

`WeaponItems.All` 共 **219** 条 spec；脚本用正则 `IconFile = "(?<v>[^"]*)"` 命中 **219** 处，只替换引号内的值，其余字段逐字不变。用 `git show HEAD:Core/WeaponItemSpec.cs` 的原文重放同一变换后与结果文件做全串 `ceq` 比对，**完全一致**；文件保持 UTF-8 无 BOM、CRLF 不变。

| 规范化前格式 | 条数 | 规范化后 | 值是否变化 |
| --- | --- | --- | --- |
| 裸文件名，如 `"kx3.png"` | **20** | 原样保留（已是相对 `Framework/Assets/` 的值，未猜测补全子目录） | 否 |
| 相对子路径，如 `"guns/m4/ergo.png"` | **29** | 原样保留 | 否 |
| 完整路径，如 `"Framework/Assets/guns/m4/Rotor43 556.png"` | **168** | 去掉开头 `Framework/Assets/`（或 `Framework\Assets\`）前缀 → `"guns/m4/Rotor43 556.png"` | **是** |
| 空字符串 `""` | **2** | 保持 `""` | 否 |

- **规范化（值发生变化）168 条；原本就合规 49 条（20 裸文件名 + 29 相对子路径）；仍为空 2 条。**
- 处理后复核 219 个 `IconFile` 值：`Framework/Assets/` 前缀 **0**、反斜杠 **0**、空 **2**、非空 **217**，全部为相对 `Framework/Assets/` 的路径。
- 为什么必须去前缀：`WeaponAssets.GetIcon(fileName)` 内部拼 `"Framework/Assets/" + fileName`；带完整前缀会拼成 `Framework/Assets/Framework/Assets/...`，正是本轮要消除的错配。
- 仅改值、未改结构/API/其它字段；未引入 `CUTarkovMedicalMod` 字面量（测试规则 `core: Core/*.cs 不得引用 CUTarkovMedicalMod` 仍通过）。

### 8.2 仍为空的 id 与源数据笔误

- 仍为空：**`cheapplate`、`advancedplate`**（2 条）。真实文件名由 `ArmorPlateItemSystem.cs:134` 的 `Path.Combine(..., $"{iconName}.png")` 在运行时插值产生，静态扫描只能得到占位符（§3.3），**不猜测、不回填**。它们的图标仍由 `ArmorPlateItemSystem.TryLoadCheapIconPublic()` / `TryLoadAdvancedIconPublic()` 两个带参分支承接。
- 源数据笔误按原样保留：`box_55645fmj` → `IconFile = "guns/ammobox/boxof54539fmj.png"`（§3.9，源码 `AmmoBoxItemSystem.cs:63` 的 `"boxof54539fmj.png"` 数字看似有误）。本轮**只去前缀，未擅自修正**；该文件在源树 `Framework/Assets/guns/ammobox/boxof54539fmj.png` 实际存在，是否更名留待下一阶段人工确认。

### 8.3 `ResolveIcon()` 的优先路径与回退策略

- 插入位置：`Integration/WeaponCUCoreLibMode.cs` 的 `private static Sprite ResolveIcon(Type itemSystemType, string itemId)`（原 913 行，现 ~917 行）**方法体最前面**，在无参 `TryLoadIcon()` 反射之前；文件顶部新增 `using CUTarkovWeaponMod.Core;`。`Plugin.cs:71` 已在 `assets` 阶段调用 `WeaponAssets.Initialize(this)`，`GetIcon` 的 `_plugin` 已就绪。
- 优先路径：`WeaponItems.TryGet(itemId, out var spec) && !string.IsNullOrEmpty(spec.IconFile)` → `WeaponAssets.GetIcon(spec.IconFile)`；命中即 `return officialIcon`。空 `IconFile`（2 个插板）直接跳过，不误调 AssetLoader。
- 未命中留痕：`[WeaponAssets] icon '<IconFile>' for '<itemId>' not found; falling back to legacy TryLoadIcon.`（Warning），随后继续走原有反射代码。
- 回退策略（**全部保留、未删、未改控制流**）：原有 115 段 `else if` + 113 次 `TryLoadIconPublic()` 白名单、`ResolveIcon` 内只匹配**无参** `TryLoadIcon()` 的反射、`TryLoadBasePrefabSprite()` 基础预制体贴图兜底。理由与任务一致：**静态无法验证 219 个图标文件全部部署到实机插件目录**，白名单是安全网，删了会让任一漏写分支变成 `registerIcon == null` → CUCoreLib MissingItem 占位图。
- 残留（留给下一阶段）：`ResolveIcon` 只在 `itemTypeMap.TryGetValue(itemId, ...)` 成功时被调用；`BuildItemTypeMap()` 只收带 `public const string ItemKey` 的类型，**10 个 `box_*` 字面量 id 无 `ItemKey` 常量**，在该调用点上不经过优先路径，仍由 `AmmoBoxItemSystem.TryLoadIconPublic(itemId)` 白名单分支承接。本轮按要求不改注册主循环，故未动。

### 8.4 日志增强（便于下一轮实机日志定位）

- `icon == null` 兜底处（原 148-149 行，现 ~149-152 行）：日志由 `Icon is null for '<itemId>'` 改为带 `IconFile='<spec.IconFile>'`，取不到 spec 时打印 `<no spec>`。
- `registerIcon == null` 统计处（原 752-756 行，现 ~755-761 行）：原代码只计数、不逐条打印；现补一条 Warning，带 `itemId` 与 `spec.IconFile`，提示 CUCoreLib 将写入 MissingItem 占位图。**只增加日志语句，不改变控制流**；结尾 `icons resolved N/M` 汇总与最多 12 个 `iconMissingIds` 保持不变。
- 两处均用 `WeaponItems.TryGet(itemId, out var spec)` 取 `spec.IconFile`（「若可得」），未引入任何新分支/新状态。

### 8.5 `WeaponAssets.GetIcon` 的 PPU 语义

- `GetIcon(fileName)`：以 `WeaponIds.AssetCacheKeyPrefix + "icon." + fileName` 为 id 走 `AssetLoader.GetCachedSprite` / `CacheSprite` 缓存；未命中则 `AssetLoader.LoadSpriteFromPluginFolder(_plugin, "Framework/Assets/" + fileName, ppu)`，失败/异常经 `WeaponLog.Warn` 留痕并返回 `null`。
- `ppu` 来自 `ResolveIconPpu(fileName)`：读插件目录下 `Framework/Assets/<fileName>` 的 PNG 头前 24 字节（8B signature + 4B length + 4B `IHDR` + 4B width + 4B height），交给 `WeaponIconSizing.ResolvePpu` → `TryReadPngSize` → `ComputePpu(w, h) = WorldPpu(8f) * max(w, h) / ReferencePixels(16f)`。
- 语义：**16px → 8 PPU，64px → 32 PPU**，不同像素尺寸的图标在世界里统一到约 **2 个世界单位**（16px / 8 PPU）。非 PNG、头不足、尺寸非法、文件不存在或读取异常时回退官方默认 `WorldPpu = 8f`，不抛异常。这正是医疗 mod v0.5.0 `Core/MedicalAssets.cs:47-67` `ResolveIconPpu()` 的对应修复，取代各 `*ItemSystem.cs` 里 330 处硬编码 PPU（6/8/16/18/32/100…）的 `Sprite.Create`。
- 测试规则 `icons: Core/WeaponAssets.cs 必须调 WeaponIconSizing.ResolvePpu` 已满足（本轮未改 `Core/WeaponAssets.cs`）。

### 8.6 无法静态确认图标文件真实存在 → 需实机日志复核

以源树 `Framework/Assets/`（共 **409** 个文件）为参照，把 217 个非空 `IconFile` 当作 `Framework/Assets/<IconFile>` 逐一 `Test-Path`：

- **197 条**能定位到真实文件；**20 条**定位不到；**2 条**为空；合计 **22 个 id 无法静态确认图标文件存在**。
- 这 20 条全部是「裸文件名」格式，PNG 实际散落在 `guns/m4/`、`guns/akm/`、`guns/sks/`、`guns/ax/`、`guns/dvl10/` 子目录下，表里的值缺少子目录前缀：`kx3`, `sakerasr556`, `nt4`, `rotor43762`, `vp09`, `sks_mc`, `wt0032_1`, `hexagon_sks`, `dtk4m`, `srvvakm`, `mtu017`, `tapco_intrafuse`, `uas_sks`, `dtkp`, `tmb338lm`, `hekate_dt338`, `ac858`, `dvl10_silenced`, `axmc_grip`, `tsm338lm`。本轮**不猜测补全子目录**（严格按任务只去前缀）。
- 另 2 条：`cheapplate`、`advancedplate`（`IconFile` 为空，运行时插值）。
- 处理方式：
  1. 22 个 id 全部仍由保留的 115 段 `else if` / `TryLoadIconPublic()` 白名单与 `TryLoadBasePrefabSprite()` 兜底承接，不会因 `WeaponAssets` 未命中而静默变占位图；
  2. 每次 `WeaponAssets.GetIcon` 返回 `null` 都打 `[WeaponAssets] icon '...' for '...' not found; falling back to legacy TryLoadIcon.`；`icon == null` / `registerIcon == null` 两处日志现都带 `itemId` 与 `spec.IconFile`，下一轮实机日志可直接对号入座；
  3. 即使 197 条在源树里存在，**静态也不能保证实机插件目录里 219 个 PNG 全部部署到位**（部署缺失 / 大小写 / 空格 / 中文名差异），因此优先路径失败一律回退并留痕，白名单不可删；
  4. 给 20 个裸文件名补 `guns/<...>/` 前缀、以及 2 个插板真实文件名的回填，留到拿到实机日志后由下一阶段处理；本轮不猜测、不改结构/API、不改其它字段。

### 8.7 本阶段验证

| 验证 | 结果 |
| --- | --- |
| 主项目 Release 构建（任务原样命令，`-clp:ErrorsOnly;Summary`） | **Build succeeded — 0 Error(s)**（286 Warning(s)，均为既有 CS8600 等，未出现在本轮改动行） |
| 测试工程 `dotnet run ... -c Release` | **30 passed, 0 failed, 30 total / ALL GREEN** |
| `IconFile` 变换字节级复核 | `git show HEAD:Core/WeaponItemSpec.cs` 原文经同一变换后与结果文件全串 `ceq` 一致（仅 168 个值变化） |
| 写入范围 | 仅 `Core/WeaponItemSpec.cs`（168 行值改动）、`Integration/WeaponCUCoreLibMode.cs`、`docs/ITEM_SPEC_AUDIT.md`（追加本节）三个文件 |
