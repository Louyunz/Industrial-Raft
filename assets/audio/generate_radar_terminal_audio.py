import os
import wave
import numpy as np
from numpy.lib.stride_tricks import sliding_window_view

SR = 48000
OUT_DIR = os.path.join(os.path.dirname(os.path.abspath(__file__)), "generated")
os.makedirs(OUT_DIR, exist_ok=True)


def fft_bandpass(sig, f_lo, f_hi, order=3.0):
    n = len(sig)
    spec = np.fft.rfft(sig)
    freqs = np.fft.rfftfreq(n, 1.0 / SR)
    gain = np.ones_like(freqs)
    if f_lo > 0.0:
        gain *= 1.0 / np.sqrt(1.0 + (f_lo / np.maximum(freqs, 1e-6)) ** (2.0 * order))
    if f_hi > 0.0 and f_hi < SR * 0.49:
        gain *= 1.0 / np.sqrt(1.0 + (freqs / f_hi) ** (2.0 * order))
    gain[0] = 0.0
    return np.fft.irfft(spec * gain, n=n)


def bp_norm(sig, f_lo, f_hi, order=3.0):
    y = fft_bandpass(sig, f_lo, f_hi, order=order)
    return y / (np.std(y) + 1e-12)


def hp(sig, fc, order=2.0):
    return fft_bandpass(sig, fc, 0.0, order=order)


def lookahead_limiter(L, R, ceiling=0.90, attack_ms=1.0, release_ms=35.0):
    n = len(L)
    peak_env = np.maximum(np.abs(L), np.abs(R))
    win = max(1, int(SR * attack_ms * 0.001))
    padded = np.pad(peak_env, (win, win), mode="edge")
    la_peak = np.max(sliding_window_view(padded, 2 * win + 1), axis=1)

    atk_a = np.exp(-1.0 / (SR * attack_ms * 0.001))
    rel_a = np.exp(-1.0 / (SR * release_ms * 0.001))
    env = np.empty(n, dtype=np.float64)
    cur = 0.0
    for i in range(n):
        p = la_peak[i]
        cur = (atk_a * cur + (1.0 - atk_a) * p) if p > cur else (rel_a * cur + (1.0 - rel_a) * p)
        env[i] = cur

    gain = np.where(env > ceiling, ceiling / (env + 1e-12), 1.0)
    L_out = L * gain
    R_out = R * gain
    mx = max(float(np.max(np.abs(L_out))), float(np.max(np.abs(R_out))), 1e-12)
    if mx > ceiling:
        L_out *= ceiling / mx
        R_out *= ceiling / mx
    return L_out, R_out


def apply_clean_end_silence(L, R, t, fade_start, zero_at):
    env = np.ones_like(t)
    m_f = (t >= fade_start) & (t < zero_at)
    u = (t[m_f] - fade_start) / max(zero_at - fade_start, 1e-6)
    env[m_f] = (0.5 * (1.0 + np.cos(np.pi * u))) ** 2.0
    env[t >= zero_at] = 0.0
    return L * env, R * env


def write_stereo_wav(path, L, R):
    stereo = np.stack([L, R], axis=1)
    pcm = np.clip(stereo * 32767.0, -32768, 32767).astype(np.int16)
    with wave.open(path, "wb") as wf:
        wf.setnchannels(2)
        wf.setsampwidth(2)
        wf.setframerate(SR)
        wf.writeframes(pcm.tobytes())
    rms_db = 20.0 * np.log10(np.sqrt(np.mean(0.5 * (L * L + R * R))) + 1e-12)
    pk_db = 20.0 * np.log10(max(float(np.max(np.abs(L))), float(np.max(np.abs(R)))) + 1e-12)
    print(f"[TerminalAudio] Wrote {os.path.basename(path)} ({len(L)/SR:.2f}s, RMS={rms_db:.1f}dBFS, Peak={pk_db:.1f}dBFS)")


def dry_transient(t, t0, tau_ms, f_lo, f_hi, rng, amp=1.0, attack_ms=0.18):
    """
    Ultra-dry mechanical click impulse built strictly from bandpassed noise + sub-millisecond
    attack and fast exponential decay (NO sustained sine modes -> zero 'ceramic bowl' ring!).
    """
    tau = t - t0
    mask = tau >= 0.0
    env = np.zeros_like(t)
    t_pos = tau[mask]
    atk = np.minimum(1.0, t_pos / (attack_ms * 0.001))
    dec = np.exp(-t_pos / (tau_ms * 0.001))
    # Hard-zero after 9*tau so there is zero residual hiss
    cutoff = np.where(t_pos < (tau_ms * 0.009), 1.0, 0.0)
    env[mask] = atk * dec * cutoff
    noise = bp_norm(rng.standard_normal(len(t)), f_lo, f_hi, order=3.0)
    return noise * env * amp


def damped_thock(t, t0, freq, tau_ms, amp=1.0):
    """Very short 2-4ms damped housing thock (single half-to-one cycle plastic/panel bump, no pitch ring)."""
    tau = t - t0
    mask = tau >= 0.0
    out = np.zeros_like(t)
    t_pos = tau[mask]
    # Rapidly pitching down damped pulse (sounds like physical plastic/metal bottom-out, never tonal)
    ph = 2.0 * np.pi * freq * t_pos * np.exp(-t_pos / (tau_ms * 0.0025))
    env = np.minimum(1.0, t_pos / 0.0003) * np.exp(-t_pos / (tau_ms * 0.001))
    out[mask] = np.sin(ph) * env * amp
    return out


def piezo_beep(t, t_start, t_end, freq=2250.0, amp=0.55, edge_ms=2.5):
    """
    Clean active piezo buzzer '哔' tone:
    Dead-steady pitch, subtle odd-harmonic square edge (real piezo buzz character),
    crisp 2.5ms anti-click edges, zero echo/wobble.
    """
    edge = edge_ms * 0.001
    env = np.zeros_like(t)
    mask = (t >= t_start) & (t <= t_end)
    if not np.any(mask):
        return env
    tm = t[mask]
    atk = np.clip((tm - t_start) / edge, 0.0, 1.0)
    rel = np.clip((t_end - tm) / edge, 0.0, 1.0)
    # Smooth cosine edge to eliminate speaker pop while staying razor-crisp
    atk = 0.5 - 0.5 * np.cos(np.pi * atk)
    rel = 0.5 - 0.5 * np.cos(np.pi * rel)
    env[mask] = np.minimum(atk, rel)

    # Classic active piezo buzzer harmonic spectrum (fundamental + light odd harmonics)
    ph = 2.0 * np.pi * freq * t
    wave_raw = (
        0.78 * np.sin(ph)
        + 0.20 * np.sin(3.0 * ph)
        + 0.07 * np.sin(5.0 * ph)
        + 0.03 * np.sin(2.0 * ph)
    )
    return wave_raw * env * amp


# ==============================================================================
# 1. TACTILE MECHANICAL PUSHBUTTON "咔哒" (0.085s)
#    Dry micro-switch snap down ("咔" at 0.001s) + crisp bottom-out/release ("哒" at 0.022s)
# ==============================================================================
def synth_btn_click():
    dur = 0.085
    n = int(SR * dur)
    t = np.linspace(0.0, dur, n, endpoint=False)
    rng = np.random.default_rng(8201)

    # "咔" — Crisp leaf-spring micro-switch snap (very short, dry high+mid burst)
    ka = (
        dry_transient(t, 0.001, tau_ms=1.1, f_lo=3200.0, f_hi=11500.0, rng=rng, amp=0.72)
        + dry_transient(t, 0.0012, tau_ms=2.2, f_lo=1100.0, f_hi=3400.0, rng=rng, amp=0.58)
        + damped_thock(t, 0.001, freq=340.0, tau_ms=2.6, amp=0.38)
    )

    # "哒" — Solid plastic keycap bottom-out on bezel housing (19ms later, slightly lower & fuller)
    da = (
        dry_transient(t, 0.020, tau_ms=1.5, f_lo=2400.0, f_hi=9600.0, rng=rng, amp=0.62)
        + dry_transient(t, 0.0202, tau_ms=2.8, f_lo=700.0, f_hi=2500.0, rng=rng, amp=0.68)
        + damped_thock(t, 0.020, freq=210.0, tau_ms=3.4, amp=0.52)
    )

    # Subtle spring return micro-tick (46ms later)
    ret = dry_transient(t, 0.046, tau_ms=0.9, f_lo=3800.0, f_hi=11000.0, rng=rng, amp=0.22)

    mono = hp(ka + da + ret, 90.0, 2.0)
    L = mono * 0.96
    R = mono * 0.94
    L, R = lookahead_limiter(L, R, ceiling=0.88)
    return apply_clean_end_silence(L, R, t, 0.064, 0.080)


# ==============================================================================
# 2. ROTARY FREQUENCY DIAL DETENT "哒" (0.065s)
#    Super tight, dry mechanical rotary notch click (zero ring!)
# ==============================================================================
def synth_dial_click():
    dur = 0.065
    n = int(SR * dur)
    t = np.linspace(0.0, dur, n, endpoint=False)
    rng = np.random.default_rng(8202)

    # Subtle knurled pre-slip tick (0.001s)
    pre = dry_transient(t, 0.001, tau_ms=0.8, f_lo=2600.0, f_hi=8500.0, rng=rng, amp=0.26)
    # Sharp dry ball-detent snap into notch (0.006s)
    snap = (
        dry_transient(t, 0.006, tau_ms=1.0, f_lo=3600.0, f_hi=12500.0, rng=rng, amp=0.80)
        + dry_transient(t, 0.0062, tau_ms=2.0, f_lo=1300.0, f_hi=3800.0, rng=rng, amp=0.65)
        + damped_thock(t, 0.006, freq=290.0, tau_ms=2.4, amp=0.45)
    )

    mono = hp(pre + snap, 100.0, 2.0)
    L = mono * 0.95
    R = mono * 0.93
    L, R = lookahead_limiter(L, R, ceiling=0.86)
    return apply_clean_end_silence(L, R, t, 0.042, 0.060)


# ==============================================================================
# 3. HEAVY LAUNCH / FIRE BUTTON "咔哒" (0.12s)
#    Heavier guarded tactical pushbutton press + crisp single buzzer confirm pip
# ==============================================================================
def synth_fire_btn():
    dur = 0.12
    n = int(SR * dur)
    t = np.linspace(0.0, dur, n, endpoint=False)
    rng = np.random.default_rng(8203)

    # Heavy tactile press ("咔")
    ka = (
        dry_transient(t, 0.001, tau_ms=1.3, f_lo=2800.0, f_hi=10500.0, rng=rng, amp=0.76)
        + dry_transient(t, 0.0012, tau_ms=2.8, f_lo=850.0, f_hi=2800.0, rng=rng, amp=0.70)
        + damped_thock(t, 0.001, freq=220.0, tau_ms=3.8, amp=0.58)
    )
    # Heavy latch bottom-out ("哒" at 24ms)
    da = (
        dry_transient(t, 0.024, tau_ms=1.6, f_lo=2200.0, f_hi=9000.0, rng=rng, amp=0.68)
        + dry_transient(t, 0.0243, tau_ms=3.2, f_lo=520.0, f_hi=2200.0, rng=rng, amp=0.74)
        + damped_thock(t, 0.024, freq=155.0, tau_ms=4.5, amp=0.68)
    )
    # Very brief, dry piezo confirmation pip ("哔" 35ms)
    pip = piezo_beep(t, 0.034, 0.088, freq=1950.0, amp=0.22, edge_ms=2.0)

    mono = hp(ka + da + pip, 75.0, 2.0)
    L = mono * 0.96
    R = mono * 0.94
    L, R = lookahead_limiter(L, R, ceiling=0.88)
    return apply_clean_end_silence(L, R, t, 0.095, 0.115)


# ==============================================================================
# 4. LOCKED / DENIED BUTTON BUZZ "嘀-嘀" (0.24s)
#    Dry click + two short low piezo error buzzes (safety locked / offline)
# ==============================================================================
def synth_btn_denied():
    dur = 0.24
    n = int(SR * dur)
    t = np.linspace(0.0, dur, n, endpoint=False)
    rng = np.random.default_rng(8204)

    click = (
        dry_transient(t, 0.001, tau_ms=1.2, f_lo=2400.0, f_hi=9000.0, rng=rng, amp=0.55)
        + damped_thock(t, 0.001, freq=240.0, tau_ms=2.8, amp=0.35)
    )
    # Low square-ish piezo error double-buzz ("嘀-嘀")
    b1 = piezo_beep(t, 0.012, 0.082, freq=520.0, amp=0.40, edge_ms=2.0)
    b2 = piezo_beep(t, 0.112, 0.205, freq=440.0, amp=0.40, edge_ms=2.0)

    mono = hp(click + b1 + b2, 80.0, 2.0)
    L = mono * 0.95
    R = mono * 0.94
    L, R = lookahead_limiter(L, R, ceiling=0.86)
    return apply_clean_end_silence(L, R, t, 0.210, 0.234)


# ==============================================================================
# 5. SAFETY FLIP-GUARD OPEN + HEAVY TOGGLE SWITCH "啪嗒—咔哒!" (0.22s)
#    Dry polycarbonate cover flicking open + heavy metal bat-handle toggle snap
# ==============================================================================
def synth_guard_open():
    dur = 0.22
    n = int(SR * dur)
    t = np.linspace(0.0, dur, n, endpoint=False)
    rng = np.random.default_rng(8205)

    # Polycarbonate lid unlatch flick (0.002s)
    flick = (
        dry_transient(t, 0.002, tau_ms=1.4, f_lo=2600.0, f_hi=9800.0, rng=rng, amp=0.55)
        + dry_transient(t, 0.0025, tau_ms=2.8, f_lo=800.0, f_hi=2600.0, rng=rng, amp=0.48)
    )
    # Lid hitting rear stop ("嗒" at 0.052s — dry plastic/hinge clack)
    lid_stop = (
        dry_transient(t, 0.052, tau_ms=1.6, f_lo=2200.0, f_hi=9200.0, rng=rng, amp=0.72)
        + dry_transient(t, 0.0523, tau_ms=3.5, f_lo=600.0, f_hi=2400.0, rng=rng, amp=0.72)
        + damped_thock(t, 0.052, freq=260.0, tau_ms=3.8, amp=0.52)
    )
    # Heavy toggle lever snapping UP into ARMED ("咔哒" at 0.125s & 0.140s)
    tog_ka = (
        dry_transient(t, 0.125, tau_ms=1.1, f_lo=3800.0, f_hi=12800.0, rng=rng, amp=0.84)
        + dry_transient(t, 0.1252, tau_ms=2.4, f_lo=1200.0, f_hi=3800.0, rng=rng, amp=0.72)
        + damped_thock(t, 0.125, freq=310.0, tau_ms=2.8, amp=0.48)
    )
    tog_da = (
        dry_transient(t, 0.141, tau_ms=1.4, f_lo=2800.0, f_hi=10800.0, rng=rng, amp=0.76)
        + dry_transient(t, 0.1413, tau_ms=3.0, f_lo=750.0, f_hi=2600.0, rng=rng, amp=0.70)
        + damped_thock(t, 0.141, freq=185.0, tau_ms=4.0, amp=0.60)
    )

    mono = hp(flick + lid_stop + tog_ka + tog_da, 70.0, 2.0)
    L = mono * 0.96
    R = mono * 0.94
    L, R = lookahead_limiter(L, R, ceiling=0.90)
    return apply_clean_end_silence(L, R, t, 0.180, 0.212)


# ==============================================================================
# 6. SAFETY FLIP-GUARD CLOSE + TOGGLE SAFE "咔—啪!" (0.18s)
#    Toggle flicked down + red hood snapping shut onto steel plate
# ==============================================================================
def synth_guard_close():
    dur = 0.18
    n = int(SR * dur)
    t = np.linspace(0.0, dur, n, endpoint=False)
    rng = np.random.default_rng(8206)

    # Toggle knocked back to SAFE (0.006s)
    tog_off = (
        dry_transient(t, 0.006, tau_ms=1.2, f_lo=3200.0, f_hi=11200.0, rng=rng, amp=0.68)
        + dry_transient(t, 0.0062, tau_ms=2.4, f_lo=1000.0, f_hi=3200.0, rng=rng, amp=0.58)
        + damped_thock(t, 0.006, freq=260.0, tau_ms=2.8, amp=0.42)
    )
    # Red hood clapping shut flat onto steel base ("啪" at 0.056s)
    shut = (
        dry_transient(t, 0.056, tau_ms=1.8, f_lo=1800.0, f_hi=8400.0, rng=rng, amp=0.80)
        + dry_transient(t, 0.0564, tau_ms=3.8, f_lo=450.0, f_hi=2000.0, rng=rng, amp=0.82)
        + damped_thock(t, 0.056, freq=165.0, tau_ms=4.6, amp=0.72)
    )
    # Tiny secondary settle click (0.084s)
    settle = dry_transient(t, 0.084, tau_ms=1.0, f_lo=2600.0, f_hi=8800.0, rng=rng, amp=0.28)

    mono = hp(tog_off + shut + settle, 65.0, 2.0)
    L = mono * 0.96
    R = mono * 0.94
    L, R = lookahead_limiter(L, R, ceiling=0.90)
    return apply_clean_end_silence(L, R, t, 0.135, 0.172)


# ==============================================================================
# 7. WEAPONS ARMED PIEZO BUZZER ALARM "哔！哔！哔——" (1.05s)
#    Clean, unmistakable industrial/military active piezo buzzer 3-beep warning!
# ==============================================================================
def synth_arm_alarm():
    dur = 1.05
    n = int(SR * dur)
    t = np.linspace(0.0, dur, n, endpoint=False)

    f_buzz = 2350.0
    b1 = piezo_beep(t, 0.020, 0.155, freq=f_buzz, amp=0.62, edge_ms=2.5)
    b2 = piezo_beep(t, 0.245, 0.380, freq=f_buzz, amp=0.62, edge_ms=2.5)
    b3 = piezo_beep(t, 0.470, 0.840, freq=f_buzz, amp=0.66, edge_ms=2.5)

    mono = fft_bandpass(b1 + b2 + b3, 400.0, 9500.0, order=2.5)
    L = mono * 0.94
    R = mono * 0.92
    L, R = lookahead_limiter(L, R, ceiling=0.86)
    return apply_clean_end_silence(L, R, t, 0.870, 0.980)


# ==============================================================================
# 8. WEAPONS ARMED STANDBY BUZZER LOOP "哔-哔 ... 哔-哔" (2.00s seamless loop)
#    Clean, quiet periodic piezo buzzer double-pip while weapons remain armed
# ==============================================================================
def synth_arm_loop():
    dur = 2.00
    n = int(SR * dur)
    t = np.linspace(0.0, dur, n, endpoint=False)

    f_buzz = 2250.0
    p1 = piezo_beep(t, 0.120, 0.205, freq=f_buzz, amp=0.52, edge_ms=2.5)
    p2 = piezo_beep(t, 0.285, 0.370, freq=f_buzz, amp=0.52, edge_ms=2.5)

    mono = fft_bandpass(p1 + p2, 400.0, 9000.0, order=2.5)
    L = mono * 0.92
    R = mono * 0.90
    L, R = lookahead_limiter(L, R, ceiling=0.82)
    return L, R


def main():
    assets = [
        ("terminal_btn_click.wav", synth_btn_click),
        ("terminal_dial_click.wav", synth_dial_click),
        ("terminal_fire_btn.wav", synth_fire_btn),
        ("terminal_btn_denied.wav", synth_btn_denied),
        ("terminal_guard_open.wav", synth_guard_open),
        ("terminal_guard_close.wav", synth_guard_close),
        ("terminal_arm_alarm.wav", synth_arm_alarm),
        ("terminal_arm_loop.wav", synth_arm_loop),
    ]
    for fname, fn in assets:
        L, R = fn()
        write_stereo_wav(os.path.join(OUT_DIR, fname), L, R)
    print(f"[TerminalAudio] Re-synthesized {len(assets)} dry tactile & piezo buzzer WAV assets into {OUT_DIR}")


if __name__ == "__main__":
    main()
