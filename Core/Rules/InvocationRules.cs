namespace CUTarkovWeaponMod.Core.Rules;

/// <summary>
/// W4：联机回调的角色判定（纯逻辑，不引用 Unity / Together / 传输层）。
///
/// 一个"会改共享状态"的回调在联机下有三种角色：
///   - <see cref="Role.Local"/>：本机玩家触发的操作（本机 UI / 本机输入）。
///   - <see cref="Role.Authority"/>：权威端（主机 / 专用服务器）代远端玩家执行。
///   - <see cref="Role.Replay"/>：其他客户端收到广播后的重放。
///
/// 三种角色都要在本进程落地状态（否则三端不一致），区别只在表现与物品创建：
/// 音效 / 提示 / 贴图刷新只允许在本机操作者机器上播放；世界物品（配件 / 子弹 / 弹匣）
/// 与物品镜像销毁只由权威端执行，客户端作为请求发给主机、主机执行后复制回来。
/// </summary>
public static class InvocationRules
{
    /// <summary>回调在本次调用中的角色。</summary>
    public enum Role
    {
        /// <summary>本机玩家触发的操作。</summary>
        Local,

        /// <summary>权威端代远端玩家执行。</summary>
        Authority,

        /// <summary>其他客户端收到广播后的重放。</summary>
        Replay,
    }

    /// <summary>一次回调调用的角色上下文。</summary>
    public readonly struct Context
    {
        public Context(Role role, bool multiplayer, bool authority)
        {
            Role = role;
            Multiplayer = multiplayer;
            Authority = authority;
        }

        /// <summary>本次调用的角色。</summary>
        public Role Role { get; }

        /// <summary>当前是否处于多人会话。</summary>
        public bool Multiplayer { get; }

        /// <summary>本进程是否为权威端（单机恒为 true；联机时为主机 / 专用服务器）。</summary>
        public bool Authority { get; }

        /// <summary>状态是否要在本进程落地：三种角色都要，否则三端会不一致。</summary>
        public bool AppliesState => true;

        /// <summary>表现（音效 / 提示 / 贴图刷新）只在本机操作者机器上播放。</summary>
        public bool PlaysPresentation => Role == Role.Local;

        /// <summary>世界物品（配件 / 子弹 / 弹匣）只由权威端创建，客户端等主机同步。</summary>
        public bool CreatesWorldItems => Authority;

        /// <summary>物品镜像的消耗 / 销毁只由权威端执行。</summary>
        public bool DestroysItems => Authority;

        /// <summary>客户端把操作作为请求发给主机。</summary>
        public bool SendsRequest => Multiplayer && !Authority && Role == Role.Local;

        /// <summary>权威端执行后把自定义状态广播给其他客户端。</summary>
        public bool Broadcasts => Multiplayer && Authority && Role != Role.Replay;
    }

    /// <summary>按会话形态与角色构造上下文。</summary>
    public static Context Resolve(bool multiplayer, bool authority, Role role)
        => new Context(role, multiplayer, authority);

    /// <summary>单机：永远是本机操作者 + 权威端。</summary>
    public static Context SinglePlayer() => new Context(Role.Local, false, true);
}
