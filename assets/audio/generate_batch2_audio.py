"""
Industrial Raft Batch 2 程序化音频生成脚本
========================================================================
涵盖（生活 / 农业 / 雷达 / 充电，共 4 个建筑，15 个 48 kHz Mono WAV）：
1. 电磁炉 InductionCooker (4 个: 安装、拆卸、6s 加热底层、功率调节小继电器)
2. 小型洒水器 SmallSprinkler (4 个: 6s 喷洒循环、水阀开启、水阀关闭、加水)
3. 相控阵雷达塔 PhasedArrayRadar (3 个: 上电起转、6s 稳态电子舱风机+PRF、断电惰转)
4. 工具充电站 ToolChargingStation (4 个: 磁吸放入、拔出、6s 磁感应充电底层、充满提示音)

严格调用 dsp_core.py：统一 48 kHz / 16-bit Mono、因果最小相位瞬态滤波、
周期整数倍无缝 Loop、ITU-R BS.1770 LUFS 校准、True Peak <= -1.0 dBTP，
并输出声谱图与支持 2x/4x 集群去同步的 HTML 试听页。
"""

import math
import os
import numpy as np

import dsp_core as dsp

SR = dsp.SR
OUT_DIR = os.path.join(os.path.dirname(os.path.abspath(__file__)), "generated", "batch2")
os.makedirs(OUT_DIR, exist_ok=True)


# ============================================================================
# 1. 电磁炉 (InductionCooker) — [R14] MDPI Energies 2024 + [R15] 小风扇 + [R3] 继电器
# ============================================================================

def gen_induction_cooker_sfx(rng):
    results = []

    # 1.1 嵌入安装底座 (0.35s)
    t = dsp.make_time(0.35)
    n = len(t)
    n_body = dsp.causal_bandpass(rng.standard_normal(n), 150.0, 520.0, order=2)
    n_body /= (np.std(n_body) + 1e-12)
    n_clip = dsp.causal_bandpass(rng.standard_normal(n), 1300.0, 4400.0, order=2)
    n_clip /= (np.std(n_clip) + 1e-12)
    dt1 = np.maximum(t - 0.008, 0.0)
    dt2 = np.maximum(t - 0.048, 0.0)
    sig = (
        (t >= 0.008) * (1.0 - np.exp(-dt1 / 0.0005)) * (0.95 * n_body * np.exp(-dt1 / 0.016) + 0.35 * n_clip * np.exp(-dt1 / 0.004))
        + dsp.damped_thock(t, 0.008, 185.0, 7.5, 0.55)
        + (t >= 0.048) * (1.0 - np.exp(-dt2 / 0.00025)) * (0.85 * n_clip * np.exp(-dt2 / 0.0038) + 0.40 * n_body * np.exp(-dt2 / 0.009))
        + 0.32 * dsp.synth_modal_impact(t, 0.048, [345.0, 690.0, 1290.0], [8.0, 10.0, 10.0], [1.0, 0.55, 0.25], rng)
    )
    sig = dsp.apply_clean_tail(sig, 0.24, 0.33)
    results.append(("induction_install.wav", "电磁炉·安装嵌入", sig, -18.5, False))

    # 1.2 拆下底座 (0.30s)
    t = dsp.make_time(0.30)
    n = len(t)
    n_rub = dsp.causal_bandpass(rng.standard_normal(n), 550.0, 2100.0, order=2)
    n_rub /= (np.std(n_rub) + 1e-12)
    n_snap = dsp.causal_bandpass(rng.standard_normal(n), 1500.0, 4800.0, order=2)
    n_snap /= (np.std(n_snap) + 1e-12)
    dt1 = np.maximum(t - 0.006, 0.0)
    dt2 = np.maximum(t - 0.026, 0.0)
    sig = (
        (t >= 0.006) * (1.0 - np.exp(-dt1 / 0.00025)) * 0.90 * n_snap * np.exp(-dt1 / 0.0035)
        + (t >= 0.026) * (1.0 - np.exp(-dt2 / 0.004)) * 0.55 * n_rub * np.exp(-dt2 / 0.032)
        + dsp.damped_thock(t, 0.026, 235.0, 6.0, 0.35)
    )
    sig = dsp.apply_clean_tail(sig, 0.20, 0.28)
    results.append(("induction_uninstall.wav", "电磁炉·拆下底座", sig, -19.0, False))

    # 1.3 6.0s 稳态加热 Loop: 100/200/300 Hz 铁磁锅底嗡鸣 + 极轻 2.6-3.8 kHz 微颤 + 小散热风扇
    dur = 6.0
    t = dsp.make_time(dur)
    n = len(t)
    f100 = dsp.snap_freq_to_loop(100.0, dur)
    f_lfo = dsp.snap_freq_to_loop(0.3333, dur)
    shimmer = 1.0 + 0.06 * np.sin(2.0 * math.pi * f_lfo * t)

    # 锅底铁磁 B^2 磁致伸缩倍频嗡鸣
    hum = shimmer * (
        0.52 * np.sin(2.0 * math.pi * f100 * t)
        + 0.34 * np.sin(2.0 * math.pi * 2.0 * f100 * t + 0.4)
        + 0.16 * np.sin(2.0 * math.pi * 3.0 * f100 * t + 1.1)
        + 0.06 * np.sin(2.0 * math.pi * 4.0 * f100 * t + 0.2)
    )
    # 极细微 2.6-3.8 kHz 锅底高频磁致微颤（受 100 Hz 包络微调制，克制不刺耳）
    buzz_n = dsp.fft_bandpass_periodic(dsp.periodic_white_noise(n, rng), 2600.0, 3850.0, order=2.5)
    buzz_n /= (np.std(buzz_n) + 1e-12)
    pot_buzz = 0.045 * (0.75 + 0.25 * np.sin(2.0 * math.pi * f100 * t)) * buzz_n

    # 内部小型轴流散热风扇 (420-2400 Hz 柔和风噪 + 极轻 180 Hz 叶片通过单音)
    fan_air = dsp.fft_bandpass_periodic(dsp.periodic_pink_noise(n, rng, slope=0.5), 420.0, 2400.0, order=2.0)
    fan_air /= (np.std(fan_air) + 1e-12)
    f_bpf = dsp.snap_freq_to_loop(180.0, dur)
    fan = 0.26 * fan_air + 0.04 * np.sin(2.0 * math.pi * f_bpf * t)

    loop = dsp.fft_bandpass_periodic(hum + pot_buzz + fan, 65.0, 5200.0, order=2.0)
    results.append(("induction_loop_heating.wav", "电磁炉·加热稳态 Loop", loop, -21.0, True))

    # 1.4 功率调节小继电器滴答 (0.14s，供运行时每 2-4s 随机触发)
    t = dsp.make_time(0.14)
    tick = dsp.synth_contactor_transient(t, 0.006, rng, is_release=False, scale=0.85)
    tick = dsp.causal_highpass(tick, 240.0, order=2)
    tick = dsp.apply_clean_tail(tick, 0.08, 0.13)
    results.append(("induction_relay_tick.wav", "电磁炉·功率继电器微响", tick, -21.0, False))

    return results


# ============================================================================
# 2. 小型洒水器 (SmallSprinkler) — [R1] + [R11] Minnaert 气泡 + [R16] 振荡水射流
# ============================================================================

def gen_small_sprinkler_sfx(rng):
    results = []

    # 2.1 6.0s 喷洒水流循环
    dur = 6.0
    t = dsp.make_time(dur)
    n = len(t)
    # 喷口自激振荡水压波动包络 (4.5 Hz + 7.0 Hz 整数周期)
    f_osc1 = dsp.snap_freq_to_loop(4.5, dur)
    f_osc2 = dsp.snap_freq_to_loop(7.0, dur)
    jet_mod = 0.84 + 0.10 * np.sin(2.0 * math.pi * f_osc1 * t) + 0.06 * np.sin(2.0 * math.pi * f_osc2 * t + 1.2)

    # 喷口宽带湍流射流嘶嘶声 (1.2-9.0 kHz)
    jet_hi = dsp.fft_bandpass_periodic(dsp.periodic_white_noise(n, rng), 1300.0, 8800.0, order=2.0)
    jet_hi /= (np.std(jet_hi) + 1e-12)
    # 自激振荡水压特征峰带 (1.05-2.35 kHz, [R16])
    jet_mid = dsp.fft_bandpass_periodic(dsp.periodic_pink_noise(n, rng, slope=0.4), 1050.0, 2350.0, order=2.2)
    jet_mid /= (np.std(jet_mid) + 1e-12)

    # 高密度细密水滴撞击作物/甲板 PhISEM 沙沙声 (2.2-7.2 kHz)
    drops = dsp.synth_phisem_grains(
        n, rate_hz=155.0, f_lo=2200.0, f_hi=7200.0, tau_ms_range=(1.2, 3.2),
        rng=rng, wrap_loop=True, env_mod=jet_mod
    )
    drops /= (np.std(drops) + 1e-12)

    # 微弱小型加压水泵底噪 (120-280 Hz + 100 Hz)
    pump_n = dsp.fft_bandpass_periodic(dsp.periodic_pink_noise(n, rng, slope=0.6), 120.0, 280.0, order=2.0)
    pump_n /= (np.std(pump_n) + 1e-12)
    f_pump = dsp.snap_freq_to_loop(100.0, dur)
    pump = 0.14 * pump_n + 0.06 * np.sin(2.0 * math.pi * f_pump * t)

    spray = 0.42 * jet_mod * jet_hi + 0.34 * jet_mod * jet_mid + 0.28 * drops + pump
    spray = dsp.fft_bandpass_periodic(spray, 90.0, 9500.0, order=2.0)
    results.append(("sprinkler_spray_loop.wav", "洒水器·喷洒循环 Loop", spray, -20.0, True))

    # 2.2 电磁水阀开启 (0.35s)
    t = dsp.make_time(0.35)
    n = len(t)
    valve = 0.75 * dsp.synth_contactor_transient(t, 0.006, rng, is_release=False, scale=0.85)
    hammer = dsp.damped_thock(t, 0.014, 142.0, 9.0, 0.48)
    surge_n = dsp.causal_bandpass(rng.standard_normal(n), 1100.0, 7500.0, order=2)
    surge_n /= (np.std(surge_n) + 1e-12)
    dt_s = np.maximum(t - 0.022, 0.0)
    surge = (t >= 0.022) * (1.0 - np.exp(-dt_s / 0.028)) * np.exp(-dt_s / 0.11) * 0.28 * surge_n
    sig = dsp.apply_clean_tail(valve + hammer + surge, 0.25, 0.33)
    results.append(("sprinkler_valve_on.wav", "洒水器·水阀开启", sig, -18.5, False))

    # 2.3 电磁水阀关闭 (0.32s)
    t = dsp.make_time(0.32)
    n = len(t)
    tail_n = dsp.causal_bandpass(rng.standard_normal(n), 1100.0, 7000.0, order=2)
    tail_n /= (np.std(tail_n) + 1e-12)
    pre_spray = (t < 0.055) * (1.0 - np.exp(-t / 0.008)) * 0.22 * tail_n + (t >= 0.055) * np.exp(-(t - 0.055) / 0.018) * 0.22 * tail_n
    valve = 0.78 * dsp.synth_contactor_transient(t, 0.048, rng, is_release=True, scale=0.85)
    hammer = dsp.damped_thock(t, 0.056, 126.0, 10.0, 0.52)
    sig = dsp.apply_clean_tail(pre_spray + valve + hammer, 0.22, 0.30)
    results.append(("sprinkler_valve_off.wav", "洒水器·水阀关闭", sig, -19.0, False))

    # 2.4 加水 (1.10s): 倾倒水流 + Minnaert 气泡簇 + 液位上升微共振
    t = dsp.make_time(1.10)
    n = len(t)
    env_pour = ((t >= 0.04) & (t <= 0.96)) * np.sin(math.pi * np.clip((t - 0.04) / 0.92, 0.0, 1.0)) ** 0.7
    flow = dsp.causal_bandpass(rng.standard_normal(n), 480.0, 2600.0, order=2)
    flow /= (np.std(flow) + 1e-12)
    splash = dsp.causal_bandpass(rng.standard_normal(n), 2200.0, 6800.0, order=2)
    splash /= (np.std(splash) + 1e-12)
    bubbles = dsp.synth_bubble_cloud(n, rate_hz=58.0, r_min_m=0.0018, r_max_m=0.0058, rng=rng, wrap_loop=False)
    bubbles /= (np.std(bubbles) + 1e-12)
    # 液位上升的轻微腔体音高上移 (260 -> 470 Hz)
    f_cav = 260.0 + 210.0 * np.clip((t - 0.04) / 0.92, 0.0, 1.0)
    ph_cav = 2.0 * math.pi * np.cumsum(f_cav) / float(SR)
    cav_hum = 0.10 * np.sin(ph_cav) * (0.6 + 0.4 * flow)

    pour = env_pour * (0.48 * flow + 0.20 * splash + 0.52 * bubbles + cav_hum)
    pour = dsp.apply_clean_tail(pour, 0.92, 1.07)
    results.append(("sprinkler_pour_water.wav", "洒水器·加注淡水", pour, -18.5, False))

    return results


# ============================================================================
# 3. 相控阵雷达塔 (PhasedArrayRadar) — [R15] 电子舱轴流风机 + [R6] 固态 PRF
# ============================================================================

def gen_phased_array_radar_sfx(rng):
    results = []

    # 3.1 上电自检与散热风机起转 (1.80s，无机械旋转声)
    t = dsp.make_time(1.80)
    n = len(t)
    # t=0.02s 机柜直流接触器吸合
    relay = 0.60 * dsp.synth_contactor_transient(t, 0.02, rng, is_release=False, scale=0.90)

    # t=0.12s 轴流散热风机起转爬升 (BPF: 55 -> 280 Hz)
    dt_f = np.maximum(t - 0.12, 0.0)
    m_f = (t >= 0.12).astype(np.float64)
    rpm_curve = 1.0 - np.exp(-dt_f / 0.48)
    f_bpf = 55.0 + 225.0 * rpm_curve
    ph_bpf = 2.0 * math.pi * np.cumsum(f_bpf * m_f) / float(SR)
    fan_tone = m_f * rpm_curve * (0.18 * np.sin(ph_bpf) + 0.08 * np.sin(2.0 * ph_bpf + 0.4))

    air = dsp.causal_bandpass(rng.standard_normal(n), 280.0, 3400.0, order=2)
    air /= (np.std(air) + 1e-12)
    fan_air = m_f * (rpm_curve ** 1.4) * 0.48 * air

    # t=0.68s 固态 T/R 阵面高压直流启动与 16 Hz PRF 电子底噪切入
    dt_r = np.maximum(t - 0.68, 0.0)
    m_r = (t >= 0.68).astype(np.float64)
    prf_env = m_r * (1.0 - np.exp(-dt_r / 0.22)) * (0.65 + 0.35 * (np.maximum(0.0, np.sin(2.0 * math.pi * 16.0 * dt_r)) ** 2.0))
    rf_n = dsp.causal_bandpass(rng.standard_normal(n), 2400.0, 4800.0, order=2)
    rf_n /= (np.std(rf_n) + 1e-12)
    rf_hum = m_r * (1.0 - np.exp(-dt_r / 0.18)) * 0.12 * (np.sin(2.0 * math.pi * 100.0 * dt_r) + 0.4 * np.sin(2.0 * math.pi * 200.0 * dt_r))

    sig = relay + fan_tone + fan_air + 0.11 * prf_env * rf_n + rf_hum
    sig = dsp.apply_clean_tail(sig, 1.62, 1.77)
    results.append(("radar_tower_power_on.wav", "相控阵雷达·上电起转", sig, -18.5, False))

    # 3.2 6.0s 稳态运行 Loop: 轴流散热风机 (BPF 280/560 Hz + 宽带湍流) + 16 Hz PRF 阵面微电子声
    dur = 6.0
    t = dsp.make_time(dur)
    n = len(t)
    f_bpf = dsp.snap_freq_to_loop(280.0, dur)
    f_prf = dsp.snap_freq_to_loop(16.0, dur)
    f_100 = dsp.snap_freq_to_loop(100.0, dur)
    f_lfo = dsp.snap_freq_to_loop(0.3333, dur)

    # 宽带空气湍流（主体，柔和低疲劳）
    air = dsp.fft_bandpass_periodic(dsp.periodic_pink_noise(n, rng, slope=0.55), 280.0, 3400.0, order=2.0)
    air /= (np.std(air) + 1e-12)
    air_mod = 1.0 + 0.05 * np.sin(2.0 * math.pi * f_lfo * t)
    # 离散叶片通过单音 (BPF + 2x BPF，音量克制)
    bpf_tone = 0.15 * np.sin(2.0 * math.pi * f_bpf * t) + 0.065 * np.sin(2.0 * math.pi * 2.0 * f_bpf * t + 0.5)
    # 固态 T/R 阵面 16 Hz PRF 轻度脉冲调制高频电子丝丝底噪
    prf_pulse = 0.55 + 0.45 * (np.maximum(0.0, np.sin(2.0 * math.pi * f_prf * t)) ** 2.5)
    rf_n = dsp.fft_bandpass_periodic(dsp.periodic_white_noise(n, rng), 2400.0, 4800.0, order=2.5)
    rf_n /= (np.std(rf_n) + 1e-12)
    # 液冷/高压电源低嗡
    psu_hum = 0.14 * np.sin(2.0 * math.pi * f_100 * t) + 0.06 * np.sin(2.0 * math.pi * 2.0 * f_100 * t + 0.3)

    loop = 0.54 * air_mod * air + bpf_tone + 0.095 * prf_pulse * rf_n + psu_hum
    loop = dsp.fft_bandpass_periodic(loop, 60.0, 5800.0, order=2.0)
    results.append(("radar_tower_loop_active.wav", "相控阵雷达·稳态工作 Loop", loop, -20.5, True))

    # 3.3 断电与风机惰转停机 (1.60s)
    t = dsp.make_time(1.60)
    n = len(t)
    relay_off = 0.50 * dsp.synth_contactor_transient(t, 0.015, rng, is_release=True, scale=0.85)
    f_down = 280.0 * np.exp(-t / 0.62)
    ph_down = 2.0 * math.pi * np.cumsum(f_down) / float(SR)
    spd = np.exp(-t / 0.65)
    air = dsp.causal_bandpass(rng.standard_normal(n), 220.0, 3000.0, order=2)
    air /= (np.std(air) + 1e-12)
    sig = relay_off + (spd ** 1.3) * (0.48 * air + 0.16 * np.sin(ph_down) + 0.06 * np.sin(2.0 * ph_down))
    sig = dsp.apply_clean_tail(sig, 1.28, 1.56)
    results.append(("radar_tower_power_off.wav", "相控阵雷达·断电停机", sig, -19.5, False))

    return results


# ============================================================================
# 4. 工具充电站 (ToolChargingStation) — [R7] 磁感应线圈啸叫 + [R3] 磁吸落位
# ============================================================================

def gen_tool_charging_station_sfx(rng):
    results = []

    # 4.1 放入电动工具磁吸落位 (0.30s)
    t = dsp.make_time(0.30)
    n = len(t)
    n_base = dsp.causal_bandpass(rng.standard_normal(n), 160.0, 580.0, order=2)
    n_base /= (np.std(n_base) + 1e-12)
    n_mag = dsp.causal_bandpass(rng.standard_normal(n), 1800.0, 4600.0, order=2)
    n_mag /= (np.std(n_mag) + 1e-12)
    dt1 = np.maximum(t - 0.008, 0.0)
    dt2 = np.maximum(t - 0.030, 0.0)
    dt3 = np.maximum(t - 0.055, 0.0)
    # 金属-橡胶底座闷响 + 磁铁“咔嗒”干脆吸合 (<3.5ms) + 极轻感应握手微音
    sig = (
        (t >= 0.008) * (1.0 - np.exp(-dt1 / 0.0005)) * 0.95 * n_base * np.exp(-dt1 / 0.015)
        + dsp.damped_thock(t, 0.008, 175.0, 7.5, 0.58)
        + (t >= 0.030) * (1.0 - np.exp(-dt2 / 0.0002)) * 1.10 * n_mag * np.exp(-dt2 / 0.0032)
        + dsp.damped_thock(t, 0.030, 410.0, 4.5, 0.25)
        + (t >= 0.055) * (1.0 - np.exp(-dt3 / 0.004)) * np.exp(-dt3 / 0.045) * 0.16 * np.sin(2.0 * math.pi * 2100.0 * dt3)
    )
    sig = dsp.apply_clean_tail(sig, 0.21, 0.28)
    results.append(("charger_dock.wav", "充电站·磁吸放入", sig, -18.0, False))

    # 4.2 拔出工具 (0.25s)
    t = dsp.make_time(0.25)
    n = len(t)
    n_mag = dsp.causal_bandpass(rng.standard_normal(n), 1500.0, 4200.0, order=2)
    n_mag /= (np.std(n_mag) + 1e-12)
    n_pull = dsp.causal_bandpass(rng.standard_normal(n), 450.0, 1700.0, order=2)
    n_pull /= (np.std(n_pull) + 1e-12)
    dt1 = np.maximum(t - 0.006, 0.0)
    dt2 = np.maximum(t - 0.022, 0.0)
    sig = (
        (t >= 0.006) * (1.0 - np.exp(-dt1 / 0.00025)) * 0.90 * n_mag * np.exp(-dt1 / 0.0035)
        + (t >= 0.022) * (1.0 - np.exp(-dt2 / 0.003)) * 0.50 * n_pull * np.exp(-dt2 / 0.028)
        + dsp.damped_thock(t, 0.006, 260.0, 5.0, 0.30)
    )
    sig = dsp.apply_clean_tail(sig, 0.16, 0.23)
    results.append(("charger_undock.wav", "充电站·拔出脱离", sig, -19.0, False))

    # 4.3 6.0s 磁感应充电底层 Loop: 近场轻柔 100/200 Hz 磁耦合微嗡 + 3.18 kHz 极细微克制线圈啸叫
    dur = 6.0
    t = dsp.make_time(dur)
    n = len(t)
    f100 = dsp.snap_freq_to_loop(100.0, dur)
    f_whine = dsp.snap_freq_to_loop(3180.0, dur)
    f_breath = dsp.snap_freq_to_loop(0.5, dur)
    breath = 0.85 + 0.15 * np.sin(2.0 * math.pi * f_breath * t)

    mag_hum = (
        0.58 * np.sin(2.0 * math.pi * f100 * t)
        + 0.26 * np.sin(2.0 * math.pi * 2.0 * f100 * t + 0.5)
        + 0.09 * np.sin(2.0 * math.pi * 3.0 * f100 * t + 1.0)
    )
    # 线圈啸叫幅度严格压低（人耳 3 kHz 敏感区防烦躁）
    coil_whine = breath * (
        0.048 * np.sin(2.0 * math.pi * f_whine * t)
        + 0.012 * np.sin(2.0 * math.pi * 2.0 * f_whine * t + 0.7)
    )
    air_bed = dsp.fft_bandpass_periodic(dsp.periodic_pink_noise(n, rng, slope=0.6), 300.0, 1800.0, order=2.0)
    air_bed /= (np.std(air_bed) + 1e-12)

    loop = dsp.fft_bandpass_periodic(mag_hum + coil_whine + 0.09 * air_bed, 70.0, 7200.0, order=2.0)
    results.append(("charger_loop_charging.wav", "充电站·磁感应充电 Loop", loop, -22.0, True))

    # 4.4 充满提示音 (0.42s): 1800 Hz -> 2400 Hz 双音短促压电蜂鸣，无混响尾音
    t = dsp.make_time(0.42)
    def _piezo_note(t_arr, t_start, dur_s, freq):
        dt = t_arr - t_start
        m = (dt >= 0.0) & (dt <= dur_s)
        u = np.clip(dt / max(dur_s, 1e-6), 0.0, 1.0)
        # 极快起音 + 平滑收尾防咔嗒
        env = np.where(m, np.minimum(1.0, dt / 0.0025) * np.minimum(1.0, (dur_s - dt) / 0.006), 0.0)
        env = np.clip(env, 0.0, 1.0)
        wave = (
            1.00 * np.sin(2.0 * math.pi * freq * np.maximum(dt, 0.0))
            + 0.14 * np.sin(2.0 * math.pi * 2.0 * freq * np.maximum(dt, 0.0))
            + 0.06 * np.sin(2.0 * math.pi * 3.0 * freq * np.maximum(dt, 0.0))
        )
        return env * wave

    beep = _piezo_note(t, 0.015, 0.095, 1800.0) + _piezo_note(t, 0.135, 0.145, 2400.0)
    beep = dsp.apply_clean_tail(beep, 0.30, 0.38)
    results.append(("charger_complete.wav", "充电站·充满提示音", beep, -17.5, False))

    return results


# ============================================================================
# 主入口：导出 WAV + 客观指标 + 声谱图 + HTML 试听页
# ============================================================================

def main():
    rng = np.random.default_rng(20260402)
    all_specs = []
    all_specs.extend(gen_induction_cooker_sfx(rng))
    all_specs.extend(gen_small_sprinkler_sfx(rng))
    all_specs.extend(gen_phased_array_radar_sfx(rng))
    all_specs.extend(gen_tool_charging_station_sfx(rng))

    print(f"=== Generating Batch 2 ({len(all_specs)} Mono 48kHz WAVs) -> {OUT_DIR} ===")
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

    spec_png = os.path.join(OUT_DIR, "batch2_spectral_analysis.png")
    dsp.render_spectrogram_grid(spec_items, spec_png, f_max=14000.0, db_floor=-80.0)

    audition_html = os.path.join(OUT_DIR, "batch2_audition.html")
    dsp.generate_audition_html(
        "Industrial Raft · Batch 2 试听验收（电磁炉 / 洒水器 / 相控阵雷达 / 充电站）",
        html_items,
        audition_html,
        spectrogram_rel_path="batch2_spectral_analysis.png",
    )
    print("=== Batch 2 Generation Complete ===")


if __name__ == "__main__":
    main()
