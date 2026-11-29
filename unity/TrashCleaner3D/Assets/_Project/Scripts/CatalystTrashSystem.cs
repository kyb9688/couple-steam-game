using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace TrashCleaner3D
{
    public enum CatalystKind
    {
        ButaneTank = 0,  // 1) 부탄가스통: 광역 화염 폭발 + 주변 큰 박스/봉투 데미지
        GoldBag = 1,     // 2) 황금 쓰레기봉투: 10초간 단가 ×3.0 골드 피버!
        VoidCapsule = 2  // 4) 시공 진공 캡슐: 5초간 미니 소용돌이로 반경 5m 쓰레기 한 점 집중!
    }

    /// <summary>
    /// [v3.3] 필드 특수 아이템 3종 (내 무기 강화와 역할 완전 분리!):
    /// 1) 부탄가스통 (광역 폭발 + 박스 파쇄)
    /// 2) 황금 쓰레기봉투 (10초 골드 단가 ×3 피버)
    /// 3) 시공 진공 캡슐 (5초 미니 소용돌이 5m 끌어모음)
    /// </summary>
    public class CatalystTrashSystem : MonoBehaviour
    {
        private class CatalystNode
        {
            public CatalystKind kind;
            public GameObject root;
            public Transform visual;
            public Transform haloRing;
            public Vector3 basePos;
            public float phase;
            public bool detonated;
        }

        private class VortexZone
        {
            public GameObject ringGo;
            public Vector3 pos;
            public float remain;
            public float pullTick;
        }

        private class BoltFx
        {
            public GameObject go;
            public Renderer rend;
            public MaterialPropertyBlock mpb;
            public float age;
            public float life;
            public Color color;
            public bool active;
        }

        private GamePrototypeManager _manager;
        private GrabPackFxController _fx;
        private readonly List<CatalystNode> _nodes = new List<CatalystNode>(24);
        private readonly List<VortexZone> _vortices = new List<VortexZone>(6);
        private readonly List<Vector3> _sampleBuf = new List<Vector3>(32);
        private readonly List<Vector3> _burstBuf = new List<Vector3>(32);
        private BoltFx[] _bolts;
        private int _boltCursor;
        private int _spawnedStage = -1;
        private bool _waitingSpawn;
        private float _retryTimer;

        private Mesh _ringMesh;
        private Material _unlitAdd;
        private Material _butaneMat;
        private Material _goldMat;
        private Material _voidMat;
        private Material _metalMat;

        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int ColorId = Shader.PropertyToID("_Color");

        public static CatalystTrashSystem Create(GamePrototypeManager mgr, GrabPackFxController fx)
        {
            GameObject go = new GameObject("CatalystTrashSystem");
            var sys = go.AddComponent<CatalystTrashSystem>();
            sys.Init(mgr, fx);
            return sys;
        }

        private void Init(GamePrototypeManager mgr, GrabPackFxController fx)
        {
            _manager = mgr;
            _fx = fx;

            Shader lit = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            Shader unlit = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Standard");

            _butaneMat = MakeLit(lit, new Color(1.0f, 0.30f, 0.12f), new Color(1.0f, 0.42f, 0.14f) * 1.5f);
            _goldMat = MakeLit(lit, new Color(1.0f, 0.84f, 0.16f), new Color(1.0f, 0.88f, 0.24f) * 1.6f);
            _voidMat = MakeLit(lit, new Color(0.62f, 0.24f, 1.0f), new Color(0.76f, 0.36f, 1.0f) * 1.5f);
            _metalMat = MakeLit(lit, new Color(0.86f, 0.88f, 0.92f), Color.black);

            _unlitAdd = new Material(unlit);
            if (_unlitAdd.HasProperty("_Surface")) _unlitAdd.SetFloat("_Surface", 1f);
            if (_unlitAdd.HasProperty("_SrcBlend")) _unlitAdd.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            if (_unlitAdd.HasProperty("_DstBlend")) _unlitAdd.SetFloat("_DstBlend", (float)BlendMode.One);
            if (_unlitAdd.HasProperty("_ZWrite")) _unlitAdd.SetFloat("_ZWrite", 0f);
            _unlitAdd.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            _unlitAdd.renderQueue = (int)RenderQueue.Transparent + 35;

            _ringMesh = BuildRingMesh(24, 0.72f, 1.0f);

            _bolts = new BoltFx[44];
            for (int i = 0; i < _bolts.Length; i++)
            {
                GameObject bgo = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                Destroy(bgo.GetComponent<Collider>());
                bgo.name = $"CatalystBolt_{i}";
                bgo.transform.SetParent(transform, false);
                var mr = bgo.GetComponent<Renderer>();
                mr.sharedMaterial = _unlitAdd;
                mr.shadowCastingMode = ShadowCastingMode.Off;
                mr.receiveShadows = false;
                bgo.SetActive(false);

                _bolts[i] = new BoltFx
                {
                    go = bgo,
                    rend = mr,
                    mpb = new MaterialPropertyBlock(),
                    active = false
                };
            }
        }

        private static Material MakeLit(Shader sh, Color baseCol, Color emitCol)
        {
            Material m = new Material(sh);
            if (m.HasProperty(BaseColorId)) m.SetColor(BaseColorId, baseCol);
            m.color = baseCol;
            if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", 0.68f);
            if (emitCol.maxColorComponent > 0.01f && m.HasProperty("_EmissionColor"))
            {
                m.SetColor("_EmissionColor", emitCol);
                m.EnableKeyword("_EMISSION");
            }
            return m;
        }

        private static Mesh BuildRingMesh(int segments, float innerR, float outerR)
        {
            Mesh m = new Mesh();
            Vector3[] verts = new Vector3[segments * 2];
            int[] tris = new int[segments * 6];
            for (int i = 0; i < segments; i++)
            {
                float a = (i / (float)segments) * Mathf.PI * 2f;
                float c = Mathf.Cos(a), s = Mathf.Sin(a);
                verts[i * 2] = new Vector3(c * innerR, 0f, s * innerR);
                verts[i * 2 + 1] = new Vector3(c * outerR, 0f, s * outerR);
                int ni = (i + 1) % segments;
                int t = i * 6;
                tris[t] = i * 2; tris[t + 1] = i * 2 + 1; tris[t + 2] = ni * 2 + 1;
                tris[t + 3] = i * 2; tris[t + 4] = ni * 2 + 1; tris[t + 5] = ni * 2;
            }
            m.vertices = verts;
            m.triangles = tris;
            m.RecalculateNormals();
            return m;
        }

        private void ClearNodes()
        {
            for (int i = 0; i < _nodes.Count; i++)
                if (_nodes[i].root != null) Destroy(_nodes[i].root);
            _nodes.Clear();
            for (int i = 0; i < _vortices.Count; i++)
                if (_vortices[i].ringGo != null) Destroy(_vortices[i].ringGo);
            _vortices.Clear();
        }

        private void SpawnForCurrentStage()
        {
            ClearNodes();
            if (_manager == null || _manager.trashSwarm == null) return;

            int stage = Mathf.Clamp(_manager.CurrentStage, 1, 7);
            int butaneCount = stage == 1 ? 4 : 8;
            int goldCount = stage == 1 ? 2 : 6;
            int voidCount = stage >= 3 ? 6 : (stage == 2 ? 2 : 0);
            int total = butaneCount + goldCount + voidCount;

            int sampled = _manager.trashSwarm.SampleExposedTrashPositions(total, 1.45f, _sampleBuf);
            if (sampled <= 0)
            {
                _waitingSpawn = true;
                return;
            }

            _spawnedStage = stage;
            _waitingSpawn = false;

            for (int i = 0; i < sampled; i++)
            {
                CatalystKind kind = i < butaneCount ? CatalystKind.ButaneTank
                    : i < butaneCount + goldCount ? CatalystKind.GoldBag
                    : CatalystKind.VoidCapsule;
                BuildCatalystNode(kind, _sampleBuf[i] + Vector3.up * 0.16f);
            }
        }

        private void BuildCatalystNode(CatalystKind kind, Vector3 pos)
        {
            GameObject root = new GameObject($"FieldItem_{kind}");
            root.transform.SetParent(transform, false);
            root.transform.position = pos;

            GameObject vis = new GameObject("Visual");
            vis.transform.SetParent(root.transform, false);

            Color haloCol;
            if (kind == CatalystKind.ButaneTank)
            {
                // 1) 부탄가스통 (빨강/주황 실린더 + 상단 밸브 노즐)
                haloCol = new Color(1.0f, 0.40f, 0.14f, 0.82f);
                var can = MakePrim(PrimitiveType.Cylinder, vis.transform, _butaneMat, Vector3.zero, new Vector3(0.15f, 0.20f, 0.15f));
                can.transform.localRotation = Quaternion.Euler(10f, 0f, -12f);
                MakePrim(PrimitiveType.Cylinder, can.transform, _metalMat, new Vector3(0f, 1.08f, 0f), new Vector3(0.50f, 0.22f, 0.50f));
            }
            else if (kind == CatalystKind.GoldBag)
            {
                // 2) 황금 쓰레기봉투 (반짝이는 황금 뭉치 + 상단 매듭)
                haloCol = new Color(1.0f, 0.86f, 0.20f, 0.88f);
                MakePrim(PrimitiveType.Sphere, vis.transform, _goldMat, new Vector3(0f, -0.02f, 0f), new Vector3(0.28f, 0.24f, 0.28f));
                MakePrim(PrimitiveType.Cylinder, vis.transform, _goldMat, new Vector3(0f, 0.13f, 0f), new Vector3(0.10f, 0.06f, 0.10f));
                MakePrim(PrimitiveType.Sphere, vis.transform, _metalMat, new Vector3(0f, 0.10f, 0f), new Vector3(0.13f, 0.04f, 0.13f));
            }
            else
            {
                // 4) 시공 진공 캡슐 (보라 코어 + 상하 금속 캡)
                haloCol = new Color(0.76f, 0.34f, 1.0f, 0.86f);
                var cap = MakePrim(PrimitiveType.Capsule, vis.transform, _voidMat, Vector3.zero, new Vector3(0.16f, 0.18f, 0.16f));
                cap.transform.localRotation = Quaternion.Euler(24f, 0f, 18f);
                MakePrim(PrimitiveType.Cylinder, cap.transform, _metalMat, new Vector3(0f, 0.72f, 0f), new Vector3(1.12f, 0.12f, 1.12f));
                MakePrim(PrimitiveType.Cylinder, cap.transform, _metalMat, new Vector3(0f, -0.72f, 0f), new Vector3(1.12f, 0.12f, 1.12f));
            }

            GameObject ring = new GameObject("HaloRing");
            ring.transform.SetParent(root.transform, false);
            ring.transform.localPosition = new Vector3(0f, -0.10f, 0f);
            ring.transform.localScale = new Vector3(0.36f, 1f, 0.36f);
            ring.AddComponent<MeshFilter>().sharedMesh = _ringMesh;
            var rr = ring.AddComponent<MeshRenderer>();
            rr.sharedMaterial = _unlitAdd;
            rr.shadowCastingMode = ShadowCastingMode.Off;
            rr.receiveShadows = false;
            var mpb = new MaterialPropertyBlock();
            mpb.SetColor(BaseColorId, haloCol);
            mpb.SetColor(ColorId, haloCol);
            rr.SetPropertyBlock(mpb);

            _nodes.Add(new CatalystNode
            {
                kind = kind,
                root = root,
                visual = vis.transform,
                haloRing = ring.transform,
                basePos = pos,
                phase = Random.Range(0f, Mathf.PI * 2f),
                detonated = false
            });
        }

        private static GameObject MakePrim(PrimitiveType type, Transform parent, Material mat, Vector3 localPos, Vector3 localScale)
        {
            GameObject go = GameObject.CreatePrimitive(type);
            Destroy(go.GetComponent<Collider>());
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localScale = localScale;
            var r = go.GetComponent<Renderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = ShadowCastingMode.Off;
            return go;
        }

        public bool TryDetonateNear(Vector3 worldPos, float triggerRadius, Vector3 playerDest)
        {
            if (_manager == null || _manager.trashSwarm == null || _nodes.Count == 0) return false;
            float rSq = triggerRadius * triggerRadius;
            bool any = false;

            for (int i = 0; i < _nodes.Count; i++)
            {
                CatalystNode n = _nodes[i];
                if (n.detonated) continue;
                Vector3 d = n.basePos - worldPos;
                d.y *= 0.5f;
                if (d.sqrMagnitude <= rSq)
                {
                    Detonate(n, playerDest);
                    any = true;
                }
            }
            return any;
        }

        private void Detonate(CatalystNode n, Vector3 playerDest)
        {
            n.detonated = true;
            if (n.root != null) n.root.SetActive(false);

            Vector3 p = n.basePos;
            float tierBonus = 1f + _manager.GrabEvolutionTier * 0.16f;

            if (n.kind == CatalystKind.ButaneTank)
            {
                // 💥 1) 부탄가스통: 광역 화염 폭발 + 주변 큰 박스/봉투 동시 격파!
                _burstBuf.Clear();
                int cap = Mathf.RoundToInt(24 * tierBonus);
                int got = _manager.trashSwarm.CollectBurstAround(p, 2.8f, cap, playerDest, true, _burstBuf);

                var piles = FindObjectsByType<CleanableTarget>(FindObjectsSortMode.None);
                for (int i = 0; i < piles.Length; i++)
                {
                    var ct = piles[i];
                    if (ct == null || ct.IsCleaned || ct.kind != CleanableKind.TrashPile) continue;
                    if ((ct.transform.position - p).sqrMagnitude <= 3.5f * 3.5f)
                    {
                        if (ct.ApplyCleanDamage(55f * tierBonus, null))
                            _manager.OnBigPileBurst(ct);
                    }
                }

                Color fireCol = new Color(1.0f, 0.45f, 0.14f, 0.96f);
                for (int i = 0; i < _burstBuf.Count && i < 12; i++)
                    SpawnQuickBolt(p + Vector3.up * 0.12f, _burstBuf[i] + Vector3.up * 0.08f, fireCol);
                if (_fx != null) _fx.SpawnGrabBurst(p, false, 15, true, true);
                if (_manager.sfx != null) _manager.sfx.PlayBigBurst();
                _manager.SpawnFloatingText(p + Vector3.up * 0.48f, $"💥 부탄 폭발 +{got}!", fireCol, 1.25f);
            }
            else if (n.kind == CatalystKind.GoldBag)
            {
                // ✨ 2) 황금 쓰레기봉투: 10초간 모든 쓰레기 단가 ×3.0 골드 피버!
                _manager.TriggerGoldFever(10f);
                Color goldCol = new Color(1.0f, 0.88f, 0.22f, 0.96f);
                if (_fx != null) _fx.SpawnGrabBurst(p, true, 10, true, true);
                if (_manager.sfx != null) _manager.sfx.PlayFanfare();
                _manager.SpawnFloatingText(p + Vector3.up * 0.48f, "✨ 골드 피버 10초 (×3)!", goldCol, 1.35f);
            }
            else
            {
                // 🌀 4) 시공 진공 캡슐: 5초간 미니 소용돌이 생성 → 반경 5m 쓰레기 한 점 집중!
                SpawnVortexZone(p, 5.0f);
                Color voidCol = new Color(0.76f, 0.36f, 1.0f, 0.96f);
                if (_fx != null) _fx.SpawnGrabBurst(p, false, 14, true, false);
                if (_manager.sfx != null) _manager.sfx.PlayUpgrade();
                _manager.SpawnFloatingText(p + Vector3.up * 0.48f, "🌀 시공 소용돌이 5초!", voidCol, 1.25f);
            }
        }

        public void SpawnVortexZone(Vector3 pos, float duration)
        {
            GameObject rgo = new GameObject("VoidVortexRing");
            rgo.transform.SetParent(transform, false);
            rgo.transform.position = pos + Vector3.up * 0.08f;
            rgo.transform.localScale = new Vector3(1.4f, 1f, 1.4f);
            rgo.AddComponent<MeshFilter>().sharedMesh = _ringMesh;
            var rr = rgo.AddComponent<MeshRenderer>();
            rr.sharedMaterial = _unlitAdd;
            rr.shadowCastingMode = ShadowCastingMode.Off;
            rr.receiveShadows = false;
            var mpb = new MaterialPropertyBlock();
            Color c = new Color(0.74f, 0.32f, 1.0f, 0.80f);
            mpb.SetColor(BaseColorId, c);
            mpb.SetColor(ColorId, c);
            rr.SetPropertyBlock(mpb);

            _vortices.Add(new VortexZone { ringGo = rgo, pos = pos, remain = duration, pullTick = 0f });
        }

        /// <summary>그랩팩 확률 스킬(정전기 스파크 / 반사 그랩 등)에서도 공용으로 호출하는 지그재그 번개 빔.</summary>
        public void SpawnQuickBolt(Vector3 from, Vector3 to, Color col)
        {
            if (_bolts == null) return;
            Vector3 mid = (from + to) * 0.5f + new Vector3(Random.Range(-0.16f, 0.16f), Random.Range(0.08f, 0.24f), Random.Range(-0.16f, 0.16f));
            SpawnBoltSegment(from, mid, col);
            SpawnBoltSegment(mid, to, col);
        }

        private void SpawnBoltSegment(Vector3 a, Vector3 b, Color col)
        {
            Vector3 diff = b - a;
            float dist = diff.magnitude;
            if (dist < 0.04f) return;

            BoltFx bf = _bolts[_boltCursor];
            _boltCursor = (_boltCursor + 1) % _bolts.Length;

            bf.go.transform.position = (a + b) * 0.5f;
            bf.go.transform.rotation = Quaternion.FromToRotation(Vector3.up, diff / dist);
            bf.go.transform.localScale = new Vector3(0.028f, dist * 0.5f, 0.028f);
            bf.age = 0f;
            bf.life = 0.24f;
            bf.color = col;
            bf.active = true;
            bf.go.SetActive(true);

            bf.mpb.SetColor(BaseColorId, col);
            bf.mpb.SetColor(ColorId, col);
            bf.rend.SetPropertyBlock(bf.mpb);
        }

        private void Update()
        {
            if (_manager == null) return;
            float dt = Time.deltaTime;

            int curStage = Mathf.Clamp(_manager.CurrentStage, 1, 7);
            if (_manager.Phase == GamePhase.Phase1_TrashRemoval)
            {
                if (_spawnedStage != curStage || _waitingSpawn)
                {
                    _retryTimer -= dt;
                    if (_retryTimer <= 0f)
                    {
                        _retryTimer = 0.5f;
                        if (_manager.trashSwarm != null && !_manager.trashSwarm.SpawnInProgress)
                            SpawnForCurrentStage();
                    }
                }
            }

            float now = Time.time;
            for (int i = 0; i < _nodes.Count; i++)
            {
                CatalystNode n = _nodes[i];
                if (n.detonated || n.visual == null) continue;
                float bob = Mathf.Sin(now * 3.4f + n.phase) * 0.055f;
                n.visual.localPosition = new Vector3(0f, bob, 0f);
                n.visual.Rotate(0f, 85f * dt, 0f, Space.World);
                if (n.haloRing != null)
                {
                    float sc = 0.30f + 0.08f * Mathf.Sin(now * 5.2f + n.phase);
                    n.haloRing.localScale = new Vector3(sc, 1f, sc);
                }
            }

            // 시공 소용돌이(Vortex) 업데이트 — 5초 동안 반경 5m 쓰레기를 한 점으로 와르르 끌어모음!
            for (int i = _vortices.Count - 1; i >= 0; i--)
            {
                VortexZone v = _vortices[i];
                v.remain -= dt;
                if (v.remain <= 0f)
                {
                    if (v.ringGo != null) Destroy(v.ringGo);
                    _vortices.RemoveAt(i);
                    continue;
                }
                if (v.ringGo != null)
                {
                    v.ringGo.transform.Rotate(0f, 220f * dt, 0f, Space.World);
                    float pulse = 1.2f + 0.5f * Mathf.Sin(now * 8f);
                    v.ringGo.transform.localScale = new Vector3(pulse, 1f, pulse);
                }
                v.pullTick -= dt;
                if (v.pullTick <= 0f && _manager.trashSwarm != null)
                {
                    v.pullTick = 0.45f;
                    _manager.trashSwarm.MagnetPullAround(v.pos, 5.0f, 22);
                }
            }

            if (_bolts != null)
            {
                for (int i = 0; i < _bolts.Length; i++)
                {
                    BoltFx b = _bolts[i];
                    if (!b.active) continue;
                    b.age += dt;
                    if (b.age >= b.life)
                    {
                        b.active = false;
                        b.go.SetActive(false);
                        continue;
                    }
                    float u = b.age / b.life;
                    Color c = b.color;
                    c.a = b.color.a * (1f - u);
                    b.mpb.SetColor(BaseColorId, c);
                    b.mpb.SetColor(ColorId, c);
                    b.rend.SetPropertyBlock(b.mpb);
                }
            }
        }
    }
}
