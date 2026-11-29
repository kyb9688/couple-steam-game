using System;
using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace TrashCleaner3D
{
    /// <summary>
    /// v1.3 1인칭 컨트롤러:
    /// - [LMB 꾹(HOLD)] = 바닥 쓰레기 전용! (1단계 맨손 1.00초 진동 차징 → 강화할수록 0.25 → 0.07초)
    /// - [LMB 단타 클릭] = 큰 쓰레기 봉투/박스 타격 전용
    /// - [RMB] = 트럭 정산 구역에서 담긴 쓰레기 전부 쏟아 정산 (봉투 만들기/던지기 없음 — 요청 #4·#12)
    /// - [E] = 트럭 옆 '통합 강화소' 키오스크 열기/닫기 (엣 상시 [Tab] 트리는 삭제 — 요청 #5·#10)
    /// - [F] 현관문 / [K] 80% 조기 정산 / [Space] 점프 / [ESC] 설정
    /// - v1.3: 닦기 모션은 화면 중앙으로(요청 #13), 쓰레기는 도구/손 끝으로 빨려온다(요청 #9)
    /// </summary>
    [RequireComponent(typeof(CharacterController))]
    public class FirstPersonCleanerController : MonoBehaviour
    {
        public GamePrototypeManager manager;
        public Transform cameraTransform;
        public Transform rightToolPivot;
        public GameObject fistHandVisual;
        public GameObject tongsBroomVisual;
        public GameObject vacuumVisual;
        public GameObject tissueVisual;
        public GameObject mopVisual;
        public GameObject orbGunVisual;
        public GameObject blackHoleGunVisual;
        public Light flashlight;
        public float baseMoveSpeed = 3.85f;
        public float mouseSensitivity = 0.14f;
        public float jumpHeight = 0.85f;
        public float gravity = -18.5f;

        public bool AimIsPile { get; private set; }
        public bool AimIsSwarmNear { get; private set; }
        public bool AimIsStain { get; private set; }
        public InteractiveDoor AimDoor { get; private set; }
        public TreasureTarget AimTreasure { get; private set; }
        public SecurityCameraController AimCctv { get; private set; }
        public bool NeedMouseShakeHint { get; private set; }
        public float AimProgress01 { get; private set; } = -1f;
        public bool ShowHelp { get; private set; }
        public float AimPileHp01 { get; private set; } = 1f;

        // ===== [v2.5] 실시간 슈킹(주머니) 상태 =====
        public bool TreasureInteract { get; private set; }
        public float TreasureHold01 { get; private set; }
        public const float TreasureHoldSeconds = 0.35f;
        private float _treasureHoldTimer;

        private TreasureTarget _lastTreasure;

        /// <summary>트럭 정산 구역 안에 서 있는지 (HUD 프롬프트용)</summary>
        public bool SettlementZoneActive { get; private set; }
        public int SettlementReadyCount { get; private set; }

        // ===== v1.3 트럭 옆 '통합 강화소' 키오스크 상태 (HUD 표시용) =====
        public bool KioskActive { get; private set; }
        public string KioskTitle { get; private set; } = "";
        public string KioskDetail { get; private set; } = "";
        public Color KioskColor { get; private set; } = Color.white;

        private CharacterController _cc;
        private Camera _cam;
        private float _pitch;
        private float _verticalVel;
        private bool _isCrouching;
        private bool _camInit;
        private float _camStandLocalY = 1.50f;
        private float _ccStandHeight = 1.75f;
        private float _ccStandCenterY = 0.875f;
        private CleanableTarget _lastTarget;
        private InteractiveDoor _lastDoor;
        private float _punchCooldown;
        private float _binHintCooldown;

        private Vector3 _rightBasePos;
        private Quaternion _rightBaseRot;

        // ===== [v2.4] 그랩팩 고정 발사통 + 관절형 손바닥(주먹↔보자기) & 검은 와이어 (오른손 파랑 / 왼손 빨강) =====
        private Transform _leftPivot;
        private GameObject _fistLeftCopy;
        private GrabPackHandPose _rightHandPose;
        private GrabPackHandPose _leftHandPose;
        private Transform _rightLauncher;
        private Transform _leftLauncher;
        private Transform _rightWire;
        private Transform _leftWire;
        private bool _activeHandRight = true;
        private bool _pullBothHands = false;

        // ===== [v2.6] 그랩팩 그랩 모션 상태 =====
        // 발사→손바닥 펼치기→움켜쥐기→장력 회수가 한 주기로 이어지도록 시계를 하나만 돌린다.
        // 주기 길이 = 수거 1회 시간(manager.EffectiveHoldDuration)이라 '쥐는 순간'에 정확히 쓰레기가 딸려온다.
        private float _grabClock;
        private bool _grabFirstCycle = true;      // 첫 발사는 회수 구간을 건너뛰고 발사부터 시작
        private bool _grabWasHolding;
        private float _grabShakeCooldown;

        // ===== [v2.7~v3.3] 맨손 그랩팩 전용 이펙트·콤보·런처 반동 + 복제손 러쉬 + 촉매 + 3축 스킬 =====
        private GrabPackFxController _grabFx;
        private GrabPackCloneRush _cloneRush;
        private CatalystTrashSystem _catalysts;
        private Renderer _rightCoreGlow;
        private Renderer _leftCoreGlow;
        private Vector3 _rightLauncherBasePos;
        private Vector3 _leftLauncherBasePos;
        private float _rightLauncherKick;
        private float _leftLauncherKick;
        private int _handGrabCombo;
        private float _handComboTimer;
        private int _lastGrabPhaseBucket = -1;
        private Vector3 _lastTargetWorldPos;
        private float _procSkillCooldown;
        private float _activeMagnetCd;
        private float _activeMagnetDur;
        private float _activeMagnetTick;
        private Vector3 _activeMagnetPos;
        private float _activeCloneCd;
        private float _activeCloneDur;
        private readonly System.Collections.Generic.List<Vector3> _skillFxBuf = new System.Collections.Generic.List<Vector3>(16);

        public float ActiveMagnetCooldown => _activeMagnetCd;
        public float ActiveMagnetRemaining => _activeMagnetDur;
        public float ActiveCloneCooldown => _activeCloneCd;
        public float ActiveCloneRemaining => _activeCloneDur;
        public int HandGrabCombo => _handGrabCombo;
        private GameObject _orbGunBuilt;
        private GameObject _bhGunBuilt;
        private GarbageOrbProjectile _orbProjectile;
        private BlackHoleRig _blackHoleRig;
        private float _beatT = 9f;             // 4박자 모션 시작 후 경과
        private float _beatDur = 0.36f;
        private bool _beatRight = true;
        private static readonly Vector3[] BeatPos =
        {
            new Vector3(0f, 0.02f, 0.26f),    // 뻗기
            new Vector3(0f, -0.02f, 0.31f),   // 집기
            new Vector3(-0.10f, -0.10f, 0.07f), // 당기기
            new Vector3(0.05f, -0.16f, -0.13f)  // 넣기
        };
        private static readonly Vector3[] BeatEul =
        {
            new Vector3(8f, 0f, 0f), new Vector3(27f, -10f, 0f),
            new Vector3(39f, -21f, 6f), new Vector3(-6f, 22f, -8f)
        };

        public bool OrbCharging => _orbProjectile != null;
        public int OrbAbsorbedCount => _orbProjectile != null ? _orbProjectile.Absorbed : 0;
        public bool BlackHoleDeployed => _blackHoleRig != null;

        // v1.3 (요청 #9): 쓰레기가 빨려 들어올 목적지 = 실제 1인칭 손/노즐 끝.
        //   우측 도구 피벗의 자식으로 두어 수납·흡입 애니메이션을 그대로 따라간다.
        private Transform _suckTarget;

        // v1.2: 카메라 흔들림은 '로컬 포지션 오프셋'만 쓴다 (회전 멀미 없이 짧고 묵직하게)
        private Vector3 _camBaseLocalPos;
        private float _shakeIntensity;
        private float _shakeDuration;
        private float _shakeTime;
        private float _shakeSeed;

        // v1.2: 진공청소기 노즐 앞 흡입 소용돌이
        private VacuumSuctionVortex _vacuumVortex;
        private float _punchTimer;
        private float _grabSwingTimer;
        private float _scrubMotionWeight;
        private float _scrubPhase;
        private float _scrubSoundCooldown;
        private Vector2 _scrubSway;

        // v1.1.2: LMB 꾹 누르기만 해도 들어가는 기본 닦기 속도(마우스 흔들기는 가속 보너스)
        private const float BaseScrubPower = 0.55f;
        private bool _isHoldingTrashNow;
        private bool _isVacuumingNow;

        // [v1.8.1 수정 #1] 실제 타겟 쓰레기 월드 좌표까지 손이 뻗어가 집고 당겨오는 리치 모션 상태
        private Vector3 _reachTargetLocal;
        private bool _hasReachTarget;
        private float _pullBackTimer;
        private float _pullBackDur = 0.24f;
        private Vector3 _pullStartLocal;
        private bool _pullWithRight = true;

        private void Awake()
        {
            _cc = GetComponent<CharacterController>();
            if (_cc != null)
            {
                // 벽 통과(터널링) 및 벽 근접 시 시야 가려짐/뚫림 방지용 안전 물리 규격
                _cc.radius = Mathf.Max(_cc.radius, 0.34f);
                _cc.skinWidth = 0.04f;
                _cc.minMoveDistance = 0.0001f;
            }
            if (cameraTransform == null && Camera.main != null) cameraTransform = Camera.main.transform;
            if (cameraTransform != null)
            {
                _cam = cameraTransform.GetComponent<Camera>();
                if (_cam != null) _cam.nearClipPlane = 0.08f; // WebGL 깊이 버퍼 정밀도 확보 (바닥 Z-fighting 방지!)
            }
            if (rightToolPivot != null) { _rightBasePos = rightToolPivot.localPosition; _rightBaseRot = rightToolPivot.localRotation; }
            if (cameraTransform != null) _camBaseLocalPos = cameraTransform.localPosition;
            EnsureSuckTarget();
        }

        /// <summary>손/노즐 끝에 흡입 도착점을 만든다(없을 때만).</summary>
        private void EnsureSuckTarget()
        {
            if (_suckTarget != null) return;
            if (rightToolPivot == null) return;

            GameObject t = new GameObject("SuckTarget_HandTip");
            t.transform.SetParent(rightToolPivot, false);
            t.transform.localPosition = new Vector3(0f, -0.02f, 0.16f);
            t.transform.localRotation = Quaternion.identity;
            _suckTarget = t.transform;
        }

        private void Start()
        {
            if (manager == null) manager = FindFirstObjectByType<GamePrototypeManager>();
            if (manager != null) mouseSensitivity = manager.MouseSensitivity;
            EnsureVacuumVortex();
            EnsureGearVisuals();
#if !UNITY_WEBGL || UNITY_EDITOR
            if (!GamePrototypeManager.UiCursorFree &&
                (manager == null || manager.Phase == GamePhase.Phase1_TrashRemoval || manager.Phase == GamePhase.Phase2_FloorMopping))
                LockCursorStrict();
#endif
        }

        /// <summary>
        /// 진공 노즐 비주얼이 준비돼 있으면 그 입구에 흡입 소용돌이를 한 번만 붙인다.
        /// (씬을 다시 빌드하지 않아도 런타임에 항상 생기도록 컨트롤러가 직접 만든다)
        /// </summary>
        private void EnsureVacuumVortex()
        {
            if (_vacuumVortex != null || vacuumVisual == null) return;
            _vacuumVortex = VacuumSuctionVortex.Attach(
                vacuumVisual.transform,
                new Vector3(0f, -0.17f, 0.60f),
                Quaternion.Euler(14f, 0f, 0f));
        }

        /// <summary>
        /// [v1.8] 양손 줍기용 왼손 피벗·손 복제, 원기옥·블랙홀 건 비주얼을 런타임에 한 번 만든다.
        /// (씬을 다시 빌드하지 않아도 세이브를 그대로 열면 장비가 보인다)
        /// </summary>
        private void EnsureGearVisuals()
        {
            if (rightToolPivot == null) return;

            if (_leftPivot == null)
            {
                GameObject lp = new GameObject("LeftHandPivot");
                Transform parent = rightToolPivot.parent != null ? rightToolPivot.parent : cameraTransform;
                if (parent != null) lp.transform.SetParent(parent, false);
                lp.transform.localPosition = new Vector3(-_rightBasePos.x, _rightBasePos.y, _rightBasePos.z);
                lp.transform.localRotation = new Quaternion(_rightBaseRot.x, -_rightBaseRot.y, -_rightBaseRot.z, _rightBaseRot.w);
                _leftPivot = lp.transform;

                if (fistHandVisual != null)
                {
                    _fistLeftCopy = Instantiate(fistHandVisual, _leftPivot, false);
                    _fistLeftCopy.name = "Visual_FistHand_Left";
                    Vector3 s = _fistLeftCopy.transform.localScale;
                    _fistLeftCopy.transform.localScale = new Vector3(-Mathf.Abs(s.x), s.y, s.z);
                    // [v2.3] Poppy Playtime처럼 왼손 그랩팩은 선명한 빨간 손바닥으로!
                    Shader lit = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
                    Material redHand = new Material(lit);
                    Color rc = new Color(0.86f, 0.22f, 0.28f);
                    if (redHand.HasProperty("_BaseColor")) redHand.SetColor("_BaseColor", rc);
                    redHand.color = rc;
                    if (redHand.HasProperty("_Smoothness")) redHand.SetFloat("_Smoothness", 0.48f);
                    foreach (var r in _fistLeftCopy.GetComponentsInChildren<Renderer>(true))
                    {
                        if (r != null && (r.name.Contains("Palm_Back") || r.name.Contains("Finger_") || r.name.Contains("Thumb_")))
                            r.sharedMaterial = redHand;
                    }
                    _fistLeftCopy.SetActive(false);
                    _leftHandPose = _fistLeftCopy.GetComponent<GrabPackHandPose>();
                    if (_leftHandPose != null) _leftHandPose.SetOpen01(0f);
                }

                if (fistHandVisual != null && _rightHandPose == null)
                {
                    _rightHandPose = fistHandVisual.GetComponent<GrabPackHandPose>();
                    if (_rightHandPose != null) _rightHandPose.SetOpen01(0f);
                }

                // 고정 노란 그랩팩 발사통(우측/좌측) + 신축 검은 케이블 와이어 생성!
                if (parent != null)
                {
                    _rightLauncherBasePos = new Vector3(_rightBasePos.x + 0.04f, _rightBasePos.y - 0.08f, _rightBasePos.z - 0.22f);
                    _leftLauncherBasePos = new Vector3(-_rightBasePos.x - 0.04f, _rightBasePos.y - 0.08f, _rightBasePos.z - 0.22f);
                    _rightLauncher = BuildGrabLauncher(parent, "GrabPack_Launcher_Right", _rightLauncherBasePos);
                    _leftLauncher = BuildGrabLauncher(parent, "GrabPack_Launcher_Left", _leftLauncherBasePos);
                    _rightWire = BuildGrabWire(parent, "GrabPack_Wire_Right");
                    _leftWire = BuildGrabWire(parent, "GrabPack_Wire_Left");
                }
            }

            if (_grabFx == null) _grabFx = GrabPackFxController.Create();
            if (_cloneRush == null) _cloneRush = GrabPackCloneRush.Create();
            if (_catalysts == null && manager != null) _catalysts = CatalystTrashSystem.Create(manager, _grabFx);
            if (_rightCoreGlow == null && fistHandVisual != null) _rightCoreGlow = AttachPalmCoreGlow(fistHandVisual.transform);
            if (_leftCoreGlow == null && _fistLeftCopy != null) _leftCoreGlow = AttachPalmCoreGlow(_fistLeftCopy.transform);

            if (_orbGunBuilt == null)
            {
                _orbGunBuilt = orbGunVisual != null ? orbGunVisual
                    : BuildGunVisual("Visual_OrbBeamGun", new Color(0.20f, 0.94f, 0.86f), 0.0f);
            }
            if (_bhGunBuilt == null)
            {
                _bhGunBuilt = blackHoleGunVisual != null ? blackHoleGunVisual
                    : BuildGunVisual("Visual_BlackHoleGun", new Color(0.56f, 0.34f, 1.0f), 0.12f);
            }
        }

        /// <summary>[v2.3] 화면 하단에 고정되는 Poppy Playtime 스타일 노란 그랩팩 발사통.</summary>
        private static Transform BuildGrabLauncher(Transform parent, string name, Vector3 localPos)
        {
            Shader lit = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            Material yellow = new Material(lit);
            Color yc = new Color(0.96f, 0.84f, 0.22f);
            if (yellow.HasProperty("_BaseColor")) yellow.SetColor("_BaseColor", yc);
            yellow.color = yc;
            if (yellow.HasProperty("_Smoothness")) yellow.SetFloat("_Smoothness", 0.42f);

            Material dark = new Material(lit);
            Color dc = new Color(0.14f, 0.16f, 0.19f);
            if (dark.HasProperty("_BaseColor")) dark.SetColor("_BaseColor", dc);
            dark.color = dc;

            GameObject root = new GameObject(name);
            root.transform.SetParent(parent, false);
            root.transform.localPosition = localPos;
            root.transform.localRotation = Quaternion.Euler(8f, 0f, 0f);

            GameObject tube = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            Destroy(tube.GetComponent<Collider>());
            tube.transform.SetParent(root.transform, false);
            tube.transform.localPosition = new Vector3(0f, 0f, -0.02f);
            tube.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            tube.transform.localScale = new Vector3(0.135f, 0.16f, 0.135f);
            var tr = tube.GetComponent<Renderer>();
            tr.sharedMaterial = yellow;
            tr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

            GameObject muzzle = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            Destroy(muzzle.GetComponent<Collider>());
            muzzle.transform.SetParent(root.transform, false);
            muzzle.transform.localPosition = new Vector3(0f, 0f, 0.13f);
            muzzle.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            muzzle.transform.localScale = new Vector3(0.105f, 0.022f, 0.105f);
            var mr = muzzle.GetComponent<Renderer>();
            mr.sharedMaterial = dark;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

            root.SetActive(false);
            return root.transform;
        }

        private static Transform BuildGrabWire(Transform parent, string name)
        {
            Shader lit = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            Material wireMat = new Material(lit);
            Color wc = new Color(0.10f, 0.11f, 0.13f);
            if (wireMat.HasProperty("_BaseColor")) wireMat.SetColor("_BaseColor", wc);
            wireMat.color = wc;
            if (wireMat.HasProperty("_Smoothness")) wireMat.SetFloat("_Smoothness", 0.35f);

            GameObject wire = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            Destroy(wire.GetComponent<Collider>());
            wire.name = name;
            wire.transform.SetParent(parent, false);
            wire.transform.localScale = new Vector3(0.024f, 0.1f, 0.024f);
            var r = wire.GetComponent<Renderer>();
            r.sharedMaterial = wireMat;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            wire.SetActive(false);
            return wire.transform;
        }

        private static void UpdateWireBetween(Transform wire, Vector3 localStart, Vector3 localEnd, bool show)
        {
            if (wire == null) return;
            Vector3 diff = localEnd - localStart;
            float dist = diff.magnitude;
            if (!show || dist < 0.06f)
            {
                if (wire.gameObject.activeSelf) wire.gameObject.SetActive(false);
                return;
            }
            if (!wire.gameObject.activeSelf) wire.gameObject.SetActive(true);
            wire.localPosition = (localStart + localEnd) * 0.5f;
            wire.localRotation = Quaternion.FromToRotation(Vector3.up, diff / dist);
            wire.localScale = new Vector3(0.024f, dist * 0.5f, 0.024f);
        }

        /// <summary>프리미티브만으로 만드는 장비 건 실루엣(손잡이 + 몸통 + 총구 + 발광 코어).</summary>
        private GameObject BuildGunVisual(string name, Color glow, float tiltDeg)
        {
            Shader sh = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            Material body = new Material(sh);
            if (body.HasProperty("_BaseColor")) body.SetColor("_BaseColor", new Color(0.16f, 0.17f, 0.20f));
            body.color = new Color(0.16f, 0.17f, 0.20f);
            if (body.HasProperty("_Smoothness")) body.SetFloat("_Smoothness", 0.7f);
            Material emit = new Material(sh);
            if (emit.HasProperty("_BaseColor")) emit.SetColor("_BaseColor", glow);
            emit.color = glow;
            if (emit.HasProperty("_EmissionColor"))
            {
                emit.SetColor("_EmissionColor", glow * 1.8f);
                emit.EnableKeyword("_EMISSION");
            }

            GameObject root = new GameObject(name);
            root.transform.SetParent(rightToolPivot, false);
            root.transform.localPosition = new Vector3(0f, 0f, 0.05f);
            root.transform.localRotation = Quaternion.Euler(tiltDeg, 0f, 0f);

            GameObject bodyObj = GameObject.CreatePrimitive(PrimitiveType.Cube);
            Destroy(bodyObj.GetComponent<Collider>());
            bodyObj.name = "GunBody";
            bodyObj.transform.SetParent(root.transform, false);
            bodyObj.transform.localPosition = new Vector3(0f, -0.03f, 0.20f);
            bodyObj.transform.localScale = new Vector3(0.10f, 0.11f, 0.30f);
            bodyObj.GetComponent<Renderer>().sharedMaterial = body;

            GameObject grip = GameObject.CreatePrimitive(PrimitiveType.Cube);
            Destroy(grip.GetComponent<Collider>());
            grip.name = "GunGrip";
            grip.transform.SetParent(root.transform, false);
            grip.transform.localPosition = new Vector3(0f, -0.13f, 0.10f);
            grip.transform.localRotation = Quaternion.Euler(18f, 0f, 0f);
            grip.transform.localScale = new Vector3(0.075f, 0.19f, 0.09f);
            grip.GetComponent<Renderer>().sharedMaterial = body;

            GameObject barrel = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            Destroy(barrel.GetComponent<Collider>());
            barrel.name = "GunBarrel";
            barrel.transform.SetParent(root.transform, false);
            barrel.transform.localPosition = new Vector3(0f, -0.02f, 0.42f);
            barrel.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            barrel.transform.localScale = new Vector3(0.055f, 0.15f, 0.055f);
            barrel.GetComponent<Renderer>().sharedMaterial = body;

            GameObject core = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            Destroy(core.GetComponent<Collider>());
            core.name = "GunGlow";
            core.transform.SetParent(root.transform, false);
            core.transform.localPosition = new Vector3(0f, -0.02f, 0.58f);
            core.transform.localScale = Vector3.one * 0.085f;
            core.GetComponent<Renderer>().sharedMaterial = emit;

            root.SetActive(false);
            return root;
        }

        /// <summary>
        /// 짧고 묵직한 카메라 흔들림. 여러 요청이 겹치면 더 센 쪽 강도와 더 긴 시간을 사용한다.
        /// (회전이 아니라 카메라 로컬 포지션만 흔들어 멀미를 만들지 않는다)
        /// </summary>
        public void AddCameraShake(float intensity, float duration)
        {
            if (intensity <= 0f || duration <= 0f) return;
            _shakeIntensity = Mathf.Max(_shakeIntensity, intensity);
            _shakeDuration = Mathf.Max(_shakeDuration, duration);
            _shakeTime = Mathf.Max(_shakeTime, duration);
            if (_shakeSeed <= 0f) _shakeSeed = UnityEngine.Random.Range(0.1f, 10f);
        }

        private void ApplyCameraShake()
        {
            if (cameraTransform == null) return;
            if (_shakeTime <= 0f) return;

            _shakeTime = Mathf.Max(0f, _shakeTime - Time.deltaTime);
            float k = _shakeDuration > 0.001f ? Mathf.Clamp01(_shakeTime / _shakeDuration) : 0f;
            float amp = _shakeIntensity * k * k;   // 끝으로 갈수록 빠르게 잦아든다
            float t = Time.time * 120f + _shakeSeed;

            Vector3 offset = new Vector3(
                Mathf.Sin(t * 1.13f) * amp,
                Mathf.Sin(t * 1.61f + 1.3f) * amp * 0.75f,
                Mathf.Sin(t * 0.87f + 2.1f) * amp * 0.55f);

            if (_shakeTime <= 0f)
            {
                _shakeIntensity = 0f;
                _shakeDuration = 0f;
                cameraTransform.localPosition = _camBaseLocalPos;
            }
            else
            {
                cameraTransform.localPosition = _camBaseLocalPos + offset;
            }
        }

        private void OnApplicationFocus(bool hasFocus)
        {
#if !UNITY_WEBGL || UNITY_EDITOR
            if (hasFocus && !GamePrototypeManager.UiCursorFree && manager != null &&
                (manager.Phase == GamePhase.Phase1_TrashRemoval || manager.Phase == GamePhase.Phase2_FloorMopping))
            {
                LockCursorStrict();
            }
#endif
        }

        private static void LockCursorStrict()
        {
            Cursor.lockState = CursorLockMode.Locked;
            Cursor.visible = false;
        }

        public void TeleportTo(Vector3 pos, Quaternion rot)
        {
            _cc.enabled = false;
            transform.position = pos;
            transform.rotation = rot;
            _pitch = 0f;
            _verticalVel = 0f;
            if (cameraTransform != null) cameraTransform.localRotation = Quaternion.identity;
            _cc.enabled = true;
        }

        private void Update()
        {
            if (manager == null) return;

            // v1.2: 오버레이(설정·스킬트리) 중에도 흔들림이 자연스럽게 잦아들도록 가장 먼저 갱신
            ApplyCameraShake();
            // 흡입 연출은 1단계 청소 중에만 — 보물 팝업·설정·정산 화면에서는 즉시 끈다
            if (_vacuumVortex != null && manager.Phase != GamePhase.Phase1_TrashRemoval) _vacuumVortex.SetIntensity(0f);

            // [v2.3] 숨겨진 테스트 키 ']' : 10,000원 즉시 추가 (UI/토스트/로그 표시 없음)
            if (WasRightBracketPressed())
            {
                manager.AddDebugMoneySilent(10000);
            }

            if (WasTabPressed() &&
                (manager.Phase == GamePhase.Phase1_TrashRemoval || manager.Phase == GamePhase.Phase2_FloorMopping || manager.KioskOpen))
            {
                ClearHighlight();
                manager.ToggleTabUpgradeTree();
                return;
            }

            if (WasEscPressed() || (manager.KioskOpen && WasKeyEPressed()))
            {
                if (manager.KioskOpen) manager.CloseUpgradeKiosk();
                else if (manager.IsStageMindMapOpen) manager.CloseStageMindMap();
                else manager.ToggleSettingsMenu();
                ClearHighlight();
                return;
            }

            if (WasKeyMPressed() &&
                (manager.Phase == GamePhase.Phase1_TrashRemoval || manager.Phase == GamePhase.Phase2_FloorMopping || manager.IsStageMindMapOpen))
            {
                if (manager.IsStageMindMapOpen) manager.CloseStageMindMap();
                else manager.OpenStageMindMap();
                ClearHighlight();
                return;
            }

            if (WasAltPressed())
            {
                if (manager.Phase == GamePhase.Phase1_TrashRemoval || manager.Phase == GamePhase.Phase2_FloorMopping)
                {
                    ToggleUiCursor();
                    return;
                }
            }

            // [v2.5] 7단계 재벌 대저택 전용: Z/X/C/V = 설비 발동, B = 블랙카드(경비 매수)
            if (manager.IsMansionStage &&
                (manager.Phase == GamePhase.Phase1_TrashRemoval || manager.Phase == GamePhase.Phase2_FloorMopping))
            {
                if (WasKeyDown(KeyCode.Z)) { manager.TryBuyFacility(MansionFacility.WallDemolition); return; }
                if (WasKeyDown(KeyCode.X)) { manager.TryBuyFacility(MansionFacility.AirReverse); return; }
                if (WasKeyDown(KeyCode.N)) { manager.TryBuyFacility(MansionFacility.Sprinkler); return; }
                if (WasKeyDown(KeyCode.V)) { manager.TryBuyFacility(MansionFacility.VaultOpen); return; }
                if (WasKeyDown(KeyCode.B)) { manager.TryUseBlackCard(); return; }
            }

            if (manager.Phase != GamePhase.Phase1_TrashRemoval && manager.Phase != GamePhase.Phase2_FloorMopping)
            {
                // [v1.8] 장비 연출 정리(원기옥 발사·블랙홀 회수)
                if (_orbProjectile != null) { _orbProjectile.Launch(); _orbProjectile = null; }
                if (_blackHoleRig != null) { Destroy(_blackHoleRig.gameObject); _blackHoleRig = null; }
                ClearHighlight();
                return;
            }

            if (manager.CanEarlyCheckout && WasKeyKPressed())
            {
                ClearHighlight();
                manager.TriggerEarlyCheckout();
                return;
            }

#if UNITY_WEBGL && !UNITY_EDITOR
            // 브라우저 보안 정책: WebGL 포인터 락은 사용자 클릭 제스처 안에서만 호출
            if (!GamePrototypeManager.UiCursorFree && Cursor.lockState != CursorLockMode.Locked)
            {
                bool clicked = false;
#if ENABLE_INPUT_SYSTEM
                clicked = Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame;
#else
                clicked = Input.GetMouseButtonDown(0);
#endif
                if (clicked) LockCursorStrict();
            }
#else
            if (Application.isFocused && !GamePrototypeManager.UiCursorFree && Cursor.lockState != CursorLockMode.Locked) LockCursorStrict();
#endif

            _isHoldingTrashNow = false;
            _isVacuumingNow = false;
            UpdateToolVisuals();
            UpdateCameraEffects();
            Vector2 mouseDelta = HandleMovementAndLook();
            HandleKiosk();
            HandleInteraction(mouseDelta);
            AnimateHands();
        }

        /// <summary>
        /// [v3.3] 그랩팩 확률 발동 스킬 5종 (내부 쿨타임 0.40초로 밸런스 폭주 방지):
        /// A) 자력 흡입  B) 압축 그립  C) 반사 그랩  D) 고압 파쇄  E) 정전기 스파크
        /// </summary>
        private void TryTriggerGrabProcSkills(Vector3 fxPos, Vector3 destPos)
        {
            if (manager == null || manager.trashSwarm == null || _procSkillCooldown > 0f) return;
            bool triggered = false;

            // A) 자력 흡입: 주변 3.2m 쓰레기를 수거 지점으로 끌어모음
            if (manager.GrabMagnetChance > 0f && UnityEngine.Random.value < manager.GrabMagnetChance)
            {
                int moved = manager.trashSwarm.MagnetPullAround(fxPos, 3.2f, 16);
                if (moved > 0)
                {
                    triggered = true;
                    if (_grabFx != null) _grabFx.SpawnOpenPulse(fxPos, false, 12);
                    manager.SpawnFloatingText(fxPos + Vector3.up * 0.32f, "🧲 자력 흡입!", new Color(0.78f, 0.42f, 1f), 0.85f);
                }
            }

            // B) 압축 그립: 주변 4개를 1칸짜리 고압 큐브로 압축 (수거통 칸 절약 + 1.35배 보너스)
            if (!triggered && manager.CompactCrushChance > 0f && UnityEngine.Random.value < manager.CompactCrushChance)
            {
                triggered = true;
                manager.AddCompactCubeBonus(4);
                if (_grabFx != null) _grabFx.SpawnGrabBurst(fxPos, true, 6, true, false);
                manager.SpawnFloatingText(fxPos + Vector3.up * 0.36f, "📦 압축 큐브!", new Color(0.42f, 0.94f, 0.66f), 0.90f);
            }

            // C) 반사 그랩: 옆 쓰레기 2~3개 번개처럼 추가 연타 수거
            if (!triggered && manager.RicochetGrabChance > 0f && UnityEngine.Random.value < manager.RicochetGrabChance)
            {
                _skillFxBuf.Clear();
                int got = manager.trashSwarm.CollectBurstAround(fxPos, 2.2f, 3, destPos, false, _skillFxBuf);
                if (got > 0)
                {
                    triggered = true;
                    Color rCol = new Color(1f, 0.84f, 0.28f, 0.95f);
                    Vector3 prev = fxPos + Vector3.up * 0.1f;
                    for (int i = 0; i < _skillFxBuf.Count; i++)
                    {
                        Vector3 nxt = _skillFxBuf[i] + Vector3.up * 0.1f;
                        if (_catalysts != null) _catalysts.SpawnQuickBolt(prev, nxt, rCol);
                        prev = nxt;
                    }
                    manager.SpawnFloatingText(fxPos + Vector3.up * 0.38f, $"⚡ 반사 {got}연타!", rCol, 0.90f);
                }
            }

            // D) 고압 파쇄: 반경 2.8m 내 큰 박스/봉투 광역 충격파 데미지
            if (!triggered && manager.ArmorBreakerChance > 0f && UnityEngine.Random.value < manager.ArmorBreakerChance)
            {
                var piles = FindObjectsByType<CleanableTarget>(FindObjectsSortMode.None);
                bool hitAny = false;
                for (int i = 0; i < piles.Length; i++)
                {
                    var ct = piles[i];
                    if (ct == null || ct.IsCleaned || ct.kind != CleanableKind.TrashPile) continue;
                    if ((ct.transform.position - fxPos).sqrMagnitude <= 2.8f * 2.8f)
                    {
                        hitAny = true;
                        if (ct.ApplyCleanDamage(36f, null)) manager.OnBigPileBurst(ct);
                    }
                }
                if (hitAny)
                {
                    triggered = true;
                    if (_grabFx != null) _grabFx.SpawnGrabBurst(fxPos, false, 10, true, false);
                    manager.SpawnFloatingText(fxPos + Vector3.up * 0.38f, "💢 고압 파쇄!", new Color(1f, 0.50f, 0.22f), 0.95f);
                }
            }

            // E) 정전기 스파크: 주변 2.2m 잔쓰레기 4개 전기 증발
            if (!triggered && manager.StaticArcChance > 0f && UnityEngine.Random.value < manager.StaticArcChance)
            {
                _skillFxBuf.Clear();
                int got = manager.trashSwarm.CollectBurstAround(fxPos, 2.2f, 4, destPos, false, _skillFxBuf);
                if (got > 0)
                {
                    triggered = true;
                    Color sCol = new Color(0.28f, 0.96f, 1f, 0.95f);
                    for (int i = 0; i < _skillFxBuf.Count; i++)
                        if (_catalysts != null) _catalysts.SpawnQuickBolt(fxPos + Vector3.up * 0.1f, _skillFxBuf[i] + Vector3.up * 0.08f, sCol);
                    manager.SpawnFloatingText(fxPos + Vector3.up * 0.36f, $"⚡ 정전기 +{got}!", sCol, 0.90f);
                }
            }

            if (triggered) _procSkillCooldown = 0.40f;
        }

        /// <summary>
        /// [v3.0] 자율 청소 드론 편대 상시 독립 보조 유닛.
        /// 주무기(그랩팩)를 대체하지 않고, 해금 시 로청처럼 공중에서 플레이어를 따라다니며 자동 수거한다.
        /// </summary>
        private void TickAutonomousDrone(float floorPlaneY)
        {
            if (manager == null || manager.trashSwarm == null || cameraTransform == null) return;
            bool shouldRun = manager.HasBlackHole && (!manager.IsBinFull || manager.HasWhiteHole);
            if (!shouldRun)
            {
                if (_blackHoleRig != null) { Destroy(_blackHoleRig.gameObject); _blackHoleRig = null; }
                return;
            }
            if (_blackHoleRig == null)
            {
                _blackHoleRig = BlackHoleRig.Spawn(manager, manager.trashSwarm, cameraTransform.forward, transform.position);
            }
            _blackHoleRig.FollowPlayer(transform.position, cameraTransform.forward, floorPlaneY, Time.deltaTime);
        }

        /// <summary>
        /// [v2.0] 4티어 산업용 사이클론 청소기 / 5티어 자율 청소 드론 편대 + 직결 호스.
        /// 수거통 용량(IsBinFull)을 철저히 준수해 용량 초과 버그를 원천 차단한다.
        /// </summary>
        private void HandleGearMode(bool lmbHeld, float floorPlaneY)
        {
            if (manager.trashSwarm == null || cameraTransform == null) return;
            ClearSwarmSelection();
            Vector3 camPos = cameraTransform.position;
            Vector3 fwd = cameraTransform.forward;

            // 수거통이 가득 찼고 직결 호스 자동정산이 아니면 흡입 중단 + 안내
            bool binFull = manager.IsBinFull && !(manager.Mode == GearMode.BlackHole && manager.HasWhiteHole);
            if (binFull)
            {
                if (_orbProjectile != null) { Destroy(_orbProjectile.gameObject); _orbProjectile = null; }
                if (_blackHoleRig != null) { Destroy(_blackHoleRig.gameObject); _blackHoleRig = null; }
                AimProgress01 = -1f;
                if (lmbHeld && _binHintCooldown <= 0f)
                {
                    _binHintCooldown = 1.4f;
                    manager.ShowToast(manager.FillBinTag);
                }
                return;
            }

            if (manager.Mode == GearMode.Orb)
            {
                // 4티어: 산업용 사이클론 청소기 (전방 회오리 원뿔 흡입)
                Vector3 center = camPos + fwd * 2.15f;
                center.y = Mathf.Max(floorPlaneY + 0.35f, center.y - 0.35f);
                if (lmbHeld)
                {
                    _isVacuumingNow = true;
                    if (_orbProjectile == null)
                    {
                        _orbProjectile = GarbageOrbProjectile.Spawn(manager, manager.trashSwarm, center);
                        manager.sfx.PlayPop(0.75f);
                    }
                    _orbProjectile.AbsorbTick(center, Time.deltaTime);
                    AimProgress01 = manager.BinFill01;
                }
                else if (_orbProjectile != null)
                {
                    Destroy(_orbProjectile.gameObject);
                    _orbProjectile = null;
                    AimProgress01 = -1f;
                }
                return;
            }

            // 5티어: 자율 청소 드론 편대 + 트럭 직결 호스
            if (lmbHeld)
            {
                _isVacuumingNow = true;
                if (_blackHoleRig == null)
                {
                    _blackHoleRig = BlackHoleRig.Spawn(manager, manager.trashSwarm, fwd, transform.position);
                    manager.sfx.PlayChime();
                }
                _blackHoleRig.FollowPlayer(transform.position, fwd, floorPlaneY, Time.deltaTime);
                AimProgress01 = manager.BinFill01;
            }
            else if (_blackHoleRig != null)
            {
                Destroy(_blackHoleRig.gameObject);
                _blackHoleRig = null;
                AimProgress01 = -1f;
            }
        }

        private void HandleTreasureDecisionHotkeys()
        {
            // [v2.5] 팝업 단계가 사라져 호출되지 않는다(호환용으로만 남김).
        }

        private static bool WasKeyDown(KeyCode legacyKey)
        {
#if ENABLE_INPUT_SYSTEM
            var kb = Keyboard.current;
            if (kb == null) return false;
            switch (legacyKey)
            {
                case KeyCode.Z: return kb.zKey.wasPressedThisFrame;
                case KeyCode.X: return kb.xKey.wasPressedThisFrame;
                case KeyCode.N: return kb.nKey.wasPressedThisFrame;
                case KeyCode.V: return kb.vKey.wasPressedThisFrame;
                case KeyCode.B: return kb.bKey.wasPressedThisFrame;
                default: return false;
            }
#else
            return Input.GetKeyDown(legacyKey);
#endif
        }

        private static bool WasTabPressed()
        {
#if ENABLE_INPUT_SYSTEM
            return Keyboard.current != null && Keyboard.current.tabKey.wasPressedThisFrame;
#else
            return Input.GetKeyDown(KeyCode.Tab);
#endif
        }

        private static bool WasRightBracketPressed()
        {
#if ENABLE_INPUT_SYSTEM
            return Keyboard.current != null && Keyboard.current.rightBracketKey.wasPressedThisFrame;
#else
            return Input.GetKeyDown(KeyCode.RightBracket);
#endif
        }

        private static bool WasAltPressed()
        {
#if ENABLE_INPUT_SYSTEM
            var kb = Keyboard.current;
            return kb != null && (kb.leftAltKey.wasPressedThisFrame || kb.rightAltKey.wasPressedThisFrame);
#else
            return Input.GetKeyDown(KeyCode.LeftAlt) || Input.GetKeyDown(KeyCode.RightAlt);
#endif
        }

        /// <summary>
        /// [v1.5.1] 커서 모드 토글: 1인칭 포인터 락 상태에서는 마우스가 화면 중앙에 고정되어
        /// 하단 스테이지 퀵 전환 버튼을 눌러도 시선만 움직이고 클릭이 먹혔다.
        /// [Tab]/[Alt]로 커서를 풀어 버튼을 클릭할 수 있게 하고, 다시 누르면 1인칭으로 복귀한다.
        /// </summary>
        private void ToggleUiCursor()
        {
            if (manager == null) return;
            bool free = !GamePrototypeManager.UiCursorFree;
            GamePrototypeManager.UiCursorFree = free;

            if (free)
            {
                Cursor.lockState = CursorLockMode.None;
                Cursor.visible = true;
                manager.ShowToast("[Alt] 하단 테스트 버튼 클릭 ON");
            }
            else
            {
                LockCursorStrict();
                manager.ShowToast("[Alt] 1인칭 복귀");
            }
            ClearHighlight();
        }

        private static bool WasKeyRPressed()
        {
#if ENABLE_INPUT_SYSTEM
            return Keyboard.current != null && Keyboard.current.rKey.wasPressedThisFrame;
#else
            return Input.GetKeyDown(KeyCode.R);
#endif
        }

        private static bool WasEscPressed()
        {
#if ENABLE_INPUT_SYSTEM
            return Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame;
#else
            return Input.GetKeyDown(KeyCode.Escape);
#endif
        }

        private static bool WasKeyKPressed()
        {
#if ENABLE_INPUT_SYSTEM
            return Keyboard.current != null && Keyboard.current.kKey.wasPressedThisFrame;
#else
            return Input.GetKeyDown(KeyCode.K);
#endif
        }

        private static bool WasKeyEPressed()
        {
#if ENABLE_INPUT_SYSTEM
            return Keyboard.current != null && Keyboard.current.eKey.wasPressedThisFrame;
#else
            return Input.GetKeyDown(KeyCode.E);
#endif
        }

        private static bool WasKeyMPressed()
        {
#if ENABLE_INPUT_SYSTEM
            return Keyboard.current != null && Keyboard.current.mKey.wasPressedThisFrame;
#else
            return Input.GetKeyDown(KeyCode.M);
#endif
        }

        /// <summary>
        /// v1.3 (요청 #5·#10): 트럭 옆 통합 강화소(키오스크) 앞에 서 있을 때 안내를 띄우고,
        /// [E]로 강화 창을 연다. 발판 3개·상시 [Tab] 트리는 제거되어 이 한 곳이 유일한 강화 경로다.
        /// </summary>
        private void HandleKiosk()
        {
            KioskActive = false;
            if (manager == null || !manager.spawnFieldUpgradeStation || manager.fieldStation == null) return;

            FieldUpgradeStation station = manager.fieldStation;
            if (!station.IsPlayerInRange(transform.position)) return;

            KioskActive = true;
            int avail = manager.CountAffordableCashUpgrades();
            KioskTitle = avail > 0 ? $"[Tab] 강화 · {avail}" : "[Tab] 강화";
            KioskDetail = $"{manager.ToolBadge} · {manager.CollectingCount}/{manager.BinCapacity} · ${manager.Money:N0}";
            KioskColor = new Color(0.95f, 0.78f, 0.24f);

            if (WasKeyEPressed()) manager.OpenFieldUpgradeKiosk();
        }

        private void UpdateToolVisuals()
        {
            bool isP2 = manager.Phase == GamePhase.Phase2_FloorMopping;

            // [v3.0] 주무기 = 그랩팩 맨손 1본 진화! 빗자루·청소기·사이클론·블랙홀 건 교체 비주얼은 영구 비활성화.
            if (fistHandVisual != null) fistHandVisual.SetActive(!isP2);
            if (tongsBroomVisual != null) tongsBroomVisual.SetActive(false);
            if (vacuumVisual != null) vacuumVisual.SetActive(false);
            if (tissueVisual != null) tissueVisual.SetActive(isP2 && !manager.HasMopUnlocked);
            if (mopVisual != null) mopVisual.SetActive(isP2 && manager.HasMopUnlocked);

            EnsureGearVisuals();
            if (_orbGunBuilt != null) _orbGunBuilt.SetActive(false);
            if (_bhGunBuilt != null) _bhGunBuilt.SetActive(false);

            bool showGrabRight = !isP2;
            bool showLeft = !isP2 && manager.HasTwoHand;
            if (_fistLeftCopy != null) _fistLeftCopy.SetActive(showLeft);
            if (_rightLauncher != null) _rightLauncher.gameObject.SetActive(showGrabRight);
            if (_leftLauncher != null) _leftLauncher.gameObject.SetActive(showGrabRight && showLeft);
            if (!showGrabRight)
            {
                if (_rightWire != null) _rightWire.gameObject.SetActive(false);
                if (_leftWire != null) _leftWire.gameObject.SetActive(false);
            }
            if (_leftPivot != null && !showLeft)
                _leftPivot.localPosition = new Vector3(-_rightBasePos.x, _rightBasePos.y - 0.25f, _rightBasePos.z - 0.05f);

            // [v3.0] 그랩팩 진화 티어별 손바닥 코어 발광 (Tier2 시안 전자석, Tier3 네온 퍼플, Tier4 황금 오버드라이브)
            int evoTier = manager.GrabEvolutionTier;
            UpdatePalmCoreGlow(_rightCoreGlow, showGrabRight && evoTier >= 2, evoTier);
            UpdatePalmCoreGlow(_leftCoreGlow, showGrabRight && showLeft && evoTier >= 2, evoTier);

            if (isP2 && manager.trashSwarm != null) manager.trashSwarm.HandPullSeconds = 0f;
        }

        private static Renderer AttachPalmCoreGlow(Transform handRoot)
        {
            Shader unlit = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Standard");
            Material mat = new Material(unlit);
            Color c = new Color(0.24f, 0.92f, 1.0f);
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", c);
            mat.color = c;

            GameObject go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            Destroy(go.GetComponent<Collider>());
            go.name = "Palm_EvoCoreGlow";
            go.transform.SetParent(handRoot, false);
            go.transform.localPosition = new Vector3(0f, -0.032f, 0.050f);
            go.transform.localScale = new Vector3(0.088f, 0.024f, 0.088f);
            var r = go.GetComponent<Renderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            go.SetActive(false);
            return r;
        }

        private static void UpdatePalmCoreGlow(Renderer r, bool show, int evoTier)
        {
            if (r == null) return;
            if (r.gameObject.activeSelf != show) r.gameObject.SetActive(show);
            if (!show) return;

            Color c = evoTier >= 4 ? new Color(1.0f, 0.84f, 0.22f)
                : evoTier >= 3 ? new Color(0.72f, 0.36f, 1.0f)
                : new Color(0.22f, 0.92f, 1.0f);
            float pulse = 0.85f + 0.15f * Mathf.Sin(Time.time * 7.5f);
            Color pc = c * pulse;
            var mat = r.sharedMaterial;
            if (mat != null)
            {
                if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", pc);
                mat.color = pc;
            }
        }

        private void UpdateCameraEffects()
        {
            if (_cam == null) return;
            int st = manager.StenchStage;
            // v1.2: 방(7.2×6.0m)과 마당 왕복 동선이 한눈에 들어오도록 기본 화각을 72°로 넓힘
            float baseFov = manager.IsAdrenalineZone ? 77f : (manager.HasFeverEngine && manager.IsFeverHot) ? 75f : 72f;
            float targetFov = st == 4 ? 62f : st == 3 ? 66f : st == 2 ? 69f : baseFov;
            _cam.fieldOfView = Mathf.Lerp(_cam.fieldOfView, targetFov, 4.5f * Time.deltaTime);
        }

        private Vector2 HandleMovementAndLook()
        {
            float mx = 0f, mz = 0f;
            Vector2 lookDelta = Vector2.zero;
            bool toggleFlash = false, jumpDown = false, crouchHold = false, crouchToggle = false;
            bool lmbHeldNow = false;

#if ENABLE_INPUT_SYSTEM
            var kb = Keyboard.current;
            var mouse = Mouse.current;
            if (kb != null)
            {
                if (kb.wKey.isPressed) mz += 1f;
                if (kb.sKey.isPressed) mz -= 1f;
                if (kb.dKey.isPressed) mx += 1f;
                if (kb.aKey.isPressed) mx -= 1f;
                if (kb.spaceKey.wasPressedThisFrame) jumpDown = true;
                if (kb.leftCtrlKey.isPressed) crouchHold = true;
                if (kb.cKey.wasPressedThisFrame) crouchToggle = true;
                if (kb.tKey.wasPressedThisFrame) toggleFlash = true;
                if (kb.hKey.wasPressedThisFrame) ShowHelp = !ShowHelp;
                if (!GamePrototypeManager.UiCursorFree)
                {
                    if (kb.digit1Key.wasPressedThisFrame) manager.SetToolSlot(false);
                    else if (kb.digit2Key.wasPressedThisFrame) manager.SetToolSlot(true);
                }
            }
            if (mouse != null && Cursor.lockState == CursorLockMode.Locked)
            {
                lookDelta = mouse.delta.ReadValue();
                lmbHeldNow = mouse.leftButton.isPressed;
            }
#else
            mx = Input.GetAxis("Horizontal");
            mz = Input.GetAxis("Vertical");
            if (Cursor.lockState == CursorLockMode.Locked)
            {
                lookDelta = new Vector2(Input.GetAxis("Mouse X") * 12f, Input.GetAxis("Mouse Y") * 12f);
                lmbHeldNow = Input.GetMouseButton(0);
            }
            if (Input.GetKeyDown(KeyCode.Space)) jumpDown = true;
            if (Input.GetKey(KeyCode.LeftControl)) crouchHold = true;
            if (Input.GetKeyDown(KeyCode.C)) crouchToggle = true;
            if (Input.GetKeyDown(KeyCode.T)) toggleFlash = true;
            if (Input.GetKeyDown(KeyCode.H)) ShowHelp = !ShowHelp;
            if (!GamePrototypeManager.UiCursorFree)
            {
                if (Input.GetKeyDown(KeyCode.Alpha1)) manager.SetToolSlot(false);
                else if (Input.GetKeyDown(KeyCode.Alpha2)) manager.SetToolSlot(true);
            }
#endif

            // [v2.0] [C] 토글 / [LeftCtrl] 홀드 앉기 — 침대·의자·책상 밑 청소!
            if (crouchToggle) _isCrouching = !_isCrouching;
            bool wantCrouch = _isCrouching || crouchHold;
            if (!_camInit && cameraTransform != null)
            {
                _camInit = true;
                _camStandLocalY = cameraTransform.localPosition.y;
                if (_cc != null) { _ccStandHeight = _cc.height; _ccStandCenterY = _cc.center.y; }
            }
            if (cameraTransform != null)
            {
                float targetCamY = wantCrouch ? Mathf.Max(0.62f, _camStandLocalY * 0.48f) : _camStandLocalY;
                Vector3 lp = cameraTransform.localPosition;
                lp.y = Mathf.Lerp(lp.y, targetCamY, 12f * Time.deltaTime);
                cameraTransform.localPosition = lp;
            }
            if (_cc != null)
            {
                float targetH = wantCrouch ? 1.05f : _ccStandHeight;
                float targetCy = wantCrouch ? 0.525f : _ccStandCenterY;
                _cc.height = Mathf.Lerp(_cc.height, targetH, 12f * Time.deltaTime);
                Vector3 ccC = _cc.center;
                ccC.y = Mathf.Lerp(ccC.y, targetCy, 12f * Time.deltaTime);
                _cc.center = ccC;
            }

            if (toggleFlash && flashlight != null) flashlight.enabled = !flashlight.enabled;

            // v1.1.2: Phase 2 걸레질(얼룩을 실제로 닦는 중)에 LMB를 쥐고 있으면 시점은 고정(!) — 멀미 방지.
            // 마우스 이동은 카메라가 아니라 걸레 닦기 파워/모션에만 쓰인다 (LMB를 떼면 즉시 정상 회전).
            // 닦을 얼룩이 없을 때는 LMB를 쥐고 걸어다녀도 시점이 돌아간다(Phase 1 습관 보호).
            bool mopCameraLock = lmbHeldNow && manager.Phase == GamePhase.Phase2_FloorMopping &&
                                 (AimIsStain || _scrubMotionWeight > 0.01f);
            Vector2 cameraLook = mopCameraLock ? Vector2.zero : lookDelta;

            float activeSens = manager.MouseSensitivity;
            float sens = (_scrubMotionWeight > 0.2f) ? activeSens * 0.55f : activeSens;
            transform.Rotate(Vector3.up * (cameraLook.x * sens));
            if (cameraTransform != null)
            {
                _pitch = Mathf.Clamp(_pitch - cameraLook.y * sens, -82f, 82f);
                float coughOffset = manager.CoughKick01 * 2.6f;
                cameraTransform.localRotation = Quaternion.Euler(Mathf.Clamp(_pitch + coughOffset, -84f, 84f), 0f, 0f);
            }

            float dt = Mathf.Min(Time.deltaTime, 0.05f); // 프레임 드랍 시 벽 뚫고 순간이동(터널링) 방지
            if (_cc.isGrounded)
            {
                if (_verticalVel < 0f) _verticalVel = -2.0f;
                if (jumpDown) _verticalVel = Mathf.Sqrt(2f * Mathf.Abs(gravity) * jumpHeight);
            }
            else
            {
                _verticalVel += gravity * dt;
            }

            float speed = baseMoveSpeed * manager.MoveSpeedTotalMult;
            Vector3 horiz = (transform.right * mx + transform.forward * mz).normalized * speed;
            Vector3 move = new Vector3(horiz.x, _verticalVel, horiz.z);
            _cc.Move(move * dt);

            if (transform.position.y < -1.2f && manager.playerSpawnPoint != null)
            {
                TeleportTo(manager.playerSpawnPoint.position + Vector3.up * 0.2f, manager.playerSpawnPoint.rotation);
            }

            return lookDelta;
        }

        private void HandleInteraction(Vector2 mouseDelta)
        {
            if (_punchCooldown > 0f) _punchCooldown -= Time.deltaTime;
            if (_scrubSoundCooldown > 0f) _scrubSoundCooldown -= Time.deltaTime;
            if (_binHintCooldown > 0f) _binHintCooldown -= Time.deltaTime;

            ClearHighlight(false);
            AimIsPile = false;
            AimIsSwarmNear = false;
            AimIsStain = false;
            AimDoor = null;
            AimTreasure = null;
            AimCctv = null;
            TreasureInteract = false;
            NeedMouseShakeHint = false;
            AimProgress01 = -1f;
            _scrubMotionWeight = Mathf.MoveTowards(_scrubMotionWeight, 0f, 6f * Time.deltaTime);
            _scrubSway = Vector2.Lerp(_scrubSway, Vector2.zero, 8f * Time.deltaTime);

            if (cameraTransform == null || Cursor.lockState != CursorLockMode.Locked)
            {
                ClearSwarmSelection();
                if (manager.trashSwarm != null) manager.trashSwarm.SetCursorRing(false, Vector3.zero, 0f);
                return;
            }

            bool lmbHeld = false, lmbDown = false, rmbDown = false, rmbHeld = false, fDown = false, rDown = false, qDown = false, gDown = false;
#if ENABLE_INPUT_SYSTEM
            var mouse = Mouse.current;
            var kb = Keyboard.current;
            if (mouse != null)
            {
                lmbHeld = mouse.leftButton.isPressed;
                lmbDown = mouse.leftButton.wasPressedThisFrame;
                rmbDown = mouse.rightButton.wasPressedThisFrame;
                rmbHeld = mouse.rightButton.isPressed;
            }
            if (kb != null)
            {
                fDown = kb.fKey.wasPressedThisFrame;
                rDown = kb.rKey.wasPressedThisFrame;
                qDown = kb.qKey.wasPressedThisFrame;
                gDown = kb.gKey.wasPressedThisFrame;
            }
#else
            lmbHeld = Input.GetMouseButton(0);
            lmbDown = Input.GetMouseButtonDown(0);
            rmbDown = Input.GetMouseButtonDown(1);
            rmbHeld = Input.GetMouseButton(1);
            fDown = Input.GetKeyDown(KeyCode.F);
            rDown = Input.GetKeyDown(KeyCode.R);
            qDown = Input.GetKeyDown(KeyCode.Q);
            gDown = Input.GetKeyDown(KeyCode.G);
#endif

            Ray aimRay = new Ray(cameraTransform.position, cameraTransform.forward);
            float floorPlaneY = Mathf.Max(0f, Mathf.Round(transform.position.y * 10f) / 10f);
            if (floorPlaneY < 1.2f) floorPlaneY = 0f;
            else if (floorPlaneY < 4.5f) floorPlaneY = 3.11f;
            else floorPlaneY = 6.11f;
            float planeT = aimRay.direction.y < -0.02f ? (floorPlaneY - aimRay.origin.y) / aimRay.direction.y : -1f;

            CleanableTarget hitPile = null;
            CleanableTarget hitStain = null;
            InteractiveDoor hitDoor = null;
            TreasureTarget hitTreasure = null;
            SecurityCameraController hitCctv = null;
            bool blockedByDoor = false;
            float blockerDist = float.MaxValue;

            // [v1.9] 수평(XZ) 거리 기준 사거리 + 3D 레이 길이 여유!
            float maxReach = manager.PickupReach;
            float rayMax = Mathf.Max(4.8f, maxReach + 2.2f);
            RaycastHit[] hits = Physics.RaycastAll(aimRay, rayMax);
            Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));

            foreach (var h in hits)
            {
                if (h.collider.GetComponentInParent<FirstPersonCleanerController>() != null) continue;

                var door = h.collider.GetComponentInParent<InteractiveDoor>();
                if (door != null)
                {
                    if (hitDoor == null && h.distance <= 3.1f) hitDoor = door;
                    if (!door.IsOpen)
                    {
                        blockedByDoor = true;
                        if (h.distance < blockerDist) blockerDist = h.distance;
                        break;
                    }
                    continue;
                }

                var tt = h.collider.GetComponentInParent<TreasureTarget>();
                if (tt != null && tt.State == TreasureState.HiddenInRoom && h.distance <= 3.4f)
                {
                    if (hitTreasure == null) hitTreasure = tt;
                    continue;
                }

                var cctv = h.collider.GetComponentInParent<SecurityCameraController>();
                if (cctv != null && !cctv.IsBlinded && h.distance <= 4.8f)
                {
                    if (hitCctv == null) hitCctv = cctv;
                    continue;
                }

                var c = h.collider.GetComponentInParent<CleanableTarget>();
                if (c != null && !c.IsCleaned)
                {
                    if (c.kind == CleanableKind.TrashPile && hitPile == null) hitPile = c;
                    else if (c.kind == CleanableKind.FloorStain && hitStain == null) hitStain = c;
                    continue;
                }

                // [v3.2] 오직 벽·파티션·천장 같은 구조물만 시선 차단! 침대·책상·의자·옷장·냉장고 등 가구는 절대 차단하지 않음!
                string hName = h.collider.name;
                bool isWallOrStructure =
                    hName.IndexOf("Wall", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    hName.IndexOf("Partition", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    hName.IndexOf("Ceiling", StringComparison.OrdinalIgnoreCase) >= 0;
                if (isWallOrStructure && h.distance < blockerDist) blockerDist = h.distance;
            }

            Vector3 aimPoint = Vector3.zero;
            bool hasAimPoint = false;
            // [v1.9] 1순위: 시선 레이가 3D 쓰레기 더미 표면을 스치면 그 쓰레기 높이에 바로 락온!
            if (manager.trashSwarm != null && !blockedByDoor &&
                manager.trashSwarm.TryGetRayTrashHit(aimRay, maxReach, Mathf.Max(0.24f, manager.SweepRadius * 0.45f), out Vector3 trashHitPt))
            {
                float td = Vector3.Distance(cameraTransform.position, trashHitPt);
                if (td < blockerDist - 0.03f)
                {
                    aimPoint = trashHitPt;
                    hasAimPoint = true;
                }
            }
            // 2순위: 바닥 평면 교차점 (수평 거리 maxReach 이내!)
            if (!hasAimPoint && planeT > 0.05f)
            {
                float useT = Mathf.Min(planeT, blockerDist - 0.05f);
                if (useT > 0.18f)
                {
                    Vector3 pt = aimRay.GetPoint(useT);
                    pt.y = floorPlaneY;
                    Vector2 hDelta = new Vector2(pt.x - transform.position.x, pt.z - transform.position.z);
                    if (hDelta.magnitude <= maxReach)
                    {
                        aimPoint = pt;
                        hasAimPoint = true;
                    }
                }
            }

            if (manager.trashSwarm != null)
            {
                bool showRing = hasAimPoint && manager.Phase == GamePhase.Phase1_TrashRemoval;
                manager.trashSwarm.SetCursorRing(showRing, aimPoint, manager.SweepRadius);
            }

            // ===== 트럭 1:1 정산 구역 =====
            SettlementZoneActive = manager.IsPlayerInTruckSettleZone(transform.position);
            SettlementReadyCount = manager.CollectingCount;

            // 1) [F] 현관문 열기/닫기
            if (hitDoor != null)
            {
                _lastDoor = hitDoor;
                hitDoor.SetHighlighted(true);
                AimDoor = hitDoor;
                if (fDown) { hitDoor.ToggleDoor(manager.sfx); return; }
            }

            if (blockedByDoor) { ClearSwarmSelection(); return; }

            // 1.5) [v2.5] 보물 = 화면 멈춤 없는 실시간 선택!
            //   [R] 또는 우클릭 0.35초 홀드 = 주머니(미정산 장물) / [F] = 안전 반환 / 그냥 두면 10초 뒤 자동 반환
            if (hitTreasure != null)
            {
                _lastTreasure = hitTreasure;
                hitTreasure.SetHighlighted(true);
                AimTreasure = hitTreasure;
                TreasureInteract = true;

                if (rmbHeld)
                {
                    _treasureHoldTimer += Time.deltaTime;
                    TreasureHold01 = Mathf.Clamp01(_treasureHoldTimer / TreasureHoldSeconds);
                }
                else
                {
                    _treasureHoldTimer = 0f;
                    TreasureHold01 = 0f;
                }

                if (fDown)
                {
                    _treasureHoldTimer = 0f;
                    TreasureHold01 = 0f;
                    manager.ReturnTreasureSafely(hitTreasure);
                    return;
                }
                if (rDown || _treasureHoldTimer >= TreasureHoldSeconds)
                {
                    _treasureHoldTimer = 0f;
                    TreasureHold01 = 0f;
                    float exposure = manager.CameraExposureAt(hitTreasure.transform.position);
                    manager.BagTreasure(hitTreasure, exposure);
                    return;
                }
            }
            else
            {
                _treasureHoldTimer = 0f;
                TreasureHold01 = 0f;
            }

            if (rmbDown)
            {
                if (SettlementZoneActive && manager.CollectingCount > 0)
                {
                    Vector3 origin = manager.GetLowRightPourOrigin();
                    if (manager.SettleBinAtTruck(origin, false))
                    {
                        _grabSwingTimer = 0.22f;
                    }
                    return;
                }
                if (manager.CollectingCount > 0 && !SettlementZoneActive && _binHintCooldown <= 0f)
                {
                    _binHintCooldown = 1.6f;
                    manager.ShowToast(manager.VehicleHasRemoteSettle
                        ? $"자동 정산 대기 ({manager.RemoteSettleFill01 * 100f:0}%)"
                        : manager.VehicleHasPorchSettle ? "현관 앞 자동 정산"
                            : manager.VehicleHasYardSuction ? "마당 진입 시 자동 정산"
                                : $"수거통 {manager.CollectingCount}개 · 차량에서 [RMB] 정산");
                }
            }

            bool binBlocked = manager.IsBinFull;

            float workMult = Mathf.Max(0.35f, manager.StenchWorkSpeedMult);

            // ===== PHASE 1 =====
            if (manager.Phase == GamePhase.Phase1_TrashRemoval)
            {
                if (hitPile != null && Vector3.Distance(cameraTransform.position, hitPile.transform.position) <= 4.0f)
                {
                    _lastTarget = hitPile;
                    hitPile.SetHighlighted(true);
                    AimIsPile = true;
                    AimProgress01 = hitPile.CleanProgress01;
                    AimPileHp01 = hitPile.HpRatio01;

                    if (lmbDown && _punchCooldown <= 0f)
                    {
                        _punchCooldown = 0.12f;
                        _punchTimer = 0.15f;
                        float dmg = manager.RollFistDamage(out bool fistCrit);
                        if (hitPile.ApplyCleanDamage(dmg, null)) manager.OnBigPileBurst(hitPile);
                        else manager.sfx.PlayScrub();
                        if (fistCrit) manager.SpawnFloatingText(hitPile.transform.position + Vector3.up * 0.9f,
                            $"CRIT ×{manager.FistCritMult:0.0}!", new Color(1f, 0.62f, 0.24f), 0.8f);
                        ClearSwarmSelection();
                        return;
                    }
                }

                // [v3.0] 자율 청소 드론 편대는 주무기(그랩팩)를 대체하지 않고, 로청처럼 상시 독립 보조 유닛으로 작동!
                TickAutonomousDrone(floorPlaneY);

                // [v3.3] 액티브 스킬 2종 ([Q] 자력 오버로드 18초 / [G] 천수관음 폭주 25초) + 패시브 오버히트 갱신!
                float dt = Time.deltaTime;
                if (_procSkillCooldown > 0f) _procSkillCooldown = Mathf.Max(0f, _procSkillCooldown - dt);
                if (_activeMagnetCd > 0f) _activeMagnetCd = Mathf.Max(0f, _activeMagnetCd - dt);
                if (_activeCloneCd > 0f) _activeCloneCd = Mathf.Max(0f, _activeCloneCd - dt);
                manager.OverheatActive = _handGrabCombo >= 10;

                Vector3 skillAimPt = hasAimPoint ? aimPoint : (cameraTransform.position + cameraTransform.forward * 2.4f);
                if (qDown && manager.HasActiveMagnet && _activeMagnetCd <= 0f)
                {
                    _activeMagnetCd = 18f;
                    _activeMagnetDur = 3.0f;
                    _activeMagnetTick = 0f;
                    _activeMagnetPos = skillAimPt;
                    if (_catalysts != null) _catalysts.SpawnVortexZone(_activeMagnetPos, 3.0f);
                    if (manager.sfx != null) manager.sfx.PlayUpgrade();
                    manager.SpawnFloatingText(_activeMagnetPos + Vector3.up * 0.5f, "🧲 [Q] 자력 오버로드!", new Color(0.84f, 0.36f, 1f), 1.25f);
                }
                if (gDown && manager.HasActiveCloneRush && _activeCloneCd <= 0f)
                {
                    _activeCloneCd = 25f;
                    _activeCloneDur = 5.0f;
                    if (manager.sfx != null) manager.sfx.PlayFanfare();
                    manager.SpawnFloatingText(skillAimPt + Vector3.up * 0.5f, "★ [G] 천수관음 폭주!", new Color(1f, 0.86f, 0.22f), 1.30f);
                }

                if (_activeMagnetDur > 0f && manager.trashSwarm != null)
                {
                    _activeMagnetDur -= dt;
                    _activeMagnetTick -= dt;
                    if (_activeMagnetTick <= 0f)
                    {
                        _activeMagnetTick = 0.35f;
                        manager.trashSwarm.MagnetPullAround(_activeMagnetPos, 4.8f, 24);
                    }
                    if (_activeMagnetDur <= 0f)
                    {
                        // 종료 피니시: 한 점에 뭉친 쓰레기를 한 방에 낚아챔!
                        Vector3 dPos = _suckTarget != null ? _suckTarget.position : transform.position;
                        int burst = manager.trashSwarm.CollectBurstAround(_activeMagnetPos, 2.6f, 25, dPos, true, null);
                        if (_grabFx != null) _grabFx.SpawnGrabBurst(_activeMagnetPos, true, 12, true, true);
                        if (manager.sfx != null) manager.sfx.PlayBigBurst();
                        if (burst > 0) manager.SpawnFloatingText(_activeMagnetPos + Vector3.up * 0.45f, $"🧲 자력 피니시 +{burst}!", new Color(0.92f, 0.52f, 1f), 1.15f);
                    }
                }
                if (_activeCloneDur > 0f) _activeCloneDur = Mathf.Max(0f, _activeCloneDur - dt);

                _hasReachTarget = false;
                if (manager.trashSwarm != null && hasAimPoint && !binBlocked)
                {
                    float r = manager.SweepRadius;
                    int grabLimit = manager.AutoGrabPerTick;
                    manager.trashSwarm.UpdateHoverSelection(true, lmbHeld, aimPoint, r, grabLimit, cameraTransform.position, cameraTransform.forward);
                    AimIsSwarmNear = manager.trashSwarm.HoveredCount > 0;

                    if (AimIsSwarmNear && manager.trashSwarm.TryGetPrimaryTargetPos(out Vector3 targetWorld))
                    {
                        _lastTargetWorldPos = targetWorld;
                        Vector3 localT = cameraTransform.InverseTransformPoint(targetWorld);
                        float dist = localT.magnitude;
                        if (dist > 1.30f) localT = localT.normalized * 1.30f;
                        localT.x = Mathf.Clamp(localT.x, -0.62f, 0.62f);
                        localT.y = Mathf.Clamp(localT.y + 0.05f, -0.80f, 0.16f);
                        localT.z = Mathf.Clamp(localT.z - 0.06f, 0.34f, 1.30f);
                        _reachTargetLocal = localT;
                        _hasReachTarget = true;
                    }

                    EnsureSuckTarget();
                    Transform dest = _suckTarget != null ? _suckTarget : rightToolPivot;

                    // [v3.0] 그랩팩 단일 주무기: 항상 회수 구간 길이에 맞춰 쓰레기가 손과 함께 끌려온다!
                    if (manager.trashSwarm != null)
                    {
                        manager.trashSwarm.HandPullSeconds = ManagerGrabCycleSeconds * GrabPhasePullEnd;
                    }

                    int picked = manager.trashSwarm.TickHoldChargeAndPull(
                        lmbHeld && AimIsSwarmNear,
                        Time.deltaTime,
                        manager.EffectiveHoldDuration,
                        dest,
                        manager.CritChance + manager.OverheatCritBonus,
                        manager.ChainChance,
                        manager.ChainExtraCount,
                        out bool didCrit,
                        out bool didChain,
                        out Vector3 fxPos);

                    if (lmbHeld && AimIsSwarmNear)
                    {
                        _isHoldingTrashNow = true;
                        float charge01 = manager.trashSwarm.MaxSelectedCharge01;
                        if (charge01 > 0.01f) AimProgress01 = charge01;
                    }

                    // [v3.3] 다중 복제 그랩팩 러쉬 (일반 + [G] 천수관음 폭주 12손 2배속 지원!)
                    if (_cloneRush != null)
                    {
                        _cloneRush.TickRush(manager, _grabFx, _catalysts, aimPoint, dest.position, lmbHeld && AimIsSwarmNear, Time.deltaTime, _activeCloneDur > 0f);
                    }

                    if (didCrit) manager.SpawnFloatingText(fxPos + Vector3.up * 0.25f, "CRIT ×2!", new Color(1f, 0.88f, 0.22f), 0.9f);
                    if (didChain) manager.SpawnFloatingText(fxPos + Vector3.up * 0.45f, "CHAIN!", new Color(1f, 0.56f, 0.22f), 0.9f);

                    if (picked > 0 && _punchTimer <= 0f)
                    {
                        // [v3.3] 필드 특수 아이템 기폭 + 무기 확률 스킬 5종(내부 쿨타임 0.40초)
                        if (_catalysts != null) _catalysts.TryDetonateNear(fxPos, 0.95f, dest.position);
                        TryTriggerGrabProcSkills(fxPos, dest.position);

                        // [v2.6] 움켜쥔 순간이 곧 회수 시작! 시계를 0(당기기 시작)으로 되돌려
                        // 손이 주먹을 유지한 채 쓰레기를 끌고 런처로 돌아온다.
                        _grabFirstCycle = false;
                        _grabClock = 0f;

                        // [v3.1] 양손 모드에서도 항상 오른손 ↔ 왼손 1:1 교차 발사! (동시 발사 제거)
                        _handGrabCombo = _handComboTimer > 0f ? (_handGrabCombo + 1) : 1;
                        _handComboTimer = 2.4f;
                        bool leftActive = _leftPivot != null && _fistLeftCopy != null && _fistLeftCopy.activeSelf;
                        bool usedRight = !leftActive || _activeHandRight;

                        if (_grabFx != null)
                        {
                            _grabFx.SpawnGrabBurst(fxPos, usedRight, _handGrabCombo, didCrit, didChain);
                        }
                        if (manager.sfx != null) manager.sfx.PlayGrabSnap(_handGrabCombo);

                        if (usedRight) _rightLauncherKick = 0.60f;
                        else _leftLauncherKick = 0.60f;

                        if (_handGrabCombo >= 5 && _handGrabCombo % 5 == 0)
                        {
                            Color cCol = GrabPackFxController.GetComboColor(usedRight, _handGrabCombo, true);
                            manager.SpawnFloatingText(fxPos + Vector3.up * 0.34f, $"{_handGrabCombo} COMBO!", cCol, 0.85f);
                        }

                        if (manager.HasTwoHand)
                            _activeHandRight = !_activeHandRight;
                        _pullBackTimer = 0f;
                        _grabSwingTimer = 0f;

                        // 움켜쥔 순간의 짧은 "탁" — 굼뜬 초반(사이클이 긴 단계)에만 손맛을 보태고,
                        // 후반처럼 초당 여러 개를 쓸어담을 때는 화면이 계속 떨리지 않게 생략한다.
                        if (_grabShakeCooldown <= 0f && manager.EffectiveHoldDuration >= 0.30f)
                        {
                            _grabShakeCooldown = 0.16f;
                            AddCameraShake(0.0055f, 0.09f);
                        }
                    }
                }
                else
                {
                    ClearSwarmSelection();
                    if (_cloneRush != null)
                    {
                        Vector3 fallbackPt = cameraTransform.position + cameraTransform.forward * 2.2f;
                        _cloneRush.TickRush(manager, _grabFx, _catalysts, fallbackPt, transform.position, false, Time.deltaTime, _activeCloneDur > 0f);
                    }
                }
            }
            // ===== PHASE 2: 밀대/걸레 바닥 닦기 & CCTV 거품 무력화 =====
            else if (manager.Phase == GamePhase.Phase2_FloorMopping)
            {
                ClearSwarmSelection();
                if (hitCctv != null)
                {
                    AimCctv = hitCctv;
                    if (lmbHeld)
                    {
                        _scrubMotionWeight = 1f;
                        _scrubPhase += 10f * Time.deltaTime;
                        if (_scrubSoundCooldown <= 0f) { _scrubSoundCooldown = 0.16f; manager.sfx.PlayScrub(); }
                        if (hitCctv.ApplyFoamSpray(Time.deltaTime, 25f))
                        {
                            manager.ShowToast("★ CCTV 거품 무력화! (25초간 시야 차단)");
                            manager.sfx.PlayChime();
                        }
                    }
                    return;
                }
                if (hitStain != null)
                {
                    _lastTarget = hitStain;
                    hitStain.SetHighlighted(true);
                    AimIsStain = true;
                    AimProgress01 = hitStain.CleanProgress01;

                    if (lmbHeld)
                    {
                        float shake = mouseDelta.magnitude;
                        if (shake < 1.8f) NeedMouseShakeHint = true;

                        // v1.1.2: 꾹 누르고만 있어도 기본 속도로 닦이고, 마우스를 흔들면 가속(보너스).
                        float power = (BaseScrubPower + Mathf.Min(shake, 50f) * 0.145f) * manager.ScrubSpeedMult * workMult;
                        _scrubMotionWeight = 1f;
                        _scrubPhase += (6f + Mathf.Min(shake, 32f) * 0.9f) * Time.deltaTime;
                        _scrubSway = Vector2.Lerp(_scrubSway, Vector2.ClampMagnitude(mouseDelta, 40f), 12f * Time.deltaTime);
                        if (_scrubSoundCooldown <= 0f) { _scrubSoundCooldown = 0.18f; manager.sfx.PlayScrub(); }
                        if (hitStain.ApplyCleanDamage(power * Time.deltaTime, null)) manager.OnStainCleaned(hitStain);
                    }
                }
            }
        }

        // ===== [v2.6] 그랩팩(Poppy Playtime) 손 모션 타임라인 =====
        //  한 주기 길이 = 수거 1회 시간(manager.EffectiveHoldDuration, 업그레이드로 1.00s → 0.26s).
        //  주기를 이 시간에 정확히 묶어야 '손가락이 확 조여지는 순간'에 쓰레기가 딸려온다.
        //
        //  0.00~0.24  회수 : 줄이 팽팽하게 버티다 확 당겨져 런처로 쏙 (주먹 유지, 무게에 처지며 흔들림)
        //  0.24~0.40  발사 : 살짝 되감겼다 튕겨 나가며 감속, 손가락이 풀리기 시작
        //  0.40~0.58  도착 : 손목이 쓰레기 쪽으로 숙으며 손바닥을 활짝 편다(탁 착지 반동)
        //  0.58~0.70  겨냥 : 펼친 손바닥을 쓰레기 위에 얹고 미세하게 호버링
        //  0.70~0.88  움켜쥐기 : 살짝 눌러 닿고 다섯 손가락을 확 조인다
        //  0.88~1.00  그립 : 꽉 깨물고 장력을 걸어 당길 준비
        //  (기존 g1/g2/g3 정지 텀은 삭제 — 모든 구간이 곡선으로 이어져 끊김이 없다)
        private const float GrabPhasePullEnd = 0.24f;
        private const float GrabPhaseLaunchEnd = 0.40f;
        private const float GrabPhaseOpenEnd = 0.58f;
        private const float GrabPhaseHoverEnd = 0.70f;
        private const float GrabPhaseClenchEnd = 0.88f;

        /// <summary>그랩팩 한 주기 길이(초). 수거 1회 시간을 그대로 쓰되 눈에 보이는 최소/최대를 둔다.</summary>
        private float ManagerGrabCycleSeconds => Mathf.Clamp(manager.EffectiveHoldDuration, 0.26f, 1.90f);

        private struct GrabPackMotion
        {
            public float reach01;    // 0 = 런처 앞 대기, 1 = 쓰레기 앞
            public float open01;     // -0.12 = 꽉 깨문 주먹, 0 = 주먹, 1 = 활짝 편 손바닥
            public float dip01;      // 눌러 쥐는 무게
            public float tension01;  // 회수 장력(떨림/반동)
            public float pitchDeg;   // 손목 피치 (음수 = 손바닥이 앞·아래를 봄)
            public float rollDeg;    // 손목 롤
        }

        /// <summary>
        /// [v2.6] 그랩팩 모션 한 프레임 평가. p = 0~1 주기 위치.
        /// palmTiltDeg = 손바닥이 쓰레기를 마주보게 숙여야 하는 각도(음수), side = 오른손 +1 / 왼손 -1.
        /// </summary>
        private static GrabPackMotion EvaluateGrabPackMotion(float p, float palmTiltDeg, float side)
        {
            GrabPackMotion m = new GrabPackMotion();
            p = Mathf.Repeat(p, 1f);

            // ── 1) 회수: 장력 → 확 당김 → 런처로 쏙
            if (p < GrabPhasePullEnd)
            {
                float u = p / GrabPhasePullEnd;

                float yank = Mathf.Clamp01((u - 0.28f) / 0.72f);
                float ease = yank * yank * (3f - 2f * yank);
                m.reach01 = Mathf.Lerp(0.97f, 0f, ease) - 0.04f * Mathf.Sin(u * Mathf.PI);
                m.open01 = Mathf.Lerp(-0.10f, -0.05f, ease);
                m.dip01 = Mathf.Lerp(0.72f, 0f, ease);
                m.tension01 = Mathf.Sin(Mathf.Clamp01(u / 0.55f) * Mathf.PI * 0.5f) * (1f - ease);
                // 직전 '그립' 자세(장력 1.08배 숙임)에서 끊김 없이 이어지도록 시작 각을 맞춘다
                m.pitchDeg = palmTiltDeg * Mathf.Lerp(1.08f, 0.30f, ease);
                m.rollDeg = -side * 8f * (1f - ease) + side * 7f * m.tension01;
                return m;
            }

            // ── 2) 발사: 되감김 → 튕겨 나가며 감속, 손가락이 풀리기 시작
            if (p < GrabPhaseLaunchEnd)
            {
                float u = (p - GrabPhasePullEnd) / (GrabPhaseLaunchEnd - GrabPhasePullEnd);
                float recoil = -0.075f * Mathf.Sin(Mathf.Clamp01(u / 0.18f) * Mathf.PI);
                float shotT = Mathf.Clamp01((u - 0.05f) / 0.95f);
                float ease = 1f - Mathf.Pow(1f - shotT, 1.55f);
                m.reach01 = recoil * (1f - shotT) * (1f - shotT) + ease;
                m.open01 = Mathf.Lerp(-0.05f, 0.72f, ease);
                m.dip01 = 0f;
                m.tension01 = Mathf.Clamp01(1f - u * 2.5f);
                m.pitchDeg = palmTiltDeg * (0.30f + 0.70f * ease);
                m.rollDeg = -side * 3f * ease;
                return m;
            }

            // ── 3) 도착: 손목이 숙으며 손바닥을 활짝 편다 (탁 착지 반동)
            if (p < GrabPhaseOpenEnd)
            {
                float u = (p - GrabPhaseLaunchEnd) / (GrabPhaseOpenEnd - GrabPhaseLaunchEnd);
                float settle = Mathf.Sin(u * Mathf.PI * 2.2f) * Mathf.Exp(-u * 4.2f) * 0.030f;
                m.reach01 = 1f + settle;
                m.open01 = Mathf.Lerp(0.72f, 1.10f, Mathf.Sin(u * Mathf.PI * 0.5f));
                m.dip01 = 0.10f * Mathf.Sin(u * Mathf.PI * 0.5f);   // 손바닥이 공기를 눌러 내려앉는 무게
                m.tension01 = 0f;
                m.pitchDeg = palmTiltDeg * (1f + 0.05f * Mathf.Sin(u * Mathf.PI));
                m.rollDeg = -side * (3f + 5f * u);
                return m;
            }

            // ── 4) 겨냥: 활짝 편 손바닥을 쓰레기 위에 얹고 미세 호버링
            if (p < GrabPhaseHoverEnd)
            {
                float u = (p - GrabPhaseOpenEnd) / (GrabPhaseHoverEnd - GrabPhaseOpenEnd);
                m.reach01 = 1f + 0.010f * u;
                m.open01 = Mathf.Lerp(1.10f, 1.03f, u);       // 부채가 살짝 가라앉으며 자리를 잡는다
                m.dip01 = Mathf.Lerp(0.10f, 0.06f, u);
                m.tension01 = 0f;
                m.pitchDeg = palmTiltDeg;
                m.rollDeg = -side * 8f;
                return m;
            }

            // ── 5) 움켜쥐기: 초반엔 벌린 채, 끝에서 확 조인다
            if (p < GrabPhaseClenchEnd)
            {
                float u = (p - GrabPhaseHoverEnd) / (GrabPhaseClenchEnd - GrabPhaseHoverEnd);
                float press = u * u;
                m.reach01 = 1.01f + 0.022f * press;
                m.open01 = 1.03f - 1.09f * Mathf.Pow(u, 1.6f);
                m.dip01 = Mathf.Lerp(0.06f, 1f, Mathf.Sin(u * Mathf.PI * 0.5f));
                m.tension01 = 0f;
                m.pitchDeg = palmTiltDeg * (1f + 0.18f * press);
                m.rollDeg = -side * 8f;
                return m;
            }

            // ── 6) 그립: 꽉 깨물고 장력을 걸어 당길 준비
            {
                float w = (p - GrabPhaseClenchEnd) / (1f - GrabPhaseClenchEnd);
                m.reach01 = 1.032f - 0.060f * w;
                m.open01 = -0.06f - 0.045f * w;
                m.dip01 = 1f - 0.30f * w;
                m.tension01 = w;
                m.pitchDeg = palmTiltDeg * (1.18f - 0.10f * w);
                m.rollDeg = -side * 8f;
                return m;
            }
        }

        private void AnimateHands()
        {
            if (rightToolPivot == null) return;
            Vector3 targetPos = _rightBasePos;
            Quaternion targetRot = _rightBaseRot;
            bool leftShown = _leftPivot != null && _fistLeftCopy != null && _fistLeftCopy.activeSelf;
            Vector3 leftHome = new Vector3(-_rightBasePos.x, _rightBasePos.y, _rightBasePos.z);
            Vector3 leftPos = leftShown ? new Vector3(-_rightBasePos.x, _rightBasePos.y - 0.05f, _rightBasePos.z) : Vector3.zero;
            Quaternion leftRot = _rightBaseRot;
            float rightOpen01 = 0f;
            float leftOpen01 = 0f;
            bool directRightGrab = false;
            bool directLeftGrab = false;

            // v1.2: 진공 단계에서만 노즐 앞 소용돌이가 보이도록 (차징이 오를수록 조금 더 세짐)
            if (_vacuumVortex != null)
            {
                bool sucking = _isVacuumingNow && manager.Mode == GearMode.Vacuum;
                float charge = manager.trashSwarm != null ? Mathf.Clamp01(manager.trashSwarm.MaxSelectedCharge01) : 0f;
                _vacuumVortex.SetIntensity(sucking ? 0.75f + charge * 0.25f : 0f);
            }

            // [v2.6] 그랩팩을 새로 켰을 때는 '첫 발사'부터 — 회수 구간 없이 런처에서 튀어나간다.
            // (조준이 한 프레임 흔들렸다고 손을 되감지 않도록, 손이 집 쪽에 있거나 오래 놓았을 때만 재장전)
            _grabShakeCooldown = Mathf.Max(0f, _grabShakeCooldown - Time.deltaTime);
            _handComboTimer = Mathf.Max(0f, _handComboTimer - Time.deltaTime);
            if (_handComboTimer <= 0f) _handGrabCombo = 0;
            _rightLauncherKick = Mathf.MoveTowards(_rightLauncherKick, 0f, 5.8f * Time.deltaTime);
            _leftLauncherKick = Mathf.MoveTowards(_leftLauncherKick, 0f, 5.8f * Time.deltaTime);
            bool grabbingNow = _isHoldingTrashNow && manager.Phase == GamePhase.Phase1_TrashRemoval;
            if (!grabbingNow) _lastGrabPhaseBucket = -1;
            if (grabbingNow && !_grabWasHolding)
            {
                bool handAtHome = (rightToolPivot.localPosition - _rightBasePos).sqrMagnitude < 0.09f;
                if (handAtHome)
                {
                    _grabClock = 0f;
                    _grabFirstCycle = true;
                }
            }
            _grabWasHolding = grabbingNow;
            bool wireBeadPullActive = false;
            float wireBeadPull01 = 0f;

            if (_scrubMotionWeight > 0.05f && manager.Phase == GamePhase.Phase2_FloorMopping)
            {
                // v1.3 (요청 #13): 행주질은 화면 구석이 아니라 '화면 중앙 앞쪽'에서 좌우/앞뒤로 문지른다.
                //   피벗 기본 위치(0.32, -0.26, 0.52)를 중앙(0, -0.16, 0.60)으로 끌어와 걸레가 시야 가운데를 쓴다.
                float swayX = Mathf.Clamp(_scrubSway.x * 0.012f, -0.11f, 0.11f);
                float swayZ = Mathf.Clamp(-_scrubSway.y * 0.007f, -0.07f, 0.07f);
                float centerX = -_rightBasePos.x;          // 피벗 기본 X를 화면 중앙(0)으로 되돌린다
                float centerY = -_rightBasePos.y + 0.08f;  // 조금 위로 올려 손이 화면 가운데를 쓴다
                if (manager.HasMopUnlocked)
                {
                    float s = Mathf.Sin(_scrubPhase * 1.6f);
                    float c = Mathf.Cos(_scrubPhase * 1.6f);
                    targetPos = new Vector3(centerX + s * 0.17f + swayX, centerY - 0.05f, 0.62f + c * 0.09f + swayZ);
                    targetRot = Quaternion.Euler(54f, s * 10f + swayX * 90f, -s * 8f + swayZ * 60f);
                }
                else
                {
                    float s = Mathf.Cos(_scrubPhase * 2.6f) * 0.13f;
                    float c = Mathf.Sin(_scrubPhase * 2.6f) * 0.10f;
                    targetPos = new Vector3(centerX + s + swayX, centerY - 0.08f, 0.56f + c + swayZ);
                    targetRot = Quaternion.Euler(64f, s * 60f + swayX * 110f, -c * 70f + swayZ * 60f);
                }
            }
            else if (_isVacuumingNow)
            {
                targetPos += new Vector3(0f, 0.01f, 0.08f) + UnityEngine.Random.insideUnitSphere * 0.012f;
                targetRot = Quaternion.Euler(-5f, 0f, 0f);
            }
            else if (_pullBackTimer > 0f && !_isVacuumingNow && manager.Mode == GearMode.Broom)
            {
                _pullBackTimer = Mathf.Max(0f, _pullBackTimer - Time.deltaTime);
                float u = 1f - (_pullBackTimer / Mathf.Max(0.05f, _pullBackDur));
                float ease = u * u * (3f - 2f * u);
                Vector3 rHome = _rightBasePos;

                if (_pullBothHands && leftShown)
                {
                    targetPos = Vector3.Lerp(_pullStartLocal + new Vector3(0.06f, 0f, 0f), rHome, ease);
                    leftPos = Vector3.Lerp(_pullStartLocal + new Vector3(-0.06f, 0f, 0f), leftHome, ease);
                    targetRot = Quaternion.Slerp(Quaternion.Euler(34f, -14f, 8f), _rightBaseRot, ease);
                    leftRot = Quaternion.Slerp(Quaternion.Euler(34f, 14f, -8f), _rightBaseRot, ease);
                }
                else if (_pullWithRight || !leftShown)
                {
                    targetPos = Vector3.Lerp(_pullStartLocal, rHome, ease);
                    targetRot = Quaternion.Slerp(Quaternion.Euler(36f, -16f, 10f), _rightBaseRot, ease);
                }
                else
                {
                    leftPos = Vector3.Lerp(_pullStartLocal, leftHome, ease);
                    leftRot = Quaternion.Slerp(Quaternion.Euler(36f, 16f, -10f), _rightBaseRot, ease);
                }
            }
            else if (_punchTimer > 0f)
            {
                _punchTimer -= Time.deltaTime;
                float t = Mathf.Sin(Mathf.Clamp01(_punchTimer / 0.15f) * Mathf.PI);
                targetPos += new Vector3(-0.14f * t, 0.04f * t, 0.28f * t);
                targetRot = Quaternion.Euler(-20f * t, -16f * t, 14f * t);
            }
            else if (_grabSwingTimer > 0f)
            {
                _grabSwingTimer -= Time.deltaTime;
                float dur = manager.ToolTier == 1 ? 0.14f : 0.18f;
                float t = Mathf.Sin(Mathf.Clamp01(_grabSwingTimer / dur) * Mathf.PI);
                targetPos += new Vector3(-0.20f * t, -0.11f * t, 0.20f * t);
                targetRot = Quaternion.Euler(26f * t, -30f * t, 14f * t);
            }
            else if (_isHoldingTrashNow && manager.Phase == GamePhase.Phase1_TrashRemoval)
            {
                // [v2.6] 한 주기 = 발사 → 손바닥 활짝 → 움켜쥐기 → 장력 회수.
                // 회수는 '방금 움켜쥔 쓰레기'를 손에 문 채 런처로 끌고 오는 구간이라 빈손으로 돌아오지 않는다.
                float holdDur = manager.EffectiveHoldDuration;
                float cycle = Mathf.Clamp(holdDur, 0.26f, 1.90f);
                bool syncMode = holdDur >= 0.255f;   // 아주 빨라지면 주기와 수거가 분리되어 자유 회전
                float ch = manager.trashSwarm != null ? Mathf.Clamp01(manager.trashSwarm.MaxSelectedCharge01) : 0f;

                float phase;
                if (syncMode)
                {
                    // 차징량(ch 0→1)을 그대로 손 모션 위상으로 쓴다 = 다 조여드는 순간이 '수거 순간'과 1프레임도 안 틀어진다.
                    // 첫 발사만 회수 구간을 건너뛰고 런처에서 튀어나간다.
                    phase = _grabFirstCycle ? Mathf.Lerp(GrabPhasePullEnd, 1f, ch) : ch;
                }
                else
                {
                    // 손이 너무 빨라진 후반: 수거는 초당 여러 번이지만 모션은 0.26초짜리 한 동작으로 묶어 읽히게 한다.
                    _grabClock += Time.deltaTime / cycle;
                    if (_grabClock >= 1f) _grabClock = Mathf.Repeat(_grabClock, 1f);
                    phase = _grabClock;
                }

                Vector3 goal = _hasReachTarget ? _reachTargetLocal : (_rightBasePos + new Vector3(-0.16f, -0.10f, 0.65f));

                // [v2.7] 페이즈 진입 시 1회성 발사 머즐 링 / 보자기 락온 펄스 / 회수 에너지 구슬 트리거!
                int bucket = phase < GrabPhasePullEnd ? 0
                    : phase < GrabPhaseLaunchEnd ? 1
                    : phase < GrabPhaseOpenEnd ? 2 : 3;
                bool activeRightNow = !leftShown || _activeHandRight;
                if (bucket != _lastGrabPhaseBucket)
                {
                    _lastGrabPhaseBucket = bucket;
                    if (bucket == 1)
                    {
                        // 발사(Launch): 노란 발사통 입구 압축공기 링 + 발사음 + 런처 반동!
                        if (manager.sfx != null) manager.sfx.PlayGrabLaunch();
                        if (activeRightNow) _rightLauncherKick = 1f;
                        else _leftLauncherKick = 1f;

                        if (_grabFx != null && cameraTransform != null)
                        {
                            if (activeRightNow && _rightLauncher != null)
                                _grabFx.SpawnMuzzleRing(_rightLauncher.TransformPoint(new Vector3(0f, 0f, 0.14f)), cameraTransform.forward, true, _handGrabCombo);
                            else if (!activeRightNow && _leftLauncher != null)
                                _grabFx.SpawnMuzzleRing(_leftLauncher.TransformPoint(new Vector3(0f, 0f, 0.14f)), cameraTransform.forward, false, _handGrabCombo);
                        }
                    }
                    else if (bucket == 2 && _hasReachTarget && _grabFx != null)
                    {
                        // 도착 + 보자기 펼침(Open): 쓰레기 바닥 락온 파동 링!
                        _grabFx.SpawnOpenPulse(_lastTargetWorldPos, activeRightNow, _handGrabCombo);
                    }
                }
                if (bucket == 0)
                {
                    wireBeadPullActive = true;
                    wireBeadPull01 = Mathf.Clamp01(phase / GrabPhasePullEnd);
                }

                // 손바닥이 쓰레기를 마주보도록: 대상이 낮을수록 손목을 앞·아래로 숙인다(음수 피치)
                float palmTilt = Mathf.Clamp(-14f - 40f * Mathf.Clamp01(-goal.y / 0.80f), -56f, -6f);
                GrabPackMotion rm = EvaluateGrabPackMotion(phase, palmTilt, 1f);

                // 눌러 쥐는 무게 + 손바닥이 펴질 때 살짝 앞으로 실리는 느낌
                Vector3 press = new Vector3(0f, -0.075f * rm.dip01, 0.030f * rm.dip01 + 0.012f * Mathf.Clamp01(rm.open01));
                // 미세 호흡 — 완전히 멈춘 기계처럼 보이지 않게
                float breathe = Mathf.Sin(Time.time * 6.4f) * 0.0035f + Mathf.Sin(Time.time * 3.1f + 1.7f) * 0.0022f;
                press += new Vector3(breathe * 0.7f, breathe, 0f);
                // 줄이 팽팽할 때의 미세한 장력 떨림
                if (rm.tension01 > 0.01f)
                {
                    float wob = rm.tension01 * 0.010f;
                    press += new Vector3(Mathf.Sin(Time.time * 41f) * wob, Mathf.Cos(Time.time * 37f) * wob * 0.8f, 0f);
                }

                float reach = rm.reach01;
                float yaw = Mathf.Clamp(goal.x * 34f, -18f, 18f) * Mathf.Clamp01(reach);

                // [v3.1] 양손 모드에서도 항상 오른손 ↔ 왼손이 교차하며 발사 (한 손이 일할 때 다른 손은 발사통 앞 대기!)
                {
                    bool useRight = !leftShown || _activeHandRight;
                    float side = useRight ? 1f : -1f;
                    Vector3 startP = useRight ? _rightBasePos : leftHome;
                    Vector3 handPos = Vector3.LerpUnclamped(startP, goal, reach) + press;
                    Quaternion rot = Quaternion.Euler(rm.pitchDeg, side * yaw, side * rm.rollDeg);
                    if (useRight)
                    {
                        targetPos = handPos;
                        targetRot = rot;
                        rightOpen01 = rm.open01;
                        directRightGrab = true;
                    }
                    else
                    {
                        leftPos = handPos;
                        leftRot = rot;
                        leftOpen01 = rm.open01;
                        directLeftGrab = true;
                    }
                }
            }
            else if (_isHoldingTrashNow && manager.Mode == GearMode.Broom)
            {
                float ch = manager.trashSwarm != null ? Mathf.Clamp01(manager.trashSwarm.MaxSelectedCharge01) : 0f;
                Vector3 goal = _hasReachTarget ? _reachTargetLocal : (_rightBasePos + new Vector3(-0.16f, -0.10f, 0.65f));
                float reachT = Mathf.Clamp01(ch / 0.50f);
                reachT = reachT * reachT * (3f - 2f * reachT);
                float pinchT = Mathf.Clamp01((ch - 0.50f) / 0.50f);
                targetPos = Vector3.Lerp(_rightBasePos, goal, reachT);
                targetRot = Quaternion.Euler(Mathf.Lerp(8f, 34f, reachT) + pinchT * 12f, -14f * reachT, pinchT * 10f);
            }
            else
            {
                // v1.2: 티어마다 손에 든 도구의 기본 자세를 다르게 → 실루엣이 한눈에 구분된다
                if (manager.Phase == GamePhase.Phase1_TrashRemoval)
                {
                    int tier = manager.ToolTier;
                    if (tier >= 2)
                    {
                        // 진공: 무게감 있게 낮게, 노즐을 바닥 쪽으로
                        targetPos += new Vector3(0.03f, 0.02f, 0.03f);
                        targetRot = Quaternion.Euler(8f, 2f, -2f);
                    }
                    else if (tier == 1)
                    {
                        // 빗자루: 몸 바깥으로 비스듬히 쓸어내는 자세
                        targetPos += new Vector3(-0.03f, -0.01f, 0.02f);
                        targetRot = Quaternion.Euler(-6f, -8f, 7f);
                    }
                }
                targetPos += new Vector3(0f, Mathf.Sin(Time.time * 2.4f) * 0.005f, 0f);
                if (leftShown)
                    leftPos += new Vector3(0f, Mathf.Sin(Time.time * 2.1f + 1.3f) * 0.006f, 0f);
            }

            if (directRightGrab)
            {
                // [v2.6] 한 프레임에 통째로 순간이동하지 않도록 속도만 제한 (발사 속도는 그대로 유지)
                Vector3 cur = rightToolPivot.localPosition;
                Vector3 step = targetPos - cur;
                float maxStep = Mathf.Max(0.12f, 13f * Time.deltaTime);
                float d = step.magnitude;
                if (d > maxStep) targetPos = cur + step * (maxStep / d);
                rightToolPivot.localPosition = targetPos;
                rightToolPivot.localRotation = targetRot;
            }
            else
            {
                // [v2.6] 멀리 떨어진 상태(그랩팩을 놓았을 때)일수록 빠르게 되돌려 손이 휙 떨어져 보이지 않게
                float distToTarget = (rightToolPivot.localPosition - targetPos).magnitude;
                float follow = Mathf.Lerp(22f, 46f, Mathf.Clamp01(distToTarget * 0.9f));
                rightToolPivot.localPosition = Vector3.Lerp(rightToolPivot.localPosition, targetPos, follow * Time.deltaTime);
                rightToolPivot.localRotation = Quaternion.Slerp(rightToolPivot.localRotation, targetRot, follow * Time.deltaTime);
            }

            if (leftShown && _leftPivot != null)
            {
                if (directLeftGrab)
                {
                    _leftPivot.localPosition = leftPos;
                    _leftPivot.localRotation = leftRot;
                }
                else
                {
                    _leftPivot.localPosition = Vector3.Lerp(_leftPivot.localPosition, leftPos, 26f * Time.deltaTime);
                    _leftPivot.localRotation = Quaternion.Slerp(_leftPivot.localRotation, leftRot, 26f * Time.deltaTime);
                }
            }

            if (_rightHandPose != null) _rightHandPose.SetOpen01(rightOpen01);
            if (_leftHandPose != null) _leftHandPose.SetOpen01(leftOpen01);

            // [v3.0] 그랩팩 단일 주무기: Phase 1에서는 항상 발사통 반동 + 검은 케이블 + 회수 에너지 구슬 활성!
            bool grabActive = manager.Phase == GamePhase.Phase1_TrashRemoval;
            if (_rightLauncher != null && _rightWire != null)
            {
                _rightLauncher.localPosition = _rightLauncherBasePos + new Vector3(0f, 0f, -0.048f * _rightLauncherKick);
                float rSc = 1f + 0.085f * _rightLauncherKick;
                _rightLauncher.localScale = new Vector3(rSc, rSc, 1f - 0.06f * _rightLauncherKick);
                Vector3 rMuzzle = _rightLauncher.localPosition + new Vector3(0f, 0f, 0.12f);
                UpdateWireBetween(_rightWire, rMuzzle, rightToolPivot.localPosition, grabActive);
                if (_grabFx != null)
                {
                    bool showRBead = grabActive && wireBeadPullActive && (!leftShown || _activeHandRight);
                    Vector3 rMuzzleW = _rightLauncher.TransformPoint(new Vector3(0f, 0f, 0.12f));
                    _grabFx.UpdateWireBead(true, showRBead, rightToolPivot.position, rMuzzleW, wireBeadPull01, _handGrabCombo);
                }
            }
            if (_leftLauncher != null && _leftWire != null)
            {
                _leftLauncher.localPosition = _leftLauncherBasePos + new Vector3(0f, 0f, -0.048f * _leftLauncherKick);
                float lSc = 1f + 0.085f * _leftLauncherKick;
                _leftLauncher.localScale = new Vector3(lSc, lSc, 1f - 0.06f * _leftLauncherKick);
                Vector3 lMuzzle = _leftLauncher.localPosition + new Vector3(0f, 0f, 0.12f);
                UpdateWireBetween(_leftWire, lMuzzle, _leftPivot != null ? _leftPivot.localPosition : lMuzzle, grabActive && leftShown);
                if (_grabFx != null)
                {
                    bool showLBead = grabActive && leftShown && wireBeadPullActive && !_activeHandRight;
                    Vector3 lMuzzleW = _leftLauncher.TransformPoint(new Vector3(0f, 0f, 0.12f));
                    Vector3 lHandW = _leftPivot != null ? _leftPivot.position : lMuzzleW;
                    _grabFx.UpdateWireBead(false, showLBead, lHandW, lMuzzleW, wireBeadPull01, _handGrabCombo);
                }
            }
        }

        private void ClearHighlight(bool clearSwarmLock = true)
        {
            if (_lastTarget != null) { _lastTarget.SetHighlighted(false); _lastTarget = null; }
            if (_lastDoor != null) { _lastDoor.SetHighlighted(false); _lastDoor = null; }
            if (_lastTreasure != null) { _lastTreasure.SetHighlighted(false); _lastTreasure = null; }
            if (clearSwarmLock) ClearSwarmSelection();
        }

        private void ClearSwarmSelection()
        {
            if (manager != null && manager.trashSwarm != null)
                manager.trashSwarm.UpdateHoverSelection(false, false, Vector3.zero, 0f, 0);
        }
    }
}
