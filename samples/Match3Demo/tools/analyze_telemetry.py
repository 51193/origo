#!/usr/bin/env python3
"""
Origo Match3Demo — Behavioral Telemetry Funnel & Balance Analytics Tool.

Reads one or more JSONL playtest logs produced by Match3TelemetryRecorder (or
headless Persona simulations) and generates:
  1. Rich terminal / Markdown funnel & difficulty-calibration report
  2. Self-contained Dark-Gothic interactive HTML dashboard (zero CDN deps)

Usage:
  python3 samples/Match3Demo/tools/analyze_telemetry.py
  python3 samples/Match3Demo/tools/analyze_telemetry.py path/to/session.jsonl --html-out report.html --md-out report.md
"""

from __future__ import annotations

import argparse
import glob
import html
import json
import math
import os
import statistics
import sys
from collections import Counter, defaultdict
from pathlib import Path
from typing import Any


def discover_default_logs() -> list[Path]:
    candidates: list[Path] = []
    repo_telemetry = Path(__file__).resolve().parent.parent / ".telemetry"
    if repo_telemetry.is_dir():
        candidates.extend(sorted(repo_telemetry.glob("*.jsonl")))

    home = Path.home()
    godot_dirs = [
        home / ".local" / "share" / "godot" / "app_userdata" / "OrigoMatch3Demo" / "match3_demo_telemetry",
        home / "AppData" / "Roaming" / "Godot" / "app_userdata" / "OrigoMatch3Demo" / "match3_demo_telemetry",
        home / "Library" / "Application Support" / "Godot" / "app_userdata" / "OrigoMatch3Demo" / "match3_demo_telemetry",
    ]
    for gdir in godot_dirs:
        if gdir.is_dir():
            candidates.extend(sorted(gdir.glob("*.jsonl")))
    # Deduplicate by filename (mirror vs user dir) keeping first found
    seen_names: set[str] = set()
    unique: list[Path] = []
    for p in candidates:
        if p.name not in seen_names:
            seen_names.add(p.name)
            unique.append(p)
    return unique


def load_events(paths: list[Path]) -> list[dict[str, Any]]:
    events: list[dict[str, Any]] = []
    for path in paths:
        if path.is_dir():
            for child in sorted(path.glob("*.jsonl")):
                events.extend(load_events([child]))
            continue
        with path.open("r", encoding="utf-8") as fh:
            for line_no, raw in enumerate(fh, 1):
                raw = raw.strip()
                if not raw:
                    continue
                try:
                    ev = json.loads(raw)
                    ev["_source"] = path.name
                    events.append(ev)
                except json.JSONDecodeError as exc:
                    print(f"[warn] skipping malformed JSON {path}:{line_no}: {exc}", file=sys.stderr)
    return events


def percentile(values: list[float], p: float) -> float:
    if not values:
        return 0.0
    ordered = sorted(values)
    k = (len(ordered) - 1) * p
    f = math.floor(k)
    c = math.ceil(k)
    if f == c:
        return float(ordered[int(k)])
    return ordered[f] * (c - k) + ordered[c] * (k - f)


def analyze_events(events: list[dict[str, Any]]) -> dict[str, Any]:
    runs: dict[str, list[dict[str, Any]]] = defaultdict(list)
    for ev in events:
        rid = str(ev.get("run_id") or ev.get("_source") or "unknown")
        runs[rid].append(ev)

    # Global aggregates
    stage_entries: Counter[int] = Counter()
    stage_clears: Counter[int] = Counter()
    stage_deaths: Counter[int] = Counter()
    stage_nohits: Counter[int] = Counter()
    stage_durations: dict[int, list[float]] = defaultdict(list)
    stage_moves: dict[int, list[int]] = defaultdict(list)
    stage_min_dists: dict[int, list[float]] = defaultdict(list)
    stage_peak_enemies: dict[int, list[int]] = defaultdict(list)
    stage_breaches: Counter[int] = Counter()
    stage_gold_faucet: dict[int, dict[str, list[int]]] = defaultdict(lambda: defaultdict(list))
    stage_gold_spent: dict[int, list[int]] = defaultdict(list)
    stage_gold_left: dict[int, list[int]] = defaultdict(list)
    boss_ttks: dict[int, list[float]] = defaultdict(list)

    think_times_ms: list[float] = []
    drag_times_ms: list[float] = []
    swap_methods: Counter[str] = Counter()
    valid_swaps = 0
    invalid_swaps = 0
    drag_cancels: Counter[str] = Counter()
    skill_casts: Counter[str] = Counter()
    skill_cast_dists: list[float] = []

    cascade_depths: list[int] = []
    waves_per_move: list[int] = []
    cleared_per_move: list[int] = []
    score_per_move: list[int] = []
    specials_forged: Counter[str] = Counter()
    deadlock_shuffles = 0
    locked_samples: list[int] = []

    aug_offered: Counter[str] = Counter()
    aug_picked: Counter[str] = Counter()
    aug_rerolled_away: Counter[str] = Counter()
    shop_buys_by_item: Counter[str] = Counter()
    shop_rejects: Counter[str] = Counter()
    shop_evolutions: Counter[str] = Counter()
    shop_reroll_count = 0

    run_summaries: list[dict[str, Any]] = []

    for rid, revents in runs.items():
        revents.sort(key=lambda e: (e.get("seq", 0), e.get("elapsed_seconds", 0.0)))
        diff = str(revents[0].get("difficulty", "Normal"))
        outcome = "in_progress"
        final_stage = 1
        final_score = 0
        final_kills = 0
        final_hp = 5
        final_gold = 15
        seen_stages: set[int] = set()
        run_stage_peak_enemies: dict[int, int] = defaultdict(int)
        run_stage_min_dist: dict[int, float] = {}
        run_stage_spent: dict[int, int] = defaultdict(int)

        for ev in revents:
            et = str(ev.get("event", ""))
            stg = int(ev.get("stage", 1) or 1)
            data = ev.get("data") or {}
            if ev.get("difficulty"):
                diff = str(ev["difficulty"])

            if et in ("run_start", "battle_heartbeat", "battle_attack_volley", "battle_stage_clear"):
                seen_stages.add(stg)
                final_stage = max(final_stage, stg)

            if et == "input_swap_submitted":
                swap_methods[str(data.get("method", "unknown"))] += 1
                if int(data.get("drag_ms", 0)) > 0:
                    drag_times_ms.append(float(data["drag_ms"]))
            elif et == "input_drag_cancelled":
                drag_cancels[str(data.get("reason", "unknown"))] += 1
            elif et == "board_swap_resolved":
                if data.get("valid"):
                    valid_swaps += 1
                    tm = float(data.get("think_time_ms", 0))
                    if 0 < tm < 60000:
                        think_times_ms.append(tm)
                    for sp in data.get("specials_forged") or []:
                        specials_forged[str(sp)] += 1
                else:
                    invalid_swaps += 1
            elif et == "board_move_settled":
                cascade_depths.append(int(data.get("peak_combo", 1)))
                waves_per_move.append(int(data.get("total_waves", 1)))
                cleared_per_move.append(int(data.get("total_cleared", 3)))
                score_per_move.append(int(data.get("total_score_delta", 0)))
                if data.get("deadlock_shuffled"):
                    deadlock_shuffles += 1
            elif et == "battle_heartbeat":
                alive = int(data.get("enemies_alive", 0))
                run_stage_peak_enemies[stg] = max(run_stage_peak_enemies[stg], alive)
                md = float(data.get("min_enemy_dist", -1))
                if md >= 0:
                    run_stage_min_dist[stg] = min(run_stage_min_dist.get(stg, 99.0), md)
                locked_samples.append(int(data.get("locked_tiles", 0)))
            elif et == "battle_enemy_breach":
                stage_breaches[stg] += int(data.get("hp_loss", 1))
            elif et == "battle_boss_killed":
                boss_ttks[stg].append(float(data.get("ttk_s", 0.0)))
            elif et == "battle_stage_clear":
                stage_clears[stg] += 1
                if not data.get("took_hit", False):
                    stage_nohits[stg] += 1
                stage_durations[stg].append(float(data.get("stage_duration_s", 0.0)))
                stage_moves[stg].append(int(data.get("moves_in_stage", 0)))
                for k in ("base_bounty", "score_bonus", "no_hit_bonus", "interest_bonus", "topaz_gold"):
                    if k in data:
                        stage_gold_faucet[stg][k].append(int(data[k]))
            elif et == "draft_opened":
                for aid in data.get("offered_ids") or []:
                    aug_offered[str(aid)] += 1
            elif et == "draft_reroll":
                if data.get("old_id"):
                    aug_rerolled_away[str(data["old_id"])] += 1
                if data.get("new_id"):
                    aug_offered[str(data["new_id"])] += 1
            elif et == "draft_pick":
                if data.get("picked_id"):
                    aug_picked[str(data["picked_id"])] += 1
            elif et == "shop_buy":
                if data.get("accepted", True):
                    key = f"{data.get('kind', '?')}:{data.get('item_id', '?')}"
                    shop_buys_by_item[key] += 1
                    run_stage_spent[stg] += int(data.get("cost", 0))
                else:
                    shop_rejects[str(data.get("reason", "unknown"))] += 1
            elif et == "shop_reroll":
                shop_reroll_count += 1
                run_stage_spent[stg] += int(data.get("cost", 0))
            elif et == "shop_evolve":
                shop_evolutions[str(data.get("weapon_id", "?"))] += 1
            elif et == "shop_exit_next_stage":
                ls = int(data.get("leaving_stage", stg))
                stage_gold_left[ls].append(int(data.get("gold_remaining", 0)))
            elif et == "skill_cast":
                skill_casts[str(data.get("skill_id", "?"))] += 1
                sd = float(data.get("min_enemy_dist", -1))
                if sd >= 0:
                    skill_cast_dists.append(sd)
            elif et == "run_end":
                outcome = str(data.get("outcome", "ended"))
                final_stage = stg
                final_score = int(data.get("score", 0))
                final_kills = int(data.get("kills", 0))
                final_hp = int(data.get("sanctum_hp", 0))
                final_gold = int(data.get("gold", 0))
                if outcome == "gameover":
                    stage_deaths[stg] += 1

        for s in seen_stages:
            stage_entries[s] += 1
        for s, pk in run_stage_peak_enemies.items():
            stage_peak_enemies[s].append(pk)
        for s, md in run_stage_min_dist.items():
            stage_min_dists[s].append(md)
        for s, sp in run_stage_spent.items():
            stage_gold_spent[s].append(sp)

        run_summaries.append({
            "run_id": rid,
            "difficulty": diff,
            "outcome": outcome,
            "final_stage": final_stage,
            "score": final_score,
            "kills": final_kills,
            "sanctum_hp": final_hp,
            "gold": final_gold,
            "events": len(revents),
        })

    mean_depth = statistics.mean(cascade_depths) if cascade_depths else 1.0
    m_eff = (1.0 - 1.0 / mean_depth) if mean_depth > 0 else 0.0
    all_min_dists = [d for ds in stage_min_dists.values() for d in ds]

    # Automated Difficulty Calibration Diagnostics
    diagnostics: list[str] = []
    med_think = percentile(think_times_ms, 0.50)
    if med_think > 0 and med_think < 1000:
        diagnostics.append(
            f"FAST HUMAN CADENCE: Median think time is {med_think:.0f}ms (faster than Blood Moon baseline bot 1000ms), "
            f"granting ~{1000.0 / max(350.0, med_think):.2f}x higher effective APM/DPS than simulated."
        )
    overall_nohit = (sum(stage_nohits.values()) / max(1, sum(stage_clears.values()))) if stage_clears else 0.0
    if sum(stage_clears.values()) >= 3 and overall_nohit >= 0.85:
        diagnostics.append(
            f"LOW THREAT PRESSURE: No-hit stage clear rate is {overall_nohit * 100:.0f}% "
            f"(mean closest enemy dist = {statistics.mean(all_min_dists):.2f} vs Sanctum contact 1.15). "
            f"Recommend tightening Blood Moon EnemySpeedMultiplier (+12-18%) and reducing SpawnInterval floor (1.65s -> 1.35s)."
        )
    if m_eff > 0.82:
        diagnostics.append(f"HIGH CASCADE BRANCHING: Observed m_eff={m_eff:.3f} (> 0.82 target); tighten I1 fatigue.")
    for bstage, ttks in sorted(boss_ttks.items()):
        avg_ttk = statistics.mean(ttks)
        if avg_ttk < 5.0:
            diagnostics.append(
                f"FAST BOSS KILL (Stage {bstage}): Mean Boss TTK = {avg_ttk:.2f}s (< 5.0s target); "
                f"tighten BossDpsWindowRatio or increase Boss HP +25%."
            )
    if not diagnostics:
        diagnostics.append("BALANCED CORRIDOR: Observed cadence, min-distance threat pressure, cascade branching, and Boss TTK sit inside target bounds.")

    return {
        "total_events": len(events),
        "runs": run_summaries,
        "stages": {
            s: {
                "entries": stage_entries[s],
                "clears": stage_clears[s],
                "deaths": stage_deaths[s],
                "nohit_rate": stage_nohits[s] / max(1, stage_clears[s]),
                "mean_dur_s": statistics.mean(stage_durations[s]) if stage_durations[s] else 0.0,
                "mean_moves": statistics.mean(stage_moves[s]) if stage_moves[s] else 0.0,
                "mean_min_dist": statistics.mean(stage_min_dists[s]) if stage_min_dists[s] else -1.0,
                "mean_peak_enemies": statistics.mean(stage_peak_enemies[s]) if stage_peak_enemies[s] else 0.0,
                "breaches": stage_breaches[s],
                "mean_boss_ttk": statistics.mean(boss_ttks[s]) if boss_ttks[s] else 0.0,
                "faucet_avg": {k: statistics.mean(v) for k, v in stage_gold_faucet[s].items()},
                "mean_spent": statistics.mean(stage_gold_spent[s]) if stage_gold_spent[s] else 0.0,
                "mean_gold_left": statistics.mean(stage_gold_left[s]) if stage_gold_left[s] else 0.0,
            }
            for s in sorted(set(stage_entries) | set(stage_clears) | set(stage_deaths))
        },
        "input": {
            "valid_swaps": valid_swaps,
            "invalid_swaps": invalid_swaps,
            "invalid_rate": invalid_swaps / max(1, valid_swaps + invalid_swaps),
            "think_ms_p25": percentile(think_times_ms, 0.25),
            "think_ms_p50": med_think,
            "think_ms_p75": percentile(think_times_ms, 0.75),
            "think_ms_p90": percentile(think_times_ms, 0.90),
            "think_samples": think_times_ms,
            "drag_ms_p50": percentile(drag_times_ms, 0.50),
            "swap_methods": dict(swap_methods),
            "drag_cancels": dict(drag_cancels),
            "skill_casts": dict(skill_casts),
            "skill_cast_mean_dist": statistics.mean(skill_cast_dists) if skill_cast_dists else -1.0,
        },
        "board": {
            "moves": len(cascade_depths),
            "mean_depth": mean_depth,
            "m_eff": m_eff,
            "p_ge5": sum(1 for d in cascade_depths if d >= 5) / max(1, len(cascade_depths)),
            "max_depth": max(cascade_depths, default=0),
            "mean_waves": statistics.mean(waves_per_move) if waves_per_move else 0.0,
            "mean_cleared": statistics.mean(cleared_per_move) if cleared_per_move else 0.0,
            "mean_score": statistics.mean(score_per_move) if score_per_move else 0.0,
            "specials_forged": dict(specials_forged),
            "deadlock_shuffles": deadlock_shuffles,
            "mean_locked_tiles": statistics.mean(locked_samples) if locked_samples else 0.0,
        },
        "build": {
            "aug_top_picked": aug_picked.most_common(12),
            "aug_top_rerolled": aug_rerolled_away.most_common(10),
            "aug_pick_rates": sorted(
                [
                    (aid, aug_picked[aid], aug_offered[aid], aug_picked[aid] / max(1, aug_offered[aid]))
                    for aid in aug_offered
                ],
                key=lambda x: (-x[3], -x[1]),
            )[:12],
            "shop_top_buys": shop_buys_by_item.most_common(12),
            "shop_rejects": dict(shop_rejects),
            "shop_evolutions": dict(shop_evolutions),
            "shop_rerolls": shop_reroll_count,
        },
        "diagnostics": diagnostics,
    }


def render_markdown(report: dict[str, Any]) -> str:
    lines: list[str] = []
    lines.append("# Match3Demo Behavioral Telemetry & Funnel Report")
    lines.append("")
    lines.append(f"- **Runs Analyzed**: {len(report['runs'])}  |  **Total Events**: {report['total_events']}")
    victories = sum(1 for r in report["runs"] if r["outcome"] == "victory")
    gameovers = sum(1 for r in report["runs"] if r["outcome"] == "gameover")
    lines.append(f"- **Outcomes**: {victories} Victory / {gameovers} GameOver / {len(report['runs']) - victories - gameovers} In-Progress")
    lines.append("")
    lines.append("## 1. Automated Balance Diagnostics")
    for d in report["diagnostics"]:
        lines.append(f"- {d}")
    lines.append("")
    lines.append("## 2. Stage Progression, Threat Pressure & Economy Funnel")
    lines.append("| Stage | Entries | Clears | Clear% | NoHit% | AvgDur(s) | Moves | MinDist | PeakMobs | BossTTK(s) | GoldSpent | GoldLeft |")
    lines.append("|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|")
    for s, m in report["stages"].items():
        clr_pct = m["clears"] / max(1, m["entries"]) * 100.0
        nh_pct = m["nohit_rate"] * 100.0
        md_str = f"{m['mean_min_dist']:.2f}" if m["mean_min_dist"] >= 0 else "-"
        bt_str = f"{m['mean_boss_ttk']:.1f}" if m["mean_boss_ttk"] > 0 else "-"
        lines.append(
            f"| S{s} | {m['entries']} | {m['clears']} | {clr_pct:.0f}% | {nh_pct:.0f}% | {m['mean_dur_s']:.1f} | "
            f"{m['mean_moves']:.1f} | {md_str} | {m['mean_peak_enemies']:.1f} | {bt_str} | {m['mean_spent']:.0f}g | {m['mean_gold_left']:.0f}g |"
        )
    lines.append("")
    inp = report["input"]
    brd = report["board"]
    lines.append("## 3. Player Input Cadence & Board Cascade Metrics")
    lines.append(
        f"- **Swaps**: {inp['valid_swaps']} valid / {inp['invalid_swaps']} invalid ({inp['invalid_rate'] * 100:.1f}% invalid)  |  "
        f"**Methods**: {inp['swap_methods']}"
    )
    lines.append(
        f"- **Think Time (ms)**: P25={inp['think_ms_p25']:.0f} | Median={inp['think_ms_p50']:.0f} | "
        f"P75={inp['think_ms_p75']:.0f} | P90={inp['think_ms_p90']:.0f}"
    )
    lines.append(
        f"- **Galton-Watson Cascades**: E[D]={brd['mean_depth']:.2f}, m_eff={brd['m_eff']:.3f}, "
        f"P(D>=5)={brd['p_ge5'] * 100:.1f}%, MaxD={brd['max_depth']}, E[Waves]={brd['mean_waves']:.2f}, "
        f"E[Cleared]={brd['mean_cleared']:.1f}, Deadlocks={brd['deadlock_shuffles']}"
    )
    lines.append("")
    lines.append("## 4. Build Route & Choice Funnel")
    if report["build"]["aug_top_picked"]:
        lines.append("- **Top Picked Augments**: " + ", ".join(f"`{k}` ({v})" for k, v in report["build"]["aug_top_picked"][:8]))
    if report["build"]["aug_top_rerolled"]:
        lines.append("- **Most Rerolled Away**: " + ", ".join(f"`{k}` ({v})" for k, v in report["build"]["aug_top_rerolled"][:6]))
    if report["build"]["shop_top_buys"]:
        lines.append("- **Top Shop Purchases**: " + ", ".join(f"`{k}` ({v})" for k, v in report["build"]["shop_top_buys"][:8]))
    if report["build"]["shop_evolutions"]:
        lines.append("- **Super-Weapon Evolutions**: " + ", ".join(f"`{k}` ({v})" for k, v in report["build"]["shop_evolutions"].items()))
    return "\n".join(lines) + "\n"


def render_html(report: dict[str, Any]) -> str:
    stages = report["stages"]
    max_entries = max((m["entries"] for m in stages.values()), default=1)
    # Build inline SVG Stage Progression Funnel + Min-Enemy-Distance bar chart
    funnel_rows = []
    y = 24
    for s, m in stages.items():
        w = int(260 * (m["entries"] / max(1, max_entries)))
        cw = int(260 * (m["clears"] / max(1, max_entries)))
        md = m["mean_min_dist"]
        dist_col = "#ff5c6c" if 0 <= md < 2.4 else ("#f2b949" if 0 <= md < 4.2 else "#5cd6a0")
        dist_txt = f"{md:.2f}u" if md >= 0 else "-"
        funnel_rows.append(
            f'<text x="8" y="{y + 14}" fill="#e6dcc8" font-size="12">Stage {s}</text>'
            f'<rect x="78" y="{y}" width="{w}" height="18" rx="3" fill="#2c243a" stroke="#6d5636"/>'
            f'<rect x="78" y="{y}" width="{cw}" height="18" rx="3" fill="#9c2c3c"/>'
            f'<text x="350" y="{y + 14}" fill="#f0e6d2" font-size="11">{m["clears"]}/{m["entries"]} clear | NoHit {m["nohit_rate"]*100:.0f}% | MinDist <tspan fill="{dist_col}">{dist_txt}</tspan></text>'
        )
        y += 28
    svg_h = max(120, y + 12)
    funnel_svg = f'<svg width="640" height="{svg_h}" xmlns="http://www.w3.org/2000/svg">{"".join(funnel_rows)}</svg>'

    # Think-time histogram SVG (bins: 0-500, 500-1000, 1000-1500, 1500-2500, 2500+)
    bins = [("0-0.5s", 0, 500), ("0.5-1s", 500, 1000), ("1-1.5s", 1000, 1500), ("1.5-2.5s", 1500, 2500), ("2.5s+", 2500, 999999)]
    ts = report["input"]["think_samples"]
    counts = [sum(1 for v in ts if lo <= v < hi) for _, lo, hi in bins]
    max_c = max(counts, default=1) or 1
    hist_bars = []
    for i, ((label, _, _), cnt) in enumerate(zip(bins, counts)):
        bh = int(100 * (cnt / max_c))
        bx = 24 + i * 86
        hist_bars.append(
            f'<rect x="{bx}" y="{115 - bh}" width="58" height="{bh}" rx="3" fill="#c9a04c"/>'
            f'<text x="{bx + 29}" y="{108 - bh}" text-anchor="middle" fill="#f7e8c2" font-size="11">{cnt}</text>'
            f'<text x="{bx + 29}" y="134" text-anchor="middle" fill="#b8ac98" font-size="11">{label}</text>'
        )
    hist_svg = f'<svg width="480" height="148" xmlns="http://www.w3.org/2000/svg">{"".join(hist_bars)}</svg>'

    diag_items = "".join(f"<li>{html.escape(d)}</li>" for d in report["diagnostics"])
    aug_rows = "".join(
        f"<tr><td>{html.escape(aid)}</td><td>{pk}</td><td>{off}</td><td>{rate*100:.0f}%</td></tr>"
        for aid, pk, off, rate in report["build"]["aug_pick_rates"]
    )
    shop_rows = "".join(
        f"<tr><td>{html.escape(k)}</td><td>{v}</td></tr>"
        for k, v in report["build"]["shop_top_buys"]
    )
    brd = report["board"]
    inp = report["input"]

    return f"""<!DOCTYPE html>
<html lang="en">
<head>
<meta charset="utf-8"/>
<title>Match3Demo Behavioral Funnel &amp; Balance Dashboard</title>
<style>
  body {{ background:#0d0b14; color:#ece2ce; font-family:Georgia, 'Noto Serif CJK SC', serif; margin:24px; line-height:1.5; }}
  h1, h2 {{ color:#e8c468; border-bottom:1px solid #4a3a28; padding-bottom:6px; }}
  .grid {{ display:grid; grid-template-columns:repeat(auto-fit, minmax(220px, 1fr)); gap:14px; margin:16px 0; }}
  .card {{ background:#171321; border:1px solid #59442a; border-radius:6px; padding:14px 16px; }}
  .kpi {{ font-size:26px; font-weight:bold; color:#ffd778; }}
  .sub {{ font-size:12px; color:#a89c88; }}
  table {{ border-collapse:collapse; width:100%; background:#15111e; margin:10px 0; }}
  th, td {{ border:1px solid #3c3024; padding:6px 10px; text-align:left; font-size:13px; }}
  th {{ background:#221a2d; color:#e6c470; }}
  ul {{ background:#1b1526; border-left:4px solid #c94052; padding:12px 24px; border-radius:4px; }}
</style>
</head>
<body>
  <h1>Origo Match3Demo — Behavioral Funnel &amp; Balance Dashboard</h1>
  <div class="grid">
    <div class="card"><div class="sub">Runs / Events</div><div class="kpi">{len(report['runs'])} / {report['total_events']}</div></div>
    <div class="card"><div class="sub">Median Think Time</div><div class="kpi">{inp['think_ms_p50']:.0f} ms</div><div class="sub">P25 {inp['think_ms_p25']:.0f}ms • P75 {inp['think_ms_p75']:.0f}ms</div></div>
    <div class="card"><div class="sub">Cascade Branching m_eff</div><div class="kpi">{brd['m_eff']:.3f}</div><div class="sub">E[D]={brd['mean_depth']:.2f} • MaxD={brd['max_depth']}</div></div>
    <div class="card"><div class="sub">Invalid Swap Rate</div><div class="kpi">{inp['invalid_rate']*100:.1f}%</div><div class="sub">{inp['valid_swaps']} valid / {inp['invalid_swaps']} invalid</div></div>
  </div>
  <h2>Automated Balance Diagnostics</h2>
  <ul>{diag_items}</ul>
  <h2>Stage Progression &amp; Threat Proximity Funnel (Sanctum Contact = 1.15u)</h2>
  <div class="card">{funnel_svg}</div>
  <h2>Human Think-Time Distribution</h2>
  <div class="card">{hist_svg}</div>
  <div class="grid">
    <div class="card"><h2>Top Augment Pick Rates</h2><table><tr><th>Augment</th><th>Picked</th><th>Offered</th><th>Rate</th></tr>{aug_rows}</table></div>
    <div class="card"><h2>Top Shop Purchases</h2><table><tr><th>Item</th><th>Buys</th></tr>{shop_rows}</table></div>
  </div>
</body>
</html>
"""


def main() -> int:
    parser = argparse.ArgumentParser(description="Analyze Origo Match3Demo behavioral telemetry JSONL logs.")
    parser.add_argument("inputs", nargs="*", help="Telemetry .jsonl files or directories (auto-discovers if omitted).")
    parser.add_argument("--md-out", type=Path, help="Optional output path for Markdown report.")
    parser.add_argument("--html-out", type=Path, help="Optional output path for interactive HTML dashboard.")
    parser.add_argument("--json-out", type=Path, help="Optional output path for structured JSON summary.")
    args = parser.parse_args()

    paths = [Path(p) for p in args.inputs] if args.inputs else discover_default_logs()
    if not paths:
        print("No Match3Demo telemetry .jsonl logs found. Play a run first or pass a .jsonl path.", file=sys.stderr)
        return 1

    events = load_events(paths)
    if not events:
        print("No valid events found in provided logs.", file=sys.stderr)
        return 1

    report = analyze_events(events)
    md = render_markdown(report)
    print(md)

    if args.md_out:
        args.md_out.parent.mkdir(parents=True, exist_ok=True)
        args.md_out.write_text(md, encoding="utf-8")
    if args.html_out:
        args.html_out.parent.mkdir(parents=True, exist_ok=True)
        args.html_out.write_text(render_html(report), encoding="utf-8")
    if args.json_out:
        args.json_out.parent.mkdir(parents=True, exist_ok=True)
        args.json_out.write_text(json.dumps(report, indent=2, ensure_ascii=False), encoding="utf-8")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
