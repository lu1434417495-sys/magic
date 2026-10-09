#!/usr/bin/env python3
"""半巨人（提案第五版）与人类（生产内容）生命值的精确分布对照。

计算方法是逐次骰池卷积，不用蒙特卡洛：每个分支都得到完整概率质量函数，
分位数、期望、标准差和"半巨人生命高于人类"的概率都由它精确求出。

规则来源（运行时会读取或校验，不一致时直接报错）：
- 出生生命 = max(1, INITIAL_HP_BASE + 种族骰满值 + 2 × 体质调整值)
  scripts/systems/progression/CharacterCreationService.cs
- 晋升增量 = max(1, 种族骰 + 职业骰 + 2 × 体质调整值)
  scripts/systems/progression/ProgressionService.cs
- 体质调整值 = floor((体质 − 10) / 2)        scripts/player/progression/AttributeSnapshot.cs
- 人物生命百分比（战士“强健”）作用于纯人物生命并向下取整，固定生命修正在其后叠加
  scripts/systems/attributes/AttributeService.cs
- 基础ROLL每项 = max(下限, 5d3 − 1)           scripts/ui/CharacterCreationWindow.cs
- 职业生命骰、人类种族骰、人类出身加值读自 data/configs/json/ 下的生产内容。
- 半巨人尚未进入生产内容，阶段骰数与体质修正取自
  docs/proposals/progression/half_giant_race_design.md 第3、5节（第五版）。

分支模型（与提案 5.1 节一致）：角色在 G18 出生；每一列假设首次就职前已处在该阶段，
随后连续完成 N 次同一职业晋升且阶段不变。等级上限 20 依用户设定，不是当前 max_rank。

用法：
    python tools/race_hp_analysis/half_giant_vs_human_hp.py [--out tmp/half_giant_hp]
输出 data.json、summary.csv、pairwise.csv、可直接打开的 report.html，
以及发布 Artifact 用的页面主体 report_artifact.html。
"""
from __future__ import annotations

import argparse
import csv
import json
import re
import sys
from dataclasses import dataclass, field
from datetime import date
from pathlib import Path

import numpy as np

REPO = Path(__file__).resolve().parents[2]
CONTENT = REPO / "data" / "configs" / "json"
TEMPLATE = Path(__file__).with_name("report_template.html")

MAX_LEVEL = 20
P_GRID = [0.0, 0.5] + [float(p) for p in range(1, 100)] + [99.5, 100.0]
EPS = 1e-12

# 半巨人第五版提案：G18 出生，种族骰面固定为 4，阶段只覆盖骰数；体质为种族总修正。
HALF_GIANT_DIE_SIDES = 4
HALF_GIANT_BIRTH_DICE = 2
HALF_GIANT_BIRTH_CON_BONUS = 1
HALF_GIANT_STAGES = [
    # key, 阶段名, G 范围, 骰数, 体质总修正, 力量总修正
    ("hg_g18", "初始潜力", "G18–49", 2, 1, 1),
    ("hg_g50", "筋力渐成", "G50–79", 3, 1, 2),
    ("hg_g80", "骨架强健", "G80–109", 4, 2, 3),
    ("hg_g110", "血统渐显", "G110–129", 5, 3, 4),
    ("hg_g130", "巨力成型", "G130–149", 5, 3, 5),
    ("hg_g150", "潜力完全展开", "G150", 6, 4, 6),
]


# ---------------------------------------------------------------------------
# 读取并校验生产规则
# ---------------------------------------------------------------------------

def _read_text(rel: str) -> str:
    return (REPO / rel).read_text(encoding="utf-8")


def _cs_int(rel: str, name: str) -> int:
    match = re.search(rf"\b{name}\s*=\s*(-?\d+)", _read_text(rel))
    if not match:
        raise SystemExit(f"无法在 {rel} 中找到常量 {name}")
    return int(match.group(1))


def _require_source(rel: str, snippet: str, meaning: str) -> None:
    if re.sub(r"\s+", "", snippet) not in re.sub(r"\s+", "", _read_text(rel)):
        raise SystemExit(f"{rel} 不再包含预期公式（{meaning}）：{snippet}\n请先核对规则再更新本脚本。")


def _entries(path: Path) -> list[dict]:
    data = json.loads(path.read_text(encoding="utf-8"))
    return data["entries"] if isinstance(data, dict) else data


@dataclass(frozen=True)
class Profession:
    key: str
    label: str
    sides: int
    percent: int  # 人物生命百分比（character_hp_max_percent_bonus）
    percent_unlock_rank: int
    members: tuple[str, ...]


@dataclass(frozen=True)
class Variant:
    key: str
    label: str
    short: str
    group: str  # human | half_giant
    base: str  # 计算所用的底层分布 key
    flat: int  # 在百分比之后叠加的固定生命
    dice_count: int
    dice_sides: int
    birth_dice: int
    birth_con_bonus: int
    stage_con_bonus: int
    note: str = ""
    origins: tuple[str, ...] = field(default_factory=tuple)


@dataclass
class Rules:
    roll_count: int
    roll_sides: int
    roll_offset: int
    roll_floor: int
    hp_base: int
    professions: list[Profession]
    variants: list[Variant]
    sources: dict


def load_rules() -> Rules:
    ui = "scripts/ui/CharacterCreationWindow.cs"
    creation = "scripts/systems/progression/CharacterCreationService.cs"
    progression = "scripts/systems/progression/ProgressionService.cs"
    snapshot = "scripts/player/progression/AttributeSnapshot.cs"
    attributes = "scripts/systems/attributes/AttributeService.cs"

    _require_source(snapshot, "CalculateScoreModifier(int score) => Mathf.FloorToInt((score - 10) / 2.0f);",
                    "体质调整值")
    _require_source(progression, "Mathf.Max(racialHitDieRoll, 1) + Mathf.Max(professionHitDieRoll, 1)"
                    " + CalculateConstitutionModifier(constitutionValue) * 2", "晋升增量")
    _require_source(creation, "INITIAL_HP_BASE + racialHitDieSides"
                    " + ProgressionService.CalculateConstitutionModifier(constitutionValue) * 2", "出生生命")
    _require_source(attributes, "derivedValue = CalculateCharacterHpMax( GetPersistentBaseValue(HP_MAX),",
                    "人物生命百分比作用于纯人物生命")
    _require_source(attributes, "return Mathf.FloorToInt((float)baseValue * (100 + percentBonus) / 100.0f);",
                    "人物生命百分比向下取整")

    # 技能：找出职业授予的人物生命百分比被动。
    skill_hp_percent: dict[str, int] = {}
    for path in sorted((CONTENT / "skills").glob("*.json")):
        for skill in _entries(path):
            if not isinstance(skill, dict):
                continue
            total = sum(int(m.get("value", 0)) for m in skill.get("attribute_modifiers") or []
                        if m.get("attribute_id") == "character_hp_max_percent_bonus"
                        and m.get("mode", "flat") != "percent")
            if total:
                skill_hp_percent[skill["skill_id"]] = total

    groups: dict[tuple[int, int, int], list[tuple[str, str]]] = {}
    for prof in _entries(CONTENT / "professions" / "content.json"):
        percent, unlock = 0, 0
        for grant in prof.get("granted_skills") or []:
            bonus = skill_hp_percent.get(grant["skill_id"], 0)
            if bonus:
                percent += bonus
                unlock = max(unlock, int(grant.get("unlock_rank", 1)))
        groups.setdefault((int(prof["hit_die_sides"]), percent, unlock), []).append(
            (prof["profession_id"], prof["display_name"]))
    professions = []
    for (sides, percent, unlock), members in sorted(groups.items()):
        names = " / ".join(name for _, name in members)
        label = f"d{sides} {names}" + (f"（强健 +{percent}%）" if percent else "")
        key = members[0][0] if len(members) == 1 else f"d{sides}"
        professions.append(Profession(key, label, sides, percent, unlock, tuple(pid for pid, _ in members)))

    # 人类：种族骰与出身。
    human = next(r for r in _entries(CONTENT / "races" / "content.json") if r["race_id"] == "human")
    human_sides = int(human["hit_die_sides"])
    traits = {t["trait_id"]: t for t in _entries(CONTENT / "traits" / "traits.json")}

    def trait_hp_percent(trait_ids):
        return sum(int(m["value"]) for tid in trait_ids for m in traits.get(tid, {}).get("attribute_modifiers", [])
                   if m.get("attribute_id") == "hp_max" and m.get("mode") == "percent")

    if trait_hp_percent(human.get("trait_ids", [])):
        raise SystemExit("人类种族 trait 出现 hp_max 百分比修正，本脚本尚未建模。")

    combos: dict[tuple[int, int], list[str]] = {}
    for origin in _entries(CONTENT / "origins" / "content.json"):
        if "human" not in origin.get("allowed_race_ids", []):
            continue
        if trait_hp_percent(origin.get("trait_ids", [])):
            raise SystemExit(f"出身 {origin['origin_id']} 的 trait 带 hp_max 百分比，本脚本尚未建模。")
        con = sum(int(m["value"]) for m in origin.get("attribute_modifiers", [])
                  if m["attribute_id"] == "constitution" and m.get("mode", "flat") == "flat")
        flat = sum(int(m["value"]) for m in origin.get("attribute_modifiers", [])
                   if m["attribute_id"] == "hp_max" and m.get("mode", "flat") == "flat")
        name = origin["display_name"]
        if origin.get("allows_attribute_choice"):
            combos.setdefault((con + 1, flat), []).append(f"{name}（自选+1给体质）")
            combos.setdefault((con, flat), []).append(f"{name}（自选+1给其他属性）")
        else:
            combos.setdefault((con, flat), []).append(name)

    variants: list[Variant] = []
    for (con, flat), names in sorted(combos.items(), key=lambda kv: (-kv[0][0], -kv[0][1])):
        key = f"human_c{con}_f{flat}"
        short = "人类·" + names[0].split("（")[0] + ("" if len(names) == 1 else f"等{len(names)}种")
        if len(names) == 1:
            short = "人类·" + names[0]
        bonus = []
        if con:
            bonus.append(f"体质+{con}")
        if flat:
            bonus.append(f"生命+{flat}")
        label = "人类 " + ("、".join(bonus) if bonus else "无生命相关加值")
        variants.append(Variant(key, label, short, "human", f"human_c{con}", flat, 1, human_sides, 1, con, con,
                                note="、".join(names), origins=tuple(names)))

    for key, name, g_range, dice, con, strength in HALF_GIANT_STAGES:
        base = key
        for other_key, _, _, other_dice, other_con, _ in HALF_GIANT_STAGES:
            if other_dice == dice and other_con == con:
                base = other_key  # 骰数与体质都相同的阶段（G110/G130）共用一份分布
                break
        variants.append(Variant(key, f"半巨人 {g_range} {dice}d{HALF_GIANT_DIE_SIDES}", f"半巨人 {g_range}",
                                "half_giant", base, 0, dice, HALF_GIANT_DIE_SIDES, HALF_GIANT_BIRTH_DICE,
                                HALF_GIANT_BIRTH_CON_BONUS, con,
                                note=f"{name}：力量+{strength}、体质+{con}、{dice}d{HALF_GIANT_DIE_SIDES}"))

    return Rules(
        roll_count=_cs_int(ui, "DiceCount"),
        roll_sides=_cs_int(ui, "DiceSides"),
        roll_offset=_cs_int(ui, "DiceOffset"),
        roll_floor=_cs_int(ui, "DiceValueFloor"),
        hp_base=_cs_int(creation, "INITIAL_HP_BASE"),
        professions=professions,
        variants=variants,
        sources={
            "roll": ui, "birth": creation, "gain": progression, "modifier": snapshot, "percent": attributes,
            "professions": "data/configs/json/professions/content.json",
            "human": "data/configs/json/races/content.json + origins/content.json",
            "half_giant": "docs/proposals/progression/half_giant_race_design.md（第五版，未落地）",
        },
    )


# ---------------------------------------------------------------------------
# 精确分布
# ---------------------------------------------------------------------------

class Pmf:
    """整数支撑上的概率质量函数：值 lo, lo+1, ... 对应 p[0], p[1], ..."""

    __slots__ = ("lo", "p")

    def __init__(self, lo: int, p) -> None:
        p = np.asarray(p, dtype=np.float64)
        nz = np.flatnonzero(p > 0)
        if nz.size == 0:
            raise ValueError("empty pmf")
        self.lo = int(lo) + int(nz[0])
        self.p = p[nz[0]: nz[-1] + 1]

    @staticmethod
    def point(value: int) -> "Pmf":
        return Pmf(value, [1.0])

    @staticmethod
    def die(sides: int) -> "Pmf":
        return Pmf(1, np.full(sides, 1.0 / sides))

    @property
    def hi(self) -> int:
        return self.lo + len(self.p) - 1

    @property
    def values(self) -> np.ndarray:
        return np.arange(self.lo, self.hi + 1)

    def __add__(self, other: "Pmf") -> "Pmf":
        return Pmf(self.lo + other.lo, np.convolve(self.p, other.p))

    def shift(self, k: int) -> "Pmf":
        return Pmf(self.lo + k, self.p)

    def clamp_min(self, floor: int) -> "Pmf":
        if self.lo >= floor:
            return self
        below = self.values < floor
        kept = self.p[~below]
        mass = self.p[below].sum()
        if kept.size == 0:
            return Pmf.point(floor)
        start = self.lo + int(below.sum())
        out = np.concatenate(([0.0] * (start - floor), kept))
        out[0] += mass
        return Pmf(floor, out)

    def map(self, fn) -> "Pmf":
        mapped = np.array([fn(int(v)) for v in self.values])
        lo, hi = int(mapped.min()), int(mapped.max())
        out = np.zeros(hi - lo + 1)
        np.add.at(out, mapped - lo, self.p)
        return Pmf(lo, out)

    def mean(self) -> float:
        return float(np.dot(self.values, self.p))

    def sd(self) -> float:
        m = self.mean()
        return float(np.sqrt(np.dot((self.values - m) ** 2, self.p)))

    def cdf(self) -> np.ndarray:
        return np.cumsum(self.p)

    def quantile(self, percent: float) -> int:
        if percent <= 0:
            return self.lo
        if percent >= 100:
            return self.hi  # 理论最高：尾部概率可能远小于 EPS，不能走累计概率查找
        idx = int(np.searchsorted(self.cdf(), percent / 100.0 - EPS, side="left"))
        return self.lo + min(idx, len(self.p) - 1)

    def quantiles(self, grid) -> list[int]:
        cdf = self.cdf()
        out = []
        for percent in grid:
            if percent <= 0:
                out.append(self.lo)
                continue
            if percent >= 100:
                out.append(self.hi)
                continue
            idx = int(np.searchsorted(cdf, percent / 100.0 - EPS, side="left"))
            out.append(self.lo + min(idx, len(self.p) - 1))
        return out

    def prob_le(self, x: np.ndarray) -> np.ndarray:
        cdf = self.cdf()
        idx = np.asarray(x) - self.lo
        res = np.where(idx >= len(cdf), 1.0, 0.0)
        inside = (idx >= 0) & (idx < len(cdf))
        res[inside] = cdf[idx[inside]]
        return res

    def prob_eq(self, x: np.ndarray) -> np.ndarray:
        idx = np.asarray(x) - self.lo
        res = np.zeros(len(idx))
        inside = (idx >= 0) & (idx < len(self.p))
        res[inside] = self.p[idx[inside]]
        return res


def mixture(parts: list[tuple[float, Pmf]]) -> Pmf:
    lo = min(p.lo for _, p in parts)
    hi = max(p.hi for _, p in parts)
    out = np.zeros(hi - lo + 1)
    for weight, pmf in parts:
        out[pmf.lo - lo: pmf.hi - lo + 1] += weight * pmf.p
    return Pmf(lo, out)


def compare(a: Pmf, b: Pmf, b_shift: int = 0) -> tuple[float, float]:
    """独立抽取时 P(A > B + shift) 与 P(A = B + shift)。"""
    v = a.values - b_shift
    gt = float(np.dot(a.p, b.prob_le(v - 1)))
    eq = float(np.dot(a.p, b.prob_eq(v)))
    return gt, eq


def dice_pool(count: int, sides: int) -> Pmf:
    pmf = Pmf.point(0)
    for _ in range(count):
        pmf = pmf + Pmf.die(sides)
    return pmf


def modifier(score: int) -> int:
    return (score - 10) // 2


class Model:
    def __init__(self, rules: Rules) -> None:
        self.rules = rules
        roll = Pmf.point(rules.roll_offset)
        for _ in range(rules.roll_count):
            roll = roll + Pmf.die(rules.roll_sides)
        self.roll = roll.map(lambda v: max(rules.roll_floor, v))
        self.cons = list(range(self.roll.lo, self.roll.hi + 1))
        self.con_weight = {c: float(self.roll.p[c - self.roll.lo]) for c in self.cons}
        self.bases: dict[str, Variant] = {}
        for v in rules.variants:
            self.bases.setdefault(v.base, v)
        self._cache: dict = {}

    def gain(self, base: str, con: int, sides: int) -> Pmf:
        key = ("gain", base, con, sides)
        if key not in self._cache:
            v = self.bases[base]
            racial = dice_pool(v.dice_count, v.dice_sides)
            total = (racial + Pmf.die(sides)).shift(2 * modifier(con + v.stage_con_bonus))
            self._cache[key] = total.clamp_min(1)
        return self._cache[key]

    def birth(self, base: str, con: int) -> int:
        v = self.bases[base]
        return max(1, self.rules.hp_base + v.birth_dice * v.dice_sides + 2 * modifier(con + v.birth_con_bonus))

    def base_series(self, base: str, con: int, sides: int) -> list[Pmf]:
        """纯人物生命（百分比之前）在 0..MAX_LEVEL 次晋升后的分布。"""
        key = ("base", base, con, sides)
        if key not in self._cache:
            gain = self.gain(base, con, sides)
            series = [Pmf.point(self.birth(base, con))]
            for _ in range(MAX_LEVEL):
                series.append(series[-1] + gain)
            self._cache[key] = series
        return self._cache[key]

    def final(self, base: str, con, prof: Profession, level: int) -> Pmf:
        """面板最大生命（不含固定生命修正）。con 为 'mix' 时按基础ROLL加权。"""
        key = ("final", base, con, prof.key, level)
        if key in self._cache:
            return self._cache[key]
        if con == "mix":
            pmf = mixture([(self.con_weight[c], self.final(base, c, prof, level)) for c in self.cons])
        else:
            pmf = self.base_series(base, con, prof.sides)[level]
            if prof.percent and level >= prof.percent_unlock_rank:
                pct = 100 + prof.percent
                pmf = pmf.map(lambda x: (x * pct) // 100)
        self._cache[key] = pmf
        return pmf

    def win(self, hg: Variant, human: Variant, con, prof: Profession, level: int) -> tuple[float, float]:
        """同一组基础ROLL下 P(半巨人 > 人类) 与 P(相等)。"""
        if con == "mix":
            gt = eq = 0.0
            for c in self.cons:
                g, e = self.win(hg, human, c, prof, level)
                gt += self.con_weight[c] * g
                eq += self.con_weight[c] * e
            return gt, eq
        a = self.final(hg.base, con, prof, level).shift(hg.flat)
        b = self.final(human.base, con, prof, level)
        return compare(a, b, human.flat)


# ---------------------------------------------------------------------------
# 提案数值核对（第五版 5.1 节，战士 RAW 体质 10）
# ---------------------------------------------------------------------------

PROPOSAL_CHECKS = {
    # key: {level: (全最低, 期望表值, 全满)}, 以及 20 级 5%/95% 分位
    "hg_g18": {"rows": {1: (20, 29, 38), 5: (34, 79, 124), 10: (52, 142, 232), 20: (88, 268, 448)}, "q": (240, 297)},
    "hg_g50": {"rows": {1: (21, 32, 43), 5: (40, 94, 148), 10: (64, 172, 280), 20: (112, 328, 544)}, "q": (298, 358)},
    "hg_g80": {"rows": {1: (25, 37, 50), 5: (58, 121, 184), 10: (100, 226, 352), 20: (184, 436, 688)}, "q": (404, 469)},
    "hg_g110": {"rows": {1: (26, 40, 55), 5: (64, 136, 208), 10: (112, 256, 400), 20: (208, 496, 784)}, "q": (463, 530)},
    "hg_g130": {"rows": {1: (26, 40, 55), 5: (64, 136, 208), 10: (112, 256, 400), 20: (208, 496, 784)}, "q": (463, 530)},
    "hg_g150": {"rows": {1: (30, 46, 62), 5: (82, 163, 244), 10: (148, 310, 472), 20: (280, 604, 928)}, "q": (570, 639)},
    "human_c0": {"rows": {20: (None, 256, None)}, "q": None},
}


def run_checks(model: Model) -> list[dict]:
    warrior = next(p for p in model.rules.professions if p.percent)
    raw_con = 10
    results = []
    for key, spec in PROPOSAL_CHECKS.items():
        variant = next((v for v in model.rules.variants if v.key == key), None)
        base = variant.base if variant else key
        for level, (lo, expect, hi) in spec["rows"].items():
            pmf = model.final(base, raw_con, warrior, level)
            gain_mean = model.gain(base, raw_con, warrior.sides).mean()
            table_expect = int((model.birth(base, raw_con) + level * gain_mean) * (100 + warrior.percent) // 100)
            got = (pmf.lo, table_expect, pmf.hi)
            want = (lo, expect, hi)
            ok = all(w is None or w == g for w, g in zip(want, got))
            results.append({"case": f"{key} 战士{level}级 最低/期望表值/最高", "want": want, "got": got, "ok": ok,
                            "exact_mean": round(pmf.mean(), 3)})
        if spec["q"]:
            pmf = model.final(base, raw_con, warrior, 20)
            got = (pmf.quantile(5), pmf.quantile(95))
            results.append({"case": f"{key} 战士20级 5%/95%分位", "want": spec["q"], "got": got,
                            "ok": tuple(spec["q"]) == got})
    return results


# ---------------------------------------------------------------------------
# 输出
# ---------------------------------------------------------------------------

_ALPHABET = "0123456789ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz-_"


def encode_quantiles(values: list[int]) -> str:
    """单调分位数列：首值十进制 + ':' + 逐项增量（<64 用单字符，否则 ~n.）。"""
    parts = [str(values[0]), ":"]
    for prev, cur in zip(values, values[1:]):
        d = cur - prev
        parts.append(_ALPHABET[d] if 0 <= d < 63 else f"~{d}.")
    return "".join(parts)


def build(model: Model, out_dir: Path) -> dict:
    rules = model.rules
    cons_keys = [str(c) for c in model.cons] + ["mix"]
    con_values = model.cons + ["mix"]
    humans = [v for v in rules.variants if v.group == "human"]
    giants = [v for v in rules.variants if v.group == "half_giant"]
    base_keys = list(model.bases)

    quant: dict = {}
    stats: dict = {}
    for base in base_keys:
        quant[base], stats[base] = {}, {}
        for ck, con in zip(cons_keys, con_values):
            quant[base][ck], stats[base][ck] = {}, {}
            for prof in rules.professions:
                q_series, m_series, s_series = [], [], []
                for level in range(MAX_LEVEL + 1):
                    pmf = model.final(base, con, prof, level)
                    q_series.append(encode_quantiles(pmf.quantiles(P_GRID)))
                    m_series.append(round(pmf.mean(), 3))
                    s_series.append(round(pmf.sd(), 3))
                quant[base][ck][prof.key] = q_series
                stats[base][ck][prof.key] = {"mean": m_series, "sd": s_series}

    win: dict = {}
    for hg in giants:
        if hg.base != hg.key:
            continue
        win[hg.key] = {}
        for hu in humans:
            win[hg.key][hu.key] = {}
            for ck, con in zip(cons_keys, con_values):
                win[hg.key][hu.key][ck] = {}
                for prof in rules.professions:
                    gts, eqs = [], []
                    for level in range(MAX_LEVEL + 1):
                        gt, eq = model.win(hg, hu, con, prof, level)
                        gts.append(round(gt * 10000))
                        eqs.append(round(eq * 10000))
                    win[hg.key][hu.key][ck][prof.key] = {"gt": gts, "eq": eqs}

    sides_list = sorted({p.sides for p in rules.professions})
    gain: dict = {}
    for base in base_keys:
        gain[base] = {}
        for ck, con in zip(cons_keys, con_values):
            gain[base][ck] = {}
            for sides in sides_list:
                if con == "mix":
                    pmf = mixture([(model.con_weight[c], model.gain(base, c, sides)) for c in model.cons])
                else:
                    pmf = model.gain(base, con, sides)
                gain[base][ck][str(sides)] = {"lo": pmf.lo, "p": [round(float(x), 7) for x in pmf.p],
                                              "mean": round(pmf.mean(), 4), "sd": round(pmf.sd(), 4)}

    dice = {}
    for label, count, sides in [("d8", 1, 8)] + [(f"{k}d4", k, 4) for k in range(2, 7)]:
        pmf = dice_pool(count, sides)
        dice[label] = {"lo": pmf.lo, "p": [round(float(x), 7) for x in pmf.p], "mean": pmf.mean(), "sd": pmf.sd()}

    checks = run_checks(model)

    data = {
        "generated": date.today().isoformat(),
        "maxLevel": MAX_LEVEL,
        "pGrid": P_GRID,
        "cons": cons_keys,
        "conWeights": {str(c): model.con_weight[c] for c in model.cons},
        "roll": {"count": rules.roll_count, "sides": rules.roll_sides, "offset": rules.roll_offset,
                 "floor": rules.roll_floor},
        "hpBase": rules.hp_base,
        "professions": [{"key": p.key, "label": p.label, "sides": p.sides, "percent": p.percent,
                         "members": list(p.members)} for p in rules.professions],
        "variants": [{"key": v.key, "label": v.label, "short": v.short, "group": v.group, "base": v.base,
                      "flat": v.flat, "dice": f"{v.dice_count}d{v.dice_sides}" if v.dice_count > 1 else f"d{v.dice_sides}",
                      "diceCount": v.dice_count, "diceSides": v.dice_sides, "stageCon": v.stage_con_bonus,
                      "birthCon": v.birth_con_bonus, "note": v.note} for v in rules.variants],
        "sources": rules.sources,
        "quant": quant,
        "stats": stats,
        "win": win,
        "gain": gain,
        "dice": dice,
        "checks": checks,
    }

    out_dir.mkdir(parents=True, exist_ok=True)
    payload = json.dumps(data, ensure_ascii=False, separators=(",", ":"))
    (out_dir / "data.json").write_text(payload, encoding="utf-8")
    write_csvs(model, out_dir, cons_keys, con_values, humans, giants)
    if TEMPLATE.exists():
        body = TEMPLATE.read_text(encoding="utf-8").replace("/*__HP_DATA__*/null", payload.replace("</", "<\\/"))
        # report_artifact.html 是发布用的页面主体（发布时由平台补文档骨架）；report.html 可直接用浏览器打开。
        (out_dir / "report_artifact.html").write_text(body, encoding="utf-8")
        standalone = ('<!doctype html>\n<html lang="zh-CN">\n<head>\n<meta charset="utf-8">\n'
                      '<meta name="viewport" content="width=device-width, initial-scale=1">\n'
                      '<style>body{margin:0}[hidden]{display:none!important}</style>\n</head>\n<body>\n'
                      + body + '\n</body>\n</html>\n')
        (out_dir / "report.html").write_text(standalone, encoding="utf-8")
    return data


def write_csvs(model: Model, out_dir: Path, cons_keys, con_values, humans, giants) -> None:
    rules = model.rules
    picks = [0, 1, 5, 10, 25, 50, 75, 90, 95, 99, 100]
    with (out_dir / "summary.csv").open("w", newline="", encoding="utf-8-sig") as fh:
        w = csv.writer(fh)
        w.writerow(["variant", "label", "raw_con", "profession", "level", "mean", "sd"]
                   + [f"p{p}" for p in picks])
        for v in rules.variants:
            for ck, con in zip(cons_keys, con_values):
                for prof in rules.professions:
                    for level in range(MAX_LEVEL + 1):
                        pmf = model.final(v.base, con, prof, level)
                        qs = [q + v.flat for q in pmf.quantiles(picks)]
                        w.writerow([v.key, v.label, ck, prof.key, level, round(pmf.mean() + v.flat, 3),
                                    round(pmf.sd(), 3)] + qs)
    diff_picks = [5, 25, 50, 75, 95]
    with (out_dir / "pairwise.csv").open("w", newline="", encoding="utf-8-sig") as fh:
        w = csv.writer(fh)
        w.writerow(["half_giant", "human", "raw_con", "profession", "level", "p_hg_gt", "p_tie", "p_human_gt",
                    "delta_mean"] + [f"delta_p{p}" for p in diff_picks])
        for hg in giants:
            for hu in humans:
                for ck, con in zip(cons_keys, con_values):
                    for prof in rules.professions:
                        for level in range(MAX_LEVEL + 1):
                            a = model.final(hg.base, con, prof, level)
                            b = model.final(hu.base, con, prof, level)
                            gt, eq = model.win(hg, hu, con, prof, level)
                            dq = [(qa + hg.flat) - (qb + hu.flat)
                                  for qa, qb in zip(a.quantiles(diff_picks), b.quantiles(diff_picks))]
                            w.writerow([hg.key, hu.key, ck, prof.key, level, round(gt, 6), round(eq, 6),
                                        round(1 - gt - eq, 6), round(a.mean() + hg.flat - b.mean() - hu.flat, 3)]
                                       + dq)


def main(argv=None) -> int:
    parser = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    parser.add_argument("--out", default=str(REPO / "tmp" / "half_giant_hp"), help="输出目录")
    args = parser.parse_args(argv)

    rules = load_rules()
    model = Model(rules)
    data = build(model, Path(args.out))

    print(f"基础ROLL：{rules.roll_count}d{rules.roll_sides}{rules.roll_offset:+d}，下限 {rules.roll_floor}，"
          f"体质 {model.cons[0]}–{model.cons[-1]}")
    for p in rules.professions:
        print(f"职业组 {p.key}: d{p.sides} 百分比+{p.percent}% ({', '.join(p.members)})")
    for v in rules.variants:
        print(f"变体 {v.key}: {v.label} | base={v.base} flat={v.flat} | {v.note}")
    failed = [c for c in data["checks"] if not c["ok"]]
    print(f"提案数值核对：{len(data['checks']) - len(failed)}/{len(data['checks'])} 通过")
    for c in data["checks"]:
        mark = "OK " if c["ok"] else "FAIL"
        extra = f" 精确期望 {c['exact_mean']}" if "exact_mean" in c else ""
        print(f"  [{mark}] {c['case']}: 提案 {c['want']} / 计算 {c['got']}{extra}")
    print(f"输出目录：{Path(args.out)}")
    return 1 if failed else 0


if __name__ == "__main__":
    sys.exit(main())
