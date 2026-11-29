using UnityEngine;
using UnityEngine.Rendering;

namespace TrashCleaner3D
{
    /// <summary>
    /// [v2.7] 맨손(GrabPack) 줍기 전용 풀링 이펙트 컨트롤러 (WebGL 60fps 안전, URP/Unlit 전용).
    /// - 발사 머즐 에어 링 (Launch)
    /// - 도착 보자기 락온 링 (Open)
    /// - 움켜쥠 충격파 링 + 스파크/먼지 파편 버스트 (Grab/Pickup, 콤보 색상 진화!)
    /// - 와이어 회수 에너지 펄스 구슬 (Pull 구간 동안 손 → 런처로 쓩 이동)
    /// </summary>
    public class GrabPackFxController : MonoBehaviour
    {
        private struct RingFx
        {
            public GameObject go;
            public Renderer rend;
            public MaterialPropertyBlock mpb;
            public float age;
            public float life;
            public float startScale;
            public float endScale;
            public Color baseColor;
            public bool active;
        }

        private struct SparkFx
        {
            public GameObject go;
            public Renderer rend;
            public MaterialPropertyBlock mpb;
            public Vector3 vel;
            public float age;
            public float life;
            public float baseScale;
            public Color baseColor;
            public bool active;
        }

        private const int MaxRings = 20;
        private const int MaxSparks = 48;

        private RingFx[] _rings;
        private SparkFx[] _sparks;
        private Mesh _ringMesh;
        private Material _ringMat;
        private Material _sparkMat;
        private int _ringCursor;
        private int _sparkCursor;
        private float _lastBurstTime = -10f;

        // 와이어를 타고 런처로 빨려 돌아오는 에너지 구슬 (오른손/왼손 각 1개)
        private GameObject _rightBead;
        private Renderer _rightBeadRend;
        private GameObject _leftBead;
        private Renderer _leftBeadRend;
        private MaterialPropertyBlock _beadMpb;

        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int ColorId = Shader.PropertyToID("_Color");

        public static GrabPackFxController Create()
        {
            GameObject go = new GameObject("GrabPackFxController");
            var fx = go.AddComponent<GrabPackFxController>();
            fx.Init();
            return fx;
        }

        private void Init()
        {
            Shader unlit = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Standard");
            _ringMesh = BuildRingMesh(28, 0.72f, 1.0f);

            _ringMat = CreateAdditiveUnlit(unlit);
            _sparkMat = CreateAdditiveUnlit(unlit);
            _beadMpb = new MaterialPropertyBlock();

            _rings = new RingFx[MaxRings];
            for (int i = 0; i < MaxRings; i++)
            {
                GameObject rgo = new GameObject($"GrabRing_{i}");
                rgo.transform.SetParent(transform, false);
                var mf = rgo.AddComponent<MeshFilter>();
                mf.sharedMesh = _ringMesh;
                var mr = rgo.AddComponent<MeshRenderer>();
                mr.sharedMaterial = _ringMat;
                mr.shadowCastingMode = ShadowCastingMode.Off;
                mr.receiveShadows = false;
                rgo.SetActive(false);

                _rings[i] = new RingFx
                {
                    go = rgo,
                    rend = mr,
                    mpb = new MaterialPropertyBlock(),
                    active = false
                };
            }

            _sparks = new SparkFx[MaxSparks];
            for (int i = 0; i < MaxSparks; i++)
            {
                GameObject sgo = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                Destroy(sgo.GetComponent<Collider>());
                sgo.name = $"GrabSpark_{i}";
                sgo.transform.SetParent(transform, false);
                var mr = sgo.GetComponent<Renderer>();
                mr.sharedMaterial = _sparkMat;
                mr.shadowCastingMode = ShadowCastingMode.Off;
                mr.receiveShadows = false;
                sgo.SetActive(false);

                _sparks[i] = new SparkFx
                {
                    go = sgo,
                    rend = mr,
                    mpb = new MaterialPropertyBlock(),
                    active = false
                };
            }

            _rightBead = CreateBead("WireBead_R", out _rightBeadRend);
            _leftBead = CreateBead("WireBead_L", out _leftBeadRend);
        }

        private GameObject CreateBead(string name, out Renderer rend)
        {
            GameObject go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            Destroy(go.GetComponent<Collider>());
            go.name = name;
            go.transform.SetParent(transform, false);
            go.transform.localScale = Vector3.one * 0.055f;
            rend = go.GetComponent<Renderer>();
            rend.sharedMaterial = _sparkMat;
            rend.shadowCastingMode = ShadowCastingMode.Off;
            rend.receiveShadows = false;
            go.SetActive(false);
            return go;
        }

        private static Material CreateAdditiveUnlit(Shader sh)
        {
            Material m = new Material(sh);
            if (m.HasProperty("_Surface")) m.SetFloat("_Surface", 1f);
            if (m.HasProperty("_SrcBlend")) m.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            if (m.HasProperty("_DstBlend")) m.SetFloat("_DstBlend", (float)BlendMode.One);
            if (m.HasProperty("_ZWrite")) m.SetFloat("_ZWrite", 0f);
            m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            m.renderQueue = (int)RenderQueue.Transparent + 30;
            Color c = Color.white;
            if (m.HasProperty(BaseColorId)) m.SetColor(BaseColorId, c);
            m.color = c;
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

        /// <summary>콤보 수치에 따라 맨손 이펙트 색상을 진화시킨다 (파랑/빨강 → 시안 → 골드 → 네온 마젠타).</summary>
        public static Color GetComboColor(bool isRightHand, int combo, bool isCrit)
        {
            if (isCrit) return new Color(1.0f, 0.88f, 0.24f, 0.92f);
            if (combo >= 12) return new Color(1.0f, 0.36f, 0.86f, 0.86f);
            if (combo >= 5) return new Color(1.0f, 0.80f, 0.22f, 0.86f);
            if (combo >= 3) return new Color(0.28f, 0.95f, 1.0f, 0.84f);
            return isRightHand
                ? new Color(0.32f, 0.68f, 1.0f, 0.82f)
                : new Color(1.0f, 0.38f, 0.42f, 0.82f);
        }

        /// <summary>1) 발사통 입구에서 압축공기 링 1개 팡! 발사.</summary>
        public void SpawnMuzzleRing(Vector3 worldPos, Vector3 forwardDir, bool isRightHand, int combo)
        {
            Color c = Color.Lerp(Color.white, GetComboColor(isRightHand, combo, false), 0.55f);
            c.a = 0.65f;
            Quaternion rot = Quaternion.FromToRotation(Vector3.up, forwardDir.sqrMagnitude > 0.001f ? forwardDir.normalized : Vector3.forward);
            SpawnRing(worldPos, rot, 0.06f, 0.22f, 0.16f, c);
        }

        /// <summary>2) 목표 도착 + 보자기 펼침 순간 바닥 락온 파동 링.</summary>
        public void SpawnOpenPulse(Vector3 worldPos, bool isRightHand, int combo)
        {
            Color c = GetComboColor(isRightHand, combo, false);
            c.a = 0.55f;
            SpawnRing(worldPos + Vector3.up * 0.04f, Quaternion.identity, 0.08f, 0.38f, 0.18f, c);
        }

        /// <summary>3) 움켜쥠 수거 순간 — 충격파 링 + 스파크/먼지 파편 팝 버스트!</summary>
        public void SpawnGrabBurst(Vector3 worldPos, bool isRightHand, int combo, bool isCrit, bool isChain)
        {
            if (Time.time - _lastBurstTime < 0.055f) return;
            _lastBurstTime = Time.time;

            bool milestone = combo > 0 && (combo % 5 == 0);
            Color mainCol = GetComboColor(isRightHand, combo, isCrit || milestone);
            Vector3 p = worldPos + Vector3.up * 0.06f;

            // 메인 바닥 충격파 링
            float maxR = (isCrit || milestone) ? 0.82f : 0.54f;
            SpawnRing(p, Quaternion.identity, 0.10f, maxR, 0.24f, mainCol);

            // 크리티컬 / 연쇄 / 5콤보 마일스톤이면 대각선 2중 링 추가!
            if (isCrit || isChain || milestone)
            {
                Color subCol = isChain ? new Color(1f, 0.58f, 0.20f, 0.85f) : new Color(1f, 0.94f, 0.45f, 0.85f);
                SpawnRing(p + Vector3.up * 0.05f, Quaternion.Euler(35f, Random.Range(0f, 180f), 0f), 0.12f, maxR * 1.15f, 0.28f, subCol);
            }

            // 톡! 튀어 오르는 스파크/먼지 파편 6~10개
            int count = (isCrit || milestone) ? 10 : 6;
            for (int i = 0; i < count; i++)
            {
                float ang = (i / (float)count) * Mathf.PI * 2f + Random.Range(-0.28f, 0.28f);
                float horiz = Random.Range(0.95f, (isCrit || milestone) ? 2.4f : 1.75f);
                float up = Random.Range(1.4f, (isCrit || milestone) ? 3.2f : 2.3f);
                Vector3 vel = new Vector3(Mathf.Cos(ang) * horiz, up, Mathf.Sin(ang) * horiz);

                Color spCol = (i % 3 == 0)
                    ? new Color(1f, 0.97f, 0.82f, 0.95f)
                    : mainCol;
                float scale = Random.Range(0.026f, (isCrit || milestone) ? 0.062f : 0.046f);
                SpawnSpark(p, vel, scale, Random.Range(0.22f, 0.36f), spCol);
            }
        }

        /// <summary>4) 회수(Pull) 구간 동안 검은 와이어를 따라 손 → 런처로 빛나는 에너지 구슬이 쓩 이동!</summary>
        public void UpdateWireBead(bool isRight, bool show, Vector3 handWorld, Vector3 muzzleWorld, float pullProgress01, int combo)
        {
            GameObject bead = isRight ? _rightBead : _leftBead;
            Renderer rend = isRight ? _rightBeadRend : _leftBeadRend;
            if (bead == null || rend == null) return;

            if (!show)
            {
                if (bead.activeSelf) bead.SetActive(false);
                return;
            }

            if (!bead.activeSelf) bead.SetActive(true);
            float t = Mathf.Clamp01(pullProgress01);
            bead.transform.position = Vector3.Lerp(handWorld, muzzleWorld, t);
            float pulse = Mathf.Sin(t * Mathf.PI);
            bead.transform.localScale = Vector3.one * Mathf.Lerp(0.030f, 0.072f, pulse);

            Color c = GetComboColor(isRight, combo, false);
            c.a = 0.90f * pulse;
            _beadMpb.SetColor(BaseColorId, c);
            _beadMpb.SetColor(ColorId, c);
            rend.SetPropertyBlock(_beadMpb);
        }

        private void SpawnRing(Vector3 pos, Quaternion rot, float startScale, float endScale, float life, Color col)
        {
            if (_rings == null) return;
            ref RingFx r = ref _rings[_ringCursor];
            _ringCursor = (_ringCursor + 1) % MaxRings;

            r.go.transform.position = pos;
            r.go.transform.rotation = rot;
            r.go.transform.localScale = Vector3.one * startScale;
            r.age = 0f;
            r.life = life;
            r.startScale = startScale;
            r.endScale = endScale;
            r.baseColor = col;
            r.active = true;
            r.go.SetActive(true);

            r.mpb.SetColor(BaseColorId, col);
            r.mpb.SetColor(ColorId, col);
            r.rend.SetPropertyBlock(r.mpb);
        }

        private void SpawnSpark(Vector3 pos, Vector3 vel, float scale, float life, Color col)
        {
            if (_sparks == null) return;
            ref SparkFx s = ref _sparks[_sparkCursor];
            _sparkCursor = (_sparkCursor + 1) % MaxSparks;

            s.go.transform.position = pos;
            s.go.transform.localScale = Vector3.one * scale;
            s.vel = vel;
            s.age = 0f;
            s.life = life;
            s.baseScale = scale;
            s.baseColor = col;
            s.active = true;
            s.go.SetActive(true);

            s.mpb.SetColor(BaseColorId, col);
            s.mpb.SetColor(ColorId, col);
            s.rend.SetPropertyBlock(s.mpb);
        }

        private void Update()
        {
            float dt = Time.deltaTime;
            if (_rings != null)
            {
                for (int i = 0; i < MaxRings; i++)
                {
                    if (!_rings[i].active) continue;
                    ref RingFx r = ref _rings[i];
                    r.age += dt;
                    if (r.age >= r.life)
                    {
                        r.active = false;
                        r.go.SetActive(false);
                        continue;
                    }
                    float u = r.age / r.life;
                    float ease = 1f - (1f - u) * (1f - u);
                    float sc = Mathf.Lerp(r.startScale, r.endScale, ease);
                    r.go.transform.localScale = new Vector3(sc, 1f, sc);

                    Color c = r.baseColor;
                    c.a = r.baseColor.a * (1f - u) * (1f - u);
                    r.mpb.SetColor(BaseColorId, c);
                    r.mpb.SetColor(ColorId, c);
                    r.rend.SetPropertyBlock(r.mpb);
                }
            }

            if (_sparks != null)
            {
                for (int i = 0; i < MaxSparks; i++)
                {
                    if (!_sparks[i].active) continue;
                    ref SparkFx s = ref _sparks[i];
                    s.age += dt;
                    if (s.age >= s.life)
                    {
                        s.active = false;
                        s.go.SetActive(false);
                        continue;
                    }
                    float u = s.age / s.life;
                    s.vel.y -= 7.8f * dt;
                    s.go.transform.position += s.vel * dt;
                    float sc = s.baseScale * (1f - u * 0.85f);
                    s.go.transform.localScale = Vector3.one * sc;

                    Color c = s.baseColor;
                    c.a = s.baseColor.a * (1f - u);
                    s.mpb.SetColor(BaseColorId, c);
                    s.mpb.SetColor(ColorId, c);
                    s.rend.SetPropertyBlock(s.mpb);
                }
            }
        }
    }
}
