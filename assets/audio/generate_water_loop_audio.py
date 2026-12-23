"""
Industrial Raft 淡水与液体闭环包 程序化音频生成脚本
========================================================================
生成：
1. desalinator_pump_loop.wav (6.0s 48kHz 16-bit Mono PCM 无接缝循环)
   - 工业反渗透净水机高压增压水泵低频嗡鸣 + 压力膜渗透水流纹理
   - ITU-R BS.1770 响度校准至 -24.0 LUFS，True Peak <= -1.0 dBTP
   - 滤除 >3.4 kHz 刺耳频段，确保多台净水机并排运行时依然沉稳舒适不轰头
"""

import math
import os
import numpy as np

import dsp_core as dsp

SR = dsp.SR
OUT_DIR = os.path.join(os.path.dirname(os.path.abspath(__file__)), "generated", "water_loop")
os.makedirs(OUT_DIR, exist_ok=True)


def gen_desalinator_pump_loop(rng):
    dur = 6.0
    t = dsp.make_time(dur)
    n = len(t)

    # 整数周期对齐（6.0s 精确无接缝）
    f_fund = dsp.snap_freq_to_loop(58.0, dur)       # 低频电泵主基频 ~58 Hz
    f_blade = dsp.snap_freq_to_loop(116.0, dur)     # 叶轮二次谐波 ~116 Hz
    f_harm3 = dsp.snap_freq_to_loop(174.0, dur)     # 柔和三次谐波 ~174 Hz
    f_pulse = dsp.snap_freq_to_loop(2.0, dur)       # 往复柱塞泵微脉动 2 Hz
    f_breath = dsp.snap_freq_to_loop(0.5, dur)      # 缓慢压力呼吸 0.5 Hz

    pulse_mod = 0.90 + 0.10 * np.sin(2.0 * math.pi * f_pulse * t)
    breath_mod = 0.93 + 0.07 * np.sin(2.0 * math.pi * f_breath * t + 0.6)

    # 频段 A：增压水泵低频壳体共鸣与电机嗡鸣 (45–260 Hz)
    pump_hum = (
        0.52 * np.sin(2.0 * math.pi * f_fund * t)
        + 0.28 * np.sin(2.0 * math.pi * f_blade * t + 0.35)
        + 0.11 * np.sin(2.0 * math.pi * f_harm3 * t + 1.1)
    )
    pump_body = dsp.fft_bandpass_periodic(dsp.periodic_pink_noise(n, rng, slope=0.85), 48.0, 260.0, order=2.5)
    pump_body /= (np.std(pump_body) + 1e-12)

    # 频段 B：反渗透膜压力罐高压水流渗透声 (260–1400 Hz)
    flow_mid = dsp.fft_bandpass_periodic(dsp.periodic_pink_noise(n, rng, slope=0.55), 260.0, 1400.0, order=2.2)
    flow_mid /= (np.std(flow_mid) + 1e-12)

    # 频段 C：柔和水流微嘶声 (1400–2800 Hz，彻底切除 >3.4 kHz 高频疲劳段)
    flow_hi = dsp.fft_bandpass_periodic(dsp.periodic_white_noise(n, rng), 1400.0, 2800.0, order=2.5)
    flow_hi /= (np.std(flow_hi) + 1e-12)

    sig = breath_mod * (
        0.44 * pulse_mod * pump_hum
        + 0.42 * pump_body
        + 0.28 * pulse_mod * flow_mid
        + 0.09 * flow_hi
    )
    sig = dsp.fft_bandpass_periodic(sig, 42.0, 3200.0, order=2.5)

    out_path = os.path.join(OUT_DIR, "desalinator_pump_loop.wav")
    arr, metrics = dsp.export_wav_with_report(
        out_path, sig, target_lufs=-24.0, ceiling_dbtp=-1.0, is_loop=True
    )
    print(f"[WaterLoopAudio] Generated {out_path} ({len(arr)} samples)")
    print(f"  Metrics: {metrics}")


if __name__ == "__main__":
    rng = np.random.default_rng(29045)
    gen_desalinator_pump_loop(rng)
