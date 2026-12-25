"""
Industrial Raft 生物燃料工厂 程序化音频生成脚本
========================================================================
生成：
1. biofuel_factory_loop.wav (6.0s 48kHz 16-bit Mono PCM 无接缝循环)
   - 工业生物燃料发酵罐搅拌减速机低频机械嗡鸣 + 温热发酵液翻涌冒泡纹理 + 柔和精馏塔蒸汽流声
   - ITU-R BS.1770 响度校准至 -24.0 LUFS，True Peak <= -1.0 dBTP
   - 滤除 >3.2 kHz 刺耳频段，确保工厂多台并排运行时沉稳耐听
"""

import math
import os
import numpy as np

import dsp_core as dsp

SR = dsp.SR
OUT_DIR = os.path.join(os.path.dirname(os.path.abspath(__file__)), "generated", "biofuel_factory")
os.makedirs(OUT_DIR, exist_ok=True)


def gen_biofuel_factory_loop(rng):
    dur = 6.0
    t = dsp.make_time(dur)
    n = len(t)

    # 整数周期对齐（6.0s 精确无接缝）
    f_motor = dsp.snap_freq_to_loop(52.0, dur)       # 减速搅拌电机基频 ~52 Hz
    f_gear = dsp.snap_freq_to_loop(104.0, dur)       # 齿轮啮合二次谐波 ~104 Hz
    f_harm3 = dsp.snap_freq_to_loop(156.0, dur)      # 柔和三次谐波 ~156 Hz
    f_churn = dsp.snap_freq_to_loop(1.5, dur)        # 搅拌桨缓慢翻涌脉动 1.5 Hz
    f_breath = dsp.snap_freq_to_loop(0.5, dur)       # 精馏蒸汽压力缓慢呼吸 0.5 Hz

    churn_mod = 0.88 + 0.12 * np.sin(2.0 * math.pi * f_churn * t)
    breath_mod = 0.92 + 0.08 * np.sin(2.0 * math.pi * f_breath * t + 0.9)

    # 频段 A：发酵罐与搅拌电机低频壳体嗡鸣 (42–220 Hz)
    agitator_hum = (
        0.54 * np.sin(2.0 * math.pi * f_motor * t)
        + 0.27 * np.sin(2.0 * math.pi * f_gear * t + 0.4)
        + 0.10 * np.sin(2.0 * math.pi * f_harm3 * t + 1.2)
    )
    tank_body = dsp.fft_bandpass_periodic(dsp.periodic_pink_noise(n, rng, slope=0.90), 44.0, 220.0, order=2.5)
    tank_body /= (np.std(tank_body) + 1e-12)

    # 频段 B：温热发酵液周期性翻涌冒泡纹理 (220–900 Hz)
    bubble_env = 0.72 + 0.28 * np.sin(2.0 * math.pi * dsp.snap_freq_to_loop(3.0, dur) * t + 0.5)
    bubble_env *= 0.80 + 0.20 * np.sin(2.0 * math.pi * dsp.snap_freq_to_loop(4.5, dur) * t + 1.8)
    ferment_mid = dsp.fft_bandpass_periodic(dsp.periodic_pink_noise(n, rng, slope=0.60), 220.0, 950.0, order=2.4)
    ferment_mid /= (np.std(ferment_mid) + 1e-12)

    # 频段 C：精馏柱柔和热蒸汽与液体循环微嘶声 (950–2600 Hz)
    steam_hi = dsp.fft_bandpass_periodic(dsp.periodic_white_noise(n, rng), 950.0, 2600.0, order=2.5)
    steam_hi /= (np.std(steam_hi) + 1e-12)

    sig = breath_mod * (
        0.42 * churn_mod * agitator_hum
        + 0.40 * tank_body
        + 0.30 * bubble_env * ferment_mid
        + 0.11 * steam_hi
    )
    sig = dsp.fft_bandpass_periodic(sig, 40.0, 3100.0, order=2.5)

    out_path = os.path.join(OUT_DIR, "biofuel_factory_loop.wav")
    arr, metrics = dsp.export_wav_with_report(
        out_path, sig, target_lufs=-24.0, ceiling_dbtp=-1.0, is_loop=True
    )
    print(f"[BiofuelFactoryAudio] Generated {out_path} ({len(arr)} samples)")
    print(f"  Metrics: {metrics}")


if __name__ == "__main__":
    rng = np.random.default_rng(29056)
    gen_biofuel_factory_loop(rng)
