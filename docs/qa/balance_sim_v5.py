#!/usr/bin/env python3
"""
TrashCleaner3D v4.0 — 총량제 추출(Extraction) + 성역(Hideout) 인크리멘탈 밸런스 시뮬

검증 항목
  1) 1억 unit 총량이 8개 섹터에 배분될 때 섹터별 예상 클리어 시간
  2) 밀도(D)·동시 수거(G)·사이클(T) 조합이 섹터별 요구 처리량을 만족하는지
  3) 회수물(스크랩) 비율로 본 가방 충전 시간, 원정(트럭 적재) 횟수, 악취 0→100% 창
  4) 누적 수입 대비 강화 게이트 비용의 지불 가능 시점(막힘 구간 탐지)
  5) 청소 + 왕복 + 하이드아웃 가공을 포함한 캠페인 총 플레이타임

실행: python3 docs/qa/balance_sim_v4.py
"""
TOTAL_UNITS = 100_000_000
SCRAP_RATE = 0.05          # 정화 100 unit당 돈이 되는 회수물 5 unit
SCRAP_PER_100 = SCRAP_RATE * 100

# 섹터: id, 이름, 구역, 총량, 회수물 단가($/unit), 가방 용량(회수물),
#       바이옴 악취 상승(%/s), 심도 계수
SECTORS = [
    ("S1", "앞마당",              "Z1",   900_000,  2.0,   6_000, 0.18, 1.15),
    ("S2", "폐차장 안쪽",          "Z1", 1_580_000,  2.0,  10_000, 0.18, 1.15),
    ("S3", "침수 창고",            "Z2", 2_700_000,  4.0,  18_000, 0.20, 1.30),
    ("S4", "물에 잠긴 지하 주차장", "Z2", 4_700_000,  4.0,  32_000, 0.20, 1.30),
    ("S5", "화학 공장",            "Z3", 8_200_000,  7.0,  55_000, 0.22, 1.25),
    ("S6", "공장 하부 탱크",        "Z3",14_300_000,  7.0,  95_000, 0.22, 1.25),
    ("S7", "지하 벙커",            "Z4",24_800_000, 11.0, 170_000, 0.25, 1.50),
    ("S8", "벙커 심층 금고",        "Z4",42_820_000, 11.0, 320_000, 0.25, 1.50),
]

# 강화 게이트: id, 이름, 비용($), 덩어리 1개당 unit(D), 동시 수거(G), 사이클(초)
GATES = [
    ("base",      "그랩팩 기본 (봉투 100 × 양손)",   0,          100,   2, 0.50),
    ("drone1",    "호위 드론 1대 (동시 수거 +1.5)",   60_000,      100, 3.5, 0.50),
    ("bale",      "압축 베일 뜯기 (250)",            150_000,     250,   2, 0.42),
    ("clone4",    "복제손 4개",                      450_000,     250,   4, 0.48),
    ("block",     "고밀도 블록 절단 (600)",          1_300_000,   600,   2, 0.33),
    ("block4",    "블록 + 복제손 4개",               3_200_000,   600,   4, 0.38),
    ("hyper",     "초고밀도 블록 (1,500)",           6_500_000, 1_500,   3, 0.41),
    ("container", "컨테이너 압축 (3,800)",          15_000_000, 3_800,   2, 0.40),
]
GATE_MAP = {
    "S1": "base",    "S2": "drone1",
    "S3": "bale",    "S4": "clone4",
    "S5": "block",   "S6": "block4",
    "S7": "hyper",   "S8": "container",
}

TRUCK_BAGS = 2           # 트럭 적재함 = 가방 2개분
ROUND_TRIP_S = 90        # 가방 1회분을 트럭에 비우고 돌아오는 평균 왕복(초)
HOME_PER_TRIP_S = 60     # 귀환 1회당 정산·분쇄·수리·꾸미기 평균(초)


def gate(gid):
    for g in GATES:
        if g[0] == gid:
            return g
    raise KeyError(gid)


def unit_rate(g):
    _, _, _, d, n, t = g
    return d * n / t


def scrap_rate(rate):
    return rate * SCRAP_RATE


def stench_window(sec, resist=0.0):
    _, _, _, _, _, _, base, depth = sec
    return 100.0 / (base * (1.0 + depth) / 2.0 * (1.0 - resist))


def main():
    rows = []
    cum_income = 0.0
    blocked = []
    clean_s = travel_s = home_s = 0.0

    for sec in SECTORS:
        sid, name, zone, vol, price, bag, _base, _depth = sec
        g = gate(GATE_MAP[sid])
        rate = unit_rate(g)
        clean = vol / rate
        scrap = vol * SCRAP_RATE
        bag_fill = bag / scrap_rate(rate)
        trips = scrap / (bag * TRUCK_BAGS)
        income = scrap * price

        if cum_income < g[2]:
            blocked.append(f"{sid} 진입 시 '{g[1]}' ${g[2]:,} 필요 / 누적 ${cum_income:,.0f}")
        cum_income += income

        clean_s += clean
        travel_s += trips * ROUND_TRIP_S
        home_s += trips * HOME_PER_TRIP_S

        rows.append(dict(
            id=sid, name=name, zone=zone, vol=vol, rate=rate,
            minutes=clean / 60.0, gate=g[1], bag_min=bag_fill / 60.0,
            trips=trips, income=income, cum=cum_income,
            win=stench_window(sec), win_mask=stench_window(sec, 0.45),
            ok=cum_income - income >= g[2],
        ))

    hdr = (f"{'섹터':<4}{'이름':<20}{'총량':>13}{'unit/s':>8}{'분':>6}{'가방충전':>7}{'원정':>5}"
           f"{'수입$':>11}{'누적$':>12}{'악취0→100':>10}{'가면':>7}")
    print(hdr)
    for r in rows:
        print(f"{r['id']:<4}{r['name']:<20}{r['vol']:>13,}{r['rate']:>8,.0f}{r['minutes']:>6.1f}"
              f"{r['bag_min']:>7.1f}{r['trips']:>5.1f}{r['income']:>11,.0f}{r['cum']:>12,.0f}"
              f"{r['win']:>9.0f}s{r['win_mask']:>6.0f}s")

    total = clean_s + travel_s + home_s
    gate_sum = sum(g[2] for g in GATES)
    print()
    print(f"총량 합계        : {sum(r['vol'] for r in rows):,} / {TOTAL_UNITS:,}")
    print(f"청소 시간        : {clean_s/3600:.2f} h")
    print(f"트럭 왕복 이동    : {travel_s/3600:.2f} h ({sum(r['trips'] for r in rows):.1f}회 × {ROUND_TRIP_S}s)")
    print(f"하이드아웃 가공   : {home_s/3600:.2f} h")
    print(f"총 플레이타임     : {total/3600:.2f} h")
    print(f"누적 수입        : ${cum_income:,.0f}")
    print(f"강화 게이트 합    : ${gate_sum:,} ({gate_sum/cum_income:.0%} of 수입)")
    print("막힘 구간        :", "없음" if not blocked else "")
    for b in blocked:
        print("  -", b)
    print(f"원정 1회 평균     : {(clean_s + travel_s)/sum(r['trips'] for r in rows)/60:.1f}분 (청소+왕복)")


def scale_table():
    """총량 스케일별 플레이타임(섹터 배분 비율 고정, 선형 환산)."""
    base = sum(sec[3] for sec in SECTORS)
    clean = sum(sec[3] / unit_rate(gate(GATE_MAP[sec[0]])) for sec in SECTORS)
    trips = sum(sec[3] * SCRAP_RATE / (sec[5] * TRUCK_BAGS) for sec in SECTORS)
    print("\n총량 스케일 표 (같은 배분 비율·같은 장비 곡선)")
    print(f"{'총량':>14}{'청소 h':>8}{'왕복 h':>8}{'가공 h':>8}{'총 h':>8}")
    for total_units in (40_000_000, 60_000_000, 100_000_000, 150_000_000):
        k = total_units / base
        c = clean * k / 3600
        t = trips * k * ROUND_TRIP_S / 3600
        h = trips * k * HOME_PER_TRIP_S / 3600
        print(f"{total_units:>14,}{c:>8.2f}{t:>8.2f}{h:>8.2f}{c+t+h:>8.2f}")


if __name__ == "__main__":
    main()
    scale_table()
