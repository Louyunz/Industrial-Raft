"""
Synthesize dedicated Supercomputer tech-unlock chime SFX:
  assets/audio/generated/supercomputer_tech_unlock.wav
48 kHz / 16-bit Mono PCM for 3D world-space playback.
"""
import math
import os
import wave
import numpy as np

SR = 48000


def synth_tech_unlock_chime(duration=1.05):
    n = int(round(duration * SR))
    t = np.arange(n, dtype=np.float64) / float(SR)
    sig = np.zeros(n, dtype=np.float64)

    # Subtle crisp digital lock-in click at t=0
    click_len = int(0.014 * SR)
    tc = np.arange(click_len, dtype=np.float64) / float(SR)
    click = np.sin(2.0 * math.pi * 2400.0 * tc) * np.exp(-tc * 320.0) * 0.18
    sig[:click_len] += click

    # 4-note ascending crystal/lab chime: C5 -> E5 -> G5 -> C6
    notes = [
        (0.015, 523.25, 0.34, 0.28),
        (0.115, 659.25, 0.36, 0.30),
        (0.215, 783.99, 0.42, 0.32),
        (0.325, 1046.50, 0.68, 0.36),
    ]
    for onset, freq, decay_tau, amp in notes:
        i0 = int(round(onset * SR))
        if i0 >= n:
            continue
        dt = t[i0:] - onset
        attack = 1.0 - np.exp(-dt / 0.004)
        env = attack * np.exp(-dt / decay_tau)
        # Warm fundamental + clean 2nd & 3rd bell-like partials
        tone = (
            1.00 * np.sin(2.0 * math.pi * freq * dt)
            + 0.28 * np.sin(2.0 * math.pi * (freq * 2.0) * dt) * np.exp(-dt / (decay_tau * 0.65))
            + 0.10 * np.sin(2.0 * math.pi * (freq * 3.0) * dt) * np.exp(-dt / (decay_tau * 0.40))
        )
        sig[i0:] += tone * env * amp

    # Gentle high-frequency confirmation shimmer on final chord
    i_shimmer = int(round(0.325 * SR))
    dts = t[i_shimmer:] - 0.325
    shimmer_env = (1.0 - np.exp(-dts / 0.012)) * np.exp(-dts / 0.48)
    sig[i_shimmer:] += np.sin(2.0 * math.pi * 1567.98 * dts) * shimmer_env * 0.08

    # Smooth fade-out at tail to guarantee zero click
    fade_n = int(0.04 * SR)
    sig[-fade_n:] *= np.linspace(1.0, 0.0, fade_n)

    # Normalize peak to -3 dBFS (~0.70)
    peak = np.max(np.abs(sig)) + 1e-12
    sig = sig * (0.70 / peak)
    return sig


def synth_cooling_fan_loop(duration=4.0, seed=20261223):
    """
    Synthesize a seamless looping supercomputer/server-rack cooling fan sound (48 kHz mono).
    Designed to sound like a tight, dense, close-up server chassis fan (NOT hollow cave wind,
    NOT a high-pressure air leak):
      - Smooth, flat-sloped broadband airflow (-4.2 dB/oct from 120 Hz to ~3.2 kHz, no narrow
        bandpass resonances that create hollow tunnel/cave artifacts, clean roll-off above 3.5 kHz
        so there is no sharp air-leak hiss).
      - Subtle blade-pass AM on the airflow noise + clean steady tonal BPF harmonics from two
        compact 7-blade server rack fans (3120 RPM -> BPF 364 Hz, 3180 RPM -> BPF 371 Hz).
      - Rock-steady RPM with zero slow "wind gust" LFOs.
    All frequencies are exact integer Hz over 4.0s and noise is shaped in the circular FFT domain.
    """
    rng = np.random.default_rng(seed)
    n = int(round(duration * SR))
    t = np.arange(n, dtype=np.float64) / float(SR)

    freqs = np.fft.rfftfreq(n, d=1.0 / SR)
    f_safe = np.maximum(freqs, 1.0)

    # --- 1. Dense, flat-sloped broadband airflow (120 Hz - 3.2 kHz, no resonant peaks) ---
    white = rng.standard_normal(n)
    spec = np.fft.rfft(white)

    # Tight high-pass at 115 Hz (prevents hollow/boomy cavern feel)
    hp = 1.0 / np.sqrt(1.0 + (115.0 / f_safe) ** 4)
    # Smooth warm-pink slope (~ -4.2 dB/octave) across the full fan airflow band
    slope = (250.0 / f_safe) ** 0.70
    # Clean low-pass at 3000 Hz (keeps crisp mechanical grille air, eliminates 5-12 kHz leak hiss)
    lp = 1.0 / np.sqrt(1.0 + (f_safe / 3000.0) ** 4)

    air_gain = hp * slope * lp
    air_gain[0] = 0.0
    airflow = np.fft.irfft(spec * air_gain, n=n)
    airflow = airflow / (np.std(airflow) + 1e-12) * 0.14

    # --- 2. Dual 7-blade server rack fans: blade-chop AM + steady mechanical whirr ---
    # Fan A: 3120 RPM (52 Hz shaft, 7 blades -> BPF = 364 Hz)
    # Fan B: 3180 RPM (53 Hz shaft, 7 blades -> BPF = 371 Hz)
    fans = [
        (52.0, 7, 1.00, 0.25),
        (53.0, 7, 0.78, 1.85),
    ]

    # Subtle blade-chop amplitude modulation on airflow gives tactile spinning-fan density
    chop_mod = (
        1.0
        + 0.065 * np.sin(2.0 * math.pi * 364.0 * t + 0.25)
        + 0.045 * np.sin(2.0 * math.pi * 371.0 * t + 1.85)
    )
    sig = airflow * chop_mod

    tonal = np.zeros(n, dtype=np.float64)
    for shaft_hz, blades, f_gain, ph0 in fans:
        bpf = shaft_hz * blades
        # Tight brushless motor / bearing hum (2x shaft ~ 104/106 Hz)
        tonal += f_gain * 0.022 * np.sin(2.0 * math.pi * (2.0 * shaft_hz) * t + ph0)
        # Steady server fan BPF whirr (1x, 2x, 3x harmonics, well-balanced below airflow)
        tonal += f_gain * 0.046 * np.sin(2.0 * math.pi * bpf * t + ph0)
        tonal += f_gain * 0.024 * np.sin(2.0 * math.pi * (2.0 * bpf) * t + ph0 * 1.9)
        tonal += f_gain * 0.011 * np.sin(2.0 * math.pi * (3.0 * bpf) * t + ph0 * 2.7)

    # Subtle 120 Hz electronics/PSU hum
    tonal += 0.018 * np.sin(2.0 * math.pi * 120.0 * t + 0.4)

    sig += tonal

    # Normalize to comfortable steady ambient RMS (-18 dBFS)
    rms = np.sqrt(np.mean(sig ** 2)) + 1e-12
    sig = sig * (0.125 / rms)
    peak = np.max(np.abs(sig))
    if peak > 0.55:
        sig = sig * (0.55 / peak)
    return sig


def write_wav_mono_16(path, samples, sr=SR):
    os.makedirs(os.path.dirname(path), exist_ok=True)
    pcm = np.clip(samples * 32767.0, -32768.0, 32767.0).astype(np.int16)
    with wave.open(path, "wb") as wf:
        wf.setnchannels(1)
        wf.setsampwidth(2)
        wf.setframerate(sr)
        wf.writeframes(pcm.tobytes())


if __name__ == "__main__":
    out_dir = os.path.join(os.path.dirname(os.path.abspath(__file__)), "generated")

    unlock_path = os.path.join(out_dir, "supercomputer_tech_unlock.wav")
    unlock_samples = synth_tech_unlock_chime()
    write_wav_mono_16(unlock_path, unlock_samples)
    print("Generated:", unlock_path, "samples:", len(unlock_samples))

    fan_path = os.path.join(out_dir, "supercomputer_fan_loop.wav")
    fan_samples = synth_cooling_fan_loop()
    write_wav_mono_16(fan_path, fan_samples)
    seam_diff = abs(float(fan_samples[0]) - float(fan_samples[-1]))
    rms_db = 20.0 * math.log10(float(np.sqrt(np.mean(fan_samples ** 2))) + 1e-12)
    peak_db = 20.0 * math.log10(float(np.max(np.abs(fan_samples))) + 1e-12)
    print(f"Generated: {fan_path} samples: {len(fan_samples)} rms: {rms_db:.1f}dBFS peak: {peak_db:.1f}dBFS seam: {seam_diff:.5f}")
