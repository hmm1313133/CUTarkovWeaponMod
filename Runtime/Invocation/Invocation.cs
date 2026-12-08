using CUTarkovWeaponMod.Core;
using CUTarkovWeaponMod.Core.Rules;

namespace CUTarkovWeaponMod.Runtime.Invocation;

/// <summary>
/// W4：把 <see cref="WeaponExecution"/> 的会话形态翻译成 <see cref="InvocationRules.Context"/>。
/// 规则本身在 Core/Rules（纯逻辑、可单测），这里只负责读运行时状态。
/// </summary>
public static class Invocation
{
    /// <summary>本机玩家触发的操作（改枪面板 / 本机输入）。</summary>
    public static InvocationRules.Context Local() => Build(InvocationRules.Role.Local);

    /// <summary>权威端代远端玩家执行（主机收到客户端请求后）。</summary>
    public static InvocationRules.Context ForRemoteOperator() => Build(InvocationRules.Role.Authority);

    /// <summary>其他客户端收到广播后的重放。</summary>
    public static InvocationRules.Context Replay() => Build(InvocationRules.Role.Replay);

    private static InvocationRules.Context Build(InvocationRules.Role role)
        => InvocationRules.Resolve(WeaponExecution.IsMultiplayer, WeaponExecution.IsAuthority, role);
}
