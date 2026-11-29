// 移植自 CUTarkovMedicalMod/Core/Net48Polyfills.cs（医疗 mod v0.5.0）。
// 改写：归入 CUTarkovWeaponMod.Core；同时保留 System.Runtime.CompilerServices.IsExternalInit
// polyfill——该类型必须位于此 BCL 命名空间，net48 下的 C# 9 `init` 访问器才可编译。
namespace System.Runtime.CompilerServices
{
    internal static class IsExternalInit { }
}

namespace CUTarkovWeaponMod.Core
{
    // Core 命名空间占位；实际 init 访问器 polyfill 见上方 BCL 命名空间。
    internal static class IsExternalInit { }
}
