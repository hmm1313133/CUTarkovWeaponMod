# 本地静态回归测试库（CUTarkovWeaponMod）

一套**不依赖 Unity / 游戏 / CUCoreLib 程序集、不需要 NuGet 还原**的 net8.0 测试，
在任意装了 dotnet 8 的机器上都能离线跑。移植自医疗 mod v0.5.0 的
[`tests/README.md`](../../tests/README.md)，把 v0.5 重构、医疗双端实机日志与武器 mod
v2.1.0 已修项固化成可重复执行的回归规则。

## 为什么是这个形态

主项目 [CUTarkovWeaponMod.csproj](../CUTarkovWeaponMod.csproj) 是 `net48`，且通过
`HintPath` 引用真实游戏目录下的 `Assembly-CSharp` / `UnityEngine.*` / `BepInEx` /
`CUCoreLib.dll`（外加一份过渡期医疗 mod `ProjectReference`）。测试工程既不能
`ProjectReference`，也不应该把游戏 DLL 拷进来。因此沿用两层策略：

1. **纯逻辑层**：把不依赖引擎的计算放在主项目 `Core/` 下的独立文件
   （[WeaponIconSizing.cs](../Core/WeaponIconSizing.cs) /
   [WeaponLootMath.cs](../Core/WeaponLootMath.cs)，刻意只 `using System`），
   测试工程用 `<Compile Include="..." Link="Shared/..." />` **直接编译同一份源码**。
   测的是真实生产实现，不是复制品，不存在「常量漂移」。
2. **源码静态规则层**：`SourceIndex` 一次性读入 `CUTarkovWeaponMod/**/*.cs`，
   用例用「必须包含 / 禁止包含 / 正则」断言架构不变量。断言前统一用
   `SourceIndex.CodeOnly()` 去掉 `//` 注释、对 csproj 用 `StripXmlComments()` 去掉
   `<!-- -->` 注释，避免历史说明文字误伤（例如某注释里写「没有
   `<Stats>k__BackingField`」并不是真的反射残留）。

自实现的 `TestRunner` / `Check` 取代 xunit，零 `PackageReference` → restore 只解析
SDK 自带 ref pack。**退出码 0 = 全绿，1 = 有用例失败**，可直接挂到提交前检查或 CI。

## 相对医疗版 `tests/` 的三处改造

医疗版不能直接平移，本库做了三处针对性调整：

1. **仓库定位**：`RepoLayout.FindRoot()` 改为向上查找
   `CUTarkovWeaponMod/CUTarkovWeaponMod.csproj`（文件夹名也改为 `CUTarkovWeaponMod/`）；
   `SourceIndex` 扫描该子目录，用例阈值从 `>= 60` 改为 **`>= 200`**
   —— 当前 245 个生产 `.cs` + `Core/` 14 个 ≈ 259，排除副本后仍在阈值之上。
2. **扫描排除**：武器 csproj 为规避 CS1525 通过 `<Compile Remove>` 排除了
   `_review_build` / `_build_staging` / `_compat_build` / `_decomp*` / `_review_*` /
   `_tmp_*` / `_minigame_textures` / `_tools` 等本地审查副本目录（内含完整源码副本与
   obj 生成的 `.cs`）。医疗版 `SourceIndex` 只排除 `obj/bin` 会把这些副本全扫进来、
   对「全库」禁止类规则造成大面积误报，故补齐同款排除，并额外排除 `tests/` 自身、
   `.git/`、`bin/obj`；`Core/` 里由脚本生成的大数据表 `WeaponItemSpec.cs` 也不参与规则扫描
   （需要读它时用 `ReadProjectFile` 的条件式用例）。纯逻辑 Link 编译走 csproj
   `<Compile Include>`，与此索引互不影响。
3. **规则内容全部重写**：医疗 22 条几乎全绑医疗事实（`MedicalSync` / `MedicalRegistrar` /
   跨体 body / `IsAuthority` 等），武器侧改成下面 19 条针对 v2.1.0 的不变量。

## 运行

```powershell
# 本机 dotnet 不在 PATH 时（与主仓库一致）
$d = Join-Path $env:LOCALAPPDATA 'Microsoft\dotnet'
$env:DOTNET_ROOT = $d
$env:PATH = "$d;$env:PATH"
$env:DOTNET_NOLOGO = '1'
dotnet run --project E:\CUTarkovMedicalMod\CUTarkovWeaponMod\tests\CUTarkovWeaponMod.Tests\CUTarkovWeaponMod.Tests.csproj -c Release
```

仓库根目录由 `RepoLayout.FindRoot()` 从 `AppContext.BaseDirectory` 向上查找
`CUTarkovWeaponMod/CUTarkovWeaponMod.csproj` 得到，不依赖当前工作目录、不硬编码绝对路径。

## 目录

```
tests/
  README.md                                    本文件
  CUTarkovWeaponMod.Tests/
    CUTarkovWeaponMod.Tests.csproj            net8.0 Exe，零 NuGet 包，Link 两个纯逻辑文件
    Program.cs                                注册用例、退出码
    TestRunner.cs                             极简断言框架 + RepoLayout + SourceIndex（含排除规则）
    PureLogicTests.cs                         直接调用生产纯逻辑的单元测试
    SourceRules.cs                            源码静态规则（防回归）
    Shared/ (Link)                            主项目 Core/WeaponIconSizing.cs、Core/WeaponLootMath.cs
```

## 当前用例（39 条：10 纯逻辑 + 29 静态规则）

| 类别 | 条数 | 覆盖 |
|------|------|------|
| PNG IHDR / PPU（纯逻辑 Link） | 6 | 标准头解析、异形尺寸、非 PNG/短头/错误标记/零尺寸回退、16×16→8 PPU、64×64→32 PPU、不同像素尺寸同归一到 2 世界单位、非法尺寸回退 8f |
| 掉落频率（纯逻辑 Link） | 4 | 0.35/0.5/0.6 小数保留（防 `Math.Round` 归零）、倍率、负值 clamp、NaN/Infinity→0、任意输入有限非负 |
| 仓库 / 排除自检 | 2 | 生产源码数量 `>= 200`、未误收 `tests/` 与审查副本目录 |
| 启动链路 / 确定性断供 | 4 | 无裸 `harmony.PatchAll()` + `PatchAllIsolated` + `Run(`、无 `<Stats>k__BackingField`、无 `KrokoshaCasualtiesMP`、无空 `catch` |
| Keycard / Core 自包含 | 2 | 三个 Keycard `SetTags()`、`Core/*.cs` 无 `CUTarkovMedicalMod` / `Plugin.Log`（走 `WeaponLog`） |
| 协议 / 常量 / 版本 | 3 | `WeaponSync` ver=3 + `WeaponIds.Channel`、`WeaponIds` 前缀 `cutarkovweapon`、`ModVersion` 与 `<Version>` 一致（3.0.0） |
| 项目引用 / 集成 | 4 | csproj 无 `TKF_medical`/`CUCoreLibRef` 且含 `<Reference Include="CUCoreLib">`、`ConfigureCustomItem` 用 `BindingFlags.Public`、三个地堡 `_registered` 守卫、`Initialize()` ≥3 分段 catch |
| 图标 / 放大 | 3 | 禁止 `SpriteScale =`、`WeaponAssets` 调 `WeaponIconSizing.ResolvePpu`、两个 Link 文件不依赖引擎 |
| 注册链路 | 1 | Postfix 必须用 `LootTuning.TryRegisterWithFrequency` 以真实数值重新 Register，禁止「差集跳过」守卫（见 `docs/REGISTRATION_TIMING_AUDIT.md` §3 #15） |
| 本地化链路 | 1 | 禁止直接调用医疗 `I18n.Tr(`；必须统一走 `WeaponLocalization.Tr`，`Plugin.Awake` 注入 Translator，`Core/WeaponLocalization.cs` 走官方 `LocaleRegistry.Register`，注册链路调 `RegisterSafe` |
| 键位 / 配置 | 1 | 5 个键位 id 收敛到 `Core/WeaponIds.cs` 常量、5 个 `*KeybindPatch.cs` 从 `WeaponIds` 读取；`Core/WeaponConfig.cs` 的 `ModOptionsRegistry.Register` 必须走 `TryRegister` 逐项 try/catch 隔离（`AssertNotActive`） |
| 配方链路 | 1 | `Framework/RecipePatch.cs` 必须调 `RecipeRegistry.Register`（经 `RegisterOfficial` 逐项隔离）且保留 `recipes.Add(` 数据源；全库禁止 `EnableOfficialRecipes` 回退开关 |
| 依赖收敛 / 旧路径 | 1 | 全库 `.cs` 禁止 `KrokMpHelper.`、`EnableOfficialRegistration`、`EnableOfficialRecipes`；`Core/WeaponExecution.cs` 必须提供 `IsServer` + `ShouldSpawnLoot` |
| 实机自检指令 | 1 | `Framework/WeaponDiagCommand.cs` 必须经 `ConsoleCommandRegistry.Register` 注册 `weapondiag`、覆盖 9 组、逐组 try/catch、落盘报告，且只读（不改 Settings / 不加配方 / 不重跑注册） |
| 交互触发指令 | 1 | `Framework/WeaponTestCommand.cs` 必须注册 `weapontest`、覆盖 9 组（含 `ammo` 预装弹匣、只读 `gun` 状态）、`MaxBatchSpawn = 20`、声明副作用、落盘报告，且必须实际触发 `TrySpawnCustomItem` / `ReportBunkerBox` / `SuppressLocalInventoryDrop` / `ReportAttachInstall` / `Capture` / `Restore` / `Tick()` |
| 日志残留收敛 | 1 | 219 条 spec 的 `IconFile` 全非空、`OnItemsSetup` 在 `itemTypeMap` 未命中时仍走官方 `WeaponAssets.GetIcon`、键位 `ModOptionsRegistry.Register` 幂等、`weapondiag localize` 支持 `foregrip_` / `handguard_` 别名 key |
| 依赖收敛边界 | 1 | 医疗命名空间只允许出现在 7 个 `ConsoleSpawnPatch` 生成链边界文件；全库禁止 `MedicalGrantRequest`；自带 `Core/WeaponGrantRequest.cs` 必须存在 |
| 客机进世界回归锁 | 1 | `KeycardStartGrantPatch` / `VanillaBlockPatch.ItemStartBlockPatch` / `WeaponCUCoreLibMode.OnItemsSetup` 三条 worldgen 钩子必须带 `IsClientOnly` 守卫；主机频率注册与客机图标查表注册都必须保留 |
| 条件式 | 1 | `Core/WeaponItemSpec.cs` 存在时检查 id 无重复；文件暂缺则跳过（不因此失败） |

### 每条规则对应的真实故障

对照 [Release/CHANGELOG_v0.5.0.md](../../Release/CHANGELOG_v0.5.0.md)、
[docs/AUDIT_2026-11-28.md](../../docs/AUDIT_2026-11-28.md) 与本仓库 `CHANGELOG.md` 已修项：

| 规则 | 防的是哪次回归 |
|------|----------------|
| 无裸 `harmony.PatchAll()` / 必须有 `PatchAllIsolated` + `Run(` | v0.4.5：HarmonyX 2.9 的 `PatchAll()` 无逐类 try/catch，一个 Transpiler 抛异常中断后续全部安装（36 个补丁失效）；v0.5.0 改为逐类隔离 + `Run(stage, action)` 阶段化启动 |
| 全库无 `<Stats>k__BackingField` | v1.0.2 的 `Item.Stats` 改为计算属性，旧反射必然 NPE / 静默失效（CHANGELOG「确定性新版断供」P0） |
| 全库无 `KrokoshaCasualtiesMP` | Together-CasualtiesMP 5.5.5 下该类型不存在，v0.5.0 删除了依赖它的整条 MP 兼容死链 |
| 全库无空 `catch {}` | 医疗 AUDIT 修订记录 C：`OrganBurdenRules`/`ProstheticGuard` 两处空 catch 补 `LogDebug`；空 catch 吞异常让整条链路静默半失效。检测允许 `catch` 与 `{` 间空白/注释、`{}` 内仅空白/注释也算空，但不会误报有真实语句的 catch |
| 三个 Keycard `SetTags()` | 医疗双端日志 `[HasTag] actualTags is null` 刷屏 ×646，根因是 WeaponMod 的 keycard 注册 `ItemInfo` 漏调 `SetTags()`（v1.0.2 的 `SetTags` 才是 `tags.Split(',')`；CHANGELOG 修订记录 B 第 5 项） |
| `Core/*.cs` 无 `CUTarkovMedicalMod` / `Plugin.Log`（用 `WeaponLog`） | P2「收敛为自带 Core」：Core 层不得再直接绑医疗程序集或 `Plugin.Log`（主代理 `Plugin.cs` 未定稿时的空安全日志入口），`Core/WeaponLog.cs` 即为此改动 |
| `WeaponSync` ver=3 + `WeaponIds.Channel`；`WeaponIds` 前缀 `cutarkovweapon` | v0.5.0 单一 `SyncEnvelope(v3)` 通道；武器侧把散落的 `cutarkovweapon*` 字面量收敛到 `Core/WeaponIds.cs`，协议版本不得漂移 |
| `ModVersion` 与 `<Version>` 一致（3.0.0） | v0.5.0「文件变更摘要·版本号」：`Plugin.ModVersion` 与 `.csproj <Version>` 必须一致；漂移会让 BepInEx 依赖解析/更新提示错乱 |
| csproj 无 `TKF_medical`/`CUCoreLibRef` 且含 `<Reference Include="CUCoreLib">` | CUCoreLib 1.1 编译期直接引用真实 DLL，不再依赖未入库的 `CUCoreLibRef` 桩项目 / 旧 `TKF_medical` 程序集（csproj 注释「不再依赖…」）；注意规则先去掉 XML 注释，避免说明文字误报 |
| `ConfigureCustomItem` 必须含 `BindingFlags.Public` | 医疗 v0.5.0 把 `ConfigureCustomItem` 改成 `public static`，旧 `NonPublic` 反射找不到 → 读档不重配枪械（GunScript 射速/伤害/弹匣全丢），武器存档 provider 必须优先 Public |
| 三个地堡 `Register()` 含 `_registered` 守卫 | `StructureRegistry.RegisterFromJson` 首行有 `ContentReloadSession.AssertNotActive`，`Plugin.cs` 与 `WeaponCUCoreLibMode` 各调一次会重复注册（对应 v0.5.0 注册隔离） |
| `Initialize()` ≥3 分段 try/catch | CUCoreLib 1.1 的 `SaveRegistry.RegisterItemProvider`/`MultiplayerApi` 首行都有 `AssertNotActive`，任一抛异常会跳过后面全部注册；对应医疗 `Core/MedicalDiagnostics` 分段隔离 |
| 禁止 `SpriteScale =` 赋值 | v0.5.0 日志驱动修复「游戏内物品变得特别大」：把旧 `worldSizeMultiplier` 写进 `CustomItemInfo.SpriteScale` 会让物品/背包图标/碰撞体一起放大 2.5~3.25 倍；武器侧一律禁止该赋值 |
| `WeaponAssets` 调 `WeaponIconSizing.ResolvePpu` | v0.5.0 修订记录 B：图标像素尺寸不统一（16×16 / 64×64 / 59×22 / 32×16）导致部分物品特别大；修复是读 PNG IHDR 反算 PPU，武器侧对应本调用 |
| 两个 Link 文件不依赖引擎 | 保证 `net48` 与 `net8.0` 双编译成立，测的是真实生产代码而非副本 |

## 已修复的待修项（红灯 → 全绿）

移植初期 `dotnet run -c Release` 为 **28 passed, 1 failed, 29 total**（退出码 1），
唯一 FAIL 是「全库禁止: 吞掉异常的空 catch {}」—— 当时生产源码有 **20 个文件**
存在真正空的 `catch`（裸空 catch / 仅注释的 catch）。

主代理随后清理了这 20 个文件共 **29 处**空 catch：每处补一条带类名/方法名的
`LogDebug`（热路径用 Debug 级别避免刷屏），**不改变控制流**，规则随即转绿。
之后又新增一条「Postfix 必须用真实数值重新 Register，禁止差集跳过守卫」规则，
当前为 **39 passed / 0 failed / 39 total（ALL GREEN）**。

按移植约定**没有删规则、也没有放宽规则来「变绿」** —— 红灯记录待修项、
修完转全绿（医疗版 `tests/` 当初也是先 10 FAIL 红灯、修完 31 PASS 全绿）。

## 如何新增用例

- **纯逻辑**：把生产代码里不依赖引擎的计算抽到 `CUTarkovWeaponMod/Core/` 的独立文件，
  在 csproj 加一条 `<Compile Include="../../Core/Xxx.cs" Link="Shared/Xxx.cs" />`，
  然后在 `PureLogicTests.Register` 里 `runner.Add("名称", () => { ... })`。
  抽出来的文件只能 `using System`，不能用 `UnityEngine` / `Math.Clamp` 等 net48 不可用的 API
  （主项目和测试项目会同时编译它）。
- **静态规则**：在 `SourceRules.Register` 里加 `runner.Add(...)`，用 `Check.Contains` /
  `DoesNotContain` / `Matches` / `DoesNotMatch` / `Close` / `Equal` / `True` / `False`。
  禁止类断言请用 `SourceIndex.CodeOnly(src.Read(...))`；csproj 用 `StripXmlComments`。
  全库扫描请用 `foreach (var kv in src.All)` 并把 `kv.Key` 带进失败信息以便定位。
- **建议流程**：发现 bug → 先写一条会失败的规则（红灯）→ 修生产代码 → 转绿 → 提交。
  请在注释里写明它防的是哪次回归。

## 测试边界（重要）

这套测试**不能**验证：

- Unity 运行时行为、**Harmony 补丁的实际安装与执行顺序**（`PatchAllIsolated` 只能静态
  断言其存在，装没装上、顺序对不对要靠启动自检日志）；
- **ContentReload 时序**（`ContentReloadSession.AssertNotActive` 是否在热重载会话期真的
  抛异常、`_registered` 守卫与失败复位在实机是否按预期重试，需实机日志）；
- **联机双端**（请求/广播端到端往返、phantom 重放、网络去重、StatusRegistry 快照一致性、
  双端触发时序）；
- UI 展示（物品实际尺寸观感、健康面板/状态栏）、掉落概率的真实 roll 结果。

这些仍需实机日志。测试库负责的是「**已修过的坑不要被改回去**」以及
「**不依赖引擎的纯计算必须正确**」；架构级风险清单见
[docs/AUDIT_2026-11-28.md](../../docs/AUDIT_2026-11-28.md) 第三节。

## 真实程序集集成测试（CUTarkovWeaponMod.Integration）

第三层：`tests/CUTarkovWeaponMod.Integration/`。它把**游戏本体 + 依赖 mod 的真实 DLL**
（`Assembly-CSharp.dll` / `CUCoreLib.dll` / `CasualtiesMP.dll` / `0Harmony.dll` /
`BepInEx.dll` / `UnityEngine.*.dll` / `Newtonsoft.Json.dll`）在**运行时**加载进来，用反射
核对「新版本 API 是否断供」。它回答的是用户问的那件事：**测试用例能否引入游戏本身的代码
和依赖 mod 一起跑** —— 答案是「**能加载进来做程序集级契约校验，但不能真正验证功能正常**」。

### 运行方式

```powershell
$d = Join-Path $env:LOCALAPPDATA 'Microsoft\dotnet'; $env:DOTNET_ROOT=$d; $env:PATH="$d;$env:PATH"; $env:DOTNET_NOLOGO='1'
# 可选：显式指定游戏目录（本机默认路径已内置，一般不用设）
$env:CU_GAME_DIR = 'E:\SteamLibrary\steamapps\common\Casualties Unknown'
dotnet run --project E:\CUTarkovMedicalMod\CUTarkovWeaponMod\tests\CUTarkovWeaponMod.Integration\CUTarkovWeaponMod.Integration.csproj -c Release
```

- **环境变量 `CU_GAME_DIR`**：游戏安装根目录。缺失时回退到
  `E:/SteamLibrary/steamapps/common/Casualties Unknown`；目录或必需的
  `CasualtiesUnknown_Data/Managed` / `BepInEx/core` / `BepInEx/plugins` 不存在时输出清晰
  FAIL 并退出码 1。路径不硬编码死在代码里。
- **零 NuGet 包**：`net8.0` 控制台 Exe、`Nullable=enable`、`ImplicitUsings=disable`，
  不引用 xunit/NUnit，只用 BCL；手写 `Runner`（PASS/FAIL/SKIP + 一行证据 +
  `N passed, M failed, K skipped`），**退出码 0 = 无 FAIL / 1 = 有 FAIL**，与
  `tests/CUTarkovWeaponMod.Tests` 一致。
- **编译期不引用任何 net48 游戏 DLL**（`<Reference>` 会失败）：主 csproj 已排除
  `tests/**/*.cs`，新增工程不污染主插件编译；纯逻辑文件用
  `<Compile Include="../../Core/WeaponLootMath.cs" Link="Shared/WeaponLootMath.cs" />`
  Link 编译，**不链接任何依赖 Unity 的文件**。

### 原理：`Assembly.Load(byte[])` + `AssemblyResolve`

本机实测：`[System.Reflection.Assembly]::LoadFrom(path)` 对 `CUCoreLib.dll` /
`CasualtiesMP.dll` 抛 `0x80131515`，`Newtonsoft.Json.dll` 强名称校验失败；而
`[System.Reflection.Assembly]::Load(File.ReadAllBytes(path))` 可成功加载。
因此 `AssemblyProbe` 递归收集 `Managed/*.dll`、`BepInEx/core/*.dll`、
`BepInEx/plugins/*.dll`（含 `Together/` 子目录），**全部按 byte[] 预加载**，建立按
简单名（大小写不敏感）索引的字典，并同时注册
`AppDomain.CurrentDomain.AssemblyResolve`（处理器返回 `Assembly`，未命中返回 `null`）与
`AssemblyLoadContext.Default.Resolving`（.NET 8 处理器返回 `Assembly?`）两个钩子：
被加载程序集引用谁，就按请求的程序集简单名从字典里把预加载实例交回去，依赖解析即可闭环。
对 `ReflectionTypeLoadException` **容忍**：只记录 `LoaderExceptions` 数量、不算失败，
用 `ex.Types.Where(t => t != null)` 的部分类型继续（`CasualtiesMP` 在纯 .NET 8 下因
`netstandard 2.1` 差异会有少量类型缺失，属预期）。`FindType` 在全部已加载程序集里按
FullName 优先、Name 回退查类型；对 `using` 别名 / 嵌套类 / 多个程序集同名类型（例如多个
`Locale`，只有 `Assembly-CSharp.Locale` 有 `GetString`）用「任一候选命中即算存在」规避误判。

### 5 类校验覆盖（全部用真实程序集反射，不读源码文本判结论）

| # | 类别 | 核对内容 |
|---|------|----------|
| 1 | 关键程序集可枚举 | `Assembly-CSharp` / `CUCoreLib` / `CasualtiesMP` / `0Harmony` / `BepInEx` / `UnityEngine.CoreModule` / `Newtonsoft.Json` 都能拿到 >0 类型，报告各自类型数（实测 559 / 484 / 1636 / 229 / 134 / 1276 / 495） |
| 2 | CUCoreLib 官方 API 签名 | `ItemRegistry.Register` 两个重载（`(string,ItemInfo,Sprite,float)` 与 `(string,CustomItemInfo,Sprite)`，按参数个数/类型名匹配）、`BeginOwnerRegistration(string) : IDisposable`、`GetRegisteredItemIds() : IEnumerable<string>`、`MultiplayerApi` 的 `IsServer/IsRunning/RegisterServerHandler/SendToServer/Broadcast`、`AssetLoader` 的 `LoadSpriteFromPluginFolder/GetCachedSprite`、6 个注册器类型、`CustomItemInfo.SpriteScale` 默认值是否确为 `1f`（用 `Activator.CreateInstance` 读字段初始值；无法实例化则 SKIP） |
| 3 | Harmony 补丁目标存在 | 正则扫描主项目源码所有 `[HarmonyPatch(typeof(X), "M"/nameof(X.M))]`、`[HarmonyPatch(typeof(X))]` 与 `AccessTools.Method(typeof(X), "M"/nameof, ...)` 的字符串目标（56 个），用 `FindType` 在真实程序集里查类型+方法（`BindingFlags.Public\|NonPublic\|Static\|Instance`）是否存在；输出「目标数 / 命中 / 未命中 / SKIP」，未命中列 FAIL 并逐条给出类型+方法名；额外硬校验 9 个必须覆盖目标（`Body.GetWearableBySlotID/WearWearable/FixedUpdate`、`Item.SetupItems`、`Settings.EnsureLoaded`、`WorldGeneration.DamageBlock/GenerateBlockCircle`、`StructureRegistry.SpawnBackgroundTile/PlaceStructure`） |
| 4 | 反射目标存在 | 抽查源码 `AccessTools.TypeByName("Together.X")` / `AccessTools.Field(...,"name")` / `GetMethod("...")` 字符串（`Together.Multiplayer/Net/ServerMain/ScavPlayer/MyLiteNetLibExtensions`、`AllClientIdsExceptHost`、`Client_last_inventory_state` 等）能否在 `CasualtiesMP.dll` 里定位到类型或成员；容忍部分找不到，**「完全找不到」才列 FAIL** |
| 5 | 物品表 / 真实原版 prefab | 读 `Core/WeaponItemSpec.cs` 提取 219 条 `Id`/`Prefab`，统计去重 prefab（11 种：`rifle/pistol/shotgun/bruisekit/riflemagazine/bread/flashlight/burger/chocolatebar/556round/12gauge`），硬校验「219 条 Id 无重复、Prefab 非空、无 `TKF_medical` 残留」；在 `Assembly-CSharp.dll` 查这些原版 id 是否有对应定义——游戏物品由数据表/资源驱动、不是 CLR 类型，0 命中时标注 **SKIP 并说明，不硬判 FAIL** |

外加一条**纯逻辑联合测试**：把 `Core/WeaponLootMath.cs` Link 编译进本工程，跑
`0.35/0.5/0.6`、NaN、Infinity、负数、倍率、零倍率等输入，断言输出有限非负、小数不被取整。

### 能做什么 / 不能做什么（关键边界）

**做不到**：实例化 `MonoBehaviour`/`Body`/`Item`/`Sprite`、执行 Harmony patch、跑
`Update`/`OnGUI` 生命周期、联机双端——`UnityEngine.CoreModule` 的方法多为
`[MethodImpl(InternalCall)]`，无 Unity 原生引擎即抛。

**做得到**：加载真实程序集、枚举类型/方法/字段/特性、核对签名与默认值、验证「新版本
API 是否断供」。这是**程序集级契约校验**，不是运行时功能验证；**不要在项目里宣称
「功能正常」**。

### 与静态规则层 / 纯逻辑层的分工

- **静态规则层（`tests/CUTarkovWeaponMod.Tests`）**：`SourceIndex` 读源码文本做
  「必须包含 / 禁止包含 / 正则」断言，防架构坑被改回去；不需要游戏安装目录，离线可跑。
- **纯逻辑层（两层共有）**：`<Compile Link>` 直接编译 `Core/` 里只 `using System` 的
  真实实现（`WeaponIconSizing` / `WeaponLootMath`），在任意装 dotnet 8 的机器上测计算正确性。
- **本集成层**：把真实游戏 / 依赖 mod DLL 加载进来，用反射核对「类型/方法/签名/默认值
  是否仍然存在」，即**检测 CUCoreLib / CasualtiesMP / 游戏本体升级后是否断供了本 mod 依赖
  的 API**。它依赖 `CU_GAME_DIR` 指向的真实安装，不与前两层相互引用、不引入测试框架。
- 三层都**不**验证运行时功能正确性：那需要实机启动日志 / 双端实测。

本机当前结果：`16 passed, 0 failed, 1 skipped`（唯一 SKIP 是「原版 prefab id 在
`Assembly-CSharp` 中对应定义」，因游戏用数据表而非 CLR 类型，按约定不硬判 FAIL）；
主项目 `dotnet build -c Release` = 0 Error，原静态测试库 `39 passed / 0 failed`。
