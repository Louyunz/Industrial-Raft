import os
import wave
import numpy as np
from numpy.lib.stride_tricks import sliding_window_view
from PIL import Image, ImageDraw

SR = 48000
OUT_DIR = r"C:\Users\77578\.gemini\antigravity\scratch\Industrial Raft\assets\audio\generated"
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


def lp(sig, fc, order=3.0):
    return fft_bandpass(sig, 0.0, fc, order=order)


def hp(sig, fc, order=2.0):
    return fft_bandpass(sig, fc, 0.0, order=order)


def pink_noise(n, rng):
    w = rng.standard_normal(n)
    spec = np.fft.rfft(w)
    freqs = np.fft.rfftfreq(n, 1.0 / SR)
    scale = np.where(freqs > 0.0, 1.0 / np.sqrt(np.maximum(freqs, 18.0)), 0.0)
    out = np.fft.irfft(spec * scale, n=n)
    return out / (np.std(out) + 1e-12)


def friedlander_pulse(t, t0, t_pos, b=1.6):
    tau = t - t0
    out = np.zeros_like(t, dtype=np.float64)
    mask = tau >= 0.0
    u = tau[mask] / max(t_pos, 1e-5)
    rise = np.minimum(1.0, tau[mask] / 0.00035)
    out[mask] = rise * (1.0 - u) * np.exp(-b * u)
    return out


def asym_saturate(x, drive=2.2, bias=0.08):
    y = np.tanh((x + bias) * drive) - np.tanh(bias * drive)
    return y / (np.tanh(drive) + 1e-9)


def finite_window(t, t_start, t_peak, t_end, power=2.0):
    """Strictly zero outside [t_start, t_end] 鈥?guarantees ZERO lingering tail noise floor."""
    e = np.zeros_like(t)
    m_up = (t >= t_start) & (t < t_peak)
    m_dn = (t >= t_peak) & (t <= t_end)
    if t_peak > t_start:
        u = (t[m_up] - t_start) / (t_peak - t_start)
        e[m_up] = 0.5 - 0.5 * np.cos(np.pi * u)
    if t_end > t_peak:
        v = (t[m_dn] - t_peak) / (t_end - t_peak)
        e[m_dn] = (0.5 * (1.0 + np.cos(np.pi * v))) ** power
    return e


def lookahead_limiter(L, R, ceiling=0.955, attack_ms=3.0, release_ms=80.0):
    """Pure-NumPy broadcast look-ahead stereo limiter 鈥?ZERO static fuzz / IMD."""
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
    """Smooth raised-cosine fade to exact 0.0, followed by pure digital silence."""
    env = np.ones_like(t)
    m_f = (t >= fade_start) & (t < zero_at)
    u = (t[m_f] - fade_start) / (zero_at - fade_start)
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
    return 0.5 * (L + R)


# ==============================================================================
# 1. CATION CANNON FIRE v3 (2.00s @ 48kHz Stereo 鈥?Iconic Railgun/Plasma Cannon)
# ==============================================================================
def synth_cation_fire():
    dur = 2.00
    n = int(SR * dur)
    t = np.linspace(0.0, dur, n, endpoint=False)
    rng = np.random.default_rng(1001)
    L = np.zeros(n)
    R = np.zeros(n)
    t_fire = 0.085

    # Stage A: HV Capacitor Snap-Charge + Steel Breech Lock (0..85ms)
    m_pre = t < t_fire
    u_pre = np.clip(t / t_fire, 0.0, 1.0)
    f_chg = 310.0 * (8.0 ** (u_pre ** 1.55))
    ph_chg = 2.0 * np.pi * np.cumsum(f_chg) / SR
    chg_sig = 0.55 * np.sin(ph_chg) + 0.30 * np.sin(2.0 * ph_chg) + 0.15 * np.sin(3.0 * ph_chg)
    chg_env = np.where(m_pre, (u_pre ** 0.65) * np.minimum(1.0, (t_fire - t) / 0.004), 0.0)
    L += chg_sig * chg_env * 0.36
    R += chg_sig * chg_env * 0.36

    for t_clack, amp_c in [(0.010, 0.34), (0.078, 0.52)]:
        tc = np.maximum(0.0, t - t_clack)
        gate = (t >= t_clack).astype(np.float64)
        clack = np.zeros(n)
        for mf, md, ma in [(410, 0.035, 0.5), (920, 0.024, 0.48), (1620, 0.017, 0.38), (2840, 0.012, 0.28)]:
            clack += ma * np.sin(2.0 * np.pi * mf * tc) * np.exp(-tc / md)
        clack += bp_norm(rng.standard_normal(n), 1400.0, 7200.0, 3.0) * finite_window(t, t_clack, t_clack + 0.002, t_clack + 0.035, 2.5) * 0.20
        L += clack * gate * amp_c
        R += clack * gate * amp_c * 0.96

    # Stage B: Main Cation / Railgun Discharge at t = 0.085s
    tf = np.maximum(0.0, t - t_fire)
    gf = (t >= t_fire).astype(np.float64)

    f_beam = 68.0 + 1850.0 * np.exp(-tf / 0.032) + 260.0 * np.exp(-tf / 0.12)
    ph_beam = 2.0 * np.pi * np.cumsum(f_beam) / SR
    beam_body = (
        0.58 * np.sin(ph_beam)
        + 0.38 * np.sin(2.0 * ph_beam + 0.3)
        + 0.26 * np.sin(3.0 * ph_beam)
        + 0.16 * np.sin(5.0 * ph_beam)
    )
    beam_env = gf * np.minimum(1.0, tf / 0.0025) * np.exp(-tf / 0.26)
    L += lp(beam_body, 5500.0, 3.0) * beam_env * 0.68
    R += lp(beam_body, 5500.0, 3.0) * beam_env * 0.68

    f_kick = 35.0 + 95.0 * np.exp(-tf / 0.045)
    ph_kick = 2.0 * np.pi * np.cumsum(f_kick) / SR
    kick_env = gf * np.minimum(1.0, tf / 0.004) * np.exp(-tf / 0.36)
    kick = (0.82 * np.sin(ph_kick) + 0.28 * np.sin(2.0 * ph_kick)) * kick_env * 0.52
    L += kick
    R += kick

    for out in (L, R):
        crack = bp_norm(rng.standard_normal(n), 1100.0, 8800.0, 3.0)
        c_env = finite_window(t, t_fire, t_fire + 0.003, t_fire + 0.22, power=3.0)
        out += crack * c_env * 0.26

    # Stage C: Sustained Muscular Ion-Beam Roar (zero broadband noise after 1.25s)
    f_hum = 56.0 + 28.0 * np.exp(-tf / 0.38)
    ph_hum = 2.0 * np.pi * np.cumsum(f_hum) / SR
    hum_env = finite_window(t, t_fire, t_fire + 0.045, 1.55, power=2.4)
    jet_env = finite_window(t, t_fire, t_fire + 0.045, 1.25, power=2.8)
    for ch_idx, out in enumerate((L, R)):
        det = 1.0 if ch_idx == 0 else 1.007
        hum = (
            0.40 * np.sin(ph_hum * det)
            + 0.38 * np.sin(2.0 * ph_hum * det + 0.5)
            + 0.28 * np.sin(3.0 * ph_hum * det + 1.1)
            + 0.20 * np.sin(4.0 * ph_hum * det)
        )
        jet_mid = bp_norm(pink_noise(n, rng), 300.0, 1400.0, 3.0)
        jet_hi = bp_norm(pink_noise(n, rng), 1400.0, 3800.0, 3.0)
        jet_mod = 0.80 + 0.20 * np.sin(2.0 * np.pi * (13.0 + 1.5 * ch_idx) * tf)
        out += hum * 0.34 * hum_env + (jet_mid * 0.22 + jet_hi * 0.10) * jet_mod * jet_env

    # Stage D: Clean Barrel Metallic Ring-Down + Tight Coolant Steam Puff (0.28..1.18s)
    ring_env = finite_window(t, t_fire, t_fire + 0.025, 1.75, power=2.2)
    ring = (
        0.42 * np.sin(2.0 * np.pi * 178.0 * tf)
        + 0.38 * np.sin(2.0 * np.pi * 312.0 * tf) * np.exp(-tf / 0.42)
        + 0.24 * np.sin(2.0 * np.pi * 542.0 * tf) * np.exp(-tf / 0.28)
    ) * ring_env * 0.22
    L += ring
    R += ring * 0.94

    vent_env = finite_window(t, 0.28, 0.42, 1.18, power=2.6)
    for out in (L, R):
        steam = bp_norm(pink_noise(n, rng), 3000.0, 10500.0, 3.0)
        out += steam * vent_env * 0.095

    L = hp(L, 24.0, 2.0)
    R = hp(R, 24.0, 2.0)
    p995 = np.percentile(np.maximum(np.abs(L), np.abs(R)), 99.5) + 1e-12
    L *= 1.45 / p995
    R *= 1.45 / p995
    L, R = lookahead_limiter(L, R, ceiling=0.955, attack_ms=2.0, release_ms=65.0)
    return apply_clean_end_silence(L, R, t, fade_start=1.40, zero_at=1.88)


# ==============================================================================
# 2. IMPACT FRAME VACUUM TEAR (0.52s @ 48kHz Stereo 鈥?Zero Tail Noise)
# ==============================================================================
def synth_impact_tear():
    dur = 0.52
    n = int(SR * dur)
    t = np.linspace(0.0, dur, n, endpoint=False)
    rng = np.random.default_rng(20261221)
    u = t / dur

    snap = friedlander_pulse(t, 0.002, t_pos=0.0045, b=2.2) * 1.1
    snap_hi = bp_norm(rng.standard_normal(n), 1800.0, 13000.0, 2.0) * finite_window(t, 0.0, 0.003, 0.09, 2.5) * 0.35
    suction_env = finite_window(t, 0.01, 0.39, 0.48, 2.2)
    air_lo = bp_norm(pink_noise(n, rng), 140.0, 680.0, 2.0)
    air_hi = bp_norm(pink_noise(n, rng), 700.0, 3200.0, 2.0)
    suction = (air_lo * (1.0 - 0.55 * u) + air_hi * (0.35 + 0.85 * u)) * suction_env * 0.40

    buzz_raw = (
        0.55 * np.sin(2.0 * np.pi * 120.0 * t)
        + 0.42 * np.sin(2.0 * np.pi * 240.0 * t)
        + 0.30 * np.sin(2.0 * np.pi * 360.0 * t)
        + 0.25 * np.sin(2.0 * np.pi * 600.0 * t)
    )
    buzz = fft_bandpass(asym_saturate(buzz_raw * (1.0 + 0.55 * pink_noise(n, rng)), drive=2.6), 180.0, 3800.0, 2.0) * suction_env * 0.35
    sub_tense = np.sin(2.0 * np.pi * 46.0 * t) * (0.5 + 0.5 * u) * suction_env * 0.32

    L = snap + snap_hi + suction + buzz + sub_tense
    R = snap + snap_hi * 0.92 + bp_norm(pink_noise(n, rng), 700.0, 3200.0, 2.0) * (0.35 + 0.85 * u) * suction_env * 0.38 + buzz * 0.96 + sub_tense
    L = hp(L, 24.0, 2.0)
    R = hp(R, 24.0, 2.0)
    p99 = np.percentile(np.maximum(np.abs(L), np.abs(R)), 99.0) + 1e-12
    L *= 1.15 / p99
    R *= 1.15 / p99
    L, R = lookahead_limiter(L, R, ceiling=0.955, attack_ms=2.0, release_ms=45.0)
    return apply_clean_end_silence(L, R, t, fade_start=0.42, zero_at=0.495)


# ==============================================================================
# 3. MASSIVE EVA-STYLE EXPLOSION v3 (5.00s @ 48kHz Stereo 鈥?Pure Dark Tail)
# ==============================================================================
def synth_eva_cross_explosion():
    dur = 5.00
    n = int(SR * dur)
    t = np.linspace(0.0, dur, n, endpoint=False)
    rng = np.random.default_rng(2026)
    L = np.zeros(n)
    R = np.zeros(n)

    # 1. Clean Cinematic Sub-Bass Tectonic Drop (105 -> 29 Hz)
    f_sub = 29.0 + 76.0 * np.exp(-t / 0.16) + 18.0 * np.exp(-t / 0.85)
    ph_sub = 2.0 * np.pi * np.cumsum(f_sub) / SR
    sub_e = finite_window(t, 0.004, 0.08, 4.50, power=2.8)
    sub = (0.78 * np.sin(ph_sub) + 0.28 * np.sin(2.0 * ph_sub + 0.2)) * sub_e * 0.48
    L += sub
    R += sub

    # 2. Physical Multi-Shocklet Blast Wave & Thunder Core (220 discrete N-wave pressure wavelets)
    shock_L = np.zeros(n)
    shock_R = np.zeros(n)
    for _ in range(220):
        u = rng.random()
        t0 = 0.008 + 1.85 * (u ** 1.55)
        idx0 = int(t0 * SR)
        w_dur = 0.014 + 0.048 * (t0 / 1.85) + rng.uniform(0.0, 0.022)
        w_len = int(w_dur * SR)
        if idx0 + w_len >= n:
            continue
        wt = np.linspace(0.0, w_dur, w_len, endpoint=False)
        tau_p = w_dur * 0.28
        wavelet = np.sin(np.pi * wt / w_dur) * (1.0 - wt / tau_p) * np.exp(-1.9 * wt / tau_p)
        wavelet /= (np.max(np.abs(wavelet)) + 1e-12)
        amp = (0.12 + 0.12 * rng.random()) * np.exp(-t0 / 1.35)
        pan = rng.uniform(0.18, 0.82)
        itd = int(rng.uniform(-0.0018, 0.0018) * SR)
        idxR = int(np.clip(idx0 + itd, 0, n - w_len - 1))
        shock_L[idx0:idx0 + w_len] += wavelet * amp * np.cos(pan * np.pi * 0.5)
        shock_R[idxR:idxR + w_len] += wavelet * amp * np.sin(pan * np.pi * 0.5)

    shock_L, shock_R = lookahead_limiter(shock_L * 1.4, shock_R * 1.4, ceiling=0.85, attack_ms=3.0, release_ms=55.0)
    w_lo = finite_window(t, 0.0, 0.05, 3.60, 2.2)
    w_mid = finite_window(t, 0.0, 0.05, 2.70, 2.5)
    w_hi = finite_window(t, 0.0, 0.05, 1.85, 3.0)
    L += bp_norm(shock_L, 55.0, 280.0, 3.0) * 0.18 * w_lo + bp_norm(shock_L, 260.0, 1100.0, 3.0) * 0.15 * w_mid + bp_norm(shock_L, 1100.0, 3400.0, 3.0) * 0.065 * w_hi
    R += bp_norm(shock_R, 55.0, 280.0, 3.0) * 0.18 * w_lo + bp_norm(shock_R, 260.0, 1100.0, 3.0) * 0.15 * w_mid + bp_norm(shock_R, 1100.0, 3400.0, 3.0) * 0.065 * w_hi

    # 3. Clean Unclipped Warm Fireball Roar with Strict Atmospheric High-Frequency Absorption
    e_body = finite_window(t, 0.008, 0.18, 3.85, power=2.5)
    e_thun = finite_window(t, 0.012, 0.16, 2.75, power=2.8)
    e_air = finite_window(t, 0.020, 0.14, 1.65, power=3.2)
    for ch_idx, out in enumerate((L, R)):
        body = bp_norm(pink_noise(n, rng), 80.0, 260.0, 3.0)
        thunder = bp_norm(pink_noise(n, rng), 260.0, 1000.0, 3.0)
        air_r = bp_norm(pink_noise(n, rng), 1000.0, 3600.0, 3.0)

        ph1 = 0.0 if ch_idx == 0 else 2.1
        ph2 = 0.7 if ch_idx == 0 else 3.2
        billow = 0.76 + 0.14 * np.sin(2.0 * np.pi * 3.1 * t + ph1) + 0.10 * np.sin(2.0 * np.pi * 5.7 * t + ph2)

        out += body * billow * e_body * 0.25
        out += thunder * billow * e_thun * 0.30
        out += air_r * billow * e_air * 0.16

    # 4. Lush Oceanic Rolling Thunder Reflections (progressively darker)
    base_L, base_R = L.copy(), R.copy()
    taps = [
        (0.14, 0.25, 850.0),
        (0.31, 0.21, 520.0),
        (0.56, 0.18, 320.0),
        (0.92, 0.15, 200.0),
        (1.42, 0.11, 140.0),
        (2.05, 0.08, 100.0),
    ]
    for delay_s, gain, lpf_hz in taps:
        d = int(delay_s * SR)
        if d >= n:
            continue
        src_L = 0.72 * base_L[:n - d] + 0.28 * base_R[:n - d]
        src_R = 0.72 * base_R[:n - d] + 0.28 * base_L[:n - d]
        L[d:] += lp(src_L, lpf_hz, 3.0) * gain
        R[d:] += lp(src_R, lpf_hz, 3.0) * gain

    # Deep dark oceanic rumble tail ONLY (<125Hz, strictly zero by 4.68s)
    r_env = finite_window(t, 0.30, 0.95, 4.68, power=2.6)
    for ch_idx, out in enumerate((L, R)):
        rumble = bp_norm(pink_noise(n, rng), 26.0, 125.0, 3.0)
        roll = 0.78 + 0.22 * np.sin(2.0 * np.pi * (1.4 + 0.25 * ch_idx) * t + 0.8 * ch_idx)
        out += rumble * roll * r_env * 0.18

    L = hp(L, 22.0, 2.0)
    R = hp(R, 22.0, 2.0)
    p99 = np.percentile(np.maximum(np.abs(L), np.abs(R)), 99.0) + 1e-12
    L *= 2.35 / p99
    R *= 2.35 / p99
    L, R = lookahead_limiter(L, R, ceiling=0.955, attack_ms=4.0, release_ms=90.0)
    return apply_clean_end_silence(L, R, t, fade_start=3.60, zero_at=4.78)


def compute_band_energies(x):
    spec = np.abs(np.fft.rfft(x)) ** 2
    freqs = np.fft.rfftfreq(len(x), 1.0 / SR)
    total = np.sum(spec) + 1e-12
    bands = [
        ("Sub (20-80Hz)", 20, 80),
        ("Body (80-250Hz)", 80, 250),
        ("Thunder (250-1kHz)", 250, 1000),
        ("Crack (1-4kHz)", 1000, 4000),
        ("Air (4-16kHz)", 4000, 16000),
    ]
    return {name: 100.0 * float(np.sum(spec[(freqs >= f0) & (freqs < f1)])) / total for name, f0, f1 in bands}


def save_spectral_plot(named_signals, out_png):
    w, h = 1100, 680
    img = Image.new("RGB", (w, h), (16, 20, 26))
    draw = ImageDraw.Draw(img)
    row_h = h // len(named_signals)
    for idx, (title, x) in enumerate(named_signals):
        y0 = idx * row_h
        y_mid = y0 + row_h // 2
        draw.rectangle([10, y0 + 8, w - 10, y0 + row_h - 8], outline=(48, 60, 78))
        draw.text((22, y0 + 14), title, fill=(235, 242, 250))
        wf_x0, wf_x1 = 22, 560
        wf_w = wf_x1 - wf_x0
        step = max(1, len(x) // wf_w)
        amp_h = row_h // 2 - 28
        for px in range(wf_w):
            seg = x[px * step:(px + 1) * step]
            if len(seg) == 0:
                continue
            y_hi = int(y_mid - float(np.max(seg)) * amp_h)
            y_lo = int(y_mid - float(np.min(seg)) * amp_h)
            draw.line([(wf_x0 + px, y_hi), (wf_x0 + px, y_lo)], fill=(86, 204, 242))
        bands = compute_band_energies(x)
        bx, by = 590, y0 + 38
        colors = [(235, 87, 87), (242, 153, 74), (242, 201, 76), (111, 207, 151), (86, 204, 242)]
        for b_i, (b_name, pct) in enumerate(bands.items()):
            bar_w = int(min(100.0, pct) * 2.6)
            draw.text((bx, by), f"{b_name:20s} {pct:5.1f}%", fill=(200, 212, 224))
            draw.rectangle([bx + 195, by + 2, bx + 195 + bar_w, by + 13], fill=colors[b_i])
            by += 26
    img.save(out_png)


def write_audition_html(path):
    html = """<!doctype html>
<html lang="zh-CN">
<head>
<meta charset="utf-8" />
<title>Cation Cannon Acoustic Audition (48kHz Stereo v3)</title>
<style>
  body { background:#0f141a; color:#e8eef5; font-family:system-ui,sans-serif; max-width:960px; margin:28px auto; padding:0 16px; }
  .card { background:#18202a; border:1px solid #2b3848; border-radius:8px; padding:16px; margin-bottom:16px; }
  audio { width:100%; margin-top:8px; }
  img { width:100%; border-radius:6px; border:1px solid #2b3848; }
</style>
</head>
<body>
  <h2>闃崇瀛愮偖 48kHz 绔嬩綋澹版瘝甯︾骇闊虫晥璇曞惉锛坴3 鏃犲簳鍣増锛?/h2>
  <div class="card">
    <h3>1. 鍙戝皠闊虫晥 (cation_fire.wav 鈥?2.00s @ 48kHz Stereo)</h3>
    <p>85ms 楂樺帇鐢靛鍏呰兘 + 閽㈠埗鐐棭鍙屽搷閿佹 鈫?纾佽建/闃崇瀛愪富鐐皭娉㈢垎鍙?+ 鑸扮偖鑳歌厰鍙嶅啿 鈫?绂诲瓙鏉熺鑵斿拞鍝?鈫?閲戝睘鐐浣欓渿 + 闄愭椂鍐峰嵈钂告苯娉勫帇锛堟湯灏剧函闈欓煶锛?/p>
    <audio controls src="cation_fire.wav"></audio>
  </div>
  <div class="card">
    <h3>2. 鍐插嚮甯х┖闂存挄瑁?/ 鎶界湡绌洪煶鏁?(cation_impact_tear.wav 鈥?0.52s @ 48kHz Stereo)</h3>
    <p>楂樺帇浠嬭川鍑荤┛鐬€?+ 鍙嶅悜绌烘皵鎶藉惛 + 5000V 鍙樺帇鍣ㄧ數寮у樁楦ｏ紙鏈熬绾潤闊筹級</p>
    <audio controls src="cation_impact_tear.wav"></audio>
  </div>
  <div class="card">
    <h3>3. EVA 鍗佸瓧鍏夋煴澶х垎鐐?(cation_explosion.wav 鈥?5.00s @ 48kHz Stereo)</h3>
    <p>220 涓墿鐞嗗啿鍑绘尝寰厓 + 105鈫?9Hz 鍦板姩娆′綆棰戜笅娼?+ 鏃犲墛娉㈢伀鐞冨拞鍝?+ 6 绾ф捣闈㈠弽灏?+ 涓ユ牸澶ф皵楂橀鍚告敹婊氶浄灏鹃煶锛堟湯灏剧函闈欓煶锛?/p>
    <audio controls src="cation_explosion.wav"></audio>
  </div>
  <div class="card">
    <h3>娉㈠舰涓庝簲棰戞鑳介噺鍒嗗竷楠岃瘉</h3>
    <img src="cation_spectral_analysis.png" alt="Spectral Analysis" />
  </div>
</body>
</html>
"""
    with open(path, "w", encoding="utf-8") as f:
        f.write(html)


def main():
    fire_m = write_stereo_wav(os.path.join(OUT_DIR, "cation_fire.wav"), *synth_cation_fire())
    tear_m = write_stereo_wav(os.path.join(OUT_DIR, "cation_impact_tear.wav"), *synth_impact_tear())
    boom_m = write_stereo_wav(os.path.join(OUT_DIR, "cation_explosion.wav"), *synth_eva_cross_explosion())

    items = [
        ("1. cation_fire.wav (2.00s 48kHz Stereo)", fire_m),
        ("2. cation_impact_tear.wav (0.52s 48kHz Stereo)", tear_m),
        ("3. cation_explosion.wav (5.00s 48kHz Stereo)", boom_m),
    ]
    save_spectral_plot(items, os.path.join(OUT_DIR, "cation_spectral_analysis.png"))
    write_audition_html(os.path.join(OUT_DIR, "cation_audition.html"))

    for title, x in items:
        rms = float(np.sqrt(np.mean(x ** 2)))
        pk = float(np.max(np.abs(x)))
        tail_db = 20.0 * np.log10(float(np.sqrt(np.mean(x[-int(0.10 * SR):] ** 2))) + 1e-12)
        bands = compute_band_energies(x)
        band_str = ", ".join([f"{k}:{v:.1f}%" for k, v in bands.items()])
        print(f"{title} | Peak={pk:.3f} RMS={rms:.3f} Tail0.1s={tail_db:.1f}dBFS | {band_str}")


if __name__ == "__main__":
    main()

