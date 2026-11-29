using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace TrashCleaner3D
{
    public enum CatalystKind
    {
        Battery = 0, // 방전 배터리: 주변 2.8m 연쇄 감전 번개 증발
        Magnet = 1,  // 폐자석: 주변 3.6m 쓰레기를 한 점으로 와르르 끌어모음
        Spray = 2    // 부탄 스프레이: 광역 화염 폭발 + 큰 봉투/박스 데미지
    }

    /// <summary>
    /// [v3.0] 촉매 쓰레기 3종 시스템 (Feeding A Black Hole '전기 소행성' 영감).
    /// 쓰레기 더미 속에 발광하는 배터리·폐자석·부탄 스프레이를 배치해,
    /// 유저가 "저거부터 노려서 한 방에 터뜨리자!" 하고 눈이 돌아가는 능동적 타겟팅 재미를 만든다.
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
        private readonly List<Vector3> _sampleBuf = new List<Vector3>(32);
        private readonly List<Vector3> _burstBuf = new List<Vector3>(32);
        private BoltFx[] _bolts;
        private int _boltCursor;
        private int _spawnedStage = -1;
        private bool _waitingSpawn;
        private float _retryTimer;

        private Mesh _ringMesh;
        private Material _unlitAdd;
        private Material _batteryMat;
        private Material _magnetMat;
        private Material _sprayMat;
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

            _batteryMat = MakeLit(lit, new Color(0.16f, 0.88f, 1.0f), new Color(0.20f, 0.92f, 1.0f) * 1.4f);
            _magnetMat = MakeLit(lit, new Color(0.76f, 0.28f, 1.0f), new Color(0.82f, 0.34f, 1.0f) * 1.4f);
            _sprayMat = MakeLit(lit, new Color(1.0f, 0.34f, 0.14f), new Color(1.0f, 0.42f, 0.14f) * 1.5f);
            _metalMat = MakeLit(lit, new Color(0.85f, 0.88f, 0.92f), Color.black);

            _unlitAdd = new Material(unlit);
            if (_unlitAdd.HasProperty("_Surface")) _unlitAdd.SetFloat("_Surface", 1f);
            if (_unlitAdd.HasProperty("_SrcBlend")) _unlitAdd.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            if (_unlitAdd.HasProperty("_DstBlend")) _unlitAdd.SetFloat("_DstBlend", (float)BlendMode.One);
            if (_unlitAdd.HasProperty("_ZWrite")) _unlitAdd.SetFloat("_ZWrite", 0f);
            _unlitAdd.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            _unlitAdd.renderQueue = (int)RenderQueue.Transparent + 35;

            _ringMesh = BuildRingMesh(24, 0.72f, 1.0f);

            // 연쇄 번개 볼트 풀 (최대 36개 빔)
            _bolts = new BoltFx[36];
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
            if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", 0.65f);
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

        public void SetFx(GrabPackFxController fx) => _fx = fx;

        private void ClearNodes()
        {
            for (int i = 0; i < _nodes.Count; i++)
            {
                if (_nodes[i].root != null) Destroy(_nodes[i].root);
            }
            _nodes.Clear();
        }

        private void SpawnForCurrentStage()
        {
            ClearNodes();
            if (_manager == null || _manager.trashSwarm == null) return;

            int stage = Mathf.Clamp(_manager.CurrentStage, 1, 7);
            int batteryCount = stage == 1 ? 5 : stage == 2 ? 10 : 8;
            int magnetCount = stage >= 3 ? 6 : 0;
            int sprayCount = stage >= 4 ? 6 : 0;
            int total = batteryCount + magnetCount + sprayCount;

            int sampled = _manager.trashSwarm.SampleExposedTrashPositions(total, 1.35f, _sampleBuf);
            if (sampled <= 0)
            {
                _waitingSpawn = true;
                return;
            }

            _spawnedStage = stage;
            _waitingSpawn = false;

            for (int i = 0; i < sampled; i++)
            {
                CatalystKind kind = i < batteryCount ? CatalystKind.Battery
                    : i < batteryCount + magnetCount ? CatalystKind.Magnet
                    : CatalystKind.Spray;
                BuildCatalystNode(kind, _sampleBuf[i] + Vector3.up * 0.16f);
            }
        }

        private void BuildCatalystNode(CatalystKind kind, Vector3 pos)
        {
            GameObject root = new GameObject($"Catalyst_{kind}");
            root.transform.SetParent(transform, false);
            root.transform.position = pos;

            GameObject vis = new GameObject("Visual");
            vis.transform.SetParent(root.transform, false);

            Color haloCol;
            if (kind == CatalystKind.Battery)
            {
                haloCol = new Color(0.20f, 0.94f, 1.0f, 0.78f);
                var body = MakePrim(PrimitiveType.Cylinder, vis.transform, _batteryMat, Vector3.zero, new Vector3(0.14f, 0.16f, 0.14f));
                body.transform.localRotation = Quaternion.Euler(0f, 0f, 16f);
                MakePrim(PrimitiveType.Cylinder, body.transform, _metalMat, new Vector3(0f, 1.08f, 0f), new Vector3(0.55f, 0.18f, 0.55f));
            }
            else if (kind == CatalystKind.Magnet)
            {
                haloCol = new Color(0.82f, 0.34f, 1.0f, 0.78f);
                // 말굽/코어 자석 실루엣
                MakePrim(PrimitiveType.Cube, vis.transform, _magnetMat, new Vector3(0f, -0.05f, 0f), new Vector3(0.22f, 0.08f, 0.09f));
                MakePrim(PrimitiveType.Cube, vis.transform, _magnetMat, new Vector3(-0.08f, 0.06f, 0f), new Vector3(0.07f, 0.18f, 0.09f));
                MakePrim(PrimitiveType.Cube, vis.transform, _magnetMat, new Vector3(0.08f, 0.06f, 0f), new Vector3(0.07f, 0.18f, 0.09f));
                MakePrim(PrimitiveType.Cube, vis.transform, _metalMat, new Vector3(-0.08f, 0.15f, 0f), new Vector3(0.075f, 0.05f, 0.095f));
                MakePrim(PrimitiveType.Cube, vis.transform, _metalMat, new Vector3(0.08f, 0.15f, 0f), new Vector3(0.075f, 0.05f, 0.095f));
            }
            else
            {
                haloCol = new Color(1.0f, 0.44f, 0.16f, 0.80f);
                var can = MakePrim(PrimitiveType.Cylinder, vis.transform, _sprayMat, Vector3.zero, new Vector3(0.13f, 0.19f, 0.13f));
                can.transform.localRotation = Quaternion.Euler(14f, 0f, -12f);
                MakePrim(PrimitiveType.Sphere, can.transform, _metalMat, new Vector3(0f, 1.05f, 0f), new Vector3(0.70f, 0.45f, 0.70f));
            }

            // 바닥 발광 링 (한눈에 촉매 위치 식별!)
            GameObject ring = new GameObject("HaloRing");
            ring.transform.SetParent(root.transform, false);
            ring.transform.localPosition = new Vector3(0f, -0.10f, 0f);
            ring.transform.localScale = new Vector3(0.32f, 1f, 0.32f);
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

        /// <summary>그랩팩 수거 지점 근처에 촉매가 있으면 즉시 기폭!</summary>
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
            float tierBonus = 1f + _manager.GrabEvolutionTier * 0.18f;

            if (n.kind == CatalystKind.Battery)
            {
                // ⚡ 방전 배터리: 주변 2.8m 연쇄 감전 번개 증발!
                _burstBuf.Clear();
                int cap = Mathf.RoundToInt(18 * tierBonus);
                int got = _manager.trashSwarm.CollectBurstAround(p, 2.8f, cap, playerDest, true, _burstBuf);

                Color boltCol = new Color(0.28f, 0.96f, 1.0f, 0.95f);
                for (int i = 0; i < _burstBuf.Count && i < 14; i++)
                {
                    SpawnLightningBolt(p + Vector3.up * 0.12f, _burstBuf[i] + Vector3.up * 0.08f, boltCol);
                }
                if (_fx != null) _fx.SpawnGrabBurst(p, true, 10, true, true);
                if (_manager.sfx != null) _manager.sfx.PlayChime();
                _manager.SpawnFloatingText(p + Vector3.up * 0.45f, $"⚡ 감전 연쇄 +{got}!", boltCol, 1.15f);
            }
            else if (n.kind == CatalystKind.Magnet)
            {
                // 🧲 폐자석: 주변 3.6m 쓰레기를 한 점으로 와르르 끌어모음!
                int moved = _manager.trashSwarm.MagnetPullAround(p, 3.6f, Mathf.RoundToInt(45 * tierBonus));
                Color magCol = new Color(0.86f, 0.36f, 1.0f, 0.95f);
                if (_fx != null) _fx.SpawnGrabBurst(p, false, 14, true, false);
                if (_manager.sfx != null) _manager.sfx.PlayUpgrade();
                _manager.SpawnFloatingText(p + Vector3.up * 0.45f, $"🧲 자력 집중 ({moved})!", magCol, 1.10f);
            }
            else
            {
                // 💥 부탄 스프레이: 광역 화염 폭발 + 주변 큰 봉투/박스 광역 데미지!
                _burstBuf.Clear();
                int cap = Mathf.RoundToInt(24 * tierBonus);
                int got = _manager.trashSwarm.CollectBurstAround(p, 2.6f, cap, playerDest, true, _burstBuf);

                // 근처 큰 쓰레기 봉투/박스 광역 데미지
                var piles = FindObjectsByType<CleanableTarget>(FindObjectsSortMode.None);
                for (int i = 0; i < piles.Length; i++)
                {
                    var ct = piles[i];
                    if (ct == null || ct.IsCleaned || ct.kind != CleanableKind.TrashPile) continue;
                    if ((ct.transform.position - p).sqrMagnitude <= 3.2f * 3.2f)
                    {
                        if (ct.ApplyCleanDamage(45f * tierBonus, null))
                            _manager.OnBigPileBurst(ct);
                    }
                }

                Color fireCol = new Color(1.0f, 0.48f, 0.16f, 0.96f);
                for (int i = 0; i < _burstBuf.Count && i < 10; i++)
                {
                    SpawnLightningBolt(p + Vector3.up * 0.10f, _burstBuf[i] + Vector3.up * 0.08f, fireCol);
                }
                if (_fx != null) _fx.SpawnGrabBurst(p, false, 15, true, true);
                if (_manager.sfx != null) _manager.sfx.PlayBigBurst();
                _manager.SpawnFloatingText(p + Vector3.up * 0.45f, $"💥 스프레이 폭발 +{got}!", fireCol, 1.20f);
            }
        }

        private void SpawnLightningBolt(Vector3 from, Vector3 to, Color col)
        {
            if (_bolts == null) return;
            // 중간 꺾임 지점을 둬 2단 지그재그 번개 느낌 연출
            Vector3 mid = (from + to) * 0.5f + new Vector3(Random.Range(-0.18f, 0.18f), Random.Range(0.08f, 0.28f), Random.Range(-0.18f, 0.18f));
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

            int curStage = Mathf.Clamp(_manager.CurrentStage, 1, 7);
            if (_manager.Phase == GamePhase.Phase1_TrashRemoval)
            {
                if (_spawnedStage != curStage || _waitingSpawn)
                {
                    _retryTimer -= Time.deltaTime;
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
                n.visual.Rotate(0f, 85f * Time.deltaTime, 0f, Space.World);
                if (n.haloRing != null)
                {
                    float sc = 0.28f + 0.07f * Mathf.Sin(now * 5.2f + n.phase);
                    n.haloRing.localScale = new Vector3(sc, 1f, sc);
                }
            }

            if (_bolts != null)
            {
                float dt = Time.deltaTime;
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
