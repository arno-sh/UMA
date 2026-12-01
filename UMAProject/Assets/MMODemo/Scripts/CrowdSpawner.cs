using System;
using System.Collections;
using System.Collections.Generic;
using UMA;
using UMA.CharacterSystem;
using UnityEngine;

namespace MMODemo
{
    /// <summary>生成方式。</summary>
    public enum SpawnMode
    {
        /// <summary>每个实例都完整 build（M0/M1/M2 用的就是这条）。</summary>
        NormalBuild = 0,

        /// <summary>首个实例建模板，其余实例复制模板（M3 用）。</summary>
        NpcTemplate = 1
    }

    /// <summary>
    /// 生成 N 个 DCA，外观从 M 个预设里取（M &lt;= N），用于验证"组合收敛"对性能的影响。
    ///
    /// 用法：
    ///   1. avatarPrefab 拖一个带 DynamicCharacterAvatar 的 prefab
    ///   2. candidateRecipes 里放若干 UMAWardrobeRecipe（不同 wardrobeSlot 的会被分到不同部位）
    ///   3. count = 同屏人数，uniqueAppearances = M
    ///
    /// 注意：UMA 的生成器是串行队列，N 个人不会一帧出来，所以这里按"逐个生成 + 等 ready"计时。
    /// </summary>
    public class CrowdSpawner : MonoBehaviour
    {
        [Header("Prefab")]
        [Tooltip("带 DynamicCharacterAvatar 的 prefab")]
        public DynamicCharacterAvatar avatarPrefab;

        [Header("Crowd")]
        [Min(1)] public int count = 50;
        [Tooltip("唯一外观数量 M。等于 count 时是最坏情况（全随机）")]
        [Min(1)] public int uniqueAppearances = 5;
        public int columns = 10;
        public float spacing = 1.2f;
        [Tooltip("留空则用 prefab 上的种族")]
        public string raceNameOverride = "";

        [Header("Mode")]
        [Tooltip("NormalBuild = 每个实例都完整 build（M0/M1/M2）；NpcTemplate = 首个建模板、其余复制（M3）")]
        public SpawnMode mode = SpawnMode.NormalBuild;

        [Tooltip("关闭根运动。角色如果被动画带着漂移（位置一直变），打开它。默认关 = 保持旧场景行为")]
        public bool disableRootMotion = false;

        [Tooltip("强制打开资源复用。干净 prefab 默认是关的；默认关 = 保持旧场景行为")]
        public bool forceReuse = false;

        [Header("Wardrobe Pool")]
        public List<UMAWardrobeRecipe> candidateRecipes = new List<UMAWardrobeRecipe>();

        [Header("DNA (可选)")]
        [Tooltip("格式 name:value，可留空")]
        public List<string> dnaOverrides = new List<string>();

        // ---- 结果（给 Probe 读） ----
        [Tooltip("实际去重后的外观数量（生成完成后回填，可能小于配置值）")]
        [NonSerialized] public int UniqueSignatureCount;
        [NonSerialized] public int ConfiguredUnique;
        [NonSerialized] public double TotalSpawnMs;
        [NonSerialized] public bool IsFinished;
        [NonSerialized] public string Failure;
        public readonly List<double> BuildMs = new List<double>();

        readonly List<GameObject> spawned = new List<GameObject>();
        readonly Dictionary<string, int> signatureCount = new Dictionary<string, int>();
        bool warnedRejected;
        readonly Dictionary<int, List<UMAWardrobeRecipe>> appearances =
            new Dictionary<int, List<UMAWardrobeRecipe>>();

        void Start()
        {
            if (avatarPrefab == null) { Failure = "avatarPrefab 未指定"; IsFinished = true; return; }

            // 必须先算出 M，再按 M 建表。顺序反了会得到一个空表。
            ConfiguredUnique = Mathf.Max(1, Mathf.Min(uniqueAppearances, count));
            UniqueSignatureCount = ConfiguredUnique;
            BuildAppearanceTable();

            if (mode == SpawnMode.NpcTemplate)
                StartCoroutine(SpawnNpcRoutine());
            else
                StartCoroutine(SpawnRoutine());
        }

        /// <summary>按 slot 分组，避免同一部位穿两件。每个外观 id 用固定步长从池子里取，结果可复现。</summary>
        void BuildAppearanceTable()
        {
            var bySlot = new Dictionary<string, List<UMAWardrobeRecipe>>();
            foreach (var r in candidateRecipes)
            {
                if (r == null) continue;
                string slot = string.IsNullOrEmpty(r.wardrobeSlot) ? "Default" : r.wardrobeSlot;
                if (!bySlot.TryGetValue(slot, out var list)) bySlot[slot] = list = new List<UMAWardrobeRecipe>();
                list.Add(r);
            }

            // 槽位名排序，保证枚举顺序稳定（Dictionary 顺序不保证）
            var slotNames = new List<string>(bySlot.Keys);
            slotNames.Sort(StringComparer.Ordinal);

            // 组合空间 = 各槽位数量相乘。M 不可能超过它。
            long combos = 1;
            var detail = new System.Text.StringBuilder();
            foreach (var s in slotNames)
            {
                combos *= bySlot[s].Count;
                if (detail.Length > 0) detail.Append(" × ");
                detail.Append($"{s}:{bySlot[s].Count}");
            }
            Debug.Log($"[CrowdSpawner] 外观池（{detail}）→ 组合空间 {combos}");

            if (combos < ConfiguredUnique)
            {
                Debug.LogWarning($"[CrowdSpawner] 组合空间只有 {combos}，达不到配置的 M={ConfiguredUnique}。" +
                                 $"多放几件衣服，否则 M 会被截断到 {combos}。");
            }

            // 混合进制枚举：a 的第 i 位决定第 i 个槽位穿哪件。
            // 这样 a = 0..combos-1 会枚举出全部不同组合，且第一个槽位变化最快。
            for (int a = 0; a < ConfiguredUnique; a++)
            {
                int idx = a;
                var pick = new List<UMAWardrobeRecipe>(slotNames.Count);
                foreach (var s in slotNames)
                {
                    var list = bySlot[s];
                    pick.Add(list[idx % list.Count]);
                    idx /= list.Count;
                }
                appearances[a] = pick;
            }

            if (bySlot.Count == 0)
            {
                Debug.LogWarning("[CrowdSpawner] candidateRecipes 是空的：所有人会长得一模一样，" +
                                 "此时 M 实际等于 1。要做 M1（全随机）必须往池子里放衣服。");
            }
        }

        // ===================== M3: NPC 模板路径 =====================
        // 设计：每种外观先建一个"源角色"（完整 build），顺便产出模板；
        //       剩下的实例只复制模板。
        //       所以 N=50 / M=5 时 = 5 次完整 build + 45 次复制。

        readonly List<UMANPCBuildHandle> npcTemplates = new List<UMANPCBuildHandle>();
        readonly Dictionary<int, string> appearanceSig = new Dictionary<int, string>();

        IEnumerator SpawnNpcRoutine()
        {
            var total = System.Diagnostics.Stopwatch.StartNew();
            int sources = Mathf.Min(ConfiguredUnique, count);

            // ---------- 阶段 1：每种外观建一个源角色，产出模板 ----------
            for (int a = 0; a < sources; a++)
            {
                var go = Instantiate(avatarPrefab.gameObject, transform);
                go.name = $"UMMA_{a:D3}_A{a}_SRC";
                go.transform.localPosition = new Vector3(
                    (a % columns) * spacing, 0f, (a / columns) * spacing);

                var dca = go.GetComponent<DynamicCharacterAvatar>();
                if (dca == null)
                {
                    Failure = "prefab 上没有 DynamicCharacterAvatar";
                    IsFinished = true;
                    yield break;
                }

                ConfigureAvatar(dca, a, out var accepted);
                string sig = Signature(raceNameOverride, accepted);
                appearanceSig[a] = sig;
                signatureCount[sig] = signatureCount.TryGetValue(sig, out var c) ? c + 1 : 1;

                var sw = System.Diagnostics.Stopwatch.StartNew();
                var handle = dca.BuildNPC();
                if (handle == null)
                {
                    Debug.LogWarning("[CrowdSpawner] BuildNPC 返回 null，回退到普通 build。NPCBuildStatus=" +
                                     dca.NPCBuildStatus + "\n" +
                                     "常见原因：prefab 里已经烘焙了 renderer（RendererCount≠0），" +
                                     "或者没开 reuseGeneratedMeshes/reuseGeneratedTextures。");
                    mode = SpawnMode.NormalBuild;
                    Destroy(go);
                    for (int t = 0; t < npcTemplates.Count; t++) npcTemplates[t]?.Dispose();
                    npcTemplates.Clear();
                    DestroyAlreadySpawned();
                    StartCoroutine(SpawnRoutine());
                    yield break;
                }

                npcTemplates.Add(handle.Retain());

                float timeout = 120f;
                while (timeout > 0f && !handle.IsReady && !handle.IsInvalidated)
                {
                    timeout -= Time.unscaledDeltaTime;
                    yield return null;
                }
                sw.Stop();
                BuildMs.Add(sw.Elapsed.TotalMilliseconds);
                spawned.Add(go);

                if (!handle.IsReady)
                    Debug.LogWarning($"[CrowdSpawner] 源角色 {a} 的模板未就绪：{handle.FailureReason}");
            }

            // ---------- 阶段 2：复制实例 ----------
            for (int i = sources; i < count; i++)
            {
                int appearanceId = i % ConfiguredUnique;

                var go = Instantiate(avatarPrefab.gameObject, transform);
                go.name = $"UMMA_{i:D3}_A{appearanceId}";
                go.transform.localPosition = new Vector3(
                    (i % columns) * spacing, 0f, (i / columns) * spacing);

                var dca = go.GetComponent<DynamicCharacterAvatar>();
                dca.BuildCharacterEnabled = false;
                dca.useNPCBuilds = true;
                dca.reuseGeneratedMeshes = true;
                dca.reuseGeneratedTextures = true;
                if (disableRootMotion) dca.applyRootMotion = false;
                ClearNpcBlockingCallbacks(dca);
                if (!string.IsNullOrEmpty(raceNameOverride)) dca.RacePreset = raceNameOverride;

                var sw = System.Diagnostics.Stopwatch.StartNew();
                var tpl = appearanceId < npcTemplates.Count ? npcTemplates[appearanceId] : null;
                dca.BuildNPC(tpl);

                float timeout = 30f;
                while (timeout > 0f && !IsReady(dca))
                {
                    timeout -= Time.unscaledDeltaTime;
                    yield return null;
                }
                sw.Stop();

                BuildMs.Add(sw.Elapsed.TotalMilliseconds);
                spawned.Add(go);

                if (appearanceSig.TryGetValue(appearanceId, out var sig2))
                    signatureCount[sig2] = signatureCount.TryGetValue(sig2, out var c2) ? c2 + 1 : 1;

                if (timeout <= 0f)
                    Debug.LogWarning($"[CrowdSpawner] 复制实例 {i} 等待超时，NPCBuildStatus={dca.NPCBuildStatus}");

                if (i < sources + 3 || (i + 1) % 10 == 0)
                    Debug.Log($"[CrowdSpawner] 复制进度 {i + 1}/{count} 用时={total.ElapsedMilliseconds}ms " +
                              $"本次={sw.Elapsed.TotalMilliseconds:F0}ms 位置={go.transform.position}");

                yield return null;
            }

            total.Stop();
            TotalSpawnMs = total.Elapsed.TotalMilliseconds;
            UniqueSignatureCount = signatureCount.Count;
            IsFinished = true;
            Debug.Log($"[CrowdSpawner] 完成（NPC 模板）：N={count} 源={sources} 复制={count - sources} " +
                      $"M(配置)={ConfiguredUnique} M(实际)={UniqueSignatureCount} " +
                      $"总耗时={TotalSpawnMs:F0}ms 平均={Average():F1}ms");
        }

        /// <summary>
        /// 干净 prefab 的 CharacterBegun 上挂着一个悬空的持久化回调（m_Target=null, RandomHead），
        /// UMA 会因此判定"有自定义 build-stage 回调"，拒绝走 NPC 模板路径。
        /// 换成空事件即可——我们不需要这些回调。
        /// </summary>
        static void ClearNpcBlockingCallbacks(DynamicCharacterAvatar dca)
        {
            // UMAData.CharacterBegun 是 public 字段，可直接替换
            dca.CharacterBegun = new UMADataEvent();
        }

        /// <summary>按 appearanceId 配置一个 DCA（种族、衣服、DNA）。</summary>
        void ConfigureAvatar(DynamicCharacterAvatar dca, int appearanceId, out List<UMAWardrobeRecipe> accepted)
        {
            dca.BuildCharacterEnabled = false;
            dca.useNPCBuilds = true;
            dca.reuseGeneratedMeshes = true;
            dca.reuseGeneratedTextures = true;
            if (disableRootMotion) dca.applyRootMotion = false;
            ClearNpcBlockingCallbacks(dca);
            if (!string.IsNullOrEmpty(raceNameOverride)) dca.RacePreset = raceNameOverride;

            if (!appearances.TryGetValue(appearanceId, out var picked))
            {
                picked = new List<UMAWardrobeRecipe>();
                appearances[appearanceId] = picked;
            }

            accepted = new List<UMAWardrobeRecipe>(picked.Count);
            foreach (var recipe in picked)
                if (dca.SetSlot(recipe)) accepted.Add(recipe);
                else if (!warnedRejected)
                {
                    warnedRejected = true;
                    Debug.LogWarning($"[CrowdSpawner] 有 Recipe 被拒绝（通常是种族不兼容）：'{recipe.name}'");
                }

            foreach (var s in dnaOverrides)
            {
                var parts = s.Split(':');
                if (parts.Length == 2 && float.TryParse(parts[1], out var v))
                    dca.SetDNA(parts[0].Trim(), v, false);
            }
        }

        void DestroyAlreadySpawned()
        {
            for (int i = 0; i < spawned.Count; i++)
                if (spawned[i] != null) Destroy(spawned[i]);
            spawned.Clear();
            BuildMs.Clear();
            signatureCount.Clear();
        }

        void OnDestroy()
        {
            for (int i = 0; i < npcTemplates.Count; i++)
                npcTemplates[i]?.Dispose();
            npcTemplates.Clear();
        }

        IEnumerator SpawnRoutine()
        {
            var total = System.Diagnostics.Stopwatch.StartNew();

            for (int i = 0; i < count; i++)
            {
                int appearanceId = i % ConfiguredUnique;

                var go = Instantiate(avatarPrefab.gameObject, transform);
                go.name = $"UMMA_{i:D3}_A{appearanceId}";
                go.transform.localPosition = new Vector3(
                    (i % columns) * spacing,
                    0f,
                    (i / columns) * spacing);

                var dca = go.GetComponent<DynamicCharacterAvatar>();
                // 关键：先关掉自动 build，配置完再手动 build 一次
                dca.BuildCharacterEnabled = false;
                if (disableRootMotion) dca.applyRootMotion = false;
                if (forceReuse) { dca.reuseGeneratedMeshes = true; dca.reuseGeneratedTextures = true; }

                if (!string.IsNullOrEmpty(raceNameOverride))
                    dca.RacePreset = raceNameOverride;

                if (!appearances.TryGetValue(appearanceId, out var picked))
                {
                    picked = new List<UMAWardrobeRecipe>();
                    appearances[appearanceId] = picked;
                }

                var accepted = new List<UMAWardrobeRecipe>(picked.Count);
                foreach (var recipe in picked)
                    if (dca.SetSlot(recipe)) accepted.Add(recipe);
                    else if (!warnedRejected)
                    {
                        warnedRejected = true;
                        Debug.LogWarning($"[CrowdSpawner] 有 Recipe 被拒绝（通常是种族不兼容）：'{recipe.name}'。\n" +
                                         $"这些都算不进外观签名，否则 M 会被虚高。检查 compatibleRaces 是否包含 " +
                                         $"{dca.activeRace.name}。");
                    }

                foreach (var s in dnaOverrides)
                {
                    var parts = s.Split(':');
                    if (parts.Length == 2 && float.TryParse(parts[1], out var v))
                        dca.SetDNA(parts[0].Trim(), v, false);
                }

                string sig = Signature(raceNameOverride, accepted);
                signatureCount[sig] = signatureCount.TryGetValue(sig, out var c) ? c + 1 : 1;

                var sw = System.Diagnostics.Stopwatch.StartNew();
                dca.BuildCharacter(true);

                // 等这个角色真正出图（UMA 生成器是队列，不能只看调用返回）
                float timeout = 30f;
                while (timeout > 0f && !IsReady(dca))
                {
                    timeout -= Time.unscaledDeltaTime;
                    yield return null;
                }
                sw.Stop();

                BuildMs.Add(sw.Elapsed.TotalMilliseconds);
                spawned.Add(go);

                if (timeout <= 0f)
                    Debug.LogWarning($"[CrowdSpawner] 角色 {i} 等待生成超时（可能是生成器没挂或资源缺失）");

                if (i < 3 || (i + 1) % 10 == 0)
                    Debug.Log($"[CrowdSpawner] 进度 {i + 1}/{count} 用时={total.ElapsedMilliseconds}ms " +
                              $"本次={sw.Elapsed.TotalMilliseconds:F0}ms 位置={go.transform.position}");

                // 让出一帧，避免单帧塞入过多
                yield return null;
            }

            total.Stop();
            TotalSpawnMs = total.Elapsed.TotalMilliseconds;
            // 回填“实际”去重后的外观数：配置值可能因为外观池为空/重复而达不到。
            UniqueSignatureCount = signatureCount.Count;
            IsFinished = true;
            Debug.Log($"[CrowdSpawner] 完成：N={count} M(配置)={ConfiguredUnique} M(实际)={UniqueSignatureCount} " +
                      $"总耗时={TotalSpawnMs:F0}ms 平均={Average():F1}ms");
        }

        static bool IsReady(DynamicCharacterAvatar dca)
        {
            if (dca == null || dca.umaData == null) return false;
            if (dca.umaData.dirty) return false;
            var renderers = dca.umaData.GetRenderers();
            return renderers != null && renderers.Length > 0 && renderers[0] != null
                   && renderers[0].sharedMesh != null;
        }

        static string Signature(string race, List<UMAWardrobeRecipe> recipes)
        {
            var names = new List<string>();
            foreach (var r in recipes) if (r != null) names.Add(r.name);
            names.Sort(StringComparer.Ordinal);
            return (race ?? "") + "|" + string.Join(",", names);
        }

        public double Average()
        {
            if (BuildMs.Count == 0) return 0;
            double sum = 0;
            foreach (var v in BuildMs) sum += v;
            return sum / BuildMs.Count;
        }

        public double Percentile(double p)
        {
            if (BuildMs.Count == 0) return 0;
            var copy = new List<double>(BuildMs);
            copy.Sort();
            int idx = Mathf.Clamp(Mathf.RoundToInt((float)(p / 100.0 * (copy.Count - 1))), 0, copy.Count - 1);
            return copy[idx];
        }

        public IReadOnlyList<GameObject> Spawned => spawned;
    }
}
