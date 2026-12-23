"""
Industrial Raft 公共程序化音频 DSP 核心模块 (dsp_core.py)
========================================================================
纯 NumPy + Pillow 零额外依赖，严格遵循 docs/design/building-audio-acoustic-research.md
经学术文献审计后的工程规范：
- 统一 48 kHz / 16-bit PCM；3D 世界空间建筑强制单声道 (Mono)，2D 全屏音效用立体声。
- 稳态无缝循环使用零相位周期 FFT 滤波；非周期瞬态/冲击使用因果最小相位 IIR (SOS) 防 Pre-ringing。
- 物理建模基元：
  * Modal Bank 阻尼模态合成 (van den Doel, Kry & Pai, ACM SIGGRAPH 2001)
  * Minnaert 液体气泡与气泡云 (van den Doel, ACM TAP 2005; Stanford ACM TOG 2023)
  * PhISEM 随机微粒碰撞模型 (Perry R. Cook, 1997 / 2002)
  * 高压电磁接触器/断路器多冲击瞬态 (Honda R&D Tech Review 33-1)
- 响度与验收：
  * ITU-R BS.1770-4 / EBU R128 精确 48 kHz K-加权门控响度 (LUFS) 与 4x 过采样 True Peak (dBTP)
  * 客观指标报告 + Pillow 声谱图网格 + Web Audio 单机/多实例集群 HTML 试听页
"""

import html
import math
import os
import wave
import numpy as np
from numpy.lib.stride_tricks import sliding_window_view
from PIL import Image, ImageDraw, ImageFont

SR = 48000


# ============================================================================
# 1. 基础时间轴、循环对齐与周期噪声
# ============================================================================

def make_time(duration_sec, sr=SR):
    n = int(round(duration_sec * sr))
    return np.arange(n, dtype=np.float64) / float(sr)


def snap_freq_to_loop(freq_hz, duration_sec):
    """将频率对齐到循环总时长 duration_sec 的整数倍周期，数学上消除接缝相位跳变。"""
    cycles = max(1, int(round(freq_hz * duration_sec)))
    return cycles / float(duration_sec)


def periodic_white_noise(n, rng):
    x = rng.standard_normal(n)
    x -= np.mean(x)
    return x / (np.std(x) + 1e-12)


def periodic_pink_noise(n, rng, slope=0.5, f_knee=18.0, sr=SR):
    """频域整形无缝周期粉红/棕红噪声（slope=0.5 为标准 1/f 粉噪，1.0 为棕噪）。"""
    white = rng.standard_normal(n)
    spec = np.fft.rfft(white)
    freqs = np.fft.rfftfreq(n, 1.0 / sr)
    scale = np.zeros_like(freqs)
    nz = freqs > 0.0
    scale[nz] = 1.0 / (np.maximum(freqs[nz], f_knee) ** slope)
    out = np.fft.irfft(spec * scale, n=n)
    return out / (np.std(out) + 1e-12)


def soft_saturate(x, drive=1.4, bias=0.0):
    """平滑非线性软饱和（bias != 0 时引入偶次谐波温暖感）。"""
    if bias == 0.0:
        return np.tanh(x * drive) / (np.tanh(drive) + 1e-12)
    y = np.tanh((x + bias) * drive) - np.tanh(bias * drive)
    return y / (np.tanh(drive) + 1e-12)


# ============================================================================
# 2. 滤波器：稳态周期零相位 FFT vs 瞬态因果最小相位 IIR (RBJ / Butterworth SOS)
# ============================================================================

def fft_bandpass_periodic(sig, f_lo=0.0, f_hi=0.0, order=2.5, sr=SR):
    """
    零相位周期 FFT 滤波：仅用于【稳态无缝循环 Loop】！
    严禁对已成型的非周期冲击/瞬态直接调用此函数（会产生非因果 Pre-ringing）。
    """
    x = np.asarray(sig, dtype=np.float64)
    n = len(x)
    spec = np.fft.rfft(x)
    freqs = np.fft.rfftfreq(n, 1.0 / sr)
    gain = np.ones_like(freqs)
    if f_lo > 0.0:
        gain *= 1.0 / np.sqrt(1.0 + (f_lo / np.maximum(freqs, 1e-6)) ** (2.0 * order))
    if f_hi > 0.0 and f_hi < sr * 0.495:
        gain *= 1.0 / np.sqrt(1.0 + (freqs / f_hi) ** (2.0 * order))
    gain[0] = 0.0
    return np.fft.irfft(spec * gain, n=n)


def biquad_process(x, b, a):
    """
    因果二阶节滤波（Direct Form II Transposed），严格满足 H(z) = (b0+b1 z^-1+b2 z^-2)/(a0+a1 z^-1+a2 z^-2)。
    输入数组按单声道处理；零 Pre-ringing，数值稳定性极佳。
    """
    x = np.asarray(x, dtype=np.float64)
    a0 = float(a[0])
    b0 = float(b[0]) / a0
    b1 = float(b[1]) / a0
    b2 = float(b[2]) / a0
    a1 = float(a[1]) / a0
    a2 = float(a[2]) / a0

    y = np.empty_like(x)
    z1 = 0.0
    z2 = 0.0
    for i in range(len(x)):
        xi = x[i]
        yi = b0 * xi + z1
        z1 = b1 * xi - a1 * yi + z2
        z2 = b2 * xi - a2 * yi
        y[i] = yi
    return y


def sos_process(x, sections):
    """级联多个二阶节 (b, a)，保证因果最小相位。"""
    y = np.asarray(x, dtype=np.float64)
    for b, a in sections:
        y = biquad_process(y, b, a)
    return y


def _rbj_lowpass(fc, q, sr=SR):
    w0 = 2.0 * math.pi * min(fc, sr * 0.48) / sr
    cos_w0 = math.cos(w0)
    alpha = math.sin(w0) / (2.0 * q)
    b0 = (1.0 - cos_w0) * 0.5
    b1 = 1.0 - cos_w0
    b2 = b0
    a0 = 1.0 + alpha
    a1 = -2.0 * cos_w0
    a2 = 1.0 - alpha
    return (b0, b1, b2), (a0, a1, a2)


def _rbj_highpass(fc, q, sr=SR):
    w0 = 2.0 * math.pi * max(fc, 1.0) / sr
    cos_w0 = math.cos(w0)
    alpha = math.sin(w0) / (2.0 * q)
    b0 = (1.0 + cos_w0) * 0.5
    b1 = -(1.0 + cos_w0)
    b2 = b0
    a0 = 1.0 + alpha
    a1 = -2.0 * cos_w0
    a2 = 1.0 - alpha
    return (b0, b1, b2), (a0, a1, a2)


def causal_lowpass(x, fc, order=4, sr=SR):
    """因果最小相位 Butterworth 低通（2 阶或 4 阶），专为瞬态/冲击设计。"""
    qs = [0.70710678] if order <= 2 else [0.54119610, 1.30656296]
    sections = [_rbj_lowpass(fc, q, sr) for q in qs]
    return sos_process(x, sections)


def causal_highpass(x, fc, order=4, sr=SR):
    """因果最小相位 Butterworth 高通（2 阶或 4 阶），专为瞬态/冲击设计。"""
    qs = [0.70710678] if order <= 2 else [0.54119610, 1.30656296]
    sections = [_rbj_highpass(fc, q, sr) for q in qs]
    return sos_process(x, sections)


def causal_bandpass(x, f_lo, f_hi, order=2, sr=SR):
    """因果最小相位带通（级联高通 + 低通），完全无 Pre-ringing。"""
    y = np.asarray(x, dtype=np.float64)
    if f_lo > 0.0:
        y = causal_highpass(y, f_lo, order=order, sr=sr)
    if f_hi > 0.0 and f_hi < sr * 0.48:
        y = causal_lowpass(y, f_hi, order=order, sr=sr)
    return y


# ============================================================================
# 3. 物理建模合成基元（严格参照权威论文）
# ============================================================================

def synth_modal_impact(t, t0, freqs, qs, gains, rng, contact_ms=1.2, hf_decay_boost=1.0):
    """
    刚体阻尼模态合成 (van den Doel, Kry & Pai, FoleyAutomatic, ACM SIGGRAPH 2001):
    y(t) = sum_i a_i * exp(-d_i * tau) * sin(2*pi*f_i*tau + phi_i)
    - 使用非谐模态频率 + 高阻尼低 Q (推荐 Q in [5, 25]) + 频率相关衰减，彻底避免“陶瓷碗”伪影。
    - contact_ms: 有限赫兹接触起音时间，避免理想狄拉克冲激带来的高频硬刺。
    """
    tau = t - t0
    mask = tau >= 0.0
    if not np.any(mask):
        return np.zeros_like(t)

    tp = tau[mask]
    atk = 1.0 - np.exp(-tp / max(contact_ms * 0.001 * 0.35, 1e-5))
    acc = np.zeros_like(tp)
    f_ref = max(float(np.min(freqs)), 100.0)
    for f, q, g in zip(freqs, qs, gains):
        # 物理材料内阻尼：高频模态衰减显著快于低频
        d = (math.pi * f / max(q, 1.0)) * ((f / f_ref) ** (0.25 * hf_decay_boost))
        phi = rng.uniform(0.0, 2.0 * math.pi)
        acc += g * np.exp(-d * tp) * np.sin(2.0 * math.pi * f * tp + phi)

    out = np.zeros_like(t)
    out[mask] = atk * acc
    return out


def modal_filter_bank(excitation, freqs, decays_rad_s, gains, sr=SR):
    """
    二阶极点模态滤波器组 (FoleyAutomatic 离散化传递函数):
    H_i(z) = (g_i * R_i * sin(theta_i) * z^-1) / (1 - 2*R_i*cos(theta_i)*z^-1 + R_i^2*z^-2)
    可用于宽带摩擦、滚筒滚动、矿石碾压等任意连续物理激励信号。
    """
    x = np.asarray(excitation, dtype=np.float64)
    out = np.zeros_like(x)
    for f, d, g in zip(freqs, decays_rad_s, gains):
        if f <= 0.0 or f >= sr * 0.48:
            continue
        r = math.exp(-d / sr)
        theta = 2.0 * math.pi * f / sr
        b = (0.0, g * r * math.sin(theta), 0.0)
        a = (1.0, -2.0 * r * math.cos(theta), r * r)
        out += biquad_process(x, b, a)
    return out


def synth_minnaert_bubble(t, t0, radius_m, amp=1.0, xi=0.10, coupling_n=1.0):
    """
    Minnaert 单气泡 / 耦合气泡群物理模型:
    - van den Doel, "Physically Based Models for Liquid Sounds", ACM TAP 2005:
      f0 = 3.0 / r (r 单位: 米), d = 0.043*f0 + 0.0014*f0^1.5
      上升频率上扫: f(t) = f0 * (1 + xi * d * t), xi ≈ 0.10
    - Stanford ACM TOG 2023 (Coupled Bubbles):
      N 个耦合气泡群的集体最低模态频率下移为 f0 / N^(1/3)。
    """
    f0 = (3.0 / max(radius_m, 1e-4)) / (max(coupling_n, 1.0) ** (1.0 / 3.0))
    if f0 < 25.0 or f0 > SR * 0.45:
        return np.zeros_like(t)
    d = 0.043 * f0 + 0.0014 * (f0 ** 1.5)
    tau = t - t0
    dur = min(8.0 / max(d, 1.0), 0.35)
    mask = (tau >= 0.0) & (tau <= dur)
    if not np.any(mask):
        return np.zeros_like(t)

    tp = tau[mask]
    # 瞬时频率 f(t)=f0*(1 + xi*d*t) 的精确积分相位
    phase = 2.0 * math.pi * f0 * (tp + 0.5 * xi * d * tp * tp)
    atk = 1.0 - np.exp(-tp / 0.0006)
    env = atk * np.exp(-d * tp)
    out = np.zeros_like(t)
    out[mask] = amp * env * np.sin(phase)
    return out


def synth_bubble_cloud(n, rate_hz, r_min_m, r_max_m, rng, xi=0.10, coupling_n=1.0,
                       wrap_loop=True, sr=SR):
    """
    泊松过程液体气泡云合成器 (van den Doel 2005)。
    wrap_loop=True 时自动将尾部环绕叠加至开头，实现 100% 无缝循环。
    """
    dur = n / float(sr)
    out = np.zeros(n, dtype=np.float64)
    count = max(1, int(rng.poisson(rate_hz * dur)))
    t_starts = rng.uniform(0.0, dur, size=count)
    # 半径对数均匀分布，贴合真实液体/电解气泡尺度谱
    log_r = rng.uniform(math.log(r_min_m), math.log(r_max_m), size=count)
    radii = np.exp(log_r)
    depths = rng.uniform(0.0, 1.0, size=count) ** 1.5  # 深度衰减因子 D = rnd^beta

    for t0, r, d_fac in zip(t_starts, radii, depths):
        f0 = (3.0 / max(r, 1e-4)) / (max(coupling_n, 1.0) ** (1.0 / 3.0))
        if f0 < 25.0 or f0 > sr * 0.45:
            continue
        damp = 0.043 * f0 + 0.0014 * (f0 ** 1.5)
        b_len = min(int(math.ceil(min(7.5 / max(damp, 1.0), 0.28) * sr)), n)
        if b_len < 4:
            continue
        tp = np.arange(b_len, dtype=np.float64) / float(sr)
        phase = 2.0 * math.pi * f0 * (tp + 0.5 * xi * damp * tp * tp)
        amp = d_fac * (r / r_max_m) ** 0.7
        sig = amp * (1.0 - np.exp(-tp / 0.0005)) * np.exp(-damp * tp) * np.sin(phase)
        idx0 = int(round(t0 * sr)) % n
        if wrap_loop:
            end = idx0 + b_len
            if end <= n:
                out[idx0:end] += sig
            else:
                split = n - idx0
                out[idx0:] += sig[:split]
                out[:b_len - split] += sig[split:]
        else:
            end = min(idx0 + b_len, n)
            out[idx0:end] += sig[:end - idx0]
    return out


def synth_phisem_grains(n, rate_hz, f_lo, f_hi, tau_ms_range, rng,
                        wrap_loop=True, env_mod=None, sr=SR):
    """
    PhISEM 随机微粒碰撞合成器 (Perry R. Cook, 1997 / 2002):
    用于矿石破碎裂解、砂砾摩擦、洒水液滴撞击等颗粒声纹理。
    """
    dur = n / float(sr)
    out = np.zeros(n, dtype=np.float64)
    count = max(1, int(rng.poisson(rate_hz * dur)))
    t_starts = rng.uniform(0.0, dur, size=count)
    # 预先生成一条因果带通噪声池，切片取粒大幅加速且避免重复滤波
    pool_len = max(n, sr)
    pool = causal_bandpass(rng.standard_normal(pool_len), f_lo, f_hi, order=2, sr=sr)
    pool /= (np.std(pool) + 1e-12)

    for t0 in t_starts:
        tau_s = rng.uniform(tau_ms_range[0], tau_ms_range[1]) * 0.001
        g_len = min(int(math.ceil(tau_s * 7.0 * sr)), n)
        if g_len < 8:
            continue
        tp = np.arange(g_len, dtype=np.float64) / float(sr)
        env = np.minimum(1.0, tp / 0.00025) * np.exp(-tp / tau_s)
        p0 = int(rng.integers(0, pool_len - g_len))
        amp = rng.uniform(0.35, 1.0) ** 1.4
        grain = pool[p0:p0 + g_len] * env * amp

        idx0 = int(round(t0 * sr)) % n
        if env_mod is not None:
            grain *= float(env_mod[idx0])
        if wrap_loop:
            end = idx0 + g_len
            if end <= n:
                out[idx0:end] += grain
            else:
                split = n - idx0
                out[idx0:] += grain[:split]
                out[:g_len - split] += grain[split:]
        else:
            end = min(idx0 + g_len, n)
            out[idx0:end] += grain[:end - idx0]
    return out


def damped_thock(t, t0, freq_hz, tau_ms, amp=1.0):
    """极短 2–6 ms 阻尼下扫壳体敲击（单周期以内，无持续音高振铃）。"""
    tau = t - t0
    mask = tau >= 0.0
    out = np.zeros_like(t)
    tp = tau[mask]
    ph = 2.0 * math.pi * freq_hz * tp * np.exp(-tp / (tau_ms * 0.0025))
    env = np.minimum(1.0, tp / 0.0003) * np.exp(-tp / (tau_ms * 0.001))
    out[mask] = np.sin(ph) * env * amp
    return out


def synth_contactor_transient(t, t0, rng, is_release=False, scale=1.0, sr=SR):
    """
    高压电磁接触器 / 断路器多冲击瞬态 (Honda R&D Tech Review 33-1 + 因果最小相位滤波):
    - 150–680 Hz 铁芯主体撞击 (60–72% 能量)
    - 780–2400 Hz 钢件干脆撞击 (4–5.5 ms 衰减)
    - 2500–6500 Hz 铜钨触头轻响 (<2 ms)
    """
    n = len(t)
    out = np.zeros(n, dtype=np.float64)
    iron = causal_bandpass(rng.standard_normal(n), 150.0, 680.0, order=2, sr=sr)
    iron /= (np.std(iron) + 1e-12)
    clack = causal_bandpass(rng.standard_normal(n), 780.0, 2400.0, order=2, sr=sr)
    clack /= (np.std(clack) + 1e-12)
    tick = causal_bandpass(rng.standard_normal(n), 2500.0, 6500.0, order=2, sr=sr)
    tick /= (np.std(tick) + 1e-12)

    if not is_release:
        events = [
            (t0,         0.20, 0.72, 0.65, 0.005, 0.0038, 0.0017, 260.0, 0.08),
            (t0 + 0.009, 0.96, 1.05, 0.58, 0.010, 0.0055, 0.0020, 205.0, 0.25),
            (t0 + 0.018, 0.26, 0.28, 0.16, 0.006, 0.0035, 0.0014, 190.0, 0.06),
        ]
    else:
        events = [
            (t0,         0.62, 0.96, 0.62, 0.008, 0.0048, 0.0018, 240.0, 0.16),
            (t0 + 0.007, 0.40, 0.58, 0.32, 0.007, 0.0040, 0.0015, 215.0, 0.10),
        ]

    for hit_t, a_ir, a_cl, a_tk, t_ir, t_cl, t_tk, f_fr, a_fr in events:
        dt = np.maximum(t - hit_t, 0.0)
        mask = (t >= hit_t).astype(np.float64)
        atk = 1.0 - np.exp(-dt / 0.0003)
        hit = (
            a_ir * iron * np.exp(-dt / t_ir)
            + a_cl * clack * np.exp(-dt / t_cl)
            + a_tk * tick * np.exp(-dt / t_tk)
            + damped_thock(t, hit_t, f_fr, 6.0, a_fr)
        )
        out += mask * atk * hit
    return out * scale


def synth_hvcb_close(t, t0, rng, scale=1.0, sr=SR):
    """
    高压弹簧操动断路器合闸瞬态（弹簧蓄能上弦 -> 掣子锁止 -> 重型金属冲击“铛” -> 受电励磁涌流）：
    依据高压断路器声学文献：
    - PMC11603140 (2024): 72.5 kV CT126 弹簧机构空气声主频段集中在 0–3 kHz
    - MDPI Energies 18(1):24 (2024) & PolyU (2024): 弹簧储能合闸与释放动力学
    - MDPI Energies 19(17):4108: 三相操动机构存在 3.5–8 ms 级微时差
    - Extrica 22728: 12 kV 真空断路器有效声学瞬态与柜体余振持续 0.06–0.36 s

    物理分阶段（建议总时长 >= 1.25 s）：
    0) t0+0.00~0.42 s: 弹簧储能机构上弦（减速电机/棘轮上紧过程）：
       - 10 齿棘轮咬合声（由疏到密、音高随弹簧张力升高微升），伴随重型弹簧拉伸低中频摩擦与减速电机负载嗡鸣
       - t0+0.425 s 储能到位“卡哒”锁止棘爪，随后 45 ms 满载蓄势停顿
    1) t0+0.470 s: 合闸电磁铁/掣子解锁清脆预击
    2) t0+0.484~0.504 s: 三相主弹簧驱动连杆高速推进与动触头预撞（微时差）
    3) t0+0.514 s: 重型钢制操动机构砸落开关柜限位块（核心“铛”）：
       - 超厚重低频下扫体量（150->44 Hz 冲击 + 62 Hz 机柜共振）
       - 厚钢板/母排非谐模态群（215–2400 Hz 金属厚重余振）
       - 预击穿微电弧与铜触头咬合前缘
    4) t0+0.522~1.15 s: 合闸受电后 100/200/300 Hz 变压器/母排励磁涌流由强转稳衰减
    """
    n = len(t)
    out = np.zeros(n, dtype=np.float64)

    # 预生成因果带通噪声源（零 Pre-ringing）
    n_sub = causal_bandpass(rng.standard_normal(n), 42.0, 260.0, order=2, sr=sr)
    n_sub /= (np.std(n_sub) + 1e-12)
    n_low = causal_bandpass(rng.standard_normal(n), 70.0, 480.0, order=2, sr=sr)
    n_low /= (np.std(n_low) + 1e-12)
    n_mid = causal_bandpass(rng.standard_normal(n), 450.0, 1850.0, order=2, sr=sr)
    n_mid /= (np.std(n_mid) + 1e-12)
    n_hi = causal_bandpass(rng.standard_normal(n), 1800.0, 6200.0, order=2, sr=sr)
    n_hi /= (np.std(n_hi) + 1e-12)

    # =========================================================================
    # Stage 0: 弹簧蓄能上弦过程 (t0 ~ t0 + 0.425 s)
    # =========================================================================
    charge_dur = 0.410
    dt_c = np.maximum(t - t0, 0.0)
    m_c = ((t >= t0) & (t <= t0 + charge_dur)).astype(np.float64)
    prog = np.clip(dt_c / charge_dur, 0.0, 1.0)
    # 储能电机负载声：随弹簧压缩阻力增大，基频从 215 Hz 爬升至 320 Hz 并带齿轮啮合谐波
    f_motor = 215.0 + 105.0 * (prog ** 1.35)
    ph_motor = 2.0 * math.pi * np.cumsum(f_motor * m_c) / float(sr)
    env_c = m_c * np.minimum(1.0, dt_c / 0.025) * np.minimum(1.0, np.maximum(0.0, (t0 + charge_dur - t) / 0.018))
    motor_strain = env_c * (0.20 + 0.22 * prog) * (
        0.55 * np.sin(ph_motor)
        + 0.35 * np.sin(2.0 * ph_motor + 0.4)
        + 0.20 * np.sin(3.0 * ph_motor + 1.1)
        + 0.25 * n_mid * (0.5 + 0.5 * prog)
        + 0.16 * n_low
    )
    out += motor_strain

    # 10 齿重型棘轮咬合声（节奏略加速、力度与金属张力随压缩进度递增）
    ratchet_offsets = [0.020, 0.068, 0.114, 0.158, 0.200, 0.240, 0.278, 0.314, 0.348, 0.382]
    for idx, off in enumerate(ratchet_offsets):
        frac = idx / float(max(1, len(ratchet_offsets) - 1))
        tr = t0 + off
        dtr = np.maximum(t - tr, 0.0)
        mr = (t >= tr).astype(np.float64)
        amp_r = 0.24 + 0.22 * frac
        # 钢齿轻敲 + 弹簧张力微振（频率随张力上升）
        f_ring = 580.0 + 280.0 * frac
        tick = mr * (1.0 - np.exp(-dtr / 0.0002)) * amp_r * (
            0.55 * n_hi * np.exp(-dtr / 0.0032)
            + 0.65 * n_mid * np.exp(-dtr / 0.0065)
            + 0.40 * np.sin(2.0 * math.pi * f_ring * dtr) * np.exp(-dtr / 0.014)
        )
        out += tick + damped_thock(t, tr, 190.0 + 55.0 * frac, 4.5, 0.12 + 0.10 * frac)

    # 蓄能到位锁止棘爪 "卡哒" (t0 + 0.422 s)
    t_cocked = t0 + 0.422
    dt_ck = np.maximum(t - t_cocked, 0.0)
    m_ck = (t >= t_cocked).astype(np.float64)
    out += m_ck * (1.0 - np.exp(-dt_ck / 0.0002)) * (
        0.55 * n_hi * np.exp(-dt_ck / 0.0040)
        + 0.65 * n_mid * np.exp(-dt_ck / 0.0095)
        + 0.38 * n_low * np.exp(-dt_ck / 0.016)
    ) + damped_thock(t, t_cocked, 255.0, 6.0, 0.32)

    # =========================================================================
    # Stage 1~4: 掣子释放 -> 三相推进 -> 重锤砸落 "铛！" -> 电网受电涌流
    # =========================================================================
    t_rel = t0 + 0.470

    # Stage 1: 掣子解锁轻响 (t_rel)
    dt_l = np.maximum(t - t_rel, 0.0)
    m_l = (t >= t_rel).astype(np.float64)
    out += m_l * (1.0 - np.exp(-dt_l / 0.00022)) * (
        0.30 * n_hi * np.exp(-dt_l / 0.0035)
        + 0.24 * n_mid * np.exp(-dt_l / 0.0065)
    ) + damped_thock(t, t_rel, 230.0, 5.0, 0.18)

    # Stage 2: 三相弹簧连杆高速推进预撞 (t_rel + 14, 20, 27 ms)
    for dt_off, amp_s in [(0.014, 0.28), (0.020, 0.36), (0.027, 0.46)]:
        ts = t_rel + dt_off
        dts = np.maximum(t - ts, 0.0)
        ms = (t >= ts).astype(np.float64)
        out += ms * (1.0 - np.exp(-dts / 0.00028)) * amp_s * (
            0.58 * n_mid * np.exp(-dts / 0.009)
            + 0.45 * n_low * np.exp(-dts / 0.014)
            + 0.28 * n_hi * np.exp(-dts / 0.0038)
        )

    # Stage 3: 主触头闭合 & 重型操动机构砸落限位块 ("铛！" 核心, t_rel + 44 ms = t0 + 0.514 s)
    t_slam = t_rel + 0.044
    dt_s = np.maximum(t - t_slam, 0.0)
    m_s = (t >= t_slam).astype(np.float64)
    atk_s = 1.0 - np.exp(-dt_s / 0.00032)

    # 3A. 重冲击低频下扫体量 (152 Hz -> 44 Hz) + 62 Hz 开关柜低频重震
    f_sub = 44.0 + 108.0 * np.exp(-dt_s / 0.018)
    ph_sub = 2.0 * math.pi * np.cumsum(f_sub * m_s) / float(sr)
    sub_punch = m_s * atk_s * (
        1.30 * np.sin(ph_sub) * np.exp(-dt_s / 0.085)
        + 0.45 * np.sin(2.0 * math.pi * 62.0 * dt_s) * np.exp(-dt_s / 0.115)
    )

    # 3B. 厚钢宽带冲击主体（带次低频体量）
    impact_body = m_s * atk_s * (
        1.15 * n_sub * np.exp(-dt_s / 0.070)
        + 1.45 * n_low * np.exp(-dt_s / 0.042)
        + 0.95 * n_mid * np.exp(-dt_s / 0.022)
        + 0.30 * n_hi * np.exp(-dt_s / 0.0045)
    )
    out += soft_saturate(1.40 * sub_punch + impact_body, drive=1.45, bias=0.04)

    # 3C. 预击穿/铜触头咬合电弧尖峰 (t_slam - 2 ms)
    t_arc = t_slam - 0.002
    dt_a = np.maximum(t - t_arc, 0.0)
    out += (t >= t_arc) * (1.0 - np.exp(-dt_a / 0.00015)) * 0.42 * n_hi * np.exp(-dt_a / 0.0030)

    # 3D. 开关柜厚钢板与重型触头架非谐模态群 ("铛" 的厚重金属共鸣，215–2380 Hz)
    steel_freqs = [215.0, 348.0, 520.0, 718.0, 985.0, 1310.0, 1665.0, 2020.0, 2380.0]
    steel_qs    = [26.0,  30.0,  28.0,  25.0,  22.0,   19.0,   16.0,   13.0,   11.0]
    steel_amps  = [1.15,  1.25,  1.08,  0.84,  0.60,   0.42,   0.26,   0.16,   0.10]
    modal_ring = (
        1.30 * synth_modal_impact(t, t_slam, steel_freqs, steel_qs, steel_amps, rng)
        + 0.55 * synth_modal_impact(t, t_slam + 0.0058, [f * 1.016 for f in steel_freqs], steel_qs, steel_amps, rng)
    )
    out += 1.00 * soft_saturate(modal_ring, drive=1.35, bias=0.02)

    # Stage 4: 合闸受电励磁涌流低沉嗡鸣（100 / 200 / 300 Hz，先涌起再平稳衰减）
    t_hum = t_slam + 0.010
    dt_h = np.maximum(t - t_hum, 0.0)
    env_h = (t >= t_hum) * (1.0 - np.exp(-dt_h / 0.020)) * np.exp(-dt_h / 0.300)
    out += 0.24 * env_h * (
        1.00 * np.sin(2.0 * math.pi * 100.0 * dt_h)
        + 0.52 * np.sin(2.0 * math.pi * 200.0 * dt_h + 0.3)
        + 0.22 * np.sin(2.0 * math.pi * 300.0 * dt_h + 0.8)
    )

    out = soft_saturate(out, drive=1.35, bias=0.0)
    return out * scale


def synth_hvcb_open(t, t0, rng, scale=1.0, sr=SR):
    """
    高压弹簧操动断路器跳闸/分闸瞬态（重型爆发式脱扣“砰！！” + 过载电弧闪络 + 机柜闷震 + 电网失电跌落）：
    依据高压断路器声学文献：
    - MDPI Energies 18(1):24 (2024): 分闸动作显著快于合闸
    - MDPI Energies 19(17):4108: 预储能分闸弹簧瞬间释放，动触头高速撞入液压油缓冲器（Oil Dashpot）
    - MDPI Energies 16(18):6551 (2023): 带载分断瞬间伴随电弧开断与灭弧室气体热膨胀爆裂冲击
    - PMC11603140 (2024): 空气声主能集中在 0–3 kHz

    物理分阶段（建议总时长 >= 1.15 s）：
    1) t0+0.004~0.022 s: 过载电弧闪络前锋（2–3 次尖锐电弧击穿爆裂 + 脱扣掣子弹开），先立住“电气故障”辨识度
    2) t0+0.022 s: 跳闸主爆发（超厚重“砰！！”）：
       - 双层深低频气压冲击波（165->34 Hz 胸腔冲击 + 72->28 Hz 机柜/甲板深沉闷震，衰减 140–185 ms）
       - 厚实低中频气压爆破噪声（38–420 Hz 饱满体量 + 300–1450 Hz 爆发拍击）
       - 三相重型连杆微时差撞入油压缓冲器（+0 / +11 / +22 ms）与高阻尼机柜闷震（95–780 Hz，Q=5.5–9.5）
    3) t0+0.085 s & t0+0.150 s: 重型横梁撞击油压止动块的二次回弹闷响，赋予真实工业机械厚重感
    4) t0+0.035~0.85 s: 电网失电跌落尾音（100->38 Hz 励磁掉电下滑嗡鸣），强化“整片电网断电”体感
    """
    n = len(t)
    out = np.zeros(n, dtype=np.float64)

    n_deep = causal_bandpass(rng.standard_normal(n), 35.0, 210.0, order=2, sr=sr)
    n_deep /= (np.std(n_deep) + 1e-12)
    n_sub = causal_bandpass(rng.standard_normal(n), 55.0, 460.0, order=2, sr=sr)
    n_sub /= (np.std(n_sub) + 1e-12)
    n_mid = causal_bandpass(rng.standard_normal(n), 320.0, 1550.0, order=2, sr=sr)
    n_mid /= (np.std(n_mid) + 1e-12)
    n_arc = causal_bandpass(rng.standard_normal(n), 1500.0, 7200.0, order=2, sr=sr)
    n_arc /= (np.std(n_arc) + 1e-12)

    # Stage 1: 过载电弧闪络 & 脱扣掣子解锁前锋 (t0 + 4 ms, 11 ms, 18 ms)
    for dt_a, amp_a, tau_a in [(0.004, 0.35, 0.0035), (0.011, 0.58, 0.0055), (0.018, 0.72, 0.0070)]:
        ta = t0 + dt_a
        dta = np.maximum(t - ta, 0.0)
        ma = (t >= ta).astype(np.float64)
        out += ma * (1.0 - np.exp(-dta / 0.00018)) * amp_a * (
            0.70 * n_arc * np.exp(-dta / tau_a)
            + 0.55 * n_mid * np.exp(-dta / (tau_a * 1.6))
        )

    # Stage 2: 跳闸主爆发 — 深低频气压波 + 灭弧室爆裂 + 油压缓冲重击 ("砰！！", t0 + 0.022 s)
    t_bang = t0 + 0.022
    dt_b = np.maximum(t - t_bang, 0.0)
    m_b = (t >= t_bang).astype(np.float64)
    atk_b = 1.0 - np.exp(-dt_b / 0.00035)

    # 2A. 双层深低频冲击波：快速胸腔重击 (168 -> 34 Hz) + 开关柜/甲板深沉气压闷震 (72 -> 28 Hz)
    f_punch = 34.0 + 134.0 * np.exp(-dt_b / 0.016)
    ph_punch = 2.0 * math.pi * np.cumsum(f_punch * m_b) / float(sr)
    f_chest = 28.0 + 44.0 * np.exp(-dt_b / 0.055)
    ph_chest = 2.0 * math.pi * np.cumsum(f_chest * m_b) / float(sr)
    blast_wave = m_b * atk_b * (
        1.45 * np.sin(ph_punch) * np.exp(-dt_b / 0.115)
        + 1.05 * np.sin(ph_chest) * np.exp(-dt_b / 0.195)
    )

    # 2B. 厚实宽带气压爆破噪声（大幅加厚 35–460 Hz 体量并拉长自然衰尾）
    blast_noise = m_b * atk_b * (
        1.85 * n_deep * np.exp(-dt_b / 0.165)
        + 1.65 * n_sub * np.exp(-dt_b / 0.105)
        + 1.15 * n_mid * np.exp(-dt_b / 0.042)
        + 0.40 * n_arc * np.exp(-dt_b / 0.011)
    )
    out += soft_saturate(1.35 * blast_wave + 1.10 * blast_noise, drive=1.45, bias=0.04)

    # 2C. 三相重型触头连杆微时差撞入油压缓冲器 & 机柜低频闷震 (0 / +11 / +22 ms)
    thud_freqs = [94.0, 158.0, 246.0, 385.0, 560.0, 790.0]
    thud_qs    = [6.5,  7.5,   8.5,   7.5,   6.0,   5.0]
    thud_amps  = [1.30, 1.15,  0.85,  0.52,  0.30,  0.16]
    out += (
        0.95 * synth_modal_impact(t, t_bang, thud_freqs, thud_qs, thud_amps, rng)
        + 0.58 * synth_modal_impact(t, t_bang + 0.011, [f * 1.03 for f in thud_freqs], thud_qs, thud_amps, rng)
        + 0.36 * synth_modal_impact(t, t_bang + 0.022, [f * 0.97 for f in thud_freqs], thud_qs, thud_amps, rng)
    )

    # Stage 3: 重型横梁与油压缓冲止动二次回弹闷响 (t0 + 85 ms, t0 + 148 ms)
    for dt_st, amp_st, f_st in [(0.085, 0.55, 118.0), (0.148, 0.32, 92.0)]:
        ts = t0 + dt_st
        dts = np.maximum(t - ts, 0.0)
        ms = (t >= ts).astype(np.float64)
        out += ms * (1.0 - np.exp(-dts / 0.0006)) * amp_st * (
            0.85 * n_deep * np.exp(-dts / 0.070)
            + 0.65 * n_sub * np.exp(-dts / 0.045)
            + 0.38 * n_mid * np.exp(-dts / 0.022)
        ) + damped_thock(t, ts, f_st, 11.0, amp_st * 0.65)

    # Stage 4: 电网失电跌落尾音（变压器/母排励磁从 100 Hz 急速坠落至 36 Hz 并消散）
    t_droop = t_bang + 0.015
    dt_d = np.maximum(t - t_droop, 0.0)
    m_d = (t >= t_droop).astype(np.float64)
    f_droop = 36.0 + 64.0 * np.exp(-dt_d / 0.18)
    ph_droop = 2.0 * math.pi * np.cumsum(f_droop * m_d) / float(sr)
    env_d = m_d * (1.0 - np.exp(-dt_d / 0.018)) * np.exp(-dt_d / 0.28)
    out += 0.34 * env_d * (
        1.00 * np.sin(ph_droop)
        + 0.45 * np.sin(2.0 * ph_droop + 0.5)
        + 0.20 * np.sin(3.0 * ph_droop + 1.1)
    )

    # 适度软限幅，保留冲击波瞬态张力与饱满低频体量
    out = soft_saturate(out, drive=1.35, bias=0.0)
    return out * scale


# ============================================================================
# 4. ITU-R BS.1770-4 K-加权响度 (LUFS)、True Peak、限幅与导出
# ============================================================================

# ITU-R BS.1770-4 / BS.1770-5 官方 48 kHz K-weighting 精确双二阶系数
_K_STAGE1_B = (1.53512485958697, -2.69169618940638, 1.19839281085285)
_K_STAGE1_A = (1.0, -1.69065929318241, 0.73248077421585)
_K_STAGE2_B = (1.0, -2.0, 1.0)
_K_STAGE2_A = (1.0, -1.99004745483398, 0.99007225036621)


def apply_k_weighting(x, sr=SR):
    """施加 ITU-R BS.1770-4 K-weighting（仅支持 48 kHz 精确官方系数）。"""
    if sr != 48000:
        raise ValueError(f"ITU-R BS.1770-4 exact coefficients require sr=48000, got {sr}")
    y = biquad_process(x, _K_STAGE1_B, _K_STAGE1_A)
    y = biquad_process(y, _K_STAGE2_B, _K_STAGE2_A)
    return y


def measure_lufs(x, sr=SR):
    """
    ITU-R BS.1770-4 / EBU R128 综合感知响度 (Integrated LUFS):
    - 支持 Mono (1D) 或 Stereo (2D: [N, 2])
    - >= 400 ms 音频执行标准 400 ms 滑窗 (75% 重叠) + -70 LKFS 绝对门限 + -10 LU 相对门限
    - < 400 ms 短瞬态退化为有效发声段（高于峰值 -40 dB）的 K-加权均值能量，避免静音填充拉偏
    """
    arr = np.asarray(x, dtype=np.float64)
    if arr.ndim == 1:
        chans = [apply_k_weighting(arr, sr=sr)]
    else:
        chans = [apply_k_weighting(arr[:, c], sr=sr) for c in range(arr.shape[1])]

    n = len(chans[0])
    win = int(round(0.400 * sr))
    step = int(round(0.100 * sr))

    if n < win:
        power = sum(c * c for c in chans)
        pk = float(np.max(power))
        if pk <= 1e-18:
            return -120.0
        active = power[power >= pk * 1e-4]
        mean_sq = float(np.mean(active)) if len(active) > 0 else float(np.mean(power))
        return -0.691 + 10.0 * math.log10(max(mean_sq, 1e-18))

    block_powers = []
    for start in range(0, n - win + 1, step):
        z_sum = 0.0
        for c in chans:
            seg = c[start:start + win]
            z_sum += float(np.mean(seg * seg))
        block_powers.append(z_sum)

    z = np.asarray(block_powers, dtype=np.float64)
    l_blocks = -0.691 + 10.0 * np.log10(np.maximum(z, 1e-18))
    # 第一道绝对门限 -70 LKFS
    abs_mask = l_blocks > -70.0
    if not np.any(abs_mask):
        return -120.0
    z_abs = z[abs_mask]
    l_ungated = -0.691 + 10.0 * math.log10(max(float(np.mean(z_abs)), 1e-18))
    # 第二道相对门限 -10 LU
    rel_mask = l_blocks > (l_ungated - 10.0)
    z_final = z[rel_mask] if np.any(rel_mask) else z_abs
    return -0.691 + 10.0 * math.log10(max(float(np.mean(z_final)), 1e-18))


def measure_true_peak_dbtp(x, oversample=4):
    """4x 频域零填充过采样 True Peak 测量 (dBTP)，防 DAC 采样点间削波。"""
    arr = np.asarray(x, dtype=np.float64)
    if arr.ndim == 1:
        chans = [arr]
    else:
        chans = [arr[:, c] for c in range(arr.shape[1])]

    max_tp = 0.0
    for c in chans:
        n = len(c)
        if n == 0:
            continue
        spec = np.fft.rfft(c)
        n_up = n * oversample
        spec_up = np.zeros(n_up // 2 + 1, dtype=np.complex128)
        spec_up[:len(spec)] = spec
        up = np.fft.irfft(spec_up, n=n_up) * oversample
        max_tp = max(max_tp, float(np.max(np.abs(up))))
    return 20.0 * math.log10(max(max_tp, 1e-12))


def lookahead_limiter(x, ceiling_dbtp=-1.0, attack_ms=1.5, release_ms=45.0, sr=SR):
    """前瞻透明限幅器（兼容 Mono 1D 与 Stereo 2D），零静态削波失真。"""
    arr = np.asarray(x, dtype=np.float64).copy()
    ceiling = 10.0 ** (ceiling_dbtp / 20.0)
    is_mono = (arr.ndim == 1)
    peak_env = np.abs(arr) if is_mono else np.max(np.abs(arr), axis=1)

    n = len(peak_env)
    win = max(1, int(sr * attack_ms * 0.001))
    padded = np.pad(peak_env, (win, win), mode="edge")
    la_peak = np.max(sliding_window_view(padded, 2 * win + 1), axis=1)

    atk_a = math.exp(-1.0 / max(sr * attack_ms * 0.001, 1.0))
    rel_a = math.exp(-1.0 / max(sr * release_ms * 0.001, 1.0))
    env = np.empty(n, dtype=np.float64)
    cur = 0.0
    for i in range(n):
        p = float(la_peak[i])
        cur = (atk_a * cur + (1.0 - atk_a) * p) if p > cur else (rel_a * cur + (1.0 - rel_a) * p)
        env[i] = cur

    gain = np.where(env > ceiling, ceiling / (env + 1e-12), 1.0)
    if is_mono:
        out = arr * gain
    else:
        out = arr * gain[:, None]

    # 二次 True Peak 安全兜底
    tp_db = measure_true_peak_dbtp(out, oversample=4)
    if tp_db > ceiling_dbtp:
        out *= 10.0 ** ((ceiling_dbtp - tp_db) / 20.0)
    return out


def apply_clean_tail(x, fade_start_sec, zero_at_sec, sr=SR):
    """对非循环瞬态做余弦平方平滑淡出并硬置零，杜绝残留尾噪。"""
    arr = np.asarray(x, dtype=np.float64)
    n = arr.shape[0]
    t = np.arange(n, dtype=np.float64) / float(sr)
    env = np.ones(n, dtype=np.float64)
    m = (t >= fade_start_sec) & (t < zero_at_sec)
    u = (t[m] - fade_start_sec) / max(zero_at_sec - fade_start_sec, 1e-6)
    env[m] = (0.5 * (1.0 + np.cos(math.pi * u))) ** 2.0
    env[t >= zero_at_sec] = 0.0
    return arr * env if arr.ndim == 1 else arr * env[:, None]


def analyze_audio_metrics(x, is_loop=False, sr=SR):
    """计算验收所需的全套客观声学指标。"""
    arr = np.asarray(x, dtype=np.float64)
    mono = arr if arr.ndim == 1 else np.mean(arr, axis=1)
    lufs = measure_lufs(arr, sr=sr)
    tp_dbtp = measure_true_peak_dbtp(arr, oversample=4)
    rms = math.sqrt(float(np.mean(mono * mono)) + 1e-18)
    pk = float(np.max(np.abs(mono))) + 1e-18
    crest_db = 20.0 * math.log10(pk / rms)

    spec = np.abs(np.fft.rfft(mono))
    freqs = np.fft.rfftfreq(len(mono), 1.0 / sr)
    centroid_hz = float(np.sum(freqs * spec) / (np.sum(spec) + 1e-12))

    seam_db = None
    if is_loop and len(mono) >= 16:
        seam_diff = abs(float(mono[-1] - mono[0]))
        seam_db = 20.0 * math.log10(max(seam_diff, 1e-9))

    return {
        "duration_sec": len(mono) / float(sr),
        "channels": 1 if arr.ndim == 1 else arr.shape[1],
        "lufs": lufs,
        "true_peak_dbtp": tp_dbtp,
        "crest_db": crest_db,
        "centroid_hz": centroid_hz,
        "dc_offset": float(np.mean(mono)),
        "seam_db": seam_db,
    }


def export_wav_with_report(path, x, target_lufs=None, ceiling_dbtp=-1.0,
                           is_loop=False, sr=SR):
    """
    按项目修订规范校准响度并导出 48 kHz / 16-bit PCM WAV，同时返回并打印客观指标报告。
    """
    arr = np.asarray(x, dtype=np.float64).copy()
    # 去直流偏移
    if arr.ndim == 1:
        arr -= np.mean(arr)
    else:
        arr -= np.mean(arr, axis=0, keepdims=True)

    if target_lufs is not None:
        cur_lufs = measure_lufs(arr, sr=sr)
        if cur_lufs > -100.0:
            gain_db = target_lufs - cur_lufs
            arr *= 10.0 ** (gain_db / 20.0)

    arr = lookahead_limiter(arr, ceiling_dbtp=ceiling_dbtp, sr=sr)

    os.makedirs(os.path.dirname(os.path.abspath(path)), exist_ok=True)
    channels = 1 if arr.ndim == 1 else arr.shape[1]
    pcm = np.clip(arr * 32767.0, -32768, 32767).astype(np.int16)
    with wave.open(path, "wb") as wf:
        wf.setnchannels(channels)
        wf.setsampwidth(2)
        wf.setframerate(sr)
        wf.writeframes(pcm.tobytes())

    metrics = analyze_audio_metrics(arr, is_loop=is_loop, sr=sr)
    seam_str = f", Seam={metrics['seam_db']:.1f}dB" if metrics["seam_db"] is not None else ""
    ch_str = "Mono" if channels == 1 else f"{channels}ch"
    print(
        f"[DSP] {os.path.basename(path)} ({ch_str}, {metrics['duration_sec']:.2f}s) | "
        f"LUFS={metrics['lufs']:.1f}, TP={metrics['true_peak_dbtp']:.2f}dBTP, "
        f"Crest={metrics['crest_db']:.1f}dB, Centroid={metrics['centroid_hz']:.0f}Hz{seam_str}"
    )
    return arr, metrics


# ============================================================================
# 5. 双轨验收可视化：纯 Pillow 声谱图 + 多实例集群 Web Audio 试听页
# ============================================================================

def _inferno_lut():
    """256 级 Inferno 风格伪彩色查找表 (NumPy LUT)。"""
    anchors = np.array([
        [0.00,   0,   0,   4],
        [0.20,  66,  10, 104],
        [0.45, 147,  38, 103],
        [0.70, 221,  81,  58],
        [0.90, 252, 165,  10],
        [1.00, 252, 255, 164],
    ], dtype=np.float64)
    xs = np.linspace(0.0, 1.0, 256)
    r = np.interp(xs, anchors[:, 0], anchors[:, 1])
    g = np.interp(xs, anchors[:, 0], anchors[:, 2])
    b = np.interp(xs, anchors[:, 0], anchors[:, 3])
    return np.stack([r, g, b], axis=1).astype(np.uint8)


def render_spectrogram_grid(items, out_png_path, sr=SR, f_max=16000.0, db_floor=-80.0):
    """
    纯 NumPy + Pillow 绘制多音效对数/线性声谱图验收总览。
    items: list of dicts {"label": str, "samples": np.ndarray, "metrics": dict}
    """
    if not items:
        return
    lut = _inferno_lut()
    cell_w, cell_h = 560, 190
    pad_l, pad_r, pad_t, pad_b = 54, 16, 26, 20
    cols = 2 if len(items) > 1 else 1
    rows = int(math.ceil(len(items) / float(cols)))
    canvas = Image.new("RGB", (cols * cell_w, rows * cell_h), (18, 20, 24))
    draw = ImageDraw.Draw(canvas)

    font_title = None
    font_axis = None
    for fpath in (r"C:\Windows\Fonts\msyh.ttc", r"C:\Windows\Fonts\simhei.ttf", r"C:\Windows\Fonts\arial.ttf"):
        if os.path.exists(fpath):
            try:
                font_title = ImageFont.truetype(fpath, 12)
                font_axis = ImageFont.truetype(fpath, 11)
                break
            except Exception:
                pass
    if font_title is None:
        font_title = ImageFont.load_default()
        font_axis = font_title

    n_fft = 1024
    win = np.hanning(n_fft)
    freqs = np.fft.rfftfreq(n_fft, 1.0 / sr)
    f_mask = freqs <= f_max
    freqs_sel = freqs[f_mask]

    for idx, item in enumerate(items):
        r_idx = idx // cols
        c_idx = idx % cols
        ox = c_idx * cell_w
        oy = r_idx * cell_h

        sig = np.asarray(item["samples"], dtype=np.float64)
        if sig.ndim > 1:
            sig = np.mean(sig, axis=1)
        if len(sig) < n_fft:
            sig = np.pad(sig, (0, n_fft - len(sig)))

        plot_w = cell_w - pad_l - pad_r
        plot_h = cell_h - pad_t - pad_b
        hop = max(1, (len(sig) - n_fft) // max(plot_w - 1, 1))
        frames = sliding_window_view(sig, n_fft)[::hop]
        if len(frames) > plot_w:
            frames = frames[:plot_w]
        spec = np.abs(np.fft.rfft(frames * win[None, :], axis=1))[:, f_mask]
        spec_db = 20.0 * np.log10(spec / (n_fft * 0.25) + 1e-12)
        norm = np.clip((spec_db - db_floor) / (0.0 - db_floor), 0.0, 1.0)
        # 转置并上下翻转（高频在上，低频在下）
        img_idx = (norm.T[::-1, :] * 255.0).astype(np.uint8)
        rgb = lut[img_idx]
        spec_img = Image.fromarray(rgb, mode="RGB").resize((plot_w, plot_h), Image.Resampling.BILINEAR)
        canvas.paste(spec_img, (ox + pad_l, oy + pad_t))

        m = item.get("metrics") or {}
        title = item.get("label", f"Item {idx}")
        info = f"LUFS:{m.get('lufs', 0):.1f}  TP:{m.get('true_peak_dbtp', 0):.1f}dB  Ct:{m.get('centroid_hz', 0):.0f}Hz"
        draw.text((ox + pad_l, oy + 5), f"{title}  [{info}]", fill=(230, 236, 244), font=font_title)
        draw.rectangle([ox + pad_l, oy + pad_t, ox + pad_l + plot_w - 1, oy + pad_t + plot_h - 1], outline=(70, 80, 95))

        for fk in (0.0, 4000.0, 8000.0, 12000.0, 16000.0):
            if fk > f_max:
                continue
            y_pos = oy + pad_t + int(round((1.0 - fk / f_max) * (plot_h - 1)))
            lbl = f"{int(fk // 1000)}k" if fk > 0 else "0"
            draw.text((ox + 10, y_pos - 6), lbl, fill=(155, 165, 180), font=font_axis)

    os.makedirs(os.path.dirname(os.path.abspath(out_png_path)), exist_ok=True)
    canvas.save(out_png_path)
    print(f"[DSP] Saved spectrogram grid -> {out_png_path}")


def generate_audition_html(title, items, out_html_path, spectrogram_rel_path=None):
    """
    生成支持【单机试听】与【2x / 4x 多实例随机相位+微音高集群试听】的 HTML 试听页。
    items: list of dicts {"label": str, "wav_rel": str, "is_loop": bool, "metrics": dict}
    """
    cards_html = []
    for i, it in enumerate(items):
        m = it.get("metrics") or {}
        lbl = html.escape(it["label"])
        wav_rel = html.escape(it["wav_rel"])
        is_loop = bool(it.get("is_loop", False))
        seam = f" | Seam {m['seam_db']:.1f}dB" if m.get("seam_db") is not None else ""
        meta = (
            f"{m.get('duration_sec', 0):.2f}s | {'Mono' if m.get('channels', 1) == 1 else 'Stereo'} | "
            f"LUFS {m.get('lufs', 0):.1f} | TP {m.get('true_peak_dbtp', 0):.2f}dBTP | "
            f"Crest {m.get('crest_db', 0):.1f}dB | Centroid {m.get('centroid_hz', 0):.0f}Hz{seam}"
        )
        cluster_btns = (
            f'<button onclick="playCluster(\'{wav_rel}\', 2)">2x 集群去同步</button>'
            f'<button onclick="playCluster(\'{wav_rel}\', 4)">4x 集群去同步</button>'
            if is_loop else ""
        )
        cards_html.append(f"""
        <div class="card">
          <div class="title">{lbl} {'<span class="tag">LOOP</span>' if is_loop else '<span class="tag oneshot">ONE-SHOT</span>'}</div>
          <div class="meta">{html.escape(meta)}</div>
          <audio controls {'loop' if is_loop else ''} src="{wav_rel}"></audio>
          <div class="actions">
            {cluster_btns}
            <button onclick="stopAll()">停止集群</button>
          </div>
        </div>""")

    spec_block = (
        f'<div class="spec"><h2>Spectrogram Inspection</h2><img src="{html.escape(spectrogram_rel_path)}" /></div>'
        if spectrogram_rel_path else ""
    )
    page = f"""<!doctype html>
<html lang="zh-CN">
<head>
<meta charset="utf-8" />
<title>{html.escape(title)}</title>
<style>
  body {{ font-family: system-ui, -apple-system, sans-serif; background:#12151a; color:#e6ecf4; margin:24px; }}
  h1 {{ font-size:20px; margin-bottom:6px; }}
  .sub {{ color:#95a3b8; font-size:13px; margin-bottom:18px; }}
  .grid {{ display:grid; grid-template-columns:repeat(auto-fill, minmax(360px, 1fr)); gap:14px; }}
  .card {{ background:#1b2029; border:1px solid #2c3545; border-radius:8px; padding:14px; }}
  .title {{ font-weight:600; font-size:15px; margin-bottom:4px; }}
  .meta {{ font-size:12px; color:#9fb0c7; margin-bottom:10px; font-family:Consolas, monospace; }}
  .tag {{ font-size:10px; padding:2px 6px; border-radius:4px; background:#1f4e3d; color:#8ef0c8; margin-left:6px; }}
  .tag.oneshot {{ background:#4a3520; color:#ffd08a; }}
  audio {{ width:100%; height:34px; }}
  .actions {{ margin-top:8px; display:flex; gap:8px; }}
  button {{ background:#283344; color:#e6ecf4; border:1px solid #3c4d66; border-radius:5px; padding:5px 10px; cursor:pointer; font-size:12px; }}
  button:hover {{ background:#34445c; }}
  .spec {{ margin-top:24px; }}
  .spec img {{ max-width:100%; border:1px solid #2c3545; border-radius:6px; }}
  #clusterStatus {{ display:none; margin-bottom:14px; padding:8px 12px; border-radius:6px; background:#1c2e26; border:1px solid #2e5c46; color:#9af2cc; font-size:13px; }}
</style>
</head>
<body>
  <h1>{html.escape(title)}</h1>
  <div class="sub">支持原生单机试听，以及多实例随机相位偏移 + ±2.5% 微音高集群试听（直接本地双击 HTML 即可运行，无需起服务）。</div>
  <div id="clusterStatus"></div>
  <div class="grid">{''.join(cards_html)}</div>
  {spec_block}
<script>
  let activeAudios = [];
  function setStatus(text) {{
    const el = document.getElementById('clusterStatus');
    if (!text) {{ el.style.display = 'none'; el.textContent = ''; }}
    else {{ el.style.display = 'block'; el.textContent = text; }}
  }}
  function stopAll() {{
    activeAudios.forEach(a => {{ try {{ a.pause(); a.src = ''; }} catch(e) {{}} }});
    activeAudios = [];
    setStatus('');
  }}
  function playCluster(url, count) {{
    stopAll();
    document.querySelectorAll('audio').forEach(a => {{ try {{ a.pause(); }} catch(e) {{}} }});
    const vol = Math.min(1.0, 0.80 / Math.sqrt(count));
    const pitches = [];
    for (let i = 0; i < count; i++) {{
      const a = new Audio(url);
      a.loop = true;
      a.volume = vol;
      const rate = 1.0 + (Math.random() * 0.05 - 0.025);
      pitches.push((rate * 100 - 100).toFixed(1) + '%');
      if ('preservesPitch' in a) a.preservesPitch = false;
      if ('mozPreservesPitch' in a) a.mozPreservesPitch = false;
      if ('webkitPreservesPitch' in a) a.webkitPreservesPitch = false;
      a.playbackRate = rate;
      const startWithOffset = () => {{
        if (isFinite(a.duration) && a.duration > 0.2) {{
          a.currentTime = Math.random() * a.duration;
        }}
        a.play().catch(err => setStatus('播放受限：' + err.message));
      }};
      a.addEventListener('loadedmetadata', startWithOffset, {{ once: true }});
      a.load();
      activeAudios.push(a);
    }}
    setStatus(`正在播放 ${{count}}x 集群去同步：${{url}}（微音高偏移：${{pitches.join(', ')}}）`);
  }}
</script>
</body>
</html>"""
    os.makedirs(os.path.dirname(os.path.abspath(out_html_path)), exist_ok=True)
    with open(out_html_path, "w", encoding="utf-8") as f:
        f.write(page)
    print(f"[DSP] Saved audition page -> {out_html_path}")


if __name__ == "__main__":
    # 内置黄金基准自测
    rng = np.random.default_rng(42)
    t = make_time(1.0)

    # 1. ITU-R BS.1770-4 黄金测试：0 dBFS 1 kHz 正弦波应为约 -3.01 LUFS（允许 ±0.15 dB）
    sine_1k = np.sin(2.0 * math.pi * 1000.0 * t)
    lufs_1k = measure_lufs(sine_1k)
    assert abs(lufs_1k - (-3.01)) < 0.15, f"LUFS 1kHz benchmark failed: {lufs_1k}"

    # 2. 因果最小相位滤波器零 Pre-ringing 测试：冲激在 t0 之前必须严格为 0.0
    imp = np.zeros_like(t)
    imp[24000] = 1.0
    imp_filt = causal_bandpass(imp, 300.0, 3000.0, order=2)
    max_pre = float(np.max(np.abs(imp_filt[:24000])))
    assert max_pre == 0.0, f"Pre-ringing detected: {max_pre}"

    # 3. 物理基元冒烟测试（Modal / Minnaert / PhISEM / Contactor）
    m_sig = synth_modal_impact(t, 0.1, [320.0, 745.0, 1410.0, 2680.0], [10.0, 12.0, 14.0, 16.0], [1.0, 0.7, 0.4, 0.2], rng)
    b_sig = synth_bubble_cloud(len(t), 40.0, 0.001, 0.005, rng, wrap_loop=True)
    p_sig = synth_phisem_grains(len(t), 60.0, 1200.0, 5500.0, (2.0, 7.0), rng, wrap_loop=True)
    c_sig = synth_contactor_transient(t, 0.05, rng, is_release=False)
    for name, s in [("modal", m_sig), ("bubble", b_sig), ("phisem", p_sig), ("contactor", c_sig)]:
        assert np.all(np.isfinite(s)) and np.max(np.abs(s)) > 1e-4, f"{name} smoke test failed"

    print(f"[SELF-TEST PASS] 1kHz Sine LUFS = {lufs_1k:.2f} (ref -3.01), Pre-ringing = {max_pre:.1f}, All primitives OK!")
