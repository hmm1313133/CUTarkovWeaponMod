using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using BepInEx;
using UnityEngine;
using UnityEngine.Networking;

namespace CUTarkovWeaponMod.Framework;

/// <summary>
/// WAV 音效缓存 + 主菜单预加载。
///
/// 背景：旧实现每个音效都用
/// <c>uwr.SendWebRequest(); while (!uwr.isDone) { }</c> 在主线程自旋解码，
/// 首次生成枪械 / 安装配件 / 换层重载时会造成明显卡顿（审查报告 4.11）。
///
/// 现在：
///  - <see cref="BeginPreload"/> 在插件 Awake 时启动协程，把插件 <c>Framework/Assets</c>
///    下所有 .wav 逐帧加载进缓存（主菜单阶段完成，共约 78 个 / 12MB）；
///  - 运行时 <see cref="Get"/> 直接查表；预加载尚未覆盖到（例如 Awake 后立刻 spawn）
///    才同步兜底一次，并有 2 秒上限，绝不无限自旋；
///  - 加载失败路径会被记住，避免每个 spawn 都重试。
/// </summary>
public static class AudioClipCache
{
    private static readonly Dictionary<string, AudioClip> Cache = new(StringComparer.OrdinalIgnoreCase);
    private static readonly HashSet<string> Failed = new(StringComparer.OrdinalIgnoreCase);
    private static bool _preloadStarted;

    /// <summary>已缓存的音效数量（诊断用）。</summary>
    public static int CachedCount => Cache.Count;

    /// <summary>按完整路径取音效；未命中时同步兜底加载并缓存。</summary>
    public static AudioClip? Get(string path)
    {
        if (string.IsNullOrEmpty(path)) return null;
        if (Cache.TryGetValue(path, out var cached)) return cached;
        if (Failed.Contains(path)) return null;

        var clip = LoadSyncBounded(path);
        if (clip != null) Cache[path] = clip;
        else Failed.Add(path);
        return clip;
    }

    /// <summary>在插件 Awake 中调用，启动后台预加载（只启动一次）。</summary>
    public static void BeginPreload(MonoBehaviour host)
    {
        if (_preloadStarted || host == null) return;
        _preloadStarted = true;
        try
        {
            host.StartCoroutine(PreloadRoutine());
        }
        catch (Exception ex)
        {
            Plugin.Log.LogWarning($"[AudioCache] Preload start failed: {ex.Message}");
        }
    }

    private static string AssetsDir => Path.Combine(
        Path.GetDirectoryName(typeof(AudioClipCache).Assembly.Location) ?? Paths.PluginPath,
        "Framework", "Assets");

    private static IEnumerator PreloadRoutine()
    {
        string[] files;
        try
        {
            files = Directory.GetFiles(AssetsDir, "*.wav", SearchOption.AllDirectories);
        }
        catch (Exception ex)
        {
            Plugin.Log.LogWarning($"[AudioCache] Cannot enumerate '{AssetsDir}': {ex.Message}");
            yield break;
        }

        int loaded = 0;
        int failed = 0;
        for (int i = 0; i < files.Length; i++)
        {
            var path = files[i];
            if (Cache.ContainsKey(path)) continue;

            UnityWebRequest request;
            try
            {
                request = UnityWebRequestMultimedia.GetAudioClip("file:///" + path, AudioType.WAV);
            }
            catch
            {
                failed++;
                Failed.Add(path);
                continue;
            }

            using (request)
            {
                yield return request.SendWebRequest();
                if (request.result == UnityWebRequest.Result.Success)
                {
                    var clip = DownloadHandlerAudioClip.GetContent(request);
                    if (clip != null)
                    {
                        Cache[path] = clip;
                        loaded++;
                    }
                    else
                    {
                        failed++;
                        Failed.Add(path);
                    }
                }
                else
                {
                    failed++;
                    Failed.Add(path);
                }
            }

            // 每 2 个文件让出一帧，避免主菜单阶段掉帧
            if ((i & 1) == 1) yield return null;
        }

        Plugin.Log.LogInfo($"[AudioCache] Preloaded {loaded}/{files.Length} wav clip(s), {failed} failed.");
    }

    /// <summary>同步兜底加载（有 2 秒上限，避免旧实现的无限自旋）。</summary>
    private static AudioClip? LoadSyncBounded(string path)
    {
        try
        {
            using var uwr = UnityWebRequestMultimedia.GetAudioClip("file:///" + path, AudioType.WAV);
            uwr.SendWebRequest();

            float deadline = Time.realtimeSinceStartup + 2f;
            while (!uwr.isDone && Time.realtimeSinceStartup < deadline) { }

            if (!uwr.isDone)
            {
                Plugin.Log.LogWarning($"[AudioCache] Timed out loading '{Path.GetFileName(path)}' (preload not finished yet).");
                return null;
            }

            if (uwr.result == UnityWebRequest.Result.Success)
                return DownloadHandlerAudioClip.GetContent(uwr);
        }
        catch (Exception ex)
        {
            Plugin.Log.LogWarning($"[AudioCache] Failed to load '{Path.GetFileName(path)}': {ex.Message}");
        }
        return null;
    }
}
