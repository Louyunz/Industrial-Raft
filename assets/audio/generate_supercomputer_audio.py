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


def write_wav_mono_16(path, samples, sr=SR):
    os.makedirs(os.path.dirname(path), exist_ok=True)
    pcm = np.clip(samples * 32767.0, -32768.0, 32767.0).astype(np.int16)
    with wave.open(path, "wb") as wf:
        wf.setnchannels(1)
        wf.setsampwidth(2)
        wf.setframerate(sr)
        wf.writeframes(pcm.tobytes())


if __name__ == "__main__":
    out_path = os.path.join(
        os.path.dirname(os.path.abspath(__file__)),
        "generated",
        "supercomputer_tech_unlock.wav",
    )
    samples = synth_tech_unlock_chime()
    write_wav_mono_16(out_path, samples)
    print("Generated:", out_path, "samples:", len(samples))
