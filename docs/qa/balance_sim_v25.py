#!/usr/bin/env python3
"""
TrashCleaner3D v2.5 밸런스 시뮬레이터 (Stage 1~7 · 구매 정책 2종).

목표(2026-11-29 확정)
  · 1단계 반지하 원룸 ........... 약 15분 (튜토리얼)
  · 2~5단계(아파트/식당/펜트/공장) 각 25~35분
  · 6단계 백화점 ................ 약 40분 — 기존 스킬트리·청소 드론 편대 졸업
  · 7단계 재벌 대저택 ........... 35~40분 — 시설 파괴 + 슈킹 모듈 폭주, 질리기 직전 엔딩
  · 캠페인 합계 약 3.4~3.8시간

수치 출처(코드와 동일)
  GamePrototypeManager            HoldDurCurve · BinCaps · CurrentStageTrashBaseValue ·
                                  EffectiveHoldDuration · AutoGrabPerTick · SweepRadius ·
                                  EffectiveTrashPriceMult · VehicleSettleMultiplier · Heavy* · Mansion*
  StageLayoutSpec · InstancedTrashSwarm   스테이지별 구역·개수(1웨이브)
  StagePropLayout                 큰 봉투/얼룩 수·체력·보상
  UpgradeTreeV18                  docs/qa/tree_v18.py (C#와 같은 데이터)

한계
  Unity 에디터가 없어 1인칭 플레이 대신 이산(1초) 시뮬레이션으로 근사한다.
  · 손이 닿는 표면 쓰레기만 초당 처리할 수 있다는 '쓸기 한계(sweep)'를 모델에 넣었다.
    sweep = 2 × 흡입반경 × 이동속도 × (그 구역 표면 밀도)
  · 이동·조준·환기 손실은 스테이지별 효율 계수(0.52~0.62)로 근사하며 실제 시간은 ±20% 흔들릴 수 있다.
  · 모듈 획득 시점(6/13/20분)과 금고 슈킹 성공률은 플레이 가정값이다.
"""

import random
import sys

sys.path.insert(0, __file__.rsplit('/', 1)[0])
import tree_v18 as T

# ===================== 코드와 같은 상수 =====================
HOLD_CURVE = [1.00, 0.84, 0.70, 0.58, 0.47, 0.37, 0.28, 0.20, 0.14, 0.10, 0.07]
BIN_CAPS = [35, 50, 70, 95, 130, 180, 250, 340, 480, 680, 980, 1500]
BASE_VALUE = {1: 2, 2: 4, 3: 8, 4: 15, 5: 28, 6: 50, 7: 90}
VEHICLE_MULT = [1.00, 1.20, 1.45, 1.80]
HEAVY_HP = [0.0, 5.5, 14.0, 34.0, 60.0]
HEAVY_VALUE = [0, 60, 220, 900, 4000]
HEAVY_WEIGHT = {1: 0.62, 2: 0.26, 3: 0.09, 4: 0.03}

STAGE_NAME = {1: "반지하 원룸", 2: "아파트(방 3개)", 3: "대형 식당", 4: "펜트하우스",
              5: "대형 공장", 6: "백화점", 7: "재벌 대저택"}
STAGE_COUNT = {1: 1200, 2: 9200, 3: 37500, 4: 60000, 5: 85000, 6: 85000, 7: 110000}
STAGE_AREA = {1: 62.2, 2: 59.1, 3: 94.9, 4: 87.0, 5: 173.3, 6: 160.1, 7: 153.4}
STAGE_ROOMS = {1: 1, 2: 4, 3: 3, 4: 4, 5: 4, 6: 4, 7: 8}

PROPS = {
    1: dict(piles=8, stains=6, pile_hp=5.5, stain_hp=2.2, stain_reward=22),
    2: dict(piles=22, stains=14, pile_hp=13.0, stain_hp=2.6, stain_reward=38),
    3: dict(piles=24, stains=36, pile_hp=24.0, stain_hp=2.8, stain_reward=65),
    4: dict(piles=30, stains=20, pile_hp=40.0, stain_hp=3.2, stain_reward=110),
    5: dict(piles=40, stains=22, pile_hp=62.0, stain_hp=3.6, stain_reward=185),
    6: dict(piles=34, stains=26, pile_hp=85.0, stain_hp=4.0, stain_reward=280),
    7: dict(piles=44, stains=28, pile_hp=120.0, stain_hp=4.5, stain_reward=450),
}
TREASURE_BASE = {1: 180, 2: 700, 3: 2600, 4: 10000, 5: 40000, 6: 140000, 7: 900000}
TREASURE_PLAN = {1: 3, 2: 4, 3: 5, 4: 6, 5: 7, 6: 8, 7: 10}

MANSION_FACILITY_COST = {1: 6000000, 2: 12000000, 3: 16000000, 4: 24000000}
MANSION_FACILITY_NAME = {1: "본관 내벽 폭파", 2: "공조기 역류", 3: "전층 스프링클러", 4: "비밀 금고 개방"}
MANSION_FACILITY_GATE = {1: 0.18, 2: 0.38, 3: 0.56, 4: 0.78}   # 청소 진행률 게이트

EFF = {1: 0.62, 2: 0.60, 3: 0.58, 4: 0.56, 5: 0.54, 6: 0.54, 7: 0.55}
# GamePrototypeManager.TrashCompression
COMP = {1: 1.0, 2: 1.0, 3: 1.0, 4: 2.2, 5: 1.9, 6: 2.3, 7: 2.7}
SETTLE_TRAVEL = {1: 7.0, 2: 8.0, 3: 9.0, 4: 10.0, 5: 12.0, 6: 14.0, 7: 15.0}

CORE = {
    "hold1": (3, 25, 2.0, None, 0), "rad1": (3, 30, 2.0, "hold1", 1),
    "broom": (1, 850, 1.0, "hold1", 2), "hold2": (4, 1100, 2.2, "broom", 1),
    "rad2": (4, 1400, 2.2, "broom", 1), "vacuum": (1, 18000, 1.0, "hold2", 3),
    "hold3": (3, 24000, 2.4, "vacuum", 1), "fever": (3, 1800, 2.3, "hold2", 1),
    "bin1": (3, 28, 2.0, None, 0), "price1": (3, 35, 2.0, "bin1", 1),
    "cart": (1, 650, 1.0, "bin1", 2), "bin2": (4, 1200, 2.2, "cart", 1),
    "price2": (4, 1600, 2.25, "cart", 1), "damas": (1, 9500, 1.0, "bin2", 2),
    "bin3": (4, 16000, 2.35, "damas", 1), "combo": (3, 900, 2.25, "price1", 2),
    "truck1t": (1, 120000, 1.0, "damas", 1),
    "speed1": (3, 30, 2.0, None, 0), "mask1": (3, 30, 2.0, "speed1", 1),
    "mop": (1, 350, 1.0, "mask1", 1), "speed2": (3, 1300, 2.2, "speed1", 3),
    "mask2": (4, 1500, 2.2, "mask1", 3), "scrub": (4, 950, 2.2, "mop", 1),
    "fist1": (3, 35, 2.0, None, 0), "roomba": (3, 1800, 1.0, "fist1", 2),
    "rspd1": (3, 1600, 2.2, "roomba", 1), "fist2": (3, 1800, 2.25, "fist1", 3),
    "rspd2": (3, 18000, 2.35, "roomba", 2),
}
ROOMBA_COST = [1800, 14000, 85000]
CORE_EXTRA = {"vacuum": [("hold2", 3), ("rad2", 2)], "damas": [("bin2", 2), ("price2", 1)],
              "truck1t": [("damas", 1), ("bin3", 2)], "price2": [("cart", 1), ("price1", 2)],
              "combo": [("price1", 2)], "rspd2": [("roomba", 2), ("rspd1", 2)]}
V18 = {n["id"]: n for n in T.NODES}


def cost(p, nid):
    if nid in CORE:
        mx, base, g, _, _ = CORE[nid]
        if nid == "roomba":
            return ROOMBA_COST[min(p.lv[nid], 2)]
        return base if mx == 1 else round(base * (g ** p.lv[nid]))
    n = V18[nid]
    return round(n["base_cost"] * (n["growth"] ** p.v18[nid]))


def maxlv(p, nid):
    return CORE[nid][0] if nid in CORE else V18[nid]["max_level"]


def level(p, nid):
    return p.lv[nid] if nid in CORE else p.v18[nid]


def prereqs(p, nid):
    if nid in CORE:
        out = []
        req = CORE[nid][3]
        if req:
            out.append((req, CORE[nid][4]))
        out += CORE_EXTRA.get(nid, [])
        return out
    n = V18[nid]
    return [(n["prereq"], n["prereq_level"])] if n["prereq"] else []


def unlocked(p, nid):
    return all(level(p, a) >= b for a, b in prereqs(p, nid))


class Player:
    def __init__(self):
        self.lv = {k: 0 for k in CORE}
        self.v18 = {k: 0 for k in V18}
        self.money = 0
        self.stage = 1
        self.turbo = False
        self.antigrav = False
        self.blackcard = False
        self._s = {}

    def vsum(self, eff):
        if eff in self._s:
            return self._s[eff]
        v = sum(V18[k]["per_level"] * lv for k, lv in self.v18.items() if V18[k]["effect"] == eff)
        self._s[eff] = v
        return v

    def invalidate(self):
        self._s.clear()

    def buy(self, nid):
        c = cost(self, nid)
        if c > self.money or level(self, nid) >= maxlv(self, nid):
            return False
        self.money -= c
        if nid in CORE:
            self.lv[nid] += 1
        else:
            self.v18[nid] += 1
        self.invalidate()
        return True

    # ---------- 코드와 동일한 스탯 ----------
    @property
    def total_hold(self): return self.lv["hold1"] + self.lv["hold2"] + self.lv["hold3"]
    @property
    def total_rad(self): return self.lv["rad1"] + self.lv["rad2"]
    @property
    def total_bin(self): return self.lv["bin1"] + self.lv["bin2"] + self.lv["bin3"]
    @property
    def total_price(self): return self.lv["price1"] + self.lv["price2"]
    @property
    def total_speed(self): return self.lv["speed1"] + self.lv["speed2"]
    @property
    def total_mask(self): return self.lv["mask1"] + self.lv["mask2"]
    @property
    def total_fist(self): return self.lv["fist1"] + self.lv["fist2"]
    @property
    def has_vacuum(self): return self.lv["vacuum"] > 0
    @property
    def has_broom(self): return self.lv["broom"] > 0
    @property
    def has_orb(self): return self.vsum("orbunlock") > 0 or self.vsum("bhunlock") > 0
    @property
    def has_bh(self): return self.vsum("bhunlock") > 0
    @property
    def has_wh(self): return self.vsum("whunlock") > 0
    @property
    def vehicle_stage(self): return 3 if self.lv["truck1t"] else 2 if self.lv["damas"] else 1 if self.lv["cart"] else 0

    @property
    def hold_dur(self):
        base = HOLD_CURVE[min(self.total_hold, len(HOLD_CURVE) - 1)]
        if self.has_broom: base *= 0.86
        if self.has_vacuum: base *= 0.78
        spd = 0.90 * (1.0 + (0.10 * self.lv["fever"] if self.lv["fever"] else 0.0)) * (1 + self.vsum("hold"))
        if self.turbo: spd *= 1.45
        return max(0.05, min(1.5, base / spd))

    @property
    def grab(self):
        extra = round(self.vsum("grab")) + (1 if self.vsum("twograb") > 0 else 0)
        if self.has_vacuum: return 2 + self.lv["rad2"] + self.lv["hold3"] + extra
        if self.has_broom: return 2 + self.lv["rad1"] // 2 + self.lv["rad2"] + extra
        return 1 + self.lv["rad1"] // 3 + extra

    @property
    def bin_cap(self):
        cap = BIN_CAPS[min(self.total_bin, len(BIN_CAPS) - 1)] * (2 if self.has_vacuum else 1)
        return round(cap * (1 + self.vsum("bincap")))

    @property
    def price_mult(self):
        return (1 + self.total_price * 0.12 + self.vsum("price")) * 1.05

    @property
    def vehicle_mult(self):
        return VEHICLE_MULT[self.vehicle_stage] * (1.10 + 0.02 * min(5, self.lv["combo"]))

    @property
    def tool_rate(self):
        """프레임당 흡입 예산(60fps) — GearEffects.cs v2.5 식과 동일."""
        comp = COMP[self.stage]
        hand = self.grab / (self.hold_dur * comp)
        orb = 60 * min(3, max(1, round(0.9 * (1 + self.vsum("orbcharge"))))) / comp
        bh = 60 * min(6, max(1, 1 + round(self.vsum("bhpull")) + (self.blackhole_count - 1))) / comp
        if self.has_bh: return max(hand * 0.35, bh)
        if self.has_orb: return max(hand * 0.5, orb)
        return hand

    @property
    def blackhole_count(self):
        return 1 + round(self.vsum("bhcount")) if self.has_bh else 0

    @property
    def sweep_radius(self):
        base = 0.90 if self.has_vacuum else 0.50 if self.has_broom else 0.28
        r = base + self.total_rad * 0.08
        if self.lv["fever"]: r *= 1.10
        return r * (1 + self.vsum("radius"))

    @property
    def move_speed(self):
        return 3.85 * min(1.85 if self.stage < 7 else 2.20,
                          (1 + self.total_speed * 0.05) * (1 + min(0.35, self.vsum("move"))))

    @property
    def fist_dps(self):
        return (1.45 + self.total_fist * 0.60) / 0.12

    @property
    def scrub_rate(self):
        return (2.4 if self.lv["mop"] else 1.0) * (1 + self.lv["scrub"] * 0.12)

    @property
    def heavy_per_stage(self):
        if self.vsum("trashcan") <= 0: return 0
        return 4 + round(min(0.6, self.vsum("trashratio")) * 90)

    @property
    def heavy_hp(self):
        return HEAVY_HP[1:4]

    @property
    def heavy_dps(self):
        if self.has_bh: return 6.5 * (1 + self.vsum("bhpull")) * (1 + self.vsum("heavydmg")) * 1.6
        if self.has_orb: return 5.5 * (1 + self.vsum("orbcharge")) * (1 + self.vsum("heavydmg")) * 1.3
        tick = 2.4 if self.has_vacuum else 1.5 if self.has_broom else 1.05
        return tick * (1 + self.vsum("heavydmg")) / max(0.12, self.hold_dur)

    @property
    def gear_name(self):
        if self.has_bh: return "드론 편대"
        if self.has_orb: return "사이클론"
        if self.has_vacuum: return "진공"
        if self.has_broom: return "빗자루"
        return "맨손"


# ===================== 구매 정책 =====================
GATES = ["broom", "vacuum", "cart", "damas", "truck1t", "mop", "roomba"]
GATES += [n["id"] for n in T.NODES if n["effect"] in
          ("orbunlock", "bhunlock", "whunlock", "trashcan", "twograb")]


def gate_line(p):
    """아직 못 산 관문 → 그 선행 체인까지 우선 구매 목록으로."""
    line = []
    for g in GATES:
        if level(p, g) >= maxlv(p, g):
            continue
        line.append(g)
        for a, b in prereqs(p, g):
            if level(p, a) < b and a not in line:
                line.append(a)
    return line


def buy_some(p, policy, max_buys=3):
    bought = 0
    while bought < max_buys:
        cands = []
        pool = gate_line(p) if policy == "gates" else []
        pool += list(CORE.keys()) + list(V18.keys())
        seen = set()
        for nid in pool:
            if nid in seen:
                continue
            seen.add(nid)
            if level(p, nid) >= maxlv(p, nid) or not unlocked(p, nid):
                continue
            c = cost(p, nid)
            if c <= p.money:
                cands.append((c, nid))
        if not cands:
            break
        gate_c = [t for t in cands if t[1] in set(gate_line(p))] if policy == "gates" else []
        c, nid = (min(gate_c, key=lambda t: t[0]) if gate_c else min(cands, key=lambda t: t[0]))
        if not p.buy(nid):
            break
        bought += 1
    return bought


# ===================== 스테이지 시뮬레이션 =====================
def simulate_stage(p, stage, policy="gates", seed=7):
    rng = random.Random(seed * 100 + stage)
    p.stage = stage
    total = STAGE_COUNT[stage]
    props = PROPS[stage]
    normal_left = float(total)
    heavy_left = float(p.heavy_per_stage)
    area = STAGE_AREA[stage]

    t = 22.0 if stage == 1 else 10.0          # 진입·맵 확인·튜토리얼 안내
    income = 0.0
    loot = 0.0
    settles = 0
    buys = 0
    bin_items = 0.0
    bin_value = 0.0
    pile_time = 0.0
    stain_time = props["stains"] * (props["stain_hp"] / max(0.2, 0.85 * p.scrub_rate) + 1.6)
    treasure_at = sorted(total * (i + 0.55) / TREASURE_PLAN[stage] for i in range(TREASURE_PLAN[stage]))
    treasure_idx = 0
    facilities = []
    modules = [(6 * 60.0, "turbo"), (13 * 60.0, "blackcard"), (20 * 60.0, "antigrav")]
    module_log = []

    while normal_left + heavy_left > 0.5:
        # --- 구매 ---
        n = buy_some(p, policy)
        buys += n

        # --- 7단계 설비 (진행률 게이트 + 자금) ---
        if stage == 7:
            prog = 1.0 - (normal_left + heavy_left) / max(1.0, total)
            for f in (1, 2, 3, 4):
                if f in facilities or prog < MANSION_FACILITY_GATE[f]:
                    continue
                c = MANSION_FACILITY_COST[f]
                if p.money < c:
                    continue
                p.money -= c
                facilities.append(f)
                if f == 1:
                    normal_left = max(0.0, normal_left * 0.82)
                elif f == 2:
                    normal_left = max(0.0, normal_left * 0.80)
                elif f == 3:
                    stain_time = 0.0
                elif f == 4:
                    loot += 5 * 2.5e6 * 1.35 * 2.0
            for mt, mod in list(modules):
                if t >= mt:
                    if mod == "turbo": p.turbo = True
                    elif mod == "antigrav": p.antigrav = True
                    elif mod == "blackcard": p.blackcard = True
                    module_log.append((mod, t))
                    modules.remove((mt, mod))

        # --- 속도: 손이 닿는 표면 밀도에 의해 제한 ---
        density = max(0.3, min(normal_left, total) / area)
        sweep = 2.0 * p.sweep_radius * p.move_speed * density
        grab_rate = p.tool_rate * (1.15 if p.antigrav else 1.0)
        rate = max(0.05, min(grab_rate, sweep) * EFF[stage])

        heavy_rate = 0.0
        if heavy_left > 0.5:
            per_item = max(0.5, 20.0 / max(0.5, p.heavy_dps))   # 평균 내구도 20
            heavy_rate = EFF[stage] / per_item

        got = min(normal_left, rate)
        normal_left -= got
        bin_items += got
        bin_value += got * BASE_VALUE[stage] * p.price_mult
        if heavy_rate > 0:
            h = min(heavy_left, heavy_rate)
            heavy_left -= h
            bin_items += h
            bin_value += h * 120 * p.price_mult

        # --- 보물(슈킹) ---
        collected = total - normal_left
        while treasure_idx < len(treasure_at) and collected >= treasure_at[treasure_idx]:
            treasure_idx += 1
            base = TREASURE_BASE[stage] * rng.uniform(0.95, 1.45)
            mult = 2.2 if p.blackcard else 1.7
            gain = base * 1.35 * mult
            loot += gain
            p.money += gain

        # --- 정산 ---
        if bin_items >= p.bin_cap:
            settles += 1
            gain = bin_value * p.vehicle_mult
            income += gain
            p.money += gain
            bin_items = 0.0
            bin_value = 0.0
            travel = SETTLE_TRAVEL[stage] * (0.20 if p.vehicle_stage >= 3 else 0.5 if p.vehicle_stage == 2 else 0.85)
            t += travel + [4.0, 1.4, 0.7, 0.0][p.vehicle_stage]

        t += 1.0
        if t > 8 * 3600:
            break

    # 빈 수거통 남은 것 정산
    if bin_items > 0:
        settles += 1
        gain = bin_value * p.vehicle_mult
        income += gain
        p.money += gain

    # 큰 봉투(타격) + 얼룩
    pile_time = props["piles"] * (props["pile_hp"] / max(1.0, p.fist_dps) + 1.6)
    t += pile_time + stain_time
    income += props["piles"] * 0  # 봉투 자체 현금 보너스는 노드 전용
    income += props["stains"] * props["stain_reward"] * p.price_mult
    income += STAGE_ROOMS[stage] * (140 if stage >= 2 else 60) * (1 + (stage - 1) * 0.22)
    income += 280 * (1 + (stage - 1) * 0.22)
    income += loot
    p.money += income

    return dict(stage=stage, minutes=t / 60.0, income=income, loot=loot, settles=settles, buys=buys,
                money_end=p.money, facilities=facilities, modules=module_log, gear=p.gear_name,
                bin_cap=p.bin_cap, rate=rate, density=density)


def run(policy="gates", seed=7):
    p = Player()
    rows = [simulate_stage(p, st, policy=policy, seed=seed) for st in range(1, 8)]
    return p, rows


CONTROL = {1: (12, 18), 2: (25, 35), 3: (25, 35), 4: (25, 35), 5: (25, 35), 6: (36, 44), 7: (33, 42)}


def main():
    print("TrashCleaner3D v2.5 밸런스 시뮬레이션 (1초 이산 근사)")
    print("=" * 104)
    ok_all = True
    for policy in ("gates", "cheap"):
        p, rows = run(policy)
        total_min = sum(r["minutes"] for r in rows)
        print(f"\n[구매 정책: {policy}]  캠페인 총 {total_min:.0f}분 = {total_min/60:.2f}시간")
        print(f"{'ST':>3} {'구역':<16}{'개수':>9} {'시간':>7} {'목표':>10} {'수입':>13} {'정산':>5} {'장비':>8}")
        for r in rows:
            st = r["stage"]
            lo, hi = CONTROL[st]
            ok = lo <= r["minutes"] <= hi
            if policy == "gates":
                ok_all &= ok
            print(f"{st:>3} {STAGE_NAME[st]:<16}{STAGE_COUNT[st]:>9,} {r['minutes']:>6.1f}분 "
                  f"{lo:>3}~{hi:<3}분 ${r['income']:>11,.0f} {r['settles']:>5} {r['gear']:>8} {'OK' if ok else '!!'}")
            if r["facilities"]:
                print("      설비: " + ", ".join(MANSION_FACILITY_NAME[f] for f in r["facilities"]))
            if r["modules"]:
                print("      모듈: " + ", ".join(f"{m}({int(s//60)}분)" for m, s in r["modules"]))
        print(f"      최종 보유 현금 ${p.money:,.0f}")
    print("\n" + "=" * 104)
    print("판정:", "전 구간 목표 시간 안" if ok_all else "일부 스테이지 목표 이탈 — 개수·가격 조정 필요")
    return 0 if ok_all else 1


if __name__ == "__main__":
    sys.exit(main())
