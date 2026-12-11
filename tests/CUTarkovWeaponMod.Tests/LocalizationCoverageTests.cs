using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using CUTarkovWeaponMod.Core;
using CUTarkovWeaponMod.Core.Defs;

namespace CUTarkovWeaponMod.Tests;

/// <summary>
/// 本地化覆盖：每个已注册物品在 Lang/zh_CN.json 与 Lang/EN.json 里都必须能解析出名称与描述
/// （直接 key 或 <see cref="LocalizationKeys"/> 的别名 key）。
///
/// 实机 2026-12-11：rk2 等 10 个配件在 Lang 里只有 foregrip_* / handguard_* 前缀 key，
/// 注册链路只查 "&lt;id&gt;.name"，于是全部显示成原始 key。这条用例锁死"每项都能解析"。
/// </summary>
internal static class LocalizationCoverageTests
{
    public static void Register(TestRunner runner)
    {
        runner.Add("lang: 全部已注册物品在中英文 Lang 里都能解析出名称与描述（含别名前缀 key）", () =>
        {
            var dir = Path.Combine(RepoLayout.FindRoot(), "CUTarkovWeaponMod", "Lang");
            var zh = Load(Path.Combine(dir, "zh_CN.json"));
            var en = Load(Path.Combine(dir, "EN.json"));

            var ids = new List<string>();
            foreach (var def in FoodDefs.All) ids.Add(def.Id);
            foreach (var def in BackpackDefs.All) ids.Add(def.Id);
            foreach (var def in KeycardDefs.All) ids.Add(def.Id);
            foreach (var def in ArmoredRigDefs.All) ids.Add(def.Id);
            foreach (var def in WearableDefs.All) ids.Add(def.Id);
            foreach (var def in ChestRigDefs.All) ids.Add(def.Id);
            foreach (var def in ArmorPlateDefs.All) ids.Add(def.Id);
            foreach (var def in MagazineDefs.All) ids.Add(def.Id);
            foreach (var def in AmmoRoundDefs.All) ids.Add(def.Id);
            foreach (var def in AmmoBoxDefs.All) ids.Add(def.Id);
            foreach (var def in GunDefs.All) ids.Add(def.Id);
            foreach (var def in AttachmentDefs.All) ids.Add(def.Id);
            foreach (var def in PoweredWearableDefs.All) ids.Add(def.Id);
            foreach (var def in MeleeDefs.All) ids.Add(def.Id);
            ids.Add(LeathermanDef.Id);
            ids.Add(RepairKitDef.Id);

            var distinct = new HashSet<string>(ids, StringComparer.OrdinalIgnoreCase);
            Check.Equal(ids.Count, distinct.Count, "duplicate id across definition tables");

            var missing = new List<string>();
            foreach (var id in ids)
            {
                foreach (var suffix in new[] { ".name", ".desc" })
                {
                    if (!Resolves(zh, id, suffix)) missing.Add("zh_CN:" + id + suffix);
                    if (!Resolves(en, id, suffix)) missing.Add("EN:" + id + suffix);
                }
            }
            Check.Equal(0, missing.Count, "untranslated keys: " + string.Join(", ", missing));
        });

        runner.Add("lang: 只有确实缺直接 key 的配件才走别名前缀（rk2 等 10 项）", () =>
        {
            var dir = Path.Combine(RepoLayout.FindRoot(), "CUTarkovWeaponMod", "Lang");
            var zh = Load(Path.Combine(dir, "zh_CN.json"));

            var aliasOnly = new List<string>();
            foreach (var def in AttachmentDefs.All)
            {
                bool direct = zh.ContainsKey(def.Id + ".name");
                bool alias = Resolves(zh, def.Id, ".name");
                if (!direct && alias) aliasOnly.Add(def.Id);
            }
            aliasOnly.Sort(StringComparer.Ordinal);
            Check.Equal("afg,b10mb19,b25ur1,cobra,p2,rk0,rk2,se5,shift,wasr",
                string.Join(",", aliasOnly), "alias-only attachment ids");
        });
    }

    private static Dictionary<string, string> Load(string path)
    {
        if (!File.Exists(path)) throw new InvalidOperationException("missing lang file: " + path);
        // File.ReadAllText 会去掉 UTF-8 BOM（zh_CN.json 带 BOM）。
        var text = File.ReadAllText(path);
        var raw = JsonSerializer.Deserialize<Dictionary<string, string>>(text)
                  ?? throw new InvalidOperationException("lang file is not a flat string map: " + path);
        var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var kv in raw)
            if (kv.Value != null) map[kv.Key] = kv.Value;
        return map;
    }

    private static bool Resolves(Dictionary<string, string> map, string id, string suffix)
    {
        foreach (var key in LocalizationKeys.Candidates(id, suffix))
            if (map.TryGetValue(key, out var value) && !string.IsNullOrEmpty(value)) return true;
        return false;
    }
}
