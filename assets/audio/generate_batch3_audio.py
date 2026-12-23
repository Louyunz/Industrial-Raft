"""
Industrial Raft Batch 3 程序化音频生成脚本
========================================================================
涵盖（储能、照明与电力基建，共 4 类建筑，10 个 48 kHz Mono WAV）：
1. 储电模块 BatteryBank (2 个: 模式切换小接触器、6s 极克制近场逆变器底噪)
2. 电容模块 CapacitorBank (3 个: 模式切换、6s 高功率快充/快放电致伸缩啸叫、大电流削峰脉冲)
3. 工业电灯 IndustrialLamp (3 个: 航海机械开关开/关、6s 极近场电感镇流器微嗡)
4. 电缆/连接头 PowerCable & CableConnector (2 个: 绝缘插接+卡扣+微火花、拔出断开；合闸复用 Batch 1 高压断路器)

严格调用 dsp_core.py：统一 48 kHz / 16-bit Mono、因果最小相位瞬态滤波、
周期整数倍无缝 Loop、ITU-R BS.1770 LUFS 校准、True Peak <= -1.0 dBTP，
并输出声谱图与零 CORS 多实例集群试听页。
"""

import math
import os
import numpy as np

import dsp_core as dsp

SR = dsp.SR
OUT_DIR = os.path.join(os.path.dirname(os.path.abspath(__file__)), "generated", "batch3")
os.makedirs(OUT_DIR, exist_ok=True)


# ============================================================================
# 1. 储电模块 (BatteryBank) — [R6] 双向 DC-AC 逆变器 + [R3] 紧凑接触器
# ============================================================================

def gen_battery_bank_sfx(rng):
    results = []

    # 1.1 模式切换 (0.18s): 紧凑型内部继电器干脆吸合，无拖尾
    t = dsp.make_time(0.18)
    sig = dsp.synth_contactor_transient(t, 0.006, rng, is_release=False, scale=0.90)
    sig = dsp.causal_highpass(sig, 180.0, order=2)
    sig = dsp.apply_clean_tail(sig, 0.11, 0.16)
    results.append(("battery_mode_switch.wav", "储电模块·模式切换", sig, -19.0, False))

    # 1.2 6.0s 极克制近场逆变器底噪（2-3m 内隐约可闻）
    dur = 6.0
    t = dsp.make_time(dur)
    n = len(t)
    f100 = dsp.snap_freq_to_loop(100.0, dur)
    f_sw = dsp.snap_freq_to_loop(5400.0, dur)
    f_lfo = dsp.snap_freq_to_loop(0.3333, dur)

    # 100/200 Hz 极低电平电感磁致伸缩嗡鸣
    hum = (
        0.62 * np.sin(2.0 * math.pi * f100 * t)
        + 0.24 * np.sin(2.0 * math.pi * 2.0 * f100 * t + 0.4)
        + 0.08 * np.sin(2.0 * math.pi * 3.0 * f100 * t + 0.9)
    )
    # 5.4 kHz 逆变器开关边带（极克制微弱窄带峰，[R6]）
    sb_mod = 0.85 + 0.15 * np.sin(2.0 * math.pi * f_lfo * t)
    inv_sb = sb_mod * (
        0.022 * np.sin(2.0 * math.pi * f_sw * t)
        + 0.010 * np.sin(2.0 * math.pi * (f_sw + f100) * t + 0.5)
        + 0.010 * np.sin(2.0 * math.pi * (f_sw - f100) * t + 1.1)
    )
    # 极轻机柜热对流/微风扇底噪
    vent = dsp.fft_bandpass_periodic(dsp.periodic_pink_noise(n, rng, slope=0.6), 250.0, 1600.0, order=2.0)
    vent /= (np.std(vent) + 1e-12)

    loop = dsp.fft_bandpass_periodic(hum + inv_sb + 0.12 * vent, 65.0, 6500.0, order=2.0)
    results.append(("battery_loop_active.wav", "储电模块·近场逆变器 Loop", loop, -23.0, True))

    return results


# ============================================================================
# 2. 电容模块 (CapacitorBank) — [R6] 电致伸缩啸叫 + 强电流母排洛伦兹力
# ============================================================================

def gen_capacitor_bank_sfx(rng):
    results = []

    # 2.1 模式切换 (0.20s): 高压继电器切换 + 极短泄放微电弧轻响
    t = dsp.make_time(0.20)
    n = len(t)
    relay = dsp.synth_contactor_transient(t, 0.006, rng, is_release=False, scale=0.95)
    spark = dsp.causal_bandpass(rng.standard_normal(n), 3200.0, 7800.0, order=2)
    spark /= (np.std(spark) + 1e-12)
    dt_s = np.maximum(t - 0.014, 0.0)
    bleed = (t >= 0.014) * (1.0 - np.exp(-dt_s / 0.0002)) * 0.28 * spark * np.exp(-dt_s / 0.0045)
    sig = dsp.apply_clean_tail(relay + bleed, 0.13, 0.18)
    results.append(("capacitor_mode_switch.wav", "电容模块·模式切换", sig, -18.5, False))

    # 2.2 6.0s 高功率快充/快放动态电致伸缩啸叫（运行时随功率比例调制音量与音高）
    dur = 6.0
    t = dsp.make_time(dur)
    n = len(t)
    f100 = dsp.snap_freq_to_loop(100.0, dur)
    f_w1 = dsp.snap_freq_to_loop(2850.0, dur)
    f_w2 = dsp.snap_freq_to_loop(4275.0, dur)
    f_rip = dsp.snap_freq_to_loop(1.5, dur)

    # 强电流母排洛伦兹力低嗡 (100/200/300 Hz，比储电模块更有力量感)
    busbar = (
        0.60 * np.sin(2.0 * math.pi * f100 * t)
        + 0.36 * np.sin(2.0 * math.pi * 2.0 * f100 * t + 0.3)
        + 0.18 * np.sin(2.0 * math.pi * 3.0 * f100 * t + 0.8)
    )
    # 标志性双音高压薄膜电容电致伸缩啸叫（带 1.5 Hz 能量脉动感，幅度克制不刺耳）
    rip = 0.80 + 0.20 * np.sin(2.0 * math.pi * f_rip * t)
    whine = rip * (
        0.075 * np.sin(2.0 * math.pi * f_w1 * t)
        + 0.042 * np.sin(2.0 * math.pi * f_w2 * t + 0.6)
    )
    # 微弱高频电晕丝丝底噪
    corona = dsp.fft_bandpass_periodic(dsp.periodic_white_noise(n, rng), 2600.0, 6200.0, order=2.5)
    corona /= (np.std(corona) + 1e-12)

    loop = dsp.fft_bandpass_periodic(busbar + whine + 0.045 * rip * corona, 65.0, 7000.0, order=2.0)
    results.append(("capacitor_loop_whine.wav", "电容模块·充放电啸叫 Loop", loop, -21.0, True))

    # 2.3 大电流削峰脉冲释放 (0.45s): 瞬时快放泄能下扫 + 母排电磁顿挫
    t = dsp.make_time(0.45)
    n = len(t)
    dt = np.maximum(t - 0.010, 0.0)
    m = (t >= 0.010).astype(np.float64)
    # 电致伸缩频率从 4500 Hz 急促泄能下扫至 1850 Hz
    f_swp = 1850.0 + 2650.0 * np.exp(-dt / 0.095)
    ph_swp = 2.0 * math.pi * np.cumsum(f_swp * m) / float(SR)
    whine_drop = m * (1.0 - np.exp(-dt / 0.003)) * np.exp(-dt / 0.12) * 0.22 * np.sin(ph_swp)
    # 母排强电流脉冲顿挫
    thump = dsp.damped_thock(t, 0.010, 128.0, 9.0, 0.72) + m * np.exp(-dt / 0.09) * 0.35 * np.sin(2.0 * math.pi * 100.0 * dt)
    relay = 0.75 * dsp.synth_contactor_transient(t, 0.008, rng, is_release=False, scale=0.90)
    sig = dsp.apply_clean_tail(relay + thump + whine_drop, 0.33, 0.43)
    results.append(("capacitor_surge_discharge.wav", "电容模块·大电流削峰脉冲", sig, -16.5, False))

    return results


# ============================================================================
# 3. 工业电灯 (IndustrialLamp) — [R3] 航海机械拨动开关 + [R1][R6] 电感镇流器
# ============================================================================

def gen_industrial_lamp_sfx(rng):
    results = []

    # 3.1 航海搪瓷立灯机械开关·开 (0.14s): 双脉冲（0ms 起跳 + 7ms 锁止）+ 极短搪瓷灯罩微震
    t = dsp.make_time(0.14)
    n = len(t)
    n_sw = dsp.causal_bandpass(rng.standard_normal(n), 1200.0, 5600.0, order=2)
    n_sw /= (np.std(n_sw) + 1e-12)
    dt1 = np.maximum(t - 0.005, 0.0)
    dt2 = np.maximum(t - 0.012, 0.0)
    sig = (
        (t >= 0.005) * (1.0 - np.exp(-dt1 / 0.00018)) * 0.65 * n_sw * np.exp(-dt1 / 0.0024)
        + (t >= 0.012) * (1.0 - np.exp(-dt2 / 0.00018)) * 1.15 * n_sw * np.exp(-dt2 / 0.0032)
        + dsp.damped_thock(t, 0.012, 260.0, 4.5, 0.36)
        + 0.16 * dsp.synth_modal_impact(t, 0.012, [920.0, 1860.0], [10.0, 11.0], [1.0, 0.45], rng)
    )
    sig = dsp.apply_clean_tail(sig, 0.08, 0.13)
    results.append(("lamp_toggle_on.wav", "电灯·机械开关开启", sig, -18.5, False))

    # 3.2 机械开关·关 (0.12s): 略轻更快的弹簧复位
    t = dsp.make_time(0.12)
    n = len(t)
    n_sw = dsp.causal_bandpass(rng.standard_normal(n), 1400.0, 5800.0, order=2)
    n_sw /= (np.std(n_sw) + 1e-12)
    dt1 = np.maximum(t - 0.005, 0.0)
    dt2 = np.maximum(t - 0.0105, 0.0)
    sig = (
        (t >= 0.005) * (1.0 - np.exp(-dt1 / 0.00018)) * 0.55 * n_sw * np.exp(-dt1 / 0.0020)
        + (t >= 0.0105) * (1.0 - np.exp(-dt2 / 0.00018)) * 0.95 * n_sw * np.exp(-dt2 / 0.0026)
        + dsp.damped_thock(t, 0.0105, 310.0, 4.0, 0.28)
    )
    sig = dsp.apply_clean_tail(sig, 0.07, 0.11)
    results.append(("lamp_toggle_off.wav", "电灯·机械开关关闭", sig, -19.0, False))

    # 3.3 6.0s 极近场电感镇流器微嗡 (<2.5m 贴近灯罩时才可闻)
    dur = 6.0
    t = dsp.make_time(dur)
    f50 = dsp.snap_freq_to_loop(50.0, dur)
    f100 = dsp.snap_freq_to_loop(100.0, dur)
    hum = (
        0.16 * np.sin(2.0 * math.pi * f50 * t)
        + 0.72 * np.sin(2.0 * math.pi * f100 * t + 0.2)
        + 0.22 * np.sin(2.0 * math.pi * 2.0 * f100 * t + 0.7)
        + 0.09 * np.sin(2.0 * math.pi * 3.0 * f100 * t + 1.3)
    )
    hum = dsp.fft_bandpass_periodic(hum, 45.0, 1200.0, order=2.0)
    results.append(("lamp_ballast_hum.wav", "电灯·近场镇流器微嗡 Loop", hum, -24.0, True))

    return results


# ============================================================================
# 4. 电缆与连接头 (PowerCable & CableConnector) — 轻量级插拔瞬态，无常驻 Loop
# ============================================================================

def gen_cable_connector_sfx(rng):
    results = []

    # 4.1 电缆连接头插接接通 (0.26s): 绝缘套闷响 + 金属卡扣轻响 + 5ms 极轻电火花瞬态
    t = dsp.make_time(0.26)
    n = len(t)
    n_boot = dsp.causal_bandpass(rng.standard_normal(n), 200.0, 780.0, order=2)
    n_boot /= (np.std(n_boot) + 1e-12)
    n_clip = dsp.causal_bandpass(rng.standard_normal(n), 2000.0, 5400.0, order=2)
    n_clip /= (np.std(n_clip) + 1e-12)
    n_spk = dsp.causal_bandpass(rng.standard_normal(n), 4200.0, 10500.0, order=2)
    n_spk /= (np.std(n_spk) + 1e-12)

    dt1 = np.maximum(t - 0.006, 0.0)
    dt2 = np.maximum(t - 0.026, 0.0)
    dt3 = np.maximum(t - 0.032, 0.0)
    sig = (
        (t >= 0.006) * (1.0 - np.exp(-dt1 / 0.0005)) * 0.90 * n_boot * np.exp(-dt1 / 0.013)
        + dsp.damped_thock(t, 0.006, 205.0, 6.5, 0.48)
        + (t >= 0.026) * (1.0 - np.exp(-dt2 / 0.0002)) * 1.10 * n_clip * np.exp(-dt2 / 0.0028)
        + (t >= 0.032) * (1.0 - np.exp(-dt3 / 0.00015)) * 0.42 * n_spk * np.exp(-dt3 / 0.0042)
    )
    sig = dsp.apply_clean_tail(sig, 0.17, 0.24)
    results.append(("cable_plug_connect.wav", "电缆连接头·插接接通", sig, -18.0, False))

    # 4.2 电缆连接头拔出断开 (0.22s): 金属卡扣解锁 + 绝缘套拔出摩擦
    t = dsp.make_time(0.22)
    n = len(t)
    n_clip = dsp.causal_bandpass(rng.standard_normal(n), 1800.0, 4800.0, order=2)
    n_clip /= (np.std(n_clip) + 1e-12)
    n_rub = dsp.causal_bandpass(rng.standard_normal(n), 350.0, 1300.0, order=2)
    n_rub /= (np.std(n_rub) + 1e-12)

    dt1 = np.maximum(t - 0.006, 0.0)
    dt2 = np.maximum(t - 0.020, 0.0)
    sig = (
        (t >= 0.006) * (1.0 - np.exp(-dt1 / 0.0002)) * 0.95 * n_clip * np.exp(-dt1 / 0.0030)
        + (t >= 0.020) * (1.0 - np.exp(-dt2 / 0.0025)) * 0.65 * n_rub * np.exp(-dt2 / 0.022)
        + dsp.damped_thock(t, 0.020, 180.0, 6.0, 0.30)
    )
    sig = dsp.apply_clean_tail(sig, 0.14, 0.20)
    results.append(("cable_plug_disconnect.wav", "电缆连接头·拔出断开", sig, -19.0, False))

    return results


# ============================================================================
# 主入口：导出 WAV + 客观指标 + 声谱图 + HTML 试听页
# ============================================================================

def main():
    rng = np.random.default_rng(20260403)
    all_specs = []
    all_specs.extend(gen_battery_bank_sfx(rng))
    all_specs.extend(gen_capacitor_bank_sfx(rng))
    all_specs.extend(gen_industrial_lamp_sfx(rng))
    all_specs.extend(gen_cable_connector_sfx(rng))

    print(f"=== Generating Batch 3 ({len(all_specs)} Mono 48kHz WAVs) -> {OUT_DIR} ===")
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

    spec_png = os.path.join(OUT_DIR, "batch3_spectral_analysis.png")
    dsp.render_spectrogram_grid(spec_items, spec_png, f_max=14000.0, db_floor=-80.0)

    audition_html = os.path.join(OUT_DIR, "batch3_audition.html")
    dsp.generate_audition_html(
        "Industrial Raft · Batch 3 试听验收（储电模块 / 电容模块 / 电灯 / 电缆连接头）",
        html_items,
        audition_html,
        spectrogram_rel_path="batch3_spectral_analysis.png",
    )
    print("=== Batch 3 Generation Complete ===")


if __name__ == "__main__":
    main()
