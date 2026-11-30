using System;
using System.Collections;
using System.Collections.Generic;
using UMA;
using UMA.CharacterSystem;
using UnityEngine;

namespace MMODemo
{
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

        [Header("Wardrobe Pool")]
        public List<UMAWardrobeRecipe> candidateRecipes = new List<UMAWardrobeRecipe>();

        [Header("DNA (可选)")]
        [Tooltip("格式 name:value，可留空")]
        public List<string> dnaOverrides = new List<string>();

        // ---- 结果（给 Probe 读） ----
        [NonSerialized] public int UniqueSignatureCount;
        [NonSerialized] public double TotalSpawnMs;
        [NonSerialized] public bool IsFinished;
        [NonSerialized] public string Failure;
        public readonly List<double> BuildMs = new List<double>();

        readonly List<GameObject> spawned = new List<GameObject>();
        readonly Dictionary<string, int> signatureCount = new Dictionary<string, int>();
        readonly Dictionary<int, List<UMAWardrobeRecipe>> appearances =
            new Dictionary<int, List<UMAWardrobeRecipe>>();

        void Start()
        {
            if (avatarPrefab == null) { Failure = "avatarPrefab 未指定"; IsFinished = true; return; }
            BuildAppearanceTable();
            UniqueSignatureCount = Mathf.Min(uniqueAppearances, count);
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

            for (int a = 0; a < UniqueSignatureCount; a++)
            {
                var pick = new List<UMAWardrobeRecipe>();
                foreach (var kv in bySlot)
                {
                    var list = kv.Value;
                    pick.Add(list[(a * 3 + kv.Key.Length) % list.Count]);
                }
                appearances[a] = pick;
            }
        }

        IEnumerator SpawnRoutine()
        {
            var total = System.Diagnostics.Stopwatch.StartNew();

            for (int i = 0; i < count; i++)
            {
                int appearanceId = i % UniqueSignatureCount;

                var go = Instantiate(avatarPrefab.gameObject, transform);
                go.name = $"UMMA_{i:D3}_A{appearanceId}";
                go.transform.localPosition = new Vector3(
                    (i % columns) * spacing,
                    0f,
                    (i / columns) * spacing);

                var dca = go.GetComponent<DynamicCharacterAvatar>();
                // 关键：先关掉自动 build，配置完再手动 build 一次
                dca.BuildCharacterEnabled = false;

                if (!string.IsNullOrEmpty(raceNameOverride))
                    dca.RacePreset = raceNameOverride;

                foreach (var recipe in appearances[appearanceId])
                    dca.SetSlot(recipe);

                foreach (var s in dnaOverrides)
                {
                    var parts = s.Split(':');
                    if (parts.Length == 2 && float.TryParse(parts[1], out var v))
                        dca.SetDNA(parts[0].Trim(), v, false);
                }

                string sig = Signature(raceNameOverride, appearances[appearanceId]);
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

                // 让出一帧，避免单帧塞入过多
                yield return null;
            }

            total.Stop();
            TotalSpawnMs = total.Elapsed.TotalMilliseconds;
            IsFinished = true;
            Debug.Log($"[CrowdSpawner] 完成：N={count} M={UniqueSignatureCount} " +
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
