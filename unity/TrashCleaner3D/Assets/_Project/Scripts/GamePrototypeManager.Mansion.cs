using System.Collections.Generic;
using UnityEngine;

namespace TrashCleaner3D
{
    public enum MansionFacility
    {
        WallDemolition = 0,   // ① 본관 내벽 폭파
        AirReverse = 1,       // ② 공조기 역류
        Sprinkler = 2,        // ③ 전층 스프링클러 폭파
        VaultOpen = 3         // ④ 비밀 금고 개방
    }

    public enum MansionModule
    {
        None = 0,
        TurboEngine = 1,      // 차고 · 슈퍼카 터보 엔진
        BlackCard = 2,        // 서재 · 회장 블랙카드
        AntiGravCore = 4      // 연구실 · 반중력 코어
    }

    /// <summary>
    /// [v2.5] 7단계 재벌 회장 대저택 전용 시스템.
    ///
    ///  - 청소 돈은 '내 스탯 +N%'가 아니라 **저택 시설을 부수는 데** 쓴다(4종).
    ///  - 슈킹은 저택에 숨은 **특수 장비를 훔쳐 즉시 장착**한다(3종). 주머니에 넣지 않는다.
    ///  - 다른 스테이지에서는 이 시스템이 전부 비활성(기존 트리가 그대로 동작).
    /// </summary>
    public partial class GamePrototypeManager
    {
        // 설비 가격 — 7단계 한 판 수입(약 60~100M)의 절반 남짓을 차지하도록 잡았다.
        // (밸런스 시뮬레이션 docs/qa/balance_sim_v25.py 결과로 검증·조정)
        public static readonly int[] MansionFacilityCosts = { 6000000, 12000000, 16000000, 24000000 };
        public static readonly string[] MansionFacilityNames = { "본관 내벽 폭파", "공조기 역류 가동", "전층 스프링클러 폭파", "비밀 금고 개방" };
        public static readonly string[] MansionFacilityKeys = { "Z", "X", "N", "V" };
        public static readonly string[] MansionFacilityDesc =
        {
            "방 사이 벽을 날려 쓰레기를 대청으로 쏟아냅니다",
            "저택 모든 구역의 쓰레기를 대청 한가운데로 빨아모읍니다",
            "전층에 물을 뿌려 바닥 얼룩을 한 번에 지웁니다",
            "3층 금고문을 열어 금괴·비자금을 쏟아냅니다"
        };

        public const int MansionBlackCardCost = 8000000;
        public const float MansionBlackCardDuration = 60f;

        private readonly bool[] _facilityDone = new bool[4];
        private int _moduleMask;
        private bool _blackCardUsed;
        private float _antiGravTimer;
        private float _mansionPulse;
        private readonly List<TreasureTarget> _modulePickups = new List<TreasureTarget>();

        public bool IsMansionStage => CurrentStage == 7;
        public static string[] ModuleNamesForHud => new[] { "터보 엔진", "블랙카드", "반중력 코어" };

        public bool HasTurboEngine => (_moduleMask & (int)MansionModule.TurboEngine) != 0;
        public bool HasBlackCard => (_moduleMask & (int)MansionModule.BlackCard) != 0 && !_blackCardUsed;
        public bool BlackCardUsed => _blackCardUsed;
        public bool HasAntiGravCore => (_moduleMask & (int)MansionModule.AntiGravCore) != 0;

        /// <summary>터보 엔진: 흡입·이동 속도 배율(1.45 / 1.30), 사거리 +0.8m.</summary>
        public float MansionSuctionMult => HasTurboEngine ? 1.45f : 1f;
        public float MansionMoveMult => HasTurboEngine ? 1.30f : 1f;
        public float MansionReachBonus => HasTurboEngine ? 0.80f : 0f;

        public bool HasMansionModule(MansionModule m) => (_moduleMask & (int)m) != 0;
        public int MansionModuleMask => _moduleMask;
        public bool IsFacilityDone(MansionFacility f) => _facilityDone[Mathf.Clamp((int)f, 0, 3)];
        public int MansionFacilityCost(MansionFacility f) => MansionFacilityCosts[Mathf.Clamp((int)f, 0, 3)];
        public int MansionFacilityDoneCount { get { int c = 0; for (int i = 0; i < 4; i++) if (_facilityDone[i]) c++; return c; } }
        public int MansionModuleCount { get { int c = 0; for (int i = 0; i < 3; i++) if ((_moduleMask & (1 << i)) != 0) c++; return c; } }
        public float MansionPulse01 => Mathf.Clamp01(_mansionPulse);

        public string MansionModuleLabel
        {
            get
            {
                if (_moduleMask == 0) return "장착 없음";
                var parts = new List<string>(3);
                if (HasTurboEngine) parts.Add("터보 엔진");
                if (HasBlackCard) parts.Add("블랙카드");
                if (HasAntiGravCore) parts.Add("반중력 코어");
                return string.Join(" · ", parts);
            }
        }

        // ------------------------------------------------------------
        // 설비 구매/발동
        // ------------------------------------------------------------
        public bool TryBuyFacility(MansionFacility f)
        {
            if (!IsMansionStage) return false;
            int i = Mathf.Clamp((int)f, 0, 3);
            if (_facilityDone[i])
            {
                ShowToast($"{MansionFacilityNames[i]} · 이미 완료");
                return false;
            }
            int cost = MansionFacilityCosts[i];
            if (Money < cost)
            {
                ShowToast($"자금 부족 · {MansionFacilityNames[i]} ${cost:N0} (보유 ${Money:N0})");
                return false;
            }

            Money -= cost;
            _facilityDone[i] = true;
            _mansionPulse = 1f;
            if (sfx != null) sfx.PlayBigBurst();
            if (player != null) player.AddCameraShake(0.05f, 0.3f);
            SaveStateToCampaignStore();

            switch ((MansionFacility)i)
            {
                case MansionFacility.WallDemolition:
                {
                    int broken = StageThemeBuilder.BreakFacilityWalls("main");
                    int moved = trashSwarm != null
                        ? trashSwarm.GatherTo(StageLayoutSpec.MansionHallGather, 2.4f, 280, 2.2f, 1.25f) : 0;
                    BurstImpactFx.Spawn(StageLayoutSpec.MansionHallGather + Vector3.up * 0.6f, new Color(1f, 0.88f, 0.55f), 4.5f);
                    ShowToast($"★ 본관 내벽 폭파! 벽 {broken}개 붕괴 · 쓰레기 {moved:N0}개 대청 집결");
                    break;
                }
                case MansionFacility.AirReverse:
                {
                    int moved = trashSwarm != null
                        ? trashSwarm.GatherTo(StageLayoutSpec.MansionHallGather, 2.8f, 480, 2.6f, 1.5f) : 0;
                    BurstImpactFx.Spawn(StageLayoutSpec.MansionHallGather + Vector3.up * 0.8f, new Color(0.65f, 0.92f, 1f), 6f);
                    ShowToast($"★ 공조기 역류! 전 구역 쓰레기 {moved:N0}개가 대청으로 빨려옵니다");
                    break;
                }
                case MansionFacility.Sprinkler:
                {
                    int cleaned = 0;
                    for (int s = 0; s < _activeStains.Count; s++)
                    {
                        var st = _activeStains[s];
                        if (st == null || st.IsCleaned) continue;
                        if (st.ApplyCleanDamage(99999f, null)) { OnStainCleaned(st); cleaned++; }
                    }
                    FreshAirFlash01 = 1f;
                    ShowToast($"★ 전층 스프링클러 폭파! 바닥 얼룩 {cleaned}곳 일괄 제거");
                    break;
                }
                case MansionFacility.VaultOpen:
                {
                    int broken = StageThemeBuilder.BreakFacilityWalls("vault");
                    SpawnVaultLoot();
                    ShowToast($"★ 비밀 금고 개방! 금고문 {broken}개 파괴 · 금괴·비자금이 쏟아집니다");
                    break;
                }
            }
            return true;
        }

        private void SpawnVaultLoot()
        {
            Transform parent = StagePropLayout.Root != null ? StagePropLayout.Root
                : (StageThemeBuilder.Root != null ? StageThemeBuilder.Root : transform);
            Vector3 c = StageLayoutSpec.MansionVaultSpot;
            string[] names = { "회장 비자금 뭉치", "24K 순금괴", "명화 한 점", "해외 비밀계좌 통장", "다이아 목걸이" };
            int[] values = { 2400000, 3000000, 2000000, 2600000, 2200000 };
            for (int i = 0; i < names.Length; i++)
            {
                float ang = i * 1.256f;
                Vector3 p = c + new Vector3(Mathf.Cos(ang) * (0.5f + 0.22f * i), 0.02f, Mathf.Sin(ang) * (0.5f + 0.18f * i));
                var tt = TreasureTarget.SpawnProcedural(parent, i % 2 == 0 ? TreasureVisualKind.GoldBar : TreasureVisualKind.CashBundle,
                    p, names[i], values[i], false, 26f, fromBox: true);
                if (tt == null) continue;
                tt.isVaultLoot = true;
                tt.revealLife = 45f;
                tt.SetHighlighted(true);
                _revealedTreasures.Add(tt);
            }
            SparkleBurst.Spawn(c + Vector3.up * 0.5f, 40, 2.2f, new Color(1f, 0.88f, 0.30f));
            BurstImpactFx.Spawn(c + Vector3.up * 0.5f, new Color(1f, 0.86f, 0.30f), 3.4f);
        }

        // ------------------------------------------------------------
        // 특수 장비(슈킹 즉시 장착)
        // ------------------------------------------------------------
        public void EquipMansionModule(string id)
        {
            if (string.IsNullOrEmpty(id)) return;
            MansionModule m = MansionModule.None;
            string label = "";
            switch (id)
            {
                case "turbo": m = MansionModule.TurboEngine; label = "슈퍼카 터보 엔진"; break;
                case "blackcard": m = MansionModule.BlackCard; label = "회장 블랙카드"; break;
                case "antigrav": m = MansionModule.AntiGravCore; label = "반중력 코어"; break;
                default: return;
            }
            if ((_moduleMask & (int)m) != 0)
            {
                ShowToast($"{label} · 이미 장착됨");
                return;
            }
            _moduleMask |= (int)m;
            _mansionPulse = 1f;
            if (sfx != null) sfx.PlayFanfare();
            if (player != null) player.AddCameraShake(0.03f, 0.2f);

            switch (m)
            {
                case MansionModule.TurboEngine:
                    ShowToast("★ 슈퍼카 터보 엔진 장착! 이동 +30% · 흡입 속도 +45% · 사거리 +0.8m");
                    break;
                case MansionModule.BlackCard:
                    ShowToast("★ 회장 블랙카드 장착! [B] 키로 경비·CCTV를 돈으로 매수");
                    break;
                case MansionModule.AntiGravCore:
                    ShowToast("★ 반중력 코어 장착! 주변 쓰레기가 저절로 떠올라 드론이 광역 수거");
                    break;
            }
        }

        public bool TryUseBlackCard()
        {
            if (!IsMansionStage || !HasBlackCard) return false;
            if (Money < MansionBlackCardCost)
            {
                ShowToast($"블랙카드 자금 부족 · ${MansionBlackCardCost:N0}");
                return false;
            }
            Money -= MansionBlackCardCost;
            if (_stageCctvs != null)
                for (int i = 0; i < _stageCctvs.Length; i++)
                    if (_stageCctvs[i] != null) _stageCctvs[i].ForceBlind(MansionBlackCardDuration);

            SuspicionPercent = 0f;
            _blackCardUsed = true;   // 카드는 1회용(장착 상태는 유지하되 재사용 불가)
            _mansionPulse = 1f;
            if (sfx != null) sfx.PlayChime();
            ShowToast($"★ 블랙카드로 경비 매수! CCTV {MansionBlackCardDuration:0}초 무력화 · 의심 초기화");
            return true;
        }

        // ------------------------------------------------------------
        // 3개 모듈 픽업 스폰 / 정리
        // ------------------------------------------------------------
        public void SpawnMansionModulePickups()
        {
            if (!IsMansionStage) return;
            Transform parent = StagePropLayout.Root != null ? StagePropLayout.Root
                : (StageThemeBuilder.Root != null ? StageThemeBuilder.Root : transform);
            _modulePickups.Clear();

            SpawnModulePickup(parent, "turbo", "슈퍼카 터보 엔진", StageLayoutSpec.MansionTurboSpot, TreasureVisualKind.SportsCarKey, 900000);
            SpawnModulePickup(parent, "blackcard", "회장 블랙카드", StageLayoutSpec.MansionBlackCardSpot, TreasureVisualKind.CashBundle, 1200000);
            SpawnModulePickup(parent, "antigrav", "반중력 코어", StageLayoutSpec.MansionCoreSpot, TreasureVisualKind.SmartWatch, 1500000);
        }

        private void SpawnModulePickup(Transform parent, string id, string label, Vector3 pos, TreasureVisualKind kind, int value)
        {
            var tt = TreasureTarget.SpawnProcedural(parent, kind, pos, label, value, false, 22f, fromBox: true);
            if (tt == null) return;
            tt.specialModuleId = id;
            tt.revealLife = 0f;
            tt.SetHighlighted(true);
            _modulePickups.Add(tt);
        }

        public void ClearMansionRun()
        {
            for (int i = 0; i < _modulePickups.Count; i++)
                if (_modulePickups[i] != null) Destroy(_modulePickups[i].gameObject);
            _modulePickups.Clear();
            for (int i = 0; i < 4; i++) _facilityDone[i] = false;
            _moduleMask = 0;
            _blackCardUsed = false;
            _antiGravTimer = 0f;
            _mansionPulse = 0f;
        }

        // ------------------------------------------------------------
        // 틱 — 반중력 코어 자동 수거 + 연출
        // ------------------------------------------------------------
        private void UpdateMansion(float dt)
        {
            if (_mansionPulse > 0f) _mansionPulse = Mathf.MoveTowards(_mansionPulse, 0f, dt * 0.9f);
            if (!IsMansionStage) return;
            if (Phase != GamePhase.Phase1_TrashRemoval) return;
            if (!HasAntiGravCore || trashSwarm == null || player == null) return;

            _antiGravTimer -= dt;
            if (_antiGravTimer > 0f) return;
            _antiGravTimer = 2.6f;

            int space = BinCapacity - CollectingCount;
            if (space <= 0) return;
            Transform dest = player.rightToolPivot != null ? player.rightToolPivot : player.cameraTransform;
            int picked = trashSwarm.AutoSweepToPlayer(player.transform.position, 8.0f, dest, Mathf.Min(150, space));
            if (picked > 0)
                SpawnFloatingText(player.transform.position + Vector3.up * 1.35f, $"반중력 수거 ×{picked}", new Color(0.55f, 1f, 0.88f), 1.2f);
        }
    }
}
