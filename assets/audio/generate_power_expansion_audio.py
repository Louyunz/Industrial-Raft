"""
Industrial Raft - 发电与能源扩展包程序化 3D 音效合成脚本
遵循 docs/design/building-audio-acoustic-research.md 规范:
- 48 kHz / 16-bit Mono PCM WAV
- 稳态无缝循环 (零相位周期 FFT + 频率整数周期对齐, Seam <= -60 dB)
- ITU-R BS.1770-4 K-加权 LUFS 响度校准, True Peak <= -1.0 dBTP
"""

import math
import os
import sys
import numpy as np

AUDIO_DIR = os.path.dirname(os.path.abspath(__file__))
if AUDIO_DIR not in sys.path:
    sys.path.insert(0, AUDIO_DIR)

import dsp_core as dsp

OUT_DIR = os.path.join(AUDIO_DIR, "generated", "power_expansion")
os.makedirs(OUT_DIR, exist_ok=True)


def synth_wind_turbine_loop():
    """
    工业风力发电机稳态循环 (4.0s, -26 LUFS):
    - 低频三叶扫风脉动 (BPF ~ 2.25 Hz 调制的宽带气动风声, 160-1100 Hz)
    - 齿轮箱/永磁发电机柔和低频谐波 (60 Hz + 120 Hz + 180 Hz)
    """
    dur = 4.0
    t = dsp.make_time(dur)
    n = len(t)
    rng = np.random.default_rng(29041)

    bpf = dsp.snap_freq_to_loop(2.25, dur)
    swish_env = 0.72 + 0.28 * np.sin(2.0 * math.pi * bpf * t)

    pink = dsp.periodic_pink_noise(n, rng, slope=0.65, f_knee=22.0)
    aero = dsp.fft_bandpass_periodic(pink, f_lo=130.0, f_hi=1250.0, order=2.5)
    aero_mod = aero * swish_env

    low_wind = dsp.fft_bandpass_periodic(
        dsp.periodic_pink_noise(n, rng, slope=0.95, f_knee=16.0),
        f_lo=45.0, f_hi=220.0, order=2.2
    )

    f0 = dsp.snap_freq_to_loop(58.0, dur)
    gen_hum = (
        0.55 * np.sin(2.0 * math.pi * f0 * t)
        + 0.28 * np.sin(2.0 * math.pi * 2.0 * f0 * t + 0.4)
        + 0.14 * np.sin(2.0 * math.pi * 3.0 * f0 * t + 1.1)
    )

    mix = 0.62 * aero_mod + 0.26 * low_wind + 0.12 * gen_hum
    mix = dsp.soft_saturate(mix, drive=1.15)
    dsp.export_wav_with_report(
        os.path.join(OUT_DIR, "wind_turbine_loop.wav"),
        mix,
        target_lufs=-26.0,
        ceiling_dbtp=-1.5,
        is_loop=True,
    )


def synth_solar_panel_loop():
    """
    工业太阳能光伏板 MPPT 逆变器微弱电流嗡鸣 (3.0s, -31 LUFS):
    - 极轻柔和的 100 Hz / 200 Hz 逆变器基底 + 400 Hz 微弱高频开关谐波
    """
    dur = 3.0
    t = dsp.make_time(dur)
    n = len(t)
    rng = np.random.default_rng(29042)

    f_hum = dsp.snap_freq_to_loop(100.0, dur)
    f_lfo = dsp.snap_freq_to_loop(0.6667, dur)
    mod = 0.90 + 0.10 * np.sin(2.0 * math.pi * f_lfo * t)

    hum = (
        0.60 * np.sin(2.0 * math.pi * f_hum * t)
        + 0.26 * np.sin(2.0 * math.pi * 2.0 * f_hum * t + 0.3)
        + 0.10 * np.sin(2.0 * math.pi * 4.0 * f_hum * t + 0.9)
        + 0.04 * np.sin(2.0 * math.pi * 8.0 * f_hum * t + 1.5)
    ) * mod

    air = dsp.fft_bandpass_periodic(
        dsp.periodic_pink_noise(n, rng, slope=0.5, f_knee=40.0),
        f_lo=260.0, f_hi=1800.0, order=2.5
    )

    mix = 0.85 * hum + 0.15 * air
    dsp.export_wav_with_report(
        os.path.join(OUT_DIR, "solar_panel_loop.wav"),
        mix,
        target_lufs=-31.0,
        ceiling_dbtp=-2.0,
        is_loop=True,
    )


def synth_biofuel_turbine_loop():
    """
    高功率生物燃料涡轮发电机稳态循环 (4.0s, -22 LUFS):
    - 沉厚燃气燃烧室轰鸣 (55-260 Hz)
    - 高速涡轮转子啸叫谐波 (320 Hz + 640 Hz + 960 Hz)
    - 排气喷流宽带嘶鸣 (400-3400 Hz)
    """
    dur = 4.0
    t = dsp.make_time(dur)
    n = len(t)
    rng = np.random.default_rng(29043)

    f_comb = dsp.snap_freq_to_loop(68.0, dur)
    f_turb = dsp.snap_freq_to_loop(312.0, dur)
    f_wob = dsp.snap_freq_to_loop(1.25, dur)

    comb_noise = dsp.fft_bandpass_periodic(
        dsp.periodic_pink_noise(n, rng, slope=0.9, f_knee=18.0),
        f_lo=48.0, f_hi=280.0, order=2.4
    )
    jet_noise = dsp.fft_bandpass_periodic(
        dsp.periodic_pink_noise(n, rng, slope=0.45, f_knee=30.0),
        f_lo=380.0, f_hi=3400.0, order=2.4
    )

    rotor_whine = (
        0.52 * np.sin(2.0 * math.pi * f_turb * t)
        + 0.28 * np.sin(2.0 * math.pi * 2.0 * f_turb * t + 0.5)
        + 0.12 * np.sin(2.0 * math.pi * 3.0 * f_turb * t + 1.2)
    ) * (0.94 + 0.06 * np.sin(2.0 * math.pi * f_wob * t))

    comb_tone = (
        0.65 * np.sin(2.0 * math.pi * f_comb * t)
        + 0.35 * np.sin(2.0 * math.pi * 2.0 * f_comb * t + 0.7)
    )

    mix = 0.44 * comb_noise + 0.24 * comb_tone + 0.20 * rotor_whine + 0.16 * jet_noise
    mix = dsp.soft_saturate(mix, drive=1.45, bias=0.08)
    dsp.export_wav_with_report(
        os.path.join(OUT_DIR, "biofuel_turbine_loop.wav"),
        mix,
        target_lufs=-22.0,
        ceiling_dbtp=-1.2,
        is_loop=True,
    )


def synth_biofuel_turbine_start():
    """高功率生物燃料涡轮启动拉升瞬态 (2.2s, -19 LUFS)。"""
    dur = 2.2
    t = dsp.make_time(dur)
    n = len(t)
    rng = np.random.default_rng(29044)

    # 频率从 70 Hz 指数爬升到 312 Hz
    u = np.clip(t / dur, 0.0, 1.0)
    f_inst = 70.0 + (312.0 - 70.0) * (u ** 1.45)
    phase = 2.0 * math.pi * np.cumsum(f_inst) / float(dsp.SR)

    whine = 0.55 * np.sin(phase) + 0.25 * np.sin(2.0 * phase)
    # 0.28s 处燃烧室点火爆燃冲击
    ign_t = np.maximum(0.0, t - 0.28)
    ign_env = np.where(t >= 0.28, np.exp(-ign_t * 6.5) * (1.0 - np.exp(-ign_t * 140.0)), 0.0)
    ign_noise = dsp.fft_bandpass_periodic(
        dsp.periodic_pink_noise(n, rng, slope=0.8, f_knee=20.0),
        f_lo=50.0, f_hi=650.0, order=2.0
    ) * ign_env

    rise_env = np.minimum(1.0, t / 0.12)
    mix = (0.48 * whine * (0.25 + 0.75 * u) + 0.52 * ign_noise) * rise_env
    mix = dsp.soft_saturate(mix, drive=1.4)
    mix = dsp.apply_clean_tail(mix, 1.95, dur)
    dsp.export_wav_with_report(
        os.path.join(OUT_DIR, "biofuel_turbine_start.wav"),
        mix,
        target_lufs=-19.0,
        ceiling_dbtp=-1.0,
        is_loop=False,
    )


def synth_biofuel_turbine_stop():
    """高功率生物燃料涡轮泄压停机瞬态 (2.0s, -20 LUFS)。"""
    dur = 2.0
    t = dsp.make_time(dur)
    n = len(t)
    rng = np.random.default_rng(29045)

    u = np.clip(t / dur, 0.0, 1.0)
    f_inst = 312.0 * np.exp(-1.85 * u) + 36.0
    phase = 2.0 * math.pi * np.cumsum(f_inst) / float(dsp.SR)

    spool_down = (0.60 * np.sin(phase) + 0.25 * np.sin(2.0 * phase)) * np.exp(-1.5 * u)
    hiss = dsp.fft_bandpass_periodic(
        dsp.periodic_pink_noise(n, rng, slope=0.45, f_knee=30.0),
        f_lo=450.0, f_hi=3600.0, order=2.2
    ) * np.exp(-2.8 * u)

    mix = (0.62 * spool_down + 0.38 * hiss) * np.minimum(1.0, t / 0.025)
    mix = dsp.soft_saturate(mix, drive=1.25)
    mix = dsp.apply_clean_tail(mix, 1.65, dur)
    dsp.export_wav_with_report(
        os.path.join(OUT_DIR, "biofuel_turbine_stop.wav"),
        mix,
        target_lufs=-20.0,
        ceiling_dbtp=-1.0,
        is_loop=False,
    )


if __name__ == "__main__":
    synth_wind_turbine_loop()
    synth_solar_panel_loop()
    synth_biofuel_turbine_loop()
    synth_biofuel_turbine_start()
    synth_biofuel_turbine_stop()
    print("[PowerExpansionAudio] All 5 WAV assets synthesized successfully.")
