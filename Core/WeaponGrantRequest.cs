// ============================================================================
// 自带发放请求类型：替代医疗 mod 的 MedicalGrantRequest（本文件不引用医疗类型）。
// 字段与医疗版一一对应，供 219 个 ItemSystem 的 ConfigureSpawnedItem 签名使用。
// 医疗 mod 保持不动；唯一保留医疗类型引用的地方是
// Framework/WeaponItemRegistration.cs 里对 ConsoleSpawnPatch.ExternalItemConfigurer
// 的 lambda 适配（把医疗请求转成自带请求）。
// ============================================================================

namespace CUTarkovWeaponMod.Core;

/// <summary>物品发放请求（控制台 / 世界掉落 / 配方产出 / 模板预创建共用）。</summary>
public sealed class WeaponGrantRequest
{
    public WeaponGrantRequest(string itemKey, string displayName, int count, string source, string? gameItemId = null)
    {
        ItemKey = itemKey;
        DisplayName = displayName;
        Count = count;
        Source = source;
        GameItemId = gameItemId;
    }

    public string ItemKey { get; }
    public string DisplayName { get; }
    public int Count { get; }
    public string Source { get; }
    public string? GameItemId { get; }

    public string SpawnItemId => string.IsNullOrWhiteSpace(GameItemId) ? ItemKey : GameItemId!;

    public override string ToString()
    {
        return string.IsNullOrWhiteSpace(GameItemId)
            ? $"{DisplayName} x{Count} [{Source}]"
            : $"{DisplayName} x{Count} [{Source}]#{GameItemId}";
    }
}
