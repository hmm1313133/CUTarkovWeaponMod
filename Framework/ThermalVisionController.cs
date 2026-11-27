using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace CUTarkovWeaponMod.Framework;

/// <summary>
/// 本地黑白热成像：用 URP 灰度后处理处理背景，再单独提高生物与火焰等热源的亮度。
/// 只修改本地渲染器和相机后处理，不参与健康、物品或多人同步计算。
/// </summary>
internal static class ThermalVisionController
{
    private sealed class RendererState
    {
        public Material? Material;
        public Color Color;
    }

    private const float ScanInterval = 0.25f;
    private static readonly Dictionary<SpriteRenderer, RendererState> Highlighted = new Dictionary<SpriteRenderer, RendererState>();
    private static bool _active;
    private static float _nextScanTime;
    private static GameObject? _volumeObject;
    private static VolumeProfile? _profile;
    private static Material? _heatMaterial;
    private static Camera? _postCamera;
    private static bool _originalPostProcessing;

    public static bool IsActive => _active;

    public static void SetActive(bool active)
    {
        if (active)
        {
            if (_active) return;
            _active = true;
            EnsureHeatMaterial();
            EnsureGrayscaleVolume();
            EnsureCameraPostProcessing();
            RefreshHeatSources();
            _nextScanTime = Time.unscaledTime + ScanInterval;
            Plugin.Log?.LogInfo("[T7Thermal] Black-and-white thermal vision activated.");
            return;
        }

        _active = false;
        RestoreHeatSources();
        RestoreCameraPostProcessing();
        if (_volumeObject != null)
        {
            _volumeObject.SetActive(false);
            UnityEngine.Object.Destroy(_volumeObject);
            _volumeObject = null;
        }
        if (_profile != null)
        {
            UnityEngine.Object.Destroy(_profile);
            _profile = null;
        }
    }

    public static void Tick()
    {
        if (!_active) return;
        EnsureCameraPostProcessing();
        if (Time.unscaledTime < _nextScanTime) return;
        _nextScanTime = Time.unscaledTime + ScanInterval;
        RefreshHeatSources();
    }

    public static void Shutdown()
    {
        SetActive(false);
        if (_heatMaterial != null)
        {
            UnityEngine.Object.Destroy(_heatMaterial);
            _heatMaterial = null;
        }
    }

    private static void EnsureGrayscaleVolume()
    {
        if (_volumeObject != null) return;
        try
        {
            _volumeObject = new GameObject("CUTarkov_T7ThermalVolume")
            {
                layer = 0,
                hideFlags = HideFlags.DontSave,
            };
            UnityEngine.Object.DontDestroyOnLoad(_volumeObject);
            Volume volume = _volumeObject.AddComponent<Volume>();
            volume.isGlobal = true;
            volume.priority = 1000f;
            volume.weight = 1f;
            _profile = ScriptableObject.CreateInstance<VolumeProfile>();
            ColorAdjustments color = _profile.Add<ColorAdjustments>(true);
            color.active = true;
            color.saturation.overrideState = true;
            color.saturation.value = -100f;
            volume.profile = _profile;
        }
        catch (Exception ex)
        {
            Plugin.Log?.LogError("[T7Thermal] Failed to create grayscale post-processing: " + ex);
        }
    }

    private static void EnsureCameraPostProcessing()
    {
        Camera camera = Camera.main;
        if (camera == null && PlayerCamera.main != null)
            camera = PlayerCamera.main.GetComponent<Camera>();
        if (camera == null) return;
        if (_postCamera != camera)
        {
            RestoreCameraPostProcessing();
            _postCamera = camera;
            UniversalAdditionalCameraData data = camera.GetComponent<UniversalAdditionalCameraData>();
            _originalPostProcessing = data == null || data.renderPostProcessing;
        }
        UniversalAdditionalCameraData current = camera.GetComponent<UniversalAdditionalCameraData>();
        if (current != null) current.renderPostProcessing = true;
    }

    private static void RestoreCameraPostProcessing()
    {
        if (_postCamera != null)
        {
            UniversalAdditionalCameraData data = _postCamera.GetComponent<UniversalAdditionalCameraData>();
            if (data != null) data.renderPostProcessing = _originalPostProcessing;
        }
        _postCamera = null;
        _originalPostProcessing = false;
    }

    private static void EnsureHeatMaterial()
    {
        if (_heatMaterial != null) return;
        Shader shader = Shader.Find("Sprites/Default");
        if (shader == null) shader = Shader.Find("Universal Render Pipeline/2D/Sprite-Unlit-Default");
        if (shader == null) return;
        _heatMaterial = new Material(shader)
        {
            name = "CUTarkov_T7WhiteHot",
            hideFlags = HideFlags.DontSave,
        };
        var whiteHot = new Color(32f, 32f, 32f, 1f);
        if (_heatMaterial.HasProperty("_Color")) _heatMaterial.SetColor("_Color", whiteHot);
        if (_heatMaterial.HasProperty("_RendererColor")) _heatMaterial.SetColor("_RendererColor", whiteHot);
    }

    private static void RefreshHeatSources()
    {
        if (!_active || _heatMaterial == null) return;
        var current = new HashSet<SpriteRenderer>();
        try
        {
            Body[] bodies = UnityEngine.Object.FindObjectsOfType<Body>();
            for (int i = 0; i < bodies.Length; i++)
            {
                if (bodies[i] != null && bodies[i].alive) AddBodyRenderers(bodies[i], current);
            }

            BuildingEntity[] entities = UnityEngine.Object.FindObjectsOfType<BuildingEntity>();
            for (int i = 0; i < entities.Length; i++)
            {
                BuildingEntity entity = entities[i];
                if (entity != null && entity.animal && entity.health >= 0.5f)
                    AddRenderers(entity, current);
            }

            CampfireAnimation[] campfires = UnityEngine.Object.FindObjectsOfType<CampfireAnimation>();
            for (int i = 0; i < campfires.Length; i++)
            {
                if (campfires[i] != null && IsHeatSourceEnabled(campfires[i], "fireOn"))
                    AddRenderers(campfires[i], current);
            }

            Heater[] heaters = UnityEngine.Object.FindObjectsOfType<Heater>();
            for (int i = 0; i < heaters.Length; i++)
            {
                if (heaters[i] != null && heaters[i].desiredTemp >= 37f &&
                    IsHeatSourceEnabled(heaters[i], "activeHeatSource"))
                    AddRenderers(heaters[i], current);
            }
        }
        catch (Exception ex)
        {
            Plugin.Log?.LogWarning("[T7Thermal] Heat-source scan failed: " + ex.Message);
        }

        var expired = new List<SpriteRenderer>();
        foreach (KeyValuePair<SpriteRenderer, RendererState> pair in Highlighted)
        {
            if (pair.Key == null)
            {
                expired.Add(pair.Key!);
                continue;
            }
            if (!current.Contains(pair.Key))
            {
                RestoreRenderer(pair.Key, pair.Value);
                expired.Add(pair.Key);
            }
        }
        for (int i = 0; i < expired.Count; i++) Highlighted.Remove(expired[i]);
    }

    private static bool IsHeatSourceEnabled(Behaviour source, string memberName)
    {
        const BindingFlags flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        Type type = source.GetType();
        FieldInfo field = type.GetField(memberName, flags);
        if (field != null && field.FieldType == typeof(bool)) return (bool)field.GetValue(source);
        PropertyInfo property = type.GetProperty(memberName, flags);
        if (property != null && property.PropertyType == typeof(bool) && property.CanRead)
            return (bool)property.GetValue(source, null);
        return source.isActiveAndEnabled;
    }

    private static void AddBodyRenderers(Body body, HashSet<SpriteRenderer> current)
    {
        SpriteRenderer[] renderers = body.GetComponentsInChildren<SpriteRenderer>(false);
        for (int i = 0; i < renderers.Length; i++)
        {
            SpriteRenderer renderer = renderers[i];
            if (renderer == null || !renderer.enabled || renderer.sprite == null) continue;

            // 装备和手持物品也位于 Body/Limb 层级下，但它们不是身体热源。
            if (renderer.GetComponentInParent<Item>() != null ||
                renderer.GetComponentInParent<WearableExtension>() != null)
                continue;

            Limb limb = renderer.GetComponentInParent<Limb>();
            if (limb == null || limb.GetComponentInParent<Body>() != body) continue;
            AddRenderer(renderer, current);
        }
    }

    private static void AddRenderers(Component source, HashSet<SpriteRenderer> current)
    {
        if (source == null) return;
        SpriteRenderer[] renderers = source.GetComponentsInChildren<SpriteRenderer>(false);
        for (int i = 0; i < renderers.Length; i++)
        {
            SpriteRenderer renderer = renderers[i];
            if (renderer == null || !renderer.enabled || renderer.sprite == null) continue;
            AddRenderer(renderer, current);
        }
    }

    private static void AddRenderer(SpriteRenderer renderer, HashSet<SpriteRenderer> current)
    {
        current.Add(renderer);
        if (!Highlighted.ContainsKey(renderer))
        {
            Highlighted.Add(renderer, new RendererState
            {
                Material = renderer.sharedMaterial,
                Color = renderer.color,
            });
        }
        renderer.sharedMaterial = _heatMaterial;
        renderer.color = Color.white;
    }

    private static void RestoreHeatSources()
    {
        foreach (KeyValuePair<SpriteRenderer, RendererState> pair in Highlighted)
        {
            if (pair.Key != null) RestoreRenderer(pair.Key, pair.Value);
        }
        Highlighted.Clear();
    }

    private static void RestoreRenderer(SpriteRenderer renderer, RendererState state)
    {
        if (renderer == null || state == null) return;
        if (_heatMaterial == null || renderer.sharedMaterial == _heatMaterial)
            renderer.sharedMaterial = state.Material;
        if (renderer.color == Color.white) renderer.color = state.Color;
    }
}
