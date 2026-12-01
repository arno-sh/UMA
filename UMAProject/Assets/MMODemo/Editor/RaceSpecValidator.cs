using System.Collections.Generic;
using System.Linq;
using System.Text;
using UMA;
using UMA.CharacterSystem;
using UnityEditor;
using UnityEngine;

namespace MMODemo.EditorTools
{
    /// <summary>
    /// 按《MMO 捏脸与换装规范》扫描一个种族的合规性。
    ///
    /// 用法：Project 里选中一个 RaceData → 菜单 MMODemo/规范校验/扫描选中的种族
    ///
    /// 它不修改任何资产，只输出报告。目的是把"规范"变成"可执行的检查"。
    /// </summary>
    public static class RaceSpecValidator
    {
        // ---------- 规范参数（示范种族 HumanMale30） ----------
        static readonly string[] SpecSlots =
        {
            "Body", "Chest", "Legs", "Feet", "Hands", "Shoulders", "Head", "Hair", "Back"
        };
        static readonly string[] OptionalSlots =
        {
            "TopUnderlayer", "BottomUnderlayer", "Beard"
        };

        const int MaxMaterials = 3;          // Skin / Cloth / Hair
        const int MaxBodyVertices = 15000;
        const int MaxGarmentVertices = 3000;
        const int MaxTotalVertices = 25000;
        const int MaxDnaParams = 52;         // 12 体型 + 40 面部
        const int MaxBones = 90;

        static readonly string[] BsPrefixes = { "face_", "expr_", "viseme_" };

        [MenuItem("MMODemo/规范校验/扫描选中的种族", priority = 1)]
        static void ValidateSelectedRace()
        {
            var race = Selection.activeObject as RaceData;
            if (race == null)
            {
                EditorUtility.DisplayDialog("规范校验", "请先在 Project 窗口选中一个 RaceData 资产。", "好");
                return;
            }
            Run(race);
        }

        public static void Run(RaceData race)
        {
            var sb = new StringBuilder();
            int fail = 0, warn = 0, pass = 0;

            void Head(string t) => sb.AppendLine($"\n── {t} ──");
            void Ok(string t, string msg) { pass++; sb.AppendLine($"  ✅ {t}：{msg}"); }
            void Bad(string t, string msg) { fail++; sb.AppendLine($"  ❌ {t}：{msg}"); }
            void Warn(string t, string msg) { warn++; sb.AppendLine($"  ⚠️ {t}：{msg}"); }

            sb.AppendLine($"# 规范校验报告：{race.raceName}");
            sb.AppendLine($"资产：{AssetDatabase.GetAssetPath(race)}");

            // ---------- 1. 部位表 ----------
            Head("部位表");
            var slots = race.wardrobeSlots ?? new List<string>();
            sb.AppendLine($"  现状（{slots.Count}）：{string.Join(", ", slots)}");
            var missing = SpecSlots.Where(s => !slots.Contains(s)).ToList();
            var extra = slots.Where(s => !SpecSlots.Contains(s) && !OptionalSlots.Contains(s)).ToList();
            if (missing.Count == 0) Ok("必需部位", "齐全");
            else Bad("缺少必需部位", string.Join(", ", missing));
            if (extra.Count == 0) Ok("多余部位", "无");
            else Warn("规范外部位", string.Join(", ", extra));

            // ---------- 2. 基础配方：材质 / 顶点 / 槽位 ----------
            Head("基础配方");
            if (race.baseRaceRecipe == null)
            {
                Bad("baseRaceRecipe", "为空，无法继续检查");
                Finish(sb, pass, warn, fail);
                return;
            }

            UMA.UMAData.UMARecipe recipe = null;
            try { recipe = race.baseRaceRecipe.GetCachedRecipe(loadSlots: true); }
            catch (System.Exception e) { Bad("加载配方", e.Message); Finish(sb, pass, warn, fail); return; }
            if (recipe == null || recipe.slotDataList == null)
            {
                Bad("配方槽位", "为空");
                Finish(sb, pass, warn, fail);
                return;
            }

            var slotList = recipe.slotDataList.Where(s => s != null).ToList();
            sb.AppendLine($"  槽位数：{slotList.Count}");

            // 每个部位出现的部件数（同一部位出现多次 = 违规）
            var bySlotName = new Dictionary<string, int>();
            int totalVerts = 0, bodyVerts = 0;
            var materials = new HashSet<UMAMaterial>();
            var bsNames = new List<string>();
            int garmentVertsMax = 0;

            foreach (var slot in slotList)
            {
                if (slot.asset == null) continue;
                string name = slot.asset.slotName ?? slot.asset.name;
                bySlotName[name] = bySlotName.TryGetValue(name, out var c) ? c + 1 : 1;

                int v = 0;
                var md = slot.asset.meshData;
                if (md != null && md.vertices != null) v = md.vertices.Length;
                totalVerts += v;
                if (name.IndexOf("Body", System.StringComparison.OrdinalIgnoreCase) >= 0) bodyVerts += v;
                else garmentVertsMax = Mathf.Max(garmentVertsMax, v);

                // 材质来自第一个 overlay
                var ov = slot.GetOverlay(0);
                if (ov != null && ov.asset != null)
                {
                    var m = ov.asset.GetMaterial();
                    if (m != null) materials.Add(m);
                }
                else Warn("部件无外观层", $"{name} 没有 overlay，会用默认材质");

                // BlendShape 命名
                if (md != null && md.blendShapes != null)
                    foreach (var bs in md.blendShapes)
                        if (bs != null && !string.IsNullOrEmpty(bs.shapeName)) bsNames.Add(bs.shapeName);
            }

            // 材质
            if (materials.Count <= MaxMaterials) Ok("材质数", $"{materials.Count} ≤ {MaxMaterials}");
            else Bad("材质数", $"{materials.Count} > {MaxMaterials}（每多 1 个材质 = 每角色多 1 个 submesh = 多 1~2 个 draw call）");
            sb.AppendLine("  材质清单：" + string.Join(", ", materials.Select(m => m.name)));

            // 顶点
            sb.AppendLine($"  顶点：身体 {bodyVerts}，最大单件 {garmentVertsMax}，合计 {totalVerts}");
            if (bodyVerts <= MaxBodyVertices) Ok("身体顶点", $"{bodyVerts} ≤ {MaxBodyVertices}");
            else Bad("身体顶点", $"{bodyVerts} > {MaxBodyVertices}");
            if (garmentVertsMax <= MaxGarmentVertices) Ok("单件顶点", $"{garmentVertsMax} ≤ {MaxGarmentVertices}");
            else Bad("单件顶点", $"{garmentVertsMax} > {MaxGarmentVertices}");
            if (totalVerts <= MaxTotalVertices) Ok("合计顶点", $"{totalVerts} ≤ {MaxTotalVertices}");
            else Bad("合计顶点", $"{totalVerts} > {MaxTotalVertices}");

            // 部位重复
            var dup = bySlotName.Where(kv => kv.Value > 1).ToList();
            if (dup.Count == 0) Ok("部位唯一", "每个部位只有一个部件");
            else Warn("部位重复", string.Join(", ", dup.Select(kv => $"{kv.Key}×{kv.Value}")));

            // ---------- 3. BlendShape 命名 ----------
            Head("BlendShape 命名");
            if (bsNames.Count == 0) Warn("BlendShape", "基础配方里没有任何 BlendShape（面部捏脸将不可用）");
            else
            {
                var badNames = bsNames.Where(n => !BsPrefixes.Any(p => n.StartsWith(p))).Distinct().Take(8).ToList();
                sb.AppendLine($"  共 {bsNames.Distinct().Count()} 个 shape");
                if (badNames.Count == 0) Ok("命名前缀", "全部符合 face_/expr_/viseme_");
                else Bad("命名前缀", $"不符合的示例：{string.Join(", ", badNames)}（捏脸与表情必须命名空间隔离）");
            }

            // ---------- 4. DNA ----------
            Head("DNA 参数");
            if (race.useNewDNA && race.DNACollection != null)
            {
                var names = race.DNACollection.GetDNANames();
                int n = names != null ? names.Count : 0;
                sb.AppendLine($"  新 DNA 系统：{n} 个");
                if (n <= MaxDnaParams) Ok("参数数量", $"{n} ≤ {MaxDnaParams}");
                else Bad("参数数量", $"{n} > {MaxDnaParams}（存档会膨胀，滑块也没有那么多可调的）");
            }
            else Warn("DNA", "该种族不是新 DNA 系统，无法按规范统计参数数量");

            Finish(sb, pass, warn, fail);
        }

        static void Finish(StringBuilder sb, int pass, int warn, int fail)
        {
            sb.AppendLine($"\n════════ 结论 ════════");
            sb.AppendLine($"通过 {pass} · 警告 {warn} · 失败 {fail}");
            sb.AppendLine(fail == 0 ? "✅ 该种族符合规范（警告项建议整改）" : "❌ 该种族不符合规范，见上方 ❌ 项");

            Debug.Log(sb.ToString());
            var path = "Assets/MMODemo/规范校验报告.txt";
            System.IO.File.WriteAllText(path, sb.ToString(), System.Text.Encoding.UTF8);
            AssetDatabase.Refresh();
            Debug.Log($"[规范校验] 报告已写入 {path}");
        }
    }
}
