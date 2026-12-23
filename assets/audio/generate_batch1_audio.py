"""
Industrial Raft Batch 1 程序化音频生成脚本
========================================================================
涵盖：
1. 共享工业面板与断路器瞬态库 (5 个)
2. 工业原型电机 PrototypeGenerator (4 个)
3. 工业粉碎机 OreCrusher (4 个: 6s 稳态底层 + 3 个随机矿石裂解变体)
4. 工业电弧炉 ElectricArcFurnace (5 个: 6s 稳态底层 + 3 个电弧重燃变体 + 过载炸炉)
5. 工业洗矿磁选机 OreWasher (2 个: 6s 湿法矿浆滚筒底层 + 涌浪气泡变体)
6. 工业化学电解槽 ChemicalElectrolyzer (2 个: 6s 直流电解微气泡底层 + 上电起泡)

严格调用 dsp_core.py：统一 48 kHz / 16-bit Mono、因果最小相位瞬态滤波、
ITU-R BS.1770 LUFS 校准、True Peak <= -1.0 dBTP，并输出声谱图与多实例试听页。
"""

import math
import os
import numpy as np

import dsp_core as dsp

SR = dsp.SR
OUT_DIR = os.path.join(os.path.dirname(os.path.abspath(__file__)), "generated", "batch1")
os.makedirs(OUT_DIR, exist_ok=True)


# ============================================================================
# 1. 共享工业面板与断路器瞬态库
# ============================================================================

def gen_shared_panel_sfx(rng):
    results = []

    # 1.1 高压重型断路器合闸（弹簧蓄能上弦 -> 锁止 -> 沉重金属冲击“铛” -> 受电涌流）
    t = dsp.make_time(1.25)
    sig = dsp.synth_hvcb_close(t, 0.008, rng, scale=1.0)
    sig = dsp.apply_clean_tail(sig, 1.05, 1.22)
    results.append(("shared_breaker_close.wav", "共享·高压断路器合闸 (蓄能+铛)", sig, -14.5, False))

    # 1.2 高压重型断路器跳闸/分闸（过载电弧闪络 -> 深低频爆发脱扣“砰！！” -> 失电跌落）
    t = dsp.make_time(1.15)
    sig = dsp.synth_hvcb_open(t, 0.006, rng, scale=1.0)
    sig = dsp.apply_clean_tail(sig, 0.92, 1.12)
    results.append(("shared_breaker_open.wav", "共享·高压断路器跳闸 (爆发砰+失电)", sig, -13.5, False))

    # 1.3 工业档位旋钮棘轮
    t = dsp.make_time(0.12)
    w = dsp.causal_bandpass(rng.standard_normal(len(t)), 1200.0, 4200.0, order=2)
    w /= (np.std(w) + 1e-12)
    tau = np.maximum(t - 0.005, 0.0)
    m = (t >= 0.005).astype(np.float64)
    click1 = m * np.minimum(1.0, tau / 0.0002) * np.exp(-tau / 0.0032) * w
    tau2 = np.maximum(t - 0.014, 0.0)
    m2 = (t >= 0.014).astype(np.float64)
    click2 = 0.65 * m2 * np.minimum(1.0, tau2 / 0.0002) * np.exp(-tau2 / 0.0028) * w
    sig = click1 + click2 + dsp.damped_thock(t, 0.005, 195.0, 4.5, 0.42)
    sig = dsp.apply_clean_tail(sig, 0.07, 0.11)
    results.append(("shared_rotary_click.wav", "共享·旋钮切档", sig, -20.0, False))

    # 1.4 急停按钮拍下
    t = dsp.make_time(0.22)
    body = dsp.causal_bandpass(rng.standard_normal(len(t)), 110.0, 480.0, order=2)
    body /= (np.std(body) + 1e-12)
    latch = dsp.causal_bandpass(rng.standard_normal(len(t)), 900.0, 3200.0, order=2)
    latch /= (np.std(latch) + 1e-12)
    dt1 = np.maximum(t - 0.006, 0.0)
    dt2 = np.maximum(t - 0.022, 0.0)
    sig = (
        (t >= 0.006) * np.minimum(1.0, dt1 / 0.0004) * (1.1 * body * np.exp(-dt1 / 0.014) + 0.55 * latch * np.exp(-dt1 / 0.0045))
        + (t >= 0.022) * np.minimum(1.0, dt2 / 0.0003) * (0.45 * body * np.exp(-dt2 / 0.008) + 0.85 * latch * np.exp(-dt2 / 0.0035))
        + dsp.damped_thock(t, 0.006, 145.0, 8.0, 0.65)
    )
    sig = dsp.apply_clean_tail(sig, 0.16, 0.21)
    results.append(("shared_estop_press.wav", "共享·急停拍下", sig, -17.0, False))

    # 1.5 急停旋扭复位
    t = dsp.make_time(0.18)
    snap = dsp.causal_bandpass(rng.standard_normal(len(t)), 1000.0, 4800.0, order=2)
    snap /= (np.std(snap) + 1e-12)
    dt1 = np.maximum(t - 0.006, 0.0)
    dt2 = np.maximum(t - 0.028, 0.0)
    sig = (
        (t >= 0.006) * np.minimum(1.0, dt1 / 0.0003) * 0.55 * snap * np.exp(-dt1 / 0.005)
        + (t >= 0.028) * np.minimum(1.0, dt2 / 0.00025) * 1.05 * snap * np.exp(-dt2 / 0.0045)
        + dsp.damped_thock(t, 0.028, 280.0, 4.0, 0.45)
    )
    sig = dsp.apply_clean_tail(sig, 0.12, 0.17)
    results.append(("shared_estop_reset.wav", "共享·急停复位", sig, -18.5, False))

    return results


# ============================================================================
# 2. 工业原型电机 (PrototypeGenerator) — ICA 2019 四冲程点火频率模型
# ============================================================================

def _synth_ic_engine_wave(phase_rad, rng_noise_mech, rng_noise_air, rpm_norm=1.0):
    """基于点火相位生成四冲程内燃发电机排气脉冲 + 曲轴机械 + 风冷声。"""
    # 非对称燃烧排气脉冲：利用半波整流余弦的高次幂形成清晰突突感，避免纯正弦嗡鸣
    pulse = np.maximum(0.0, np.cos(phase_rad)) ** 3.0
    # 叠加 2x / 3x / 4x 点火阶次谐波（63–250 Hz 倍频程主体）
    exhaust = (
        1.15 * pulse
        + 0.48 * np.sin(2.0 * phase_rad + 0.4)
        + 0.26 * np.sin(3.0 * phase_rad + 1.1)
        + 0.14 * np.sin(4.0 * phase_rad + 0.7)
    )
    # 燃烧脉冲同步调制缸体机械噪声与气门室清脆声
    mod = 0.55 + 0.45 * np.maximum(0.0, np.cos(phase_rad)) ** 1.5
    sig = 0.62 * dsp.soft_saturate(exhaust, drive=1.35, bias=0.06) + 0.30 * mod * rng_noise_mech + 0.14 * rpm_norm * rng_noise_air
    return sig


def gen_prototype_generator_sfx(rng):
    results = []

    # 2.1 稳态循环 (6.0s): 1500 RPM 双缸四冲程 -> 点火基频 f_fire = 1500*2/120 = 25.0 Hz
    dur = 6.0
    t = dsp.make_time(dur)
    n = len(t)
    f_fire = dsp.snap_freq_to_loop(25.0, dur)
    # 极微弱转速呼吸感（1/3 Hz，整数周期），去机械呆板感
    f_lfo = dsp.snap_freq_to_loop(0.3333, dur)
    phase = 2.0 * math.pi * f_fire * t + 0.12 * np.sin(2.0 * math.pi * f_lfo * t)

    n_mech = dsp.fft_bandpass_periodic(dsp.periodic_pink_noise(n, rng), 240.0, 1800.0, order=2.2)
    n_mech /= (np.std(n_mech) + 1e-12)
    n_air = dsp.fft_bandpass_periodic(dsp.periodic_white_noise(n, rng), 1400.0, 3800.0, order=2.0)
    n_air /= (np.std(n_air) + 1e-12)

    loop = _synth_ic_engine_wave(phase, n_mech, n_air, rpm_norm=1.0)
    # 叠加 100 Hz 发电机定子磁致伸缩微嗡（整数周期）
    loop += 0.10 * np.sin(2.0 * math.pi * dsp.snap_freq_to_loop(100.0, dur) * t)
    loop = dsp.fft_bandpass_periodic(loop, 35.0, 4200.0, order=2.0)
    results.append(("gen_loop.wav", "原型电机·稳态发电 Loop", loop, -20.0, True))

    # 2.2 启动爬升 (1.8s)
    t = dsp.make_time(1.8)
    n = len(t)
    # 0.0-0.45s 起动马达盘车，0.45s 首爆着车并爬升至 25 Hz
    f_inst = np.where(t < 0.45, 7.0 + 8.0 * (t / 0.45), 15.0 + 10.0 * (1.0 - np.exp(-(t - 0.45) / 0.35)))
    phase = 2.0 * math.pi * np.cumsum(f_inst) / SR
    n_mech = dsp.causal_bandpass(rng.standard_normal(n), 240.0, 1800.0, order=2)
    n_mech /= (np.std(n_mech) + 1e-12)
    n_air = dsp.causal_bandpass(rng.standard_normal(n), 1400.0, 3800.0, order=2)
    n_air /= (np.std(n_air) + 1e-12)
    start = _synth_ic_engine_wave(phase, n_mech, n_air, rpm_norm=f_inst / 25.0)
    env_up = np.minimum(1.0, t / 0.04) * (0.45 + 0.55 * (1.0 / (1.0 + np.exp(-(t - 0.45) / 0.04))))
    start = start * env_up + 0.55 * dsp.synth_contactor_transient(t, 0.015, rng, is_release=False)
    start = dsp.causal_lowpass(start, 4500.0, order=2)
    start = dsp.apply_clean_tail(start, 1.65, 1.78)
    results.append(("gen_start.wav", "原型电机·启动着车", start, -18.5, False))

    # 2.3 熄火惰转停机 (1.6s)
    t = dsp.make_time(1.6)
    n = len(t)
    f_inst = 25.0 * np.exp(-t / 0.55)
    phase = 2.0 * math.pi * np.cumsum(f_inst) / SR
    n_mech = dsp.causal_bandpass(rng.standard_normal(n), 200.0, 1600.0, order=2)
    n_mech /= (np.std(n_mech) + 1e-12)
    n_air = dsp.causal_bandpass(rng.standard_normal(n), 1000.0, 3200.0, order=2)
    n_air /= (np.std(n_air) + 1e-12)
    stop = _synth_ic_engine_wave(phase, n_mech, n_air, rpm_norm=f_inst / 25.0)
    stop *= np.exp(-t / 0.72)
    stop += 0.45 * dsp.synth_contactor_transient(t, 0.01, rng, is_release=True)
    stop = dsp.causal_lowpass(stop, 4000.0, order=2)
    stop = dsp.apply_clean_tail(stop, 1.30, 1.56)
    results.append(("gen_stop.wav", "原型电机·熄火停机", stop, -19.5, False))

    # 2.4 加注燃料 (0.55s): 金属盖轻启 + 倾倒/投入
    t = dsp.make_time(0.55)
    lid = 0.55 * dsp.synth_modal_impact(t, 0.015, [310.0, 680.0, 1340.0], [9.0, 11.0, 13.0], [1.0, 0.5, 0.25], rng)
    pour = dsp.synth_bubble_cloud(len(t), 45.0, 0.0022, 0.0065, rng, wrap_loop=False)
    pour *= ((t >= 0.08) & (t <= 0.42)) * np.sin(math.pi * np.clip((t - 0.08) / 0.34, 0.0, 1.0))
    flow = dsp.causal_bandpass(rng.standard_normal(len(t)), 500.0, 2200.0, order=2)
    flow /= (np.std(flow) + 1e-12)
    flow *= 0.22 * ((t >= 0.08) & (t <= 0.42)) * np.sin(math.pi * np.clip((t - 0.08) / 0.34, 0.0, 1.0))
    refuel = dsp.apply_clean_tail(lid + 1.2 * pour + flow, 0.43, 0.53)
    results.append(("gen_refuel.wav", "原型电机·加注燃料", refuel, -19.0, False))

    return results


# ============================================================================
# 3. 工业粉碎机 (OreCrusher) — 双辊齿轮轰鸣 + PhISEM 岩石脆性断裂
# ============================================================================

def gen_ore_crusher_sfx(rng):
    results = []

    # 3.1 6.0s 稳态加工底层（不含突兀大石块爆裂，大块裂解交由运行时随机变体触发）
    dur = 6.0
    t = dsp.make_time(dur)
    n = len(t)
    # 双辊咬合周期 3.0 Hz（整数周期）
    f_roll = dsp.snap_freq_to_loop(3.0, dur)
    f_gear = dsp.snap_freq_to_loop(84.0, dur)
    bite_mod = 0.65 + 0.35 * np.sin(2.0 * math.pi * f_roll * t)

    # 低频机架与齿轮箱轰鸣 (60–320 Hz)
    rumble = dsp.fft_bandpass_periodic(dsp.periodic_pink_noise(n, rng, slope=0.7), 55.0, 340.0, order=2.5)
    rumble /= (np.std(rumble) + 1e-12)
    gear = 0.28 * np.sin(2.0 * math.pi * f_gear * t) + 0.16 * np.sin(2.0 * math.pi * 2.0 * f_gear * t + 0.5)

    # 持续碎石砂砾研磨 PhISEM 纹理 (1.0–5.8 kHz，受双辊咬合周期调制)
    gravel = dsp.synth_phisem_grains(
        n, rate_hz=110.0, f_lo=1100.0, f_hi=5800.0, tau_ms_range=(2.0, 7.5),
        rng=rng, wrap_loop=True, env_mod=bite_mod
    )
    gravel /= (np.std(gravel) + 1e-12)
    mid_grind = dsp.fft_bandpass_periodic(dsp.periodic_pink_noise(n, rng), 350.0, 1600.0, order=2.0)
    mid_grind /= (np.std(mid_grind) + 1e-12)

    loop = 0.58 * bite_mod * rumble + 0.25 * gear + 0.36 * bite_mod * mid_grind + 0.42 * gravel
    loop = dsp.fft_bandpass_periodic(loop, 40.0, 7500.0, order=2.0)
    results.append(("crusher_loop_bed.wav", "粉碎机·双辊研磨 Loop", loop, -20.0, True))

    # 3.2 随机大块矿石脆性断裂变体 x3 (供 C# 加工期泊松随机触发)
    for idx in range(1, 4):
        tc = dsp.make_time(0.35)
        nc = len(tc)
        # 岩石非谐低 Q 模态 + 宽带脆裂冲击 (1.8–6.2 kHz)
        base_f = rng.uniform(340.0, 480.0)
        freqs = [base_f, base_f * 1.67, base_f * 2.41, base_f * 3.85, base_f * 5.73]
        qs = [6.5, 8.0, 9.5, 11.0, 13.0]
        gains = [0.9, 0.75, 0.55, 0.38, 0.22]
        modal = dsp.synth_modal_impact(tc, 0.008, freqs, qs, gains, rng, contact_ms=0.9, hf_decay_boost=1.4)

        snap = dsp.causal_bandpass(rng.standard_normal(nc), 1800.0, 6200.0, order=2)
        snap /= (np.std(snap) + 1e-12)
        dt = np.maximum(tc - 0.008, 0.0)
        crack = (tc >= 0.008) * np.minimum(1.0, dt / 0.00025) * np.exp(-dt / rng.uniform(0.006, 0.012)) * snap

        # 二次碎渣掉落微粒
        debris = dsp.synth_phisem_grains(nc, rate_hz=45.0, f_lo=1500.0, f_hi=6000.0, tau_ms_range=(1.5, 4.5), rng=rng, wrap_loop=False)
        debris *= (tc >= 0.025) * np.exp(-np.maximum(tc - 0.025, 0.0) / 0.09)

        sig = 0.55 * modal + 0.85 * crack + 0.35 * debris + dsp.damped_thock(tc, 0.008, rng.uniform(130.0, 175.0), 7.5, 0.45)
        sig = dsp.apply_clean_tail(sig, 0.24, 0.33)
        results.append((f"crusher_crack_0{idx}.wav", f"粉碎机·矿石裂解变体 #{idx}", sig, -16.5, False))

    return results


# ============================================================================
# 4. 工业电弧炉 (ElectricArcFurnace) — PMC7730989 三相工频嗡鸣 + 1–12 kHz 电弧
# ============================================================================

def gen_eaf_sfx(rng):
    results = []

    # 4.1 6.0s 三相电弧炉稳态冶炼底层
    dur = 6.0
    t = dsp.make_time(dur)
    n = len(t)
    f100 = dsp.snap_freq_to_loop(100.0, dur)
    f_wander = dsp.snap_freq_to_loop(0.5, dur)
    # 电弧柱长度微弱抖动产生相位起伏
    jitter = 0.18 * np.sin(2.0 * math.pi * f_wander * t) + 0.09 * np.sin(2.0 * math.pi * 3.0 * f_wander * t + 1.2)
    arc_hum = (
        1.00 * np.sin(2.0 * math.pi * f100 * t + jitter)
        + 0.62 * np.sin(2.0 * math.pi * 2.0 * f100 * t + 2.0 * jitter + 0.3)
        + 0.54 * np.sin(2.0 * math.pi * 3.0 * f100 * t + 3.0 * jitter + 0.9)  # 三相整流 300 Hz 强特征
        + 0.24 * np.sin(2.0 * math.pi * 4.0 * f100 * t + 1.7)
        + 0.16 * np.sin(2.0 * math.pi * 6.0 * f100 * t + 0.4)
    )
    arc_hum = dsp.soft_saturate(arc_hum, drive=1.55, bias=0.04)

    # 炉膛高温热对流与等离子体湍流 (250–1400 Hz)
    roar = dsp.fft_bandpass_periodic(dsp.periodic_pink_noise(n, rng, slope=0.6), 220.0, 1400.0, order=2.0)
    roar /= (np.std(roar) + 1e-12)

    # 稳态 1–9 kHz 电弧高频丝丝放电层（受 100 Hz 过零微调制）
    hiss = dsp.fft_bandpass_periodic(dsp.periodic_white_noise(n, rng), 1200.0, 9500.0, order=2.0)
    hiss /= (np.std(hiss) + 1e-12)
    hiss_mod = 0.72 + 0.28 * np.abs(np.sin(2.0 * math.pi * (f100 * 0.5) * t))

    loop = 0.62 * arc_hum + 0.34 * roar + 0.26 * hiss_mod * hiss
    loop = dsp.fft_bandpass_periodic(loop, 45.0, 11000.0, order=2.0)
    results.append(("eaf_loop_bed.wav", "电弧炉·三相熔炼 Loop", loop, -19.5, True))

    # 4.2 电弧重燃噼啪随机变体 x3 (PMC7730989 1–12 kHz 高波峰因数瞬态)
    for idx in range(1, 4):
        ts = dsp.make_time(0.40)
        ns = len(ts)
        spark = dsp.causal_bandpass(rng.standard_normal(ns), 1400.0, 11500.0, order=2)
        spark /= (np.std(spark) + 1e-12)
        sig = np.zeros(ns, dtype=np.float64)
        # 2–4 次短簇电弧跳跃
        bursts = rng.integers(2, 5)
        t_cur = 0.008
        for _ in range(bursts):
            dt = np.maximum(ts - t_cur, 0.0)
            tau_b = rng.uniform(0.004, 0.016)
            amp_b = rng.uniform(0.55, 1.0)
            sig += (ts >= t_cur) * np.minimum(1.0, dt / 0.00018) * np.exp(-dt / tau_b) * amp_b * spark
            # 伴随极短 300 Hz 电弧冲击低频
            sig += 0.22 * (ts >= t_cur) * np.exp(-dt / 0.018) * np.sin(2.0 * math.pi * 300.0 * dt)
            t_cur += rng.uniform(0.025, 0.075)
        sig = dsp.soft_saturate(sig, drive=1.6)
        sig = dsp.apply_clean_tail(sig, 0.28, 0.38)
        results.append((f"eaf_arc_snap_0{idx}.wav", f"电弧炉·电弧重燃变体 #{idx}", sig, -16.0, False))

    # 4.3 过载炸炉专属爆炸 (FurnaceExplosionVfx, 2.4s)
    te = dsp.make_time(2.4)
    ne = len(te)
    # Friedlander 冲击波 + 超低频爆轰下扫
    tau = np.maximum(te - 0.012, 0.0)
    u = tau / 0.14
    shock = (te >= 0.012) * np.minimum(1.0, tau / 0.0004) * (1.0 - u) * np.exp(-1.5 * u)
    sub_f = 115.0 * np.exp(-tau / 0.28) + 28.0
    sub_boom = (te >= 0.012) * np.exp(-tau / 0.42) * np.sin(2.0 * math.pi * np.cumsum(sub_f) / SR)
    # 炉壳薄壳金属撕裂非谐模态
    shell = dsp.synth_modal_impact(
        te, 0.014, [185.0, 412.0, 790.0, 1340.0, 2290.0], [7.0, 9.0, 11.0, 12.0, 14.0],
        [0.9, 0.7, 0.5, 0.35, 0.2], rng, contact_ms=1.5
    )
    # 宽带爆裂与飞溅熔渣嘶嘶声
    blast_n = dsp.causal_bandpass(rng.standard_normal(ne), 120.0, 2600.0, order=2)
    blast_n /= (np.std(blast_n) + 1e-12)
    blast = (te >= 0.012) * np.minimum(1.0, tau / 0.001) * np.exp(-tau / 0.48) * blast_n
    slag = dsp.synth_phisem_grains(ne, rate_hz=95.0, f_lo=3200.0, f_hi=10500.0, tau_ms_range=(3.0, 12.0), rng=rng, wrap_loop=False)
    slag *= (te >= 0.05) * np.exp(-np.maximum(te - 0.05, 0.0) / 0.85)

    boom = 0.85 * shock + 0.72 * sub_boom + 0.45 * shell + 0.78 * blast + 0.32 * slag
    boom = dsp.soft_saturate(boom, drive=1.5)
    boom = dsp.apply_clean_tail(boom, 1.85, 2.35)
    results.append(("eaf_overload_explosion.wav", "电弧炉·过载炸炉爆炸", boom, -13.0, False))

    return results


# ============================================================================
# 5. 工业洗矿磁选机 (OreWasher) — 滚筒 62.5–2000Hz + 矿浆阻尼 + 耦合气泡群
# ============================================================================

def gen_ore_washer_sfx(rng):
    results = []

    # 5.1 6.0s 湿法洗矿与永磁滚筒 Loop
    dur = 6.0
    t = dsp.make_time(dur)
    n = len(t)
    f_drum = dsp.snap_freq_to_loop(2.5, dur)  # 滚筒拨片拍水节律 2.5 Hz
    slosh_mod = 0.62 + 0.38 * np.sin(2.0 * math.pi * f_drum * t)

    # 旋转滚筒结构辐射 (80–1200 Hz，湿法矿浆抑制 3–7 kHz 硬撞击)
    drum_rumble = dsp.fft_bandpass_periodic(dsp.periodic_pink_noise(n, rng, slope=0.65), 75.0, 950.0, order=2.2)
    drum_rumble /= (np.std(drum_rumble) + 1e-12)
    motor_hum = 0.16 * np.sin(2.0 * math.pi * dsp.snap_freq_to_loop(100.0, dur) * t)

    # 矿浆翻滚水流噪声 (280–2400 Hz，柔和湿润，不过度尖锐)
    slurry = dsp.fft_bandpass_periodic(dsp.periodic_pink_noise(n, rng, slope=0.45), 280.0, 2400.0, order=2.0)
    slurry /= (np.std(slurry) + 1e-12)

    # 耦合气泡群 (Stanford ACM TOG 2023: N=10 集体低频翻滚 + 少量表层单气泡)
    coupled_bub = dsp.synth_bubble_cloud(n, rate_hz=35.0, r_min_m=0.0018, r_max_m=0.0055, rng=rng, xi=0.08, coupling_n=10.0, wrap_loop=True)
    coupled_bub /= (np.std(coupled_bub) + 1e-12)
    surf_bub = dsp.synth_bubble_cloud(n, rate_hz=28.0, r_min_m=0.0012, r_max_m=0.0038, rng=rng, xi=0.11, coupling_n=1.0, wrap_loop=True)
    surf_bub /= (np.std(surf_bub) + 1e-12)

    loop = 0.42 * drum_rumble + motor_hum + 0.52 * slosh_mod * slurry + 0.26 * slosh_mod * coupled_bub + 0.18 * surf_bub
    loop = dsp.fft_bandpass_periodic(loop, 50.0, 5200.0, order=2.2)
    results.append(("washer_loop_bed.wav", "洗矿机·湿法矿浆滚筒 Loop", loop, -20.5, True))

    # 5.2 矿浆涌浪/加水随机变体 (0.45s)
    tw = dsp.make_time(0.45)
    nw = len(tw)
    env = ((tw >= 0.01) & (tw <= 0.36)) * (np.sin(math.pi * np.clip((tw - 0.01) / 0.35, 0.0, 1.0)) ** 1.4)
    splash_n = dsp.causal_bandpass(rng.standard_normal(nw), 350.0, 3200.0, order=2)
    splash_n /= (np.std(splash_n) + 1e-12)
    bubs = dsp.synth_bubble_cloud(nw, rate_hz=65.0, r_min_m=0.0014, r_max_m=0.0050, rng=rng, xi=0.10, wrap_loop=False)
    bubs /= (np.std(bubs) + 1e-12)
    sig = dsp.apply_clean_tail(0.65 * env * splash_n + 0.45 * env * bubs, 0.34, 0.43)
    results.append(("washer_splash_01.wav", "洗矿机·矿浆涌浪/加水", sig, -18.5, False))

    return results


# ============================================================================
# 6. 工业化学电解槽 (ChemicalElectrolyzer) — 直流整流嗡鸣 + PRX Energy 微气泡毯
# ============================================================================

def gen_electrolyzer_sfx(rng):
    results = []

    # 6.1 6.0s 稳态直流电解 Loop
    dur = 6.0
    t = dsp.make_time(dur)
    n = len(t)
    f100 = dsp.snap_freq_to_loop(100.0, dur)
    # 稳定纯净的大电流直流整流变压器磁致伸缩嗡鸣（与电弧炉的狂暴噼啪形成鲜明对比）
    dc_hum = (
        1.00 * np.sin(2.0 * math.pi * f100 * t)
        + 0.42 * np.sin(2.0 * math.pi * 2.0 * f100 * t + 0.25)
        + 0.30 * np.sin(2.0 * math.pi * 3.0 * f100 * t + 0.6)
        + 0.10 * np.sin(2.0 * math.pi * 6.0 * f100 * t + 1.1)
    )
    # 阴极析氢/阳极析氧微气泡毯：高频致密细碎嘶嘶声 (3.2–11.5 kHz)
    fizz = dsp.synth_phisem_grains(
        n, rate_hz=320.0, f_lo=3400.0, f_hi=11500.0, tau_ms_range=(0.8, 2.6),
        rng=rng, wrap_loop=True
    )
    fizz /= (np.std(fizz) + 1e-12)
    micro_hiss = dsp.fft_bandpass_periodic(dsp.periodic_white_noise(n, rng), 3800.0, 12500.0, order=2.0)
    micro_hiss /= (np.std(micro_hiss) + 1e-12)

    # 少量合并大气泡从极板脱离 (Minnaert r = 0.8–2.5 mm -> 1.2–3.7 kHz)
    pop_bub = dsp.synth_bubble_cloud(n, rate_hz=18.0, r_min_m=0.0008, r_max_m=0.0025, rng=rng, xi=0.12, wrap_loop=True)
    pop_bub /= (np.std(pop_bub) + 1e-12)

    # 低电平电解液槽体微振
    tank = dsp.fft_bandpass_periodic(dsp.periodic_pink_noise(n, rng), 120.0, 600.0, order=2.0)
    tank /= (np.std(tank) + 1e-12)

    loop = 0.56 * dc_hum + 0.16 * tank + 0.28 * fizz + 0.18 * micro_hiss + 0.22 * pop_bub
    loop = dsp.fft_bandpass_periodic(loop, 55.0, 13000.0, order=2.0)
    results.append(("electrolyzer_loop_bed.wav", "电解槽·直流微气泡 Loop", loop, -20.5, True))

    # 6.2 直流整流器上电与起泡建立 (0.85s)
    te = dsp.make_time(0.85)
    ne = len(te)
    contactor = dsp.synth_contactor_transient(te, 0.01, rng, is_release=False, scale=0.85)
    dt = np.maximum(te - 0.02, 0.0)
    ramp = (te >= 0.02) * (1.0 - np.exp(-dt / 0.18))
    hum_up = ramp * (
        0.7 * np.sin(2.0 * math.pi * 100.0 * dt)
        + 0.3 * np.sin(2.0 * math.pi * 200.0 * dt)
        + 0.2 * np.sin(2.0 * math.pi * 300.0 * dt)
    )
    fizz_up = dsp.causal_bandpass(rng.standard_normal(ne), 3500.0, 11500.0, order=2)
    fizz_up /= (np.std(fizz_up) + 1e-12)
    fizz_env = (te >= 0.08) * (1.0 - np.exp(-np.maximum(te - 0.08, 0.0) / 0.22))
    sig = dsp.apply_clean_tail(contactor + 0.55 * hum_up + 0.28 * fizz_env * fizz_up, 0.70, 0.83)
    results.append(("electrolyzer_start.wav", "电解槽·直流上电起泡", sig, -19.0, False))

    return results


def main():
    rng = np.random.default_rng(20261222)
    all_specs = []
    all_specs.extend(gen_shared_panel_sfx(rng))
    all_specs.extend(gen_prototype_generator_sfx(rng))
    all_specs.extend(gen_ore_crusher_sfx(rng))
    all_specs.extend(gen_eaf_sfx(rng))
    all_specs.extend(gen_ore_washer_sfx(rng))
    all_specs.extend(gen_electrolyzer_sfx(rng))

    spec_items = []
    html_items = []

    print(f"=== Generating Batch 1 ({len(all_specs)} Mono 48kHz WAVs) -> {OUT_DIR} ===")
    for fname, label, raw_sig, target_lufs, is_loop in all_specs:
        out_path = os.path.join(OUT_DIR, fname)
        audio, metrics = dsp.export_wav_with_report(
            out_path, raw_sig, target_lufs=target_lufs, ceiling_dbtp=-1.0, is_loop=is_loop
        )
        spec_items.append({"label": f"{label} ({fname})", "samples": audio, "metrics": metrics})
        html_items.append({"label": label, "wav_rel": fname, "is_loop": is_loop, "metrics": metrics})

    spec_png = os.path.join(OUT_DIR, "batch1_spectral_analysis.png")
    dsp.render_spectrogram_grid(spec_items, spec_png, f_max=14000.0)

    audition_html = os.path.join(OUT_DIR, "batch1_audition.html")
    dsp.generate_audition_html(
        "Industrial Raft — Batch 1 工业核心建筑程序化音频试听与集群验收",
        html_items,
        audition_html,
        spectrogram_rel_path="batch1_spectral_analysis.png",
    )
    print("=== Batch 1 Generation Complete ===")


if __name__ == "__main__":
    main()
