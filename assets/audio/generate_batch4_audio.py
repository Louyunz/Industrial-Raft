"""
Industrial Raft Batch 4 程序化音频生成脚本
========================================================================
涵盖（自动化物流系统，共 3 个建筑，11 个 48 kHz Mono WAV）：
1. 传送带 ConveyorBelt (4 个: 6s 低疲劳滚筒皮带 Loop、启停微开关、放物品、取物品)
2. 智能分拣分流器 ConveyorSplitter (5 个: 6s 轻型滚轮 Loop、2 个分拣拨叉变体、筛选设置/清除提示)
3. 工业漏斗 StorageHopper (2 个: 2 个金属溜槽吞吐闷响变体；筛选提示与分流器共享)

重点控制多实例并发响度与高频刺激度（过滤 8 kHz 刺耳电机啸叫），
确保全船铺满物流产线时听感依然温润、清晰、不轰头。
"""

import math
import os
import numpy as np

import dsp_core as dsp

SR = dsp.SR
OUT_DIR = os.path.join(os.path.dirname(os.path.abspath(__file__)), "generated", "batch4")
os.makedirs(OUT_DIR, exist_ok=True)


# ============================================================================
# 1. 传送带 (ConveyorBelt) — [R13] MDPI Sustainability 2021 声学相机实测三频段
# ============================================================================

def gen_conveyor_belt_sfx(rng):
    results = []

    # 1.1 6.0s 平稳运行 Loop（支持 1x/2x 速度音高联动，多实例极低疲劳）
    dur = 6.0
    t = dsp.make_time(dur)
    n = len(t)
    # 托辊通过节律 5.0 Hz（整数周期）+ 轻微速度呼吸 0.5 Hz
    f_roller = dsp.snap_freq_to_loop(5.0, dur)
    f_lfo = dsp.snap_freq_to_loop(0.5, dur)
    roller_mod = 0.86 + 0.14 * np.sin(2.0 * math.pi * f_roller * t)
    breath = 0.94 + 0.06 * np.sin(2.0 * math.pi * f_lfo * t)

    # 频段 A：驱动与减速机低中频滚筒底噪 (55–900 Hz, 主峰 250–850 Hz, [R13])
    drive_n = dsp.fft_bandpass_periodic(dsp.periodic_pink_noise(n, rng, slope=0.65), 55.0, 900.0, order=2.2)
    drive_n /= (np.std(drive_n) + 1e-12)
    f_100 = dsp.snap_freq_to_loop(100.0, dur)
    drive_hum = 0.10 * np.sin(2.0 * math.pi * f_100 * t) + 0.04 * np.sin(2.0 * math.pi * 2.0 * f_100 * t + 0.4)

    # 频段 B：托辊轴承柔和周期滚动纹理 (1400–1820 Hz, 实测 1570–1581 Hz, [R13])
    bearing_n = dsp.fft_bandpass_periodic(dsp.periodic_pink_noise(n, rng, slope=0.4), 1400.0, 1820.0, order=2.5)
    bearing_n /= (np.std(bearing_n) + 1e-12)

    # 频段 C：橡胶皮带与滚筒表面微摩擦 (2200–3000 Hz, 实测 2508–2544 Hz, [R13])
    belt_n = dsp.fft_bandpass_periodic(dsp.periodic_white_noise(n, rng), 2200.0, 3000.0, order=2.5)
    belt_n /= (np.std(belt_n) + 1e-12)

    # 彻底滤除 3.6 kHz 以上刺耳频段（规避实测 8 kHz 电机高频啸叫）
    loop = breath * (0.58 * drive_n + drive_hum + 0.22 * roller_mod * bearing_n + 0.11 * belt_n)
    loop = dsp.fft_bandpass_periodic(loop, 50.0, 3600.0, order=2.2)
    results.append(("conveyor_loop_run.wav", "传送带·平稳运行 Loop", loop, -22.5, True))

    # 1.2 启停微开关 (0.16s)
    t = dsp.make_time(0.16)
    n = len(t)
    n_sw = dsp.causal_bandpass(rng.standard_normal(n), 1200.0, 4600.0, order=2)
    n_sw /= (np.std(n_sw) + 1e-12)
    dt1 = np.maximum(t - 0.005, 0.0)
    dt2 = np.maximum(t - 0.013, 0.0)
    sig = (
        (t >= 0.005) * (1.0 - np.exp(-dt1 / 0.0002)) * 0.70 * n_sw * np.exp(-dt1 / 0.0028)
        + (t >= 0.013) * (1.0 - np.exp(-dt2 / 0.0002)) * 1.00 * n_sw * np.exp(-dt2 / 0.0032)
        + dsp.damped_thock(t, 0.013, 220.0, 5.0, 0.38)
    )
    sig = dsp.apply_clean_tail(sig, 0.09, 0.15)
    results.append(("conveyor_toggle.wav", "传送带·启停微开关", sig, -19.5, False))

    # 1.3 放物品上橡胶皮带 (0.18s)
    t = dsp.make_time(0.18)
    n = len(t)
    n_thud = dsp.causal_bandpass(rng.standard_normal(n), 130.0, 560.0, order=2)
    n_thud /= (np.std(n_thud) + 1e-12)
    n_surf = dsp.causal_bandpass(rng.standard_normal(n), 850.0, 2400.0, order=2)
    n_surf /= (np.std(n_surf) + 1e-12)
    dt = np.maximum(t - 0.006, 0.0)
    sig = (
        (t >= 0.006) * (1.0 - np.exp(-dt / 0.0006)) * (0.95 * n_thud * np.exp(-dt / 0.014) + 0.35 * n_surf * np.exp(-dt / 0.008))
        + dsp.damped_thock(t, 0.006, 165.0, 6.5, 0.52)
    )
    sig = dsp.apply_clean_tail(sig, 0.11, 0.17)
    results.append(("conveyor_item_place.wav", "传送带·放置物品", sig, -19.5, False))

    # 1.4 从皮带取下物品 (0.15s)
    t = dsp.make_time(0.15)
    n = len(t)
    n_lift = dsp.causal_bandpass(rng.standard_normal(n), 480.0, 2200.0, order=2)
    n_lift /= (np.std(n_lift) + 1e-12)
    dt = np.maximum(t - 0.006, 0.0)
    sig = (
        (t >= 0.006) * (1.0 - np.exp(-dt / 0.003)) * 0.78 * n_lift * np.exp(-dt / 0.022)
        + dsp.damped_thock(t, 0.006, 250.0, 4.5, 0.24)
    )
    sig = dsp.apply_clean_tail(sig, 0.09, 0.14)
    results.append(("conveyor_item_take.wav", "传送带·拿取物品", sig, -20.0, False))

    return results


# ============================================================================
# 2. 智能分拣分流器 (ConveyorSplitter) — [R3][R4] 电磁摆臂 + 轻型滚轮
# ============================================================================

def gen_conveyor_splitter_sfx(rng):
    results = []

    # 2.1 6.0s 轻型内部滚轮底噪（比传送带更轻巧紧致）
    dur = 6.0
    t = dsp.make_time(dur)
    n = len(t)
    f_rol = dsp.snap_freq_to_loop(6.0, dur)
    mod = 0.88 + 0.12 * np.sin(2.0 * math.pi * f_rol * t)

    rollers = dsp.fft_bandpass_periodic(dsp.periodic_pink_noise(n, rng, slope=0.55), 110.0, 1050.0, order=2.2)
    rollers /= (np.std(rollers) + 1e-12)
    bearings = dsp.fft_bandpass_periodic(dsp.periodic_pink_noise(n, rng, slope=0.4), 1520.0, 2020.0, order=2.5)
    bearings /= (np.std(bearings) + 1e-12)
    loop = dsp.fft_bandpass_periodic(0.56 * rollers + 0.24 * mod * bearings, 80.0, 3200.0, order=2.2)
    results.append(("splitter_loop_run.wav", "分流器·内部滚轮 Loop", loop, -23.0, True))

    # 2.2 分拣挡板/拨叉切换瞬态（2 个微变体，轻快清脆不轰头）
    for idx, (f_vane, f_hi_lo, fname, lbl) in enumerate([
        (305.0, 1500.0, "splitter_divert_01.wav", "分流器·分拣拨叉 A"),
        (345.0, 1750.0, "splitter_divert_02.wav", "分流器·分拣拨叉 B"),
    ]):
        t = dsp.make_time(0.18)
        n = len(t)
        n_vane = dsp.causal_bandpass(rng.standard_normal(n), 260.0, 960.0, order=2)
        n_vane /= (np.std(n_vane) + 1e-12)
        n_sol = dsp.causal_bandpass(rng.standard_normal(n), f_hi_lo, 4400.0, order=2)
        n_sol /= (np.std(n_sol) + 1e-12)
        dt1 = np.maximum(t - 0.005, 0.0)
        dt2 = np.maximum(t - 0.017, 0.0)
        sig = (
            (t >= 0.005) * (1.0 - np.exp(-dt1 / 0.0002)) * 0.90 * n_sol * np.exp(-dt1 / 0.0038)
            + (t >= 0.017) * (1.0 - np.exp(-dt2 / 0.0003)) * (0.95 * n_vane * np.exp(-dt2 / 0.0095) + 0.45 * n_sol * np.exp(-dt2 / 0.0032))
            + dsp.damped_thock(t, 0.017, f_vane, 5.5, 0.45)
        )
        sig = dsp.apply_clean_tail(sig, 0.11, 0.17)
        results.append((fname, lbl, sig, -18.5, False))

    # 2.3 筛选设置 / 清除提示音（同时供工业漏斗复用）
    def _filter_chime(f1, f2):
        t = dsp.make_time(0.24)
        def _note(t0, dur_s, freq):
            dt = t - t0
            m = (dt >= 0.0) & (dt <= dur_s)
            env = np.where(m, np.minimum(1.0, dt / 0.002) * np.minimum(1.0, (dur_s - dt) / 0.006), 0.0)
            env = np.clip(env, 0.0, 1.0)
            return env * (np.sin(2.0 * math.pi * freq * np.maximum(dt, 0.0)) + 0.12 * np.sin(4.0 * math.pi * freq * np.maximum(dt, 0.0)))
        sig = _note(0.010, 0.055, f1) + _note(0.075, 0.075, f2)
        return dsp.apply_clean_tail(sig, 0.16, 0.22)

    results.append(("splitter_filter_set.wav", "物流·筛选设置提示", _filter_chime(1350.0, 1950.0), -19.0, False))
    results.append(("splitter_filter_clear.wav", "物流·筛选清除提示", _filter_chime(1750.0, 1150.0), -19.5, False))

    return results


# ============================================================================
# 3. 工业漏斗 (StorageHopper) — [R1][R2] 金属溜槽活门轻扣 + 阻尼落物闷响
# ============================================================================

def gen_storage_hopper_sfx(rng):
    results = []

    # 3.1 物品装卸吞吐瞬态（2 个微变体，低中频温润阻尼，无高频尖啸，适合高频吞吐）
    for idx, (f_scale, fname, lbl) in enumerate([
        (1.00, "hopper_transfer_01.wav", "工业漏斗·装卸吞吐 A"),
        (1.09, "hopper_transfer_02.wav", "工业漏斗·装卸吞吐 B"),
    ]):
        t = dsp.make_time(0.22)
        n = len(t)
        n_flap = dsp.causal_bandpass(rng.standard_normal(n), 180.0, 720.0, order=2)
        n_flap /= (np.std(n_flap) + 1e-12)
        n_drop = dsp.causal_bandpass(rng.standard_normal(n), 650.0, 1900.0, order=2)
        n_drop /= (np.std(n_drop) + 1e-12)

        dt1 = np.maximum(t - 0.006, 0.0)
        dt2 = np.maximum(t - 0.024, 0.0)
        sig = (
            (t >= 0.006) * (1.0 - np.exp(-dt1 / 0.0004)) * (0.95 * n_flap * np.exp(-dt1 / 0.011) + 0.35 * n_drop * np.exp(-dt1 / 0.0055))
            + 0.38 * dsp.synth_modal_impact(
                t, 0.006,
                [230.0 * f_scale, 445.0 * f_scale, 790.0 * f_scale],
                [6.5, 7.5, 8.0],
                [1.0, 0.55, 0.25],
                rng,
            )
            + (t >= 0.024) * (1.0 - np.exp(-dt2 / 0.0006)) * 0.72 * n_flap * np.exp(-dt2 / 0.014)
            + dsp.damped_thock(t, 0.024, 145.0 * f_scale, 7.0, 0.50)
        )
        sig = dsp.apply_clean_tail(sig, 0.14, 0.20)
        results.append((fname, lbl, sig, -19.0, False))

    return results


# ============================================================================
# 主入口：导出 WAV + 客观指标 + 声谱图 + HTML 试听页
# ============================================================================

def main():
    rng = np.random.default_rng(20260404)
    all_specs = []
    all_specs.extend(gen_conveyor_belt_sfx(rng))
    all_specs.extend(gen_conveyor_splitter_sfx(rng))
    all_specs.extend(gen_storage_hopper_sfx(rng))

    print(f"=== Generating Batch 4 ({len(all_specs)} Mono 48kHz WAVs) -> {OUT_DIR} ===")
    spec_items = []
    html_items = []

    for fname, label, sig, target_lufs, is_loop in all_specs:
        out_path = os.path.join(OUT_DIR, fname)
        arr, metrics = dsp.export_wav_with_report(
            out_path, sig, target_lufs=target_lufs, ceiling_dbtp=-1.0, is_loop=is_loop
        )
        spec_items.append({"label": f"{label} ({fname})", "samples": arr, "metrics": metrics})
        html_items.append({
            "label": f"{label} — {fname}",
            "wav_rel": fname,
            "is_loop": is_loop,
            "metrics": metrics,
        })

    spec_png = os.path.join(OUT_DIR, "batch4_spectral_analysis.png")
    dsp.render_spectrogram_grid(spec_items, spec_png, f_max=10000.0, db_floor=-80.0)

    audition_html = os.path.join(OUT_DIR, "batch4_audition.html")
    dsp.generate_audition_html(
        "Industrial Raft · Batch 4 试听验收（传送带 / 智能分流器 / 工业漏斗）",
        html_items,
        audition_html,
        spectrogram_rel_path="batch4_spectral_analysis.png",
    )
    print("=== Batch 4 Generation Complete ===")


if __name__ == "__main__":
    main()
