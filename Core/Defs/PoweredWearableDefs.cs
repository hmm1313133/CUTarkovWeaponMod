// W3：带电可穿戴物的真实数值与行为参数。控制器在 Runtime/Presentation，数据不引用引擎。
using System;

namespace CUTarkovWeaponMod.Core.Defs;

public sealed class PoweredWearableDef
{
    public string Id { get; init; } = "";
    public string IconFile { get; init; } = "";
    public float Weight { get; init; }
    public int Value { get; init; }
    public int Recognition { get; init; }
    public string Slot { get; init; } = "eyes";
    public int VisualOffset { get; init; } = 6;
    public bool MediumBattery { get; init; } = true;
    public string[] CompatibleHelmets { get; init; } = Array.Empty<string>();
    public float DrainPerSecond { get; init; }
    public float ClearRadius { get; init; }
    public float NoiseAlpha { get; init; }
    public float TintR { get; init; }
    public float TintG { get; init; }
    public float TintB { get; init; }
    public float TintA { get; init; }
    public float AmbientIntensity { get; init; }
    public float AmbientR { get; init; }
    public float AmbientG { get; init; }
    public float AmbientB { get; init; }
    public bool Thermal { get; init; }

    public float PoweredHearingProtection { get; init; }
    public float UnpoweredHearingProtection { get; init; }
    public float PoweredVolume { get; init; }
    public float UnpoweredVolume { get; init; }
    public float PoweredDistance { get; init; }
    public float UnpoweredDistance { get; init; }
    public float PoweredCutoffScale { get; init; }
    public float LandBonusFloor { get; init; }
    public float WaterBonusFloor { get; init; }
    public float WaterMuteCap { get; init; }
    public float LandMuteCap { get; init; }
}

public static class PoweredWearableDefs
{
    private static readonly string[] Helmets = { "6b47", "calman", "fastmt", "tkfastmt", "exfil" };
    private static readonly string[] HighEndHelmets = { "calman", "fastmt", "tkfastmt", "exfil" };

    public static readonly PoweredWearableDef[] All =
    {
        new()
        {
            Id = "pvs14", IconFile = "equipment/pvs14.png", Weight = 0.3f, Value = 30, Recognition = 7,
            CompatibleHelmets = Helmets, DrainPerSecond = 1f / 600f, ClearRadius = 0.8f, NoiseAlpha = 0.05f,
            TintR = 0f, TintG = 0.6f, TintB = 0.15f, TintA = 0.3f, AmbientIntensity = 2.5f,
            AmbientR = 0.2f, AmbientG = 0.85f, AmbientB = 0.2f,
        },
        new()
        {
            Id = "gpnvg18", IconFile = "equipment/gpnvg18.png", Weight = 0.44f, Value = 35, Recognition = 7,
            CompatibleHelmets = HighEndHelmets, DrainPerSecond = 1f / 360f, ClearRadius = 0.95f, NoiseAlpha = 0.01f,
            TintR = 0.12f, TintG = 0.8f, TintB = 0.35f, TintA = 0.22f, AmbientIntensity = 3.8f,
            AmbientR = 0.45f, AmbientG = 0.95f, AmbientB = 0.45f,
        },
        new()
        {
            Id = "pvs31a", IconFile = "equipment/pvs31a.png", Weight = 0.24f, Value = 55, Recognition = 9,
            CompatibleHelmets = HighEndHelmets, DrainPerSecond = 1f / 960f, ClearRadius = 0.994f, NoiseAlpha = 0f,
            TintR = 0.25f, TintG = 0.88f, TintB = 0.95f, TintA = 0.15f, AmbientIntensity = 4.2f,
            AmbientR = 0.5f, AmbientG = 0.95f, AmbientB = 1f,
        },
        new()
        {
            Id = "t7", IconFile = "equipment/t7thermal.png", Weight = 0.3f, Value = 39, Recognition = 7,
            CompatibleHelmets = Helmets, DrainPerSecond = 1f / 1020f, ClearRadius = 0.78f,
            AmbientIntensity = 1f, AmbientR = 1f, AmbientG = 1f, AmbientB = 1f, Thermal = true,
        },
        new()
        {
            Id = "tep300", IconFile = "headset/TEP300.png", Weight = 0.05f, Value = 20, Recognition = 7,
            Slot = "ear", VisualOffset = 1, MediumBattery = false, DrainPerSecond = 1f / 1200f,
            PoweredHearingProtection = 0.60f, UnpoweredHearingProtection = 0.50f,
            PoweredVolume = 5f, UnpoweredVolume = -13f, PoweredDistance = 1.2f, UnpoweredDistance = 0.4f,
            PoweredCutoffScale = 0.4f, LandBonusFloor = -10f, WaterBonusFloor = -40f,
            WaterMuteCap = 30f, LandMuteCap = 3f,
        },
        new()
        {
            Id = "proflextac", IconFile = "headset/ProFlex.png", Weight = 0.05f, Value = 36, Recognition = 7,
            Slot = "ear", VisualOffset = 1, MediumBattery = false, DrainPerSecond = 1f / 1200f,
            PoweredHearingProtection = 0.70f, UnpoweredHearingProtection = 0.60f,
            PoweredVolume = 5.5f, UnpoweredVolume = -14f, PoweredDistance = 1.4f, UnpoweredDistance = 0.25f,
            PoweredCutoffScale = 0.3f, LandBonusFloor = -7f, WaterBonusFloor = -40f,
            WaterMuteCap = 25f, LandMuteCap = 2f,
        },
    };
}
