using System.Collections.Generic;
using UnityEngine;

namespace TrashCleaner3D
{
    /// <summary>[v2.5] 주머니에 넣은 미정산 장물 1건.</summary>
    public class PendingLootItem
    {
        public string itemName;
        public int cashValue;        // 슈킹 감정가(×1.35) — 여기에 배율을 곱해 정산한다
        public bool designated;      // 의뢰인 지정 분실물
        public float baggedAt;
    }

    /// <summary>
    /// [v2.5] 슈킹 = '버튼 한 번에 현금'이 아니라 '주머니에 모아 트럭에서 터는 욕심'.
    ///
    /// 규칙 요약(사용자 확정):
    ///  · 발견해도 화면이 멈추지 않는다. 보물은 눈앞 바닥에 실제로 생긴다.
    ///  · [R]/우클릭 0.35초 홀드 = 주머니(미정산 장물), [F] = 안전 반환, 10초 방치 = 자동 안전 반환.
    ///  · 안 들키고 연속으로 훔칠수록 배율 1.00 → 1.25 → 1.50 → 2.00 → 2.50 → 3.00.
    ///  · 트럭에 쓰레기를 정산할 때 주머니도 같이 현금화(배율 적용) → 안전 확정.
    ///  · 의심 100% = 게임오버 아님. '아직 트럭에 못 실은 주머니'만 압수되고 의심은 0으로.
    ///    청소 수익·스킬트리는 절대 잃지 않는다.
    /// </summary>
    public partial class GamePrototypeManager
    {
        // 배율 사다리: 연속 무피격 슈킹 횟수 기준
        private static readonly int[] LootTierMin = { 0, 2, 4, 6, 9, 13 };
        private static readonly float[] LootTierMult = { 1.00f, 1.25f, 1.50f, 2.00f, 2.50f, 3.00f };

        private readonly List<PendingLootItem> _pendingLoot = new List<PendingLootItem>();
        private readonly List<TreasureTarget> _revealedTreasures = new List<TreasureTarget>();
        private int _lootStreak;
        private float _lootStreakDecay = -1f;
        private float _lootFlashTimer;
        private int _lastConfiscatedLootCount;
        private SecurityCameraController _threatCam;
        private float _threatCamRefresh;
        private float _confiscateFlash;

        public int LastLootCashThisStage { get; private set; }
        public float LootFlash01 => Mathf.Clamp01(_lootFlashTimer);
        public float ConfiscateFlash01 => Mathf.Clamp01(_confiscateFlash);
        public int LastConfiscatedLootCount => _lastConfiscatedLootCount;
        public bool HasPocketLoot => _pendingLoot.Count > 0;
        public int PendingLootCount => _pendingLoot.Count;
        public int LootStreak => _lootStreak;

        public int PendingLootRawValue
        {
            get
            {
                int sum = 0;
                for (int i = 0; i < _pendingLoot.Count; i++) sum += _pendingLoot[i].cashValue;
                return sum;
            }
        }

        public float LootMultiplier => LootMultiplierFor(_lootStreak);
        public float LootMultiplierIfNext => LootMultiplierFor(_lootStreak + 1);
        public int PendingLootExpectedValue => Mathf.RoundToInt(PendingLootRawValue * LootMultiplier);

        public static float LootMultiplierFor(int streak)
        {
            int tier = 0;
            for (int i = 0; i < LootTierMin.Length; i++)
                if (streak >= LootTierMin[i]) tier = i;
            return LootTierMult[tier];
        }

        /// <summary>다음 배율까지의 진행도(0~1). 최고 단계면 1.</summary>
        public float LootTierProgress01
        {
            get
            {
                int tier = 0;
                for (int i = 0; i < LootTierMin.Length; i++)
                    if (_lootStreak >= LootTierMin[i]) tier = i;
                if (tier >= LootTierMin.Length - 1) return 1f;
                int lo = LootTierMin[tier];
                int hi = LootTierMin[tier + 1];
                return Mathf.Clamp01((_lootStreak - lo) / (float)Mathf.Max(1, hi - lo));
            }
        }

        public string LootMultiplierTag => $"×{LootMultiplier:0.00}";

        /// <summary>플레이어를 실제로 보고 있는(빨간불 ON) 가장 가까운 카메라 — HUD 리듬 표시용.</summary>
        public SecurityCameraController ThreatCamera => _threatCam;

        // ------------------------------------------------------------
        // 발견 → 실제 보물 스폰
        // ------------------------------------------------------------
        public void RevealTreasureNear(DiscoveredTreasure tr, float life)
        {
            if (tr == null || player == null || player.cameraTransform == null) return;

            Transform cam = player.cameraTransform;
            Vector3 fwd = cam.forward;
            fwd.y = 0f;
            if (fwd.sqrMagnitude < 0.0001f) fwd = player.transform.forward;
            fwd.Normalize();

            float dist = 1.15f;
            if (Physics.Raycast(cam.position, fwd, out RaycastHit hit, 1.5f))
            {
                if (hit.collider.GetComponentInParent<FirstPersonCleanerController>() == null)
                    dist = Mathf.Max(0.45f, hit.distance - 0.30f);
            }

            float floorY = FloorBandYFor(player.transform.position.y);
            Vector3 pos = cam.position + fwd * dist;
            pos.y = floorY + 0.035f;

            TreasureVisualKind kind = tr.isMentionedByClient ? TreasureVisualKind.CashBundle
                : tr.rarity == TreasureRarity.Legendary ? TreasureVisualKind.GoldBar
                : tr.rarity == TreasureRarity.Rare ? TreasureVisualKind.GoldBar
                : TreasureVisualKind.SmartWatch;

            Transform parent = StagePropLayout.Root != null ? StagePropLayout.Root
                : (StageThemeBuilder.Root != null ? StageThemeBuilder.Root : transform);
            TreasureTarget tt = TreasureTarget.SpawnProcedural(parent, kind, pos, tr.itemName, Mathf.Max(20, tr.value),
                tr.isMentionedByClient, tr.baseSuspicionGain, fromBox: true);
            if (tt == null) return;

            tt.revealLife = Mathf.Max(1f, life);
            tt.SetHighlighted(true);
            _revealedTreasures.Add(tt);

            TreasureFlash01 = 1f;
            SparkleBurst.Spawn(pos + Vector3.up * 0.22f, 24, 1.15f,
                tr.isMentionedByClient ? new Color(0.35f, 0.92f, 1f) : new Color(1f, 0.90f, 0.32f));
            if (sfx != null) sfx.PlayFanfare();

            ShowToast(tr.isMentionedByClient
                ? $"★ 의뢰인 분실물 '{tr.itemName}'! [R] 주머니 · [F] 반환"
                : $"★ '{tr.itemName}' 발견! [R] 주머니 · [F] 반환");
        }

        private static float FloorBandYFor(float y)
        {
            float band = Mathf.Max(0f, Mathf.Round(y * 10f) / 10f);
            if (band < 1.2f) return 0f;
            if (band < 4.5f) return 3.11f;
            return 6.11f;
        }

        // ------------------------------------------------------------
        // 주머니 / 반환
        // ------------------------------------------------------------
        /// <summary>
        /// 보물을 주머니에 넣는다. exposure01: 1.0 = CCTV 정면 목격, 0.15 = 불 꺼진 사각, 0.4 = 아무도 못 봄.
        /// 반환값: 성공 여부.
        /// </summary>
        public bool BagTreasure(TreasureTarget t, float exposure01)
        {
            if (t == null || t.State != TreasureState.HiddenInRoom) return false;
            if (!CoreLoopConfig.EnableTreasureBranch) return false;

            bool module = t.IsSpecialModule;
            int cash = Mathf.Max(60, Mathf.RoundToInt(t.value * 1.35f));
            string itemName = t.itemName;
            bool designated = t.isDesignatedLostItem;
            float baseSusp = t.suspicionGain;

            t.MarkStolen();
            _revealedTreasures.Remove(t);

            StolenCount++;
            LastStolenItemName = itemName;
            LastStolenValueTotal += cash;
            StealAlertFlash01 = exposure01 >= 0.85f ? 0.95f : exposure01 >= 0.35f ? 0.55f : 0.30f;
            if (sfx != null) sfx.PlaySteal();

            float gain = designated ? 100f : baseSusp * Mathf.Max(0.05f, exposure01);
            AddSuspicion(gain);

            // 7단계 특수 장비는 주머니가 아니라 '즉시 장착'
            if (module)
            {
                EquipMansionModule(t.specialModuleId);
                SpawnFloatingText(t.transform.position + Vector3.up * 0.45f, $"★ {itemName} 장착!", new Color(0.55f, 1f, 0.86f), 2.2f);
                return true;
            }

            _pendingLoot.Add(new PendingLootItem
            {
                itemName = itemName,
                cashValue = cash,
                designated = designated,
                baggedAt = Time.time
            });
            _lootStreak++;
            _lootStreakDecay = 26f;
            _lootFlashTimer = 1f;

            SpawnFloatingText(t.transform.position + Vector3.up * 0.50f,
                $"주머니 {_pendingLoot.Count} · {LootMultiplierTag}",
                new Color(1f, 0.84f, 0.28f), 1.9f);

            if (exposure01 >= 0.85f)
                ShowToast($"! CCTV 정면에서 슈킹! 주머니 {_pendingLoot.Count}개 · 의심 {SuspicionPercent:0}%");
            else if (exposure01 <= 0.2f)
                ShowToast($"사각을 노렸다! 주머니 {_pendingLoot.Count}개 · {LootMultiplierTag} · 의심 {SuspicionPercent:0}%");
            else
                ShowToast($"슈킹! 주머니 {_pendingLoot.Count}개 · {LootMultiplierTag} · 의심 {SuspicionPercent:0}%");
            return true;
        }

        /// <summary>정직 반환: 돈 대신 신뢰도·위험 감소·짧은 감사 버프.</summary>
        public void ReturnTreasureSafely(TreasureTarget t)
        {
            if (t == null || t.State != TreasureState.HiddenInRoom) return;

            if (t.isDesignatedLostItem)
            {
                FoundClientLostItem = true;
                TrustTokens += 2;
                SuspicionPercent = Mathf.Max(0f, SuspicionPercent - 25f);
                TrustBuffTimer = Mathf.Max(TrustBuffTimer, 35f);
                ShowToast("★ 분실물 반환! 신뢰도 +2 · 35초 흡입 +22% · 5성 확보");
                SpawnFloatingText(t.transform.position + Vector3.up * 0.45f, "분실물 반환 · 신뢰 +2", new Color(0.42f, 0.96f, 1f), 2.0f);
            }
            else
            {
                ReturnedCount++;
                TrustTokens += 1;
                SuspicionPercent = Mathf.Max(0f, SuspicionPercent - 12f);
                TrustBuffTimer = Mathf.Max(TrustBuffTimer, 20f);
                ShowToast("정직 반환! 신뢰도 +1 · 위험 -12% · 20초 흡입 +22%");
                SpawnFloatingText(t.transform.position + Vector3.up * 0.45f, "정직 반환", new Color(0.42f, 0.96f, 0.62f), 1.8f);
            }

            if (sfx != null) sfx.PlayChime();
            SparkleBurst.Spawn(t.transform.position + Vector3.up * 0.2f, 12, 0.7f, new Color(0.55f, 0.95f, 1f));
            _revealedTreasures.Remove(t);
            t.MarkReturned(null, 0);
            if (t.isFromBox) Destroy(t.gameObject);
        }

        // ------------------------------------------------------------
        // 의심 / 압수
        // ------------------------------------------------------------
        public void AddSuspicion(float amount)
        {
            if (amount <= 0f) return;
            SuspicionPercent = Mathf.Clamp(SuspicionPercent + amount, 0f, 100f);
            if (SuspicionPercent >= 99.5f) ConfiscatePendingLoot();
        }

        public void ConfiscatePendingLoot()
        {
            int count = _pendingLoot.Count;
            int value = PendingLootExpectedValue;
            _lastConfiscatedLootCount = count;
            _pendingLoot.Clear();
            _lootStreak = 0;
            _lootStreakDecay = -1f;
            SuspicionPercent = 0f;
            _lootFlashTimer = 0f;
            _confiscateFlash = 1f;
            StealAlertFlash01 = 1f;

            if (sfx != null) sfx.PlaySteal();
            if (player != null)
            {
                SpawnFloatingText(player.transform.position + Vector3.up * 1.2f,
                    count > 0 ? $"! 주머니 {count}개 압수 (${value:N0} 날림)" : "! 의심 폭발 · 압수할 장물 없음",
                    new Color(1f, 0.36f, 0.30f), 2.6f);
            }
            ShowToast(count > 0
                ? $"! 장물 압수! 주머니 {count}개(${value:N0}) 날림 — 청소 돈·스킬은 그대로"
                : "! 의심 100% — 주머니가 비어 있어 잃은 것이 없다");
        }

        // ------------------------------------------------------------
        // 정산
        // ------------------------------------------------------------
        /// <summary>주머니를 트럭에서 터서 현금화한다. 정산하면 욕심 배율은 1.00부터 다시.</summary>
        public int PayoutPendingLoot(Vector3 popPos)
        {
            if (_pendingLoot.Count <= 0) return 0;
            float mult = LootMultiplier;
            int sum = 0;
            for (int i = 0; i < _pendingLoot.Count; i++)
                sum += Mathf.RoundToInt(_pendingLoot[i].cashValue * mult);
            int count = _pendingLoot.Count;

            _pendingLoot.Clear();
            _lootStreak = 0;
            _lootStreakDecay = -1f;
            Money += sum;
            LastLootCashThisStage += sum;

            SpawnFloatingText(popPos, $"장물 {count}개 정산 +${sum:N0} (×{mult:0.00})", new Color(1f, 0.86f, 0.36f), 2.6f);
            SparkleBurst.Spawn(popPos, 24, 1.3f, new Color(1f, 0.90f, 0.42f));
            if (sfx != null) sfx.PlayFanfare();
            ShowToast($"★ 장물 정산 +${sum:N0} · 욕심 배율은 ×1.00부터 다시");
            return sum;
        }

        public void ClearPendingLootForNewRun()
        {
            _pendingLoot.Clear();
            for (int i = 0; i < _revealedTreasures.Count; i++)
                if (_revealedTreasures[i] != null) Destroy(_revealedTreasures[i].gameObject);
            _revealedTreasures.Clear();
            _lootStreak = 0;
            _lootStreakDecay = -1f;
            _lootFlashTimer = 0f;
            _confiscateFlash = 0f;
            _lastConfiscatedLootCount = 0;
            LastLootCashThisStage = 0;
            _threatCam = null;
        }

        // ------------------------------------------------------------
        // 틱
        // ------------------------------------------------------------
        private void UpdateLoot(float dt)
        {
            if (_lootFlashTimer > 0f) _lootFlashTimer = Mathf.MoveTowards(_lootFlashTimer, 0f, dt * 1.4f);
            if (_confiscateFlash > 0f) _confiscateFlash = Mathf.MoveTowards(_confiscateFlash, 0f, dt * 0.45f);

            // 한동안 슈킹을 안 하면 욕심 배율이 서서히 식는다(정산 전 방치 방지)
            if (_lootStreakDecay > 0f)
            {
                _lootStreakDecay -= dt;
                if (_lootStreakDecay <= 0f && _lootStreak > 0)
                {
                    _lootStreak = Mathf.Max(0, _lootStreak - 1);
                    _lootStreakDecay = _lootStreak > 0 ? 8f : -1f;
                }
            }

            // 발견된 보물: 시간이 지나면 자동 안전 반환
            for (int i = _revealedTreasures.Count - 1; i >= 0; i--)
            {
                TreasureTarget t = _revealedTreasures[i];
                if (t == null || t.State != TreasureState.HiddenInRoom)
                {
                    _revealedTreasures.RemoveAt(i);
                    continue;
                }
                if (t.revealLife > 0f && t.revealAge >= t.revealLife)
                {
                    _revealedTreasures.RemoveAt(i);
                    ShowToast($"'{t.itemName}' 그냥 두어 의뢰인에게 자동 반환");
                    t.MarkReturned(null, 0);
                    if (t.isFromBox) Destroy(t.gameObject);
                }
            }

            // HUD용 '지금 나를 보고 있는 카메라' 갱신 (0.2초 간격)
            _threatCamRefresh -= dt;
            if (_threatCamRefresh <= 0f)
            {
                _threatCamRefresh = 0.2f;
                _threatCam = null;
                if (_stageCctvs != null && player != null)
                {
                    float best = float.MaxValue;
                    Vector3 p = player.transform.position + Vector3.up * 1.3f;
                    for (int i = 0; i < _stageCctvs.Length; i++)
                    {
                        var c = _stageCctvs[i];
                        if (c == null || c.IsBlinded) continue;
                        if (!c.CanSeePosition(p)) continue;
                        float d = (c.transform.position - p).sqrMagnitude;
                        if (d < best) { best = d; _threatCam = c; }
                    }
                }
            }
        }

        /// <summary>CCTV 노출도: 1.0 빨간불 정면 / 0.15 사각 / 0.4 아무도 못 봄.</summary>
        public float CameraExposureAt(Vector3 worldPos)
        {
            if (_stageCctvs == null) return 0.4f;
            float best = -1f;
            for (int i = 0; i < _stageCctvs.Length; i++)
            {
                var c = _stageCctvs[i];
                if (c == null || c.IsBlinded) continue;
                if (!c.CanSeePosition(worldPos)) continue;
                best = Mathf.Max(best, c.ExposureFactor01);
            }
            return best < 0f ? 0.4f : best;
        }
    }
}
