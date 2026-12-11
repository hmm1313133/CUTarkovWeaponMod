using CUTarkovWeaponMod.Core.Rules;

namespace CUTarkovWeaponMod.Tests;

/// <summary>W4：联机回调角色判定与装匣规则的纯逻辑回归（测真实生产源码，非副本）。</summary>
internal static class RulesTests
{
    public static void Register(TestRunner runner)
    {
        // ------------------------------------------------------------ 角色判定
        runner.Add("rules/invocation: 三种角色都落地状态，只有本机操作者播表现", () =>
        {
            foreach (var role in new[] { InvocationRules.Role.Local, InvocationRules.Role.Authority, InvocationRules.Role.Replay })
            {
                var ctx = InvocationRules.Resolve(true, role != InvocationRules.Role.Local, role);
                Check.True(ctx.AppliesState, role + " must apply state locally");
                Check.Equal(role == InvocationRules.Role.Local, ctx.PlaysPresentation, role + " presentation");
            }
        });

        runner.Add("rules/invocation: 世界物品与镜像销毁只由权威端执行", () =>
        {
            var host = InvocationRules.Resolve(true, true, InvocationRules.Role.Authority);
            var client = InvocationRules.Resolve(true, false, InvocationRules.Role.Local);
            var replay = InvocationRules.Resolve(true, false, InvocationRules.Role.Replay);
            Check.True(host.CreatesWorldItems && host.DestroysItems, "authority creates and destroys");
            Check.False(client.CreatesWorldItems, "client must not create world items");
            Check.False(client.DestroysItems, "client must not destroy mirrors");
            Check.False(replay.CreatesWorldItems, "replay must not create world items");
        });

        runner.Add("rules/invocation: 客户端发请求、权威端广播、重放不重复上报", () =>
        {
            var client = InvocationRules.Resolve(true, false, InvocationRules.Role.Local);
            var hostLocal = InvocationRules.Resolve(true, true, InvocationRules.Role.Local);
            var hostRemote = InvocationRules.Resolve(true, true, InvocationRules.Role.Authority);
            var replay = InvocationRules.Resolve(true, false, InvocationRules.Role.Replay);

            Check.True(client.SendsRequest, "client sends request");
            Check.False(client.Broadcasts, "client must not broadcast");
            Check.True(hostLocal.Broadcasts && hostRemote.Broadcasts, "authority broadcasts");
            Check.False(hostRemote.SendsRequest, "authority must not send requests");
            Check.False(replay.SendsRequest && replay.Broadcasts, "replay is passive");
        });

        runner.Add("rules/invocation: 单机恒为本机操作者 + 权威端", () =>
        {
            var single = InvocationRules.SinglePlayer();
            Check.True(single.PlaysPresentation && single.CreatesWorldItems && single.DestroysItems, "single player");
            Check.False(single.Multiplayer || single.SendsRequest || single.Broadcasts, "single player has no network");
        });

        // ------------------------------------------------------------ 装匣规则
        runner.Add("rules/magazine: 白名单与默认弹匣", () =>
        {
            Check.True(MagazineRules.IsKnownGun("akm"), "akm is a custom gun");
            Check.False(MagazineRules.IsKnownGun("pistol"), "vanilla gun is not ours");
            Check.Equal("akm_mag", MagazineRules.DefaultMagazine("akm")!, "akm default mag");
            Check.Equal("sks_a5_mag", MagazineRules.DefaultMagazine("sks")!, "sks default mag");
            Check.True(MagazineRules.IsAllowedMagazine("akm", "x47mag"), "x47mag fits akm");
            Check.True(MagazineRules.IsAllowedMagazine("glock17", "g50_mag"), "g50 fits glock");
            Check.False(MagazineRules.IsAllowedMagazine("akm", "axmc_mag"), "axmc mag must not fit akm");
            Check.False(MagazineRules.IsAllowedMagazine("akm", ""), "empty mag id");
        });

        runner.Add("rules/magazine: 装匣校验（白名单 / 弹药盒 / SKS 弹仓 / 已装弹匣）", () =>
        {
            Check.True(MagazineRules.ValidateLoad("akm", "akm_mag", false, false).Allowed, "legal load");
            Check.False(MagazineRules.ValidateLoad("akm", "axmc_mag", false, false).Allowed, "wrong magazine");
            Check.False(MagazineRules.ValidateLoad("akm", "", false, false).Allowed, "missing id");
            Check.False(MagazineRules.ValidateLoad("akm", "akm_mag", false, true).Allowed, "already loaded");
            Check.False(MagazineRules.ValidateLoad("sks", "sks_a5_mag", true, false).Allowed, "integral mag blocks A5");
            Check.True(MagazineRules.ValidateLoad("sks", "sks_a5_mag", false, false).Allowed, "A5 after removing integral mag");
        });

        runner.Add("rules/magazine: 弹药盒不能插枪；非自定义枪一律放行", () =>
        {
            Check.False(MagazineRules.ValidateLoad("akm", "box_338ucw", false, false).Allowed, "ammo box must be blocked");
            Check.True(MagazineRules.ValidateLoad("pistol", "whatever", true, true).Allowed, "vanilla guns are not ours");
        });
    }
}
