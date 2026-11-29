using UnityEngine;
using UnityEngine.SceneManagement;

namespace TrashCleaner3D
{
    public enum StageUnlockState
    {
        Locked,
        Available,
        Cleared
    }

    public struct StageCampaignInfo
    {
        public int stageNumber;
        public string sceneName;
        public string shortName;
        public string title;
        public string sizeLabel;
        public string trashLabel;
        public string cctvLabel;
        public string clientMemo;
        public string thumbResourcePath;
        public Color themeColor;
    }

    /// <summary>
    /// Stage 1~7 캠페인 진행 상태(클리어·해금·별점) 및 씬 전환 시 플레이어 보유 현금·강화 유지 스토어.
    /// - 시작(Play) 시 OpenMindMapOnNextLoad = true → 7종 스테이지 마인드맵 즉시 노출!
    /// - Stage N 클리어 → Stage N+1 순차 해금 (PlayerPrefs 저장 + 테스트 전체해금 토글 지원)
    /// </summary>
    public static class CampaignProgressStore
    {
        public const int TotalStages = 7;

        public static readonly StageCampaignInfo[] Stages =
        {
            new StageCampaignInfo
            {
                stageNumber = 1,
                sceneName = "Room01_PlayablePrototype",
                shortName = "반지하 원룸",
                title = "직장인 반지하 원룸",
                sizeLabel = "9.4m × 7.8m · 원룸",
                trashLabel = "쓰레기 1,200개",
                cctvLabel = "CCTV 없음",
                clientMemo = "침대 밑 금반지 → 선반",
                thumbResourcePath = "StageThumbs/stage_01",
                themeColor = new Color(0.84f, 0.64f, 0.24f)
            },
            new StageCampaignInfo
            {
                stageNumber = 2,
                sceneName = "Stage02_Layout_Eunju",
                shortName = "아파트",
                title = "택배 지옥 신축 아파트 (방 3개)",
                sizeLabel = "9.6m × 8.2m · 거실·안방·작은방·주방",
                trashLabel = "쓰레기 9,200개",
                cctvLabel = "현관 홈캠 1대",
                clientMemo = "안방 화장대 은색 인식표",
                thumbResourcePath = "StageThumbs/stage_02",
                themeColor = new Color(0.46f, 0.72f, 0.94f)
            },
            new StageCampaignInfo
            {
                stageNumber = 3,
                sceneName = "Stage03_Layout_Eunju",
                shortName = "대형 식당",
                title = "200석 대형 식당 대청소",
                sizeLabel = "12.0m × 9.0m · 홀·주방·세척실",
                trashLabel = "쓰레기 37,000개",
                cctvLabel = "홀 CCTV 2대",
                clientMemo = "카운터 2달러 지폐",
                thumbResourcePath = "StageThumbs/stage_03",
                themeColor = new Color(0.94f, 0.52f, 0.22f)
            },
            new StageCampaignInfo
            {
                stageNumber = 4,
                sceneName = "Stage04_Layout_Eunju",
                shortName = "펜트하우스",
                title = "복층 펜트하우스 파티 잔해",
                sizeLabel = "11.0m × 9.0m · 더블하이트 거실·안방·다이닝",
                trashLabel = "쓰레기 60,000개",
                cctvLabel = "고급 홈캠 2대",
                clientMemo = "거실장 위 첫 돌 금반지",
                thumbResourcePath = "StageThumbs/stage_04",
                themeColor = new Color(0.92f, 0.76f, 0.30f)
            },
            new StageCampaignInfo
            {
                stageNumber = 5,
                sceneName = "Stage05_Layout_Eunju",
                shortName = "대형 공장",
                title = "폐업 직전 악덕 공장 (비자금 창고)",
                sizeLabel = "16.0m × 12.0m · 생산동 2·자재창고·사장실",
                trashLabel = "쓰레기 85,000개",
                cctvLabel = "교차 CCTV 3대",
                clientMemo = "사장실 금고 옆 법인 인감",
                thumbResourcePath = "StageThumbs/stage_05",
                themeColor = new Color(0.96f, 0.62f, 0.18f)
            },
            new StageCampaignInfo
            {
                stageNumber = 6,
                sceneName = "Stage06_Layout_Eunju",
                shortName = "백화점",
                title = "폐점 백화점 통째로 청소 (중앙 홀·명품관·푸드코트)",
                sizeLabel = "16.0m × 12.0m · 중앙 홀·명품관·푸드코트·생활관",
                trashLabel = "쓰레기 85,000개 (최대 규모)",
                cctvLabel = "중앙 감시캠 4대",
                clientMemo = "명품관 금고 옆 스마트키",
                thumbResourcePath = "StageThumbs/stage_06",
                themeColor = new Color(0.98f, 0.80f, 0.28f)
            },
            new StageCampaignInfo
            {
                stageNumber = 7,
                sceneName = "Stage07_Layout_Eunju",
                shortName = "재벌 대저택",
                title = "최종 의뢰: 재벌 회장 대저택 (비밀 금고까지)",
                sizeLabel = "10m × 8m × 3층 · 본관·차고·서재·연회장·금고",
                trashLabel = "쓰레기 110,000개 (최고 밀도)",
                cctvLabel = "저택 경비캠 3대",
                clientMemo = "비밀 금고 안 순금괴",
                thumbResourcePath = "StageThumbs/stage_07",
                themeColor = new Color(0.92f, 0.74f, 0.24f)
            }
        };

        private const string PrefClearedMask = "TC3D_ClearedMask_v15";
        private const string PrefStarsPrefix = "TC3D_StageStars_";

        private static bool _initialized;
        private static int _clearedMask;
        private static readonly int[] _stageStars = new int[TotalStages + 1];

        /// <summary>Play 시작 시 바로 7종 스테이지 마인드맵을 띄울지 여부 (최초 실행 시 true!)</summary>
        public static bool OpenMindMapOnNextLoad = true;

        /// <summary>테스트/검수용 전체 스테이지 잠금 해제 토글 (기본 false = 순차 해금)</summary>
        public static bool DevUnlockAll = false;

        // ===== 씬 전환 간 플레이어 현금 · 강화 상태 보존 (코어 28노드 + v1.8 마이크로 240노드) =====
        public static bool HasSavedPlayerState;
        public static int SavedMoney;
        public static int SavedTrustTokens;
        public static int SavedBlackMarketPts;
        public static int LvHold1, LvRad1, LvHold2, LvRad2, LvHold3, LvFever;
        public static bool HasBroom, HasVacuum;
        public static int LvBin1, LvPrice1, LvBin2, LvPrice2, LvBin3, LvComboTime;
        public static bool HasCart, HasDamas, HasTruck1Ton;
        public static int LvSpeed1, LvMask1, LvSpeed2, LvMask2, LvScrubPower;
        public static bool HasMopUnlocked;
        public static int LvFist1, LvRoombaCount, LvRoombaSpd1, LvFist2, LvRoombaSpd2;
        /// <summary>v1.8 세분화 마이크로 노드 레벨("suction_0_1:2,bin_1_0:1" 형식) — 씬 전환 시 유지.</summary>
        public static string SavedV18Nodes = "";

        private static void EnsureLoaded()
        {
            if (_initialized) return;
            _initialized = true;
            _clearedMask = PlayerPrefs.GetInt(PrefClearedMask, 0);
            for (int s = 1; s <= TotalStages; s++)
            {
                _stageStars[s] = PlayerPrefs.GetInt(PrefStarsPrefix + s, 0);
            }
        }

        public static bool IsStageCleared(int stageNum)
        {
            EnsureLoaded();
            if (stageNum < 1 || stageNum > TotalStages) return false;
            return (_clearedMask & (1 << (stageNum - 1))) != 0;
        }

        public static int GetStageStars(int stageNum)
        {
            EnsureLoaded();
            if (stageNum < 1 || stageNum > TotalStages) return 0;
            return _stageStars[stageNum];
        }

        public static bool IsStageUnlocked(int stageNum)
        {
            EnsureLoaded();
            if (stageNum <= 1) return true;
            if (stageNum > TotalStages) return false;
            if (DevUnlockAll) return true;
            return IsStageCleared(stageNum - 1);
        }

        public static StageUnlockState GetStageState(int stageNum)
        {
            EnsureLoaded();
            if (IsStageCleared(stageNum)) return StageUnlockState.Cleared;
            if (IsStageUnlocked(stageNum)) return StageUnlockState.Available;
            return StageUnlockState.Locked;
        }

        public static int ClearedStageCount
        {
            get
            {
                EnsureLoaded();
                int c = 0;
                for (int s = 1; s <= TotalStages; s++) if (IsStageCleared(s)) c++;
                return c;
            }
        }

        public static void MarkStageCleared(int stageNum, int stars = 5)
        {
            EnsureLoaded();
            if (stageNum < 1 || stageNum > TotalStages) return;
            _clearedMask |= (1 << (stageNum - 1));
            _stageStars[stageNum] = Mathf.Max(_stageStars[stageNum], Mathf.Clamp(stars, 1, 5));
            PlayerPrefs.SetInt(PrefClearedMask, _clearedMask);
            PlayerPrefs.SetInt(PrefStarsPrefix + stageNum, _stageStars[stageNum]);
            PlayerPrefs.Save();
        }

        public static void ResetCampaignProgress()
        {
            _initialized = true;
            _clearedMask = 0;
            for (int s = 1; s <= TotalStages; s++)
            {
                _stageStars[s] = 0;
                PlayerPrefs.DeleteKey(PrefStarsPrefix + s);
            }
            PlayerPrefs.DeleteKey(PrefClearedMask);
            PlayerPrefs.Save();
            HasSavedPlayerState = false;
            SavedMoney = 0;
            SavedTrustTokens = 0;
            SavedBlackMarketPts = 0;
            LvHold1 = LvRad1 = LvHold2 = LvRad2 = LvHold3 = LvFever = 0;
            HasBroom = HasVacuum = false;
            LvBin1 = LvPrice1 = LvBin2 = LvPrice2 = LvBin3 = LvComboTime = 0;
            HasCart = HasDamas = HasTruck1Ton = false;
            LvSpeed1 = LvMask1 = LvSpeed2 = LvMask2 = LvScrubPower = 0;
            HasMopUnlocked = false;
            LvFist1 = LvRoombaCount = LvRoombaSpd1 = LvFist2 = LvRoombaSpd2 = 0;
            SavedV18Nodes = "";
        }

        public static StageCampaignInfo GetInfo(int stageNum)
        {
            int idx = Mathf.Clamp(stageNum - 1, 0, Stages.Length - 1);
            return Stages[idx];
        }

        public static int DetectStageFromActiveScene()
        {
            string name = SceneManager.GetActiveScene().name;
            for (int i = 0; i < Stages.Length; i++)
            {
                if (Stages[i].sceneName == name) return Stages[i].stageNumber;
            }
            return 1;
        }

        public static bool CanLoadStageScene(int stageNum)
        {
            var info = GetInfo(stageNum);
            return Application.CanStreamedLevelBeLoaded(info.sceneName);
        }

        /// <summary>[v2.5] 7단계 = 재벌 회장 대저택(시설 파괴 + 슈킹 모듈 전용 스테이지).</summary>
        public static bool IsMansionStage(int stageNum) => Mathf.Clamp(stageNum, 1, TotalStages) == 7;
    }
}
