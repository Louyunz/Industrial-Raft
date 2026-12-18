import os
import wave
import math
import numpy as np
from PIL import Image, ImageDraw, ImageFont

SR = 44100
OUT_DIR = r"C:\Users\77578\.gemini\antigravity\scratch\Industrial Raft\assets\audio\generated"
os.makedirs(OUT_DIR, exist_ok=True)


def write_wav_fixed_gain(path, samples, master_gain):
    """Apply a shared master gain with transparent ceiling limiter (>0.86) so steady-state RMS stays identical."""
    x = np.asarray(samples, dtype=np.float64) * master_gain
    lim_thresh = 0.86
    over = np.abs(x) > lim_thresh
    if np.any(over):
        sign = np.sign(x[over])
        excess = np.abs(x[over]) - lim_thresh
        x[over] = sign * (lim_thresh + (0.96 - lim_thresh) * np.tanh(excess / 0.25))
    pcm = np.clip(x * 32767.0, -32768, 32767).astype(np.int16)
    with wave.open(path, "wb") as wf:
        wf.setnchannels(1)
        wf.setsampwidth(2)
        wf.setframerate(SR)
        wf.writeframes(pcm.tobytes())
    return x


def fft_bandpass_periodic(sig, f_lo, f_hi, order=2.0):
    """Zero-phase periodic FFT bandpass filter (100% seamless for looping)."""
    n = len(sig)
    spec = np.fft.rfft(sig)
    freqs = np.fft.rfftfreq(n, 1.0 / SR)
    gain = np.ones_like(freqs)
    if f_lo > 0:
        gain *= 1.0 / (1.0 + (f_lo / np.maximum(freqs, 1e-6)) ** (2.0 * order))
    if f_hi > 0:
        gain *= 1.0 / (1.0 + (freqs / f_hi) ** (2.0 * order))
    gain[0] = 0.0
    return np.fft.irfft(spec * gain, n=n)


def periodic_pink_noise(n, rng):
    """Generates seamless periodic pink-ish noise via FFT shaping."""
    white = rng.standard_normal(n)
    spec = np.fft.rfft(white)
    freqs = np.fft.rfftfreq(n, 1.0 / SR)
    scale = 1.0 / np.maximum(freqs, 12.0) ** 0.55
    scale[0] = 0.0
    out = np.fft.irfft(spec * scale, n=n)
    out /= (np.std(out) + 1e-9)
    return out


def soft_saturate(x, drive=1.35):
    return np.tanh(x * drive) / np.tanh(drive)


def synth_hv_contactor(t, t0, rng, is_release=False):
    """
    Physically grounded High-Voltage Electromagnetic Contactor (pull-in / release):
    Based on EV/industrial HV contactor acoustic studies (Honda R&D Technical Review 33-1):
    - Dominated by heavily damped broadband structural impact of movable iron armature striking
      fixed iron core/yoke: primary energy in 150-700 Hz (~60-72% of energy).
    - Secondary crisp dry steel-on-steel mechanical clack in 780-2400 Hz (~20-30% of energy, 4-5.5ms decay).
    - Ultra-short (<2.0ms) copper-tungsten contact seating tick in 2500-6500 Hz (~5-10% of energy).
    - ZERO high-Q sinusoidal ringing modes (eliminates ceramic bowl / bell artifact completely).
    """
    n = len(t)
    out = np.zeros(n, dtype=np.float64)

    w1 = rng.standard_normal(n)
    w2 = rng.standard_normal(n)
    w3 = rng.standard_normal(n)

    iron_body = fft_bandpass_periodic(w1, 160.0, 680.0, order=2.2)
    iron_body /= (np.std(iron_body) + 1e-9)

    steel_clack = fft_bandpass_periodic(w2, 780.0, 2400.0, order=2.0)
    steel_clack /= (np.std(steel_clack) + 1e-9)

    contact_tick = fft_bandpass_periodic(w3, 2500.0, 6500.0, order=2.0)
    contact_tick /= (np.std(contact_tick) + 1e-9)

    if not is_release:
        # Stage 1 (t0): Movable copper-tungsten contact bridge meets fixed contacts (crisp dry tick)
        # Stage 2 (t0 + 9ms): Heavy laminated iron armature slams flush onto fixed iron core (clunk-clack)
        # Stage 3 (t0 + 18ms): Tiny damped housing settle
        events = [
            # (time, amp_iron, amp_clack, amp_tick, tau_iron, tau_clack, tau_tick, frame_hz, amp_frame)
            (t0,         0.20, 0.72, 0.65, 0.005, 0.0038, 0.0017, 260.0, 0.08),
            (t0 + 0.009, 0.96, 1.08, 0.60, 0.010, 0.0055, 0.0020, 205.0, 0.28),
            (t0 + 0.018, 0.26, 0.30, 0.16, 0.006, 0.0035, 0.0014, 190.0, 0.06),
        ]
    else:
        # Release: Spring-driven breakaway (dry mechanical snap + backstop hit at +7ms)
        events = [
            (t0,         0.62, 0.98, 0.62, 0.008, 0.0048, 0.0018, 240.0, 0.18),
            (t0 + 0.007, 0.42, 0.62, 0.34, 0.007, 0.0040, 0.0015, 215.0, 0.12),
        ]

    for hit_t, a_ir, a_cl, a_tk, t_ir, t_cl, t_tk, f_fr, a_fr in events:
        dt = np.maximum(t - hit_t, 0.0)
        mask = (t >= hit_t).astype(np.float64)
        atk = 1.0 - np.exp(-dt / 0.00035)
        chassis = a_fr * np.sin(2.0 * np.pi * f_fr * dt) * np.exp(-dt / 0.0065)
        hit = (
            a_ir * iron_body * np.exp(-dt / t_ir)
            + a_cl * steel_clack * np.exp(-dt / t_cl)
            + a_tk * contact_tick * np.exp(-dt / t_tk)
            + chassis
        )
        out += mask * atk * hit

    if not is_release:
        dt_h = np.maximum(t - (t0 + 0.009), 0.0)
        m_h = (t >= (t0 + 0.009)).astype(np.float64)
        hum_env = m_h * (1.0 - np.exp(-dt_h / 0.015)) * np.exp(-dt_h / 0.20)
        out += 0.12 * hum_env * (np.sin(2.0 * np.pi * 100.0 * dt_h) + 0.45 * np.sin(2.0 * np.pi * 200.0 * dt_h))

    out = fft_bandpass_periodic(out, 65.0, 7200.0, order=2.0)
    return soft_saturate(out, drive=1.20)


def render_engine_body(
    t,
    rpm,
    blade_phase_rad,
    splash_env,
    water_level,
    motor_level,
    gear_level,
    rng,
    motor_env=None,
    inrush_mod=None,
    whine_sig=None,
    is_loop=False,
):
    """
    UNIFIED engine physical synthesis pipeline shared identically by Start, Loop, and Stop.
    Uses 1.0 Hz twin-motor detune (4 exact cycles in 4.0s loop) so every 0.40-0.50s seam window
    has consistent RMS power without slow constructive/destructive phase-beating drift.
    """
    n = len(t)
    f0 = 56.0  # Rated traction motor fundamental (56 Hz = 224 cycles in 4.0s)

    if motor_env is None:
        motor_env = np.ones(n, dtype=np.float64)
    if inrush_mod is None:
        inrush_mod = np.ones(n, dtype=np.float64)

    # 1.0 Hz subtle detune between left/right twin motors (exact integer cycles in 4.0s, averages evenly across 0.5s seams)
    detune_hz = 1.0

    if is_loop:
        ph_base = 2.0 * np.pi * f0 * t + 0.08 * np.sin(blade_phase_rad)
        ph_m2 = 2.0 * np.pi * (f0 + detune_hz) * t + 0.5 * np.pi
        ph_g1 = 2.0 * np.pi * 112.0 * t + 0.20 * np.sin(blade_phase_rad)
        ph_g2 = 2.0 * np.pi * 224.0 * t + 0.50
        ph_g3 = 2.0 * np.pi * 336.0 * t + 1.20
        ph_clatter = 2.0 * np.pi * 10.0 * t
        beat_mod = 1.0 + 0.03 * np.sin(2.0 * np.pi * 1.0 * t)
    else:
        f_inst = 14.0 + (f0 - 14.0) * rpm
        ph_base = 2.0 * np.pi * np.cumsum(f_inst) / SR + 0.08 * rpm * np.sin(blade_phase_rad)
        ph_m2 = 2.0 * np.pi * np.cumsum(f_inst + detune_hz * rpm) / SR + 0.5 * np.pi
        f_gear = 28.0 + (112.0 - 28.0) * rpm
        ph_g1 = 2.0 * np.pi * np.cumsum(f_gear) / SR + 0.20 * rpm * np.sin(blade_phase_rad)
        ph_g2 = 2.0 * np.pi * np.cumsum(2.0 * f_gear) / SR + 0.50
        ph_g3 = 2.0 * np.pi * np.cumsum(3.0 * f_gear) / SR + 1.20
        ph_clatter = 2.0 * np.pi * np.cumsum(10.0 * rpm) / SR
        beat_mod = 1.0 + 0.03 * rpm * np.sin(2.0 * np.pi * 1.0 * t)

    load_mod = 1.0 + (0.08 * np.sin(blade_phase_rad) + 0.03 * np.sin(2.0 * blade_phase_rad + 0.6)) * rpm

    # 1. Twin Heavy Electric Traction Motors
    motor_core = (
        0.52 * np.sin(ph_base)
        + 0.28 * np.sin(2.0 * ph_base + 0.3)
        + 0.14 * np.sin(3.0 * ph_base + 1.1)
        + 0.07 * np.sin(4.0 * ph_base + 0.7)
        + 0.05 * np.sin(5.0 * ph_base + 2.0)
        + 0.03 * np.sin(6.0 * ph_base + 0.4)
        + 0.22 * np.sin(ph_m2)
        + 0.11 * np.sin(2.0 * ph_m2 + 0.9)
        + 0.05 * np.sin(5.0 * ph_m2)
    ) * motor_env * inrush_mod

    brush_noise = fft_bandpass_periodic(periodic_pink_noise(n, rng), 320.0, 920.0, order=2.5) * (rpm ** 0.85)
    motor_in = motor_core * 0.72 + brush_noise * 0.08
    if whine_sig is not None:
        motor_in = motor_in + whine_sig
    motor = soft_saturate(motor_in, drive=1.35) * load_mod * beat_mod

    # 2. Meshed Bull Gear (18T) & Pinion (10T) Mechanical Whir
    gear_mod = 0.78 + 0.22 * np.sin(2.0 * blade_phase_rad + 0.4) * rpm
    gear_tone = 0.40 * np.sin(ph_g1) + 0.26 * np.sin(ph_g2) + 0.14 * np.sin(ph_g3)
    gear_grit = fft_bandpass_periodic(periodic_pink_noise(n, rng), 450.0, 1600.0, order=2.0)
    clatter_env = (0.5 + 0.5 * np.sin(ph_clatter)) ** 2.0
    gear = (gear_tone * 0.45 + gear_grit * (0.38 + 0.25 * clatter_env)) * gear_mod * (rpm ** 0.85)
    gear = fft_bandpass_periodic(gear, 85.0, 1800.0, order=2.0)

    # 3. Central Wooden Paddlewheel Water Churning
    water_body = fft_bandpass_periodic(periodic_pink_noise(n, rng), 140.0, 680.0, order=2.0)
    water_foam = fft_bandpass_periodic(periodic_pink_noise(n, rng), 900.0, 3200.0, order=2.0)
    wood_thump = fft_bandpass_periodic(periodic_pink_noise(n, rng), 90.0, 210.0, order=2.5)
    water = (0.28 * rpm + 0.85 * splash_env) * (0.76 * water_body + 0.24 * water_foam)
    water += 0.32 * (splash_env ** 1.6) * wood_thump

    mix = motor_level * motor + gear_level * gear + water_level * water
    mix = fft_bandpass_periodic(mix, 34.0, 4200.0, order=2.0)
    return soft_saturate(mix, drive=1.18)


def synth_loop(duration=4.0, water_level=0.38, motor_level=0.50, gear_level=0.22, seed=42):
    rng = np.random.default_rng(seed)
    n = int(round(SR * duration))
    t = np.arange(n, dtype=np.float64) / SR
    rpm = np.ones(n, dtype=np.float64)

    blade_hz = 10.0 / duration  # 2.5 Hz exact (10 splashes in 4.0s, 0.40s per blade)
    blade_phase_rad = 2.0 * np.pi * blade_hz * t

    splash_env = np.zeros(n, dtype=np.float64)
    num_hits = int(round(blade_hz * duration))
    for k in range(num_hits):
        hit_t = (k / blade_hz) + rng.uniform(-0.008, 0.008)
        dt = (t - hit_t) % duration
        env = (1.0 - np.exp(-dt / 0.018)) * np.exp(-dt / 0.165)
        splash_env += rng.uniform(0.92, 1.06) * env

    return render_engine_body(
        t, rpm, blade_phase_rad, splash_env,
        water_level, motor_level, gear_level, rng, is_loop=True
    )


def synth_startup(duration=5.6, water_level=0.38, motor_level=0.50, gear_level=0.22, seed=101):
    """
    5.60s Startup:
    - t=0.03s: HV electromagnetic contactor pull-in (heavily damped iron-on-iron impact)
    - t=0.10s..4.95s: Heavy S-curve spool-up from 0.0 -> 1.0 RPM
    - t=4.95s..5.60s: 0.65s pure steady-state rpm=1.0 plateau for invisible equal-power crossfade into Loop
    """
    rng = np.random.default_rng(seed)
    n = int(round(SR * duration))
    t = np.arange(n, dtype=np.float64) / SR

    contactor = synth_hv_contactor(t, 0.03, rng, is_release=False)

    u = np.clip((t - 0.10) / 4.85, 0.0, 1.0)
    rpm = u * u * (3.0 - 2.0 * u)

    motor_env = np.clip((t - 0.06) / 0.45, 0.0, 1.0)
    inrush_mod = 1.0 + 0.24 * np.exp(-((t - 0.85) / 0.55) ** 2)

    f_whine = 95.0 + 245.0 * (rpm ** 0.85)
    ph_whine = 2.0 * np.pi * np.cumsum(f_whine) / SR
    whine_env = np.sin(np.pi * np.clip((t - 0.15) / 4.60, 0.0, 1.0)) * 0.07
    whine_sig = whine_env * np.sin(ph_whine)

    blade_phase_cycles = np.cumsum(2.5 * rpm) / SR
    blade_phase_rad = 2.0 * np.pi * blade_phase_cycles

    splash_env = np.zeros(n, dtype=np.float64)
    total_blades = int(math.floor(blade_phase_cycles[-1]))
    for k in range(1, total_blades + 1):
        idx = int(np.searchsorted(blade_phase_cycles, k - 0.35))
        if idx >= n:
            break
        st = t[idx]
        sa = 0.42 + 0.58 * rpm[idx]
        dt = np.maximum(t - st, 0.0)
        m = (t >= st).astype(np.float64)
        splash_env += m * sa * (1.0 - np.exp(-dt / 0.018)) * np.exp(-dt / 0.165)

    body = render_engine_body(
        t, rpm, blade_phase_rad, splash_env,
        water_level, motor_level, gear_level, rng,
        motor_env=motor_env, inrush_mod=inrush_mod, whine_sig=whine_sig, is_loop=False
    )

    declick_end = np.clip((duration - t) / 0.015, 0.0, 1.0)
    return (0.64 * contactor + body) * declick_end


def synth_stop(duration=4.8, water_level=0.38, motor_level=0.50, gear_level=0.22, seed=202):
    """
    4.80s Shutdown (snappy tactile response):
    - t=0.00s..0.11s: 110ms steady-state rpm=1.0 lead-in for invisible 95ms equal-power crossfade out of Loop
    - t=0.11s: HV electromagnetic contactor trips open immediately (crisp dry mechanical release)
    - t=0.12s..4.55s: Heavy 4.43s inertia coast-down from 1.0 -> 0.0 RPM
    """
    rng = np.random.default_rng(seed)
    n = int(round(SR * duration))
    t = np.arange(n, dtype=np.float64) / SR

    contactor = synth_hv_contactor(t, 0.11, rng, is_release=True)

    u = np.clip((t - 0.12) / 4.43, 0.0, 1.0)
    rpm = (1.0 - u) ** 1.70
    motor_env = np.where(t < 0.12, 1.0, (1.0 - u) ** 1.15)

    blade_phase_cycles = np.cumsum(2.5 * rpm) / SR
    blade_phase_rad = 2.0 * np.pi * blade_phase_cycles

    splash_env = np.zeros(n, dtype=np.float64)
    hit_times = [0.02]
    total_blades = int(math.floor(blade_phase_cycles[-1]))
    for k in range(1, total_blades + 1):
        idx = int(np.searchsorted(blade_phase_cycles, k + 0.05))
        if idx >= n:
            break
        if t[idx] > 0.25:
            hit_times.append(t[idx])

    for st in hit_times:
        idx = min(int(st * SR), n - 1)
        sa = 0.98 * (rpm[idx] ** 0.85)
        dt = np.maximum(t - st, 0.0)
        m = (t >= st).astype(np.float64)
        splash_env += m * sa * (1.0 - np.exp(-dt / 0.018)) * np.exp(-dt / 0.165)

    body = render_engine_body(
        t, rpm, blade_phase_rad, splash_env,
        water_level, motor_level, gear_level, rng,
        motor_env=motor_env, is_loop=False
    )

    declick_start = np.clip(t / 0.012, 0.0, 1.0)
    fade_out = np.clip((duration - t) / 0.35, 0.0, 1.0)
    return (0.62 * contactor + body * declick_start) * fade_out


def rms_db(x):
    return 20.0 * math.log10(float(np.sqrt(np.mean(x ** 2))) + 1e-12)


def spectral_centroid(x):
    spec = np.abs(np.fft.rfft(x * np.hanning(len(x))))
    freqs = np.fft.rfftfreq(len(x), 1.0 / SR)
    return float(np.sum(freqs * spec) / (np.sum(spec) + 1e-12))


def concat_equal_power(start_sig, loop_sig, stop_sig, xf1=0.45, xf2=0.35):
    """Concatenate Start -> Loop -> Stop using exact equal-power (cos/sin) crossfades."""
    n1 = int(round(xf1 * SR))
    n2 = int(round(xf2 * SR))
    w1 = np.linspace(0.0, 0.5 * np.pi, n1)
    w2 = np.linspace(0.0, 0.5 * np.pi, n2)

    s1_head = start_sig[:-n1]
    s1_mid = start_sig[-n1:] * np.cos(w1) + loop_sig[:n1] * np.sin(w1)
    s_loop_mid = loop_sig[n1:-n2]
    s2_mid = loop_sig[-n2:] * np.cos(w2) + stop_sig[:n2] * np.sin(w2)
    s2_tail = stop_sig[n2:]

    full = np.concatenate([s1_head, s1_mid, s_loop_mid, s2_mid, s2_tail])
    return (
        full,
        (len(s1_head) / SR, (len(s1_head) + n1) / SR),
        ((len(s1_head) + n1 + len(s_loop_mid)) / SR, (len(s1_head) + n1 + len(s_loop_mid) + n2) / SR),
    )


def inferno_lut():
    pts = np.array([
        [0.00, 12, 16, 26],
        [0.20, 46, 18, 86],
        [0.45, 136, 34, 106],
        [0.70, 218, 82, 52],
        [0.88, 250, 168, 38],
        [1.00, 252, 248, 178],
    ], dtype=np.float64)
    x = np.linspace(0.0, 1.0, 256)
    lut = np.zeros((256, 3), dtype=np.uint8)
    for c in range(3):
        lut[:, c] = np.clip(np.interp(x, pts[:, 0], pts[:, c + 1]), 0, 255).astype(np.uint8)
    return lut


def render_diagnostic_chart(full, start_sig, xf1_span, xf2_span, out_path, metrics_text):
    W, H = 1400, 1020
    img = Image.new("RGB", (W, H), (14, 20, 28))
    draw = ImageDraw.Draw(img)

    try:
        font_title = ImageFont.truetype("msyhbd.ttc", 20)
        font_sub = ImageFont.truetype("msyh.ttc", 14)
        font_sm = ImageFont.truetype("consola.ttf", 12)
    except Exception:
        font_title = ImageFont.load_default()
        font_sub = ImageFont.load_default()
        font_sm = ImageFont.load_default()

    draw.text((24, 14), "Industrial Raft — 电动引擎音效 v3 声学与衔接诊断报告 (方案 A: Start → Loop → Stop)", fill=(76, 201, 204), font=font_title)
    draw.text((24, 44), metrics_text, fill=(180, 205, 224), font=font_sub)

    pad_l, pad_r = 76, 28
    plot_w = W - pad_l - pad_r
    total_dur = len(full) / SR

    def t_to_x(sec):
        return int(pad_l + (sec / total_dur) * plot_w)

    def draw_seam_bands(y0, y1):
        for span, col in [(xf1_span, (240, 184, 64)), (xf2_span, (240, 110, 88))]:
            x0, x1 = t_to_x(span[0]), t_to_x(span[1])
            draw.rectangle([x0, y0, x1, y1], fill=(38, 46, 56))
            draw.line([(x0, y0), (x0, y1)], fill=col, width=1)
            draw.line([(x1, y0), (x1, y1)], fill=col, width=1)

    # Panel 1: Full Concatenated Waveform
    p1_y0, p1_y1 = 80, 240
    draw.rectangle([pad_l, p1_y0, W - pad_r, p1_y1], fill=(20, 28, 38), outline=(52, 70, 88))
    draw_seam_bands(p1_y0 + 1, p1_y1 - 1)
    mid_y = (p1_y0 + p1_y1) // 2
    draw.line([(pad_l, mid_y), (W - pad_r, mid_y)], fill=(45, 62, 78), width=1)
    samples_per_px = max(1, len(full) // plot_w)
    for px in range(plot_w):
        seg = full[px * samples_per_px : (px + 1) * samples_per_px]
        if len(seg) == 0:
            continue
        hi = mid_y - int(np.max(seg) * (p1_y1 - p1_y0) * 0.45)
        lo = mid_y - int(np.min(seg) * (p1_y1 - p1_y0) * 0.45)
        draw.line([(pad_l + px, hi), (pad_l + px, lo)], fill=(76, 201, 204), width=1)
    draw.text((pad_l + 8, p1_y0 + 6), "1. 完整衔接波形 (Start 5.6s → Loop 4.0s → Stop 4.8s, Equal-Power Crossfade)", fill=(230, 238, 245), font=font_sub)
    draw.text((t_to_x(xf1_span[0]) - 16, p1_y0 + 26), "Start→Loop", fill=(240, 184, 64), font=font_sm)
    draw.text((t_to_x(xf2_span[0]) - 16, p1_y0 + 26), "Loop→Stop", fill=(240, 110, 88), font=font_sm)
    draw.text((16, mid_y - 6), "0.0", fill=(140, 160, 180), font=font_sm)

    # Panel 2: Short-time RMS Loudness (dBFS)
    p2_y0, p2_y1 = 262, 430
    draw.rectangle([pad_l, p2_y0, W - pad_r, p2_y1], fill=(20, 28, 38), outline=(52, 70, 88))
    draw_seam_bands(p2_y0 + 1, p2_y1 - 1)
    win = int(0.16 * SR)
    hop = max(1, len(full) // plot_w)
    db_min, db_max = -42.0, -4.0
    for db_tick in [-10, -15, -20, -30, -40]:
        yy = int(p2_y1 - ((db_tick - db_min) / (db_max - db_min)) * (p2_y1 - p2_y0))
        draw.line([(pad_l, yy), (W - pad_r, yy)], fill=(36, 48, 62), width=1)
        draw.text((14, yy - 6), f"{db_tick:3d} dB", fill=(140, 160, 180), font=font_sm)

    pts_rms = []
    for px in range(plot_w):
        c = px * hop
        s0 = max(0, c - win // 2)
        s1 = min(len(full), c + win // 2)
        db = max(db_min, min(db_max, rms_db(full[s0:s1])))
        yy = int(p2_y1 - ((db - db_min) / (db_max - db_min)) * (p2_y1 - p2_y0))
        pts_rms.append((pad_l + px, yy))
    draw.line(pts_rms, fill=(103, 232, 192), width=2)
    draw.text((pad_l + 8, p2_y0 + 6), "2. 短时响度包络 RMS (dBFS, 160ms 滑窗) — 观察衔接点处是否平滑无阶跃", fill=(230, 238, 245), font=font_sub)

    # Panel 3: Full STFT Spectrogram (0 - 3200 Hz)
    p3_y0, p3_y1 = 452, 710
    spec_h = p3_y1 - p3_y0
    n_fft = 2048
    max_hz = 3200.0
    freqs = np.fft.rfftfreq(n_fft, 1.0 / SR)
    max_bin = int(np.searchsorted(freqs, max_hz))
    hann = np.hanning(n_fft)

    spec_mat = np.zeros((max_bin, plot_w), dtype=np.float64)
    for col in range(plot_w):
        center = int((col / plot_w) * len(full))
        s0 = max(0, center - n_fft // 2)
        seg = full[s0 : s0 + n_fft]
        if len(seg) < n_fft:
            seg = np.pad(seg, (0, n_fft - len(seg)))
        mag = np.abs(np.fft.rfft(seg * hann))[:max_bin]
        spec_mat[:, col] = 20.0 * np.log10(mag / (n_fft * 0.5) + 1e-7)

    norm_spec = np.clip((spec_mat - (-78.0)) / 60.0, 0.0, 1.0)
    lut = inferno_lut()
    rgb_spec = lut[(norm_spec[::-1, :] * 255).astype(np.uint8)]
    spec_img = Image.fromarray(rgb_spec, mode="RGB").resize((plot_w, spec_h), Image.BILINEAR)
    img.paste(spec_img, (pad_l, p3_y0))
    draw.rectangle([pad_l, p3_y0, W - pad_r, p3_y1], outline=(52, 70, 88))
    for span, col in [(xf1_span, (240, 184, 64)), (xf2_span, (240, 110, 88))]:
        xm = t_to_x(0.5 * (span[0] + span[1]))
        for y_dash in range(p3_y0, p3_y1, 10):
            draw.line([(xm, y_dash), (xm, min(p3_y1, y_dash + 5))], fill=col, width=1)
    for hz_tick in [0, 500, 1000, 1500, 2000, 2500, 3000]:
        yy = int(p3_y1 - (hz_tick / max_hz) * spec_h)
        draw.text((14, yy - 6), f"{hz_tick:4d}Hz", fill=(140, 160, 180), font=font_sm)
    for sec_tick in range(0, int(total_dur) + 1):
        xx = t_to_x(sec_tick)
        draw.text((xx - 8, p3_y1 + 4), f"{sec_tick}s", fill=(140, 160, 180), font=font_sm)
    draw.text((pad_l + 8, p3_y0 + 6), "3. 全程 STFT 语谱图 (0–3200 Hz) — 验证谐波斜坡、横纹连续性与无频谱断层", fill=(245, 248, 250), font=font_sub)

    # Panel 4: HV Contactor Zoom (Left: 25-90ms waveform, Right: 0-5000Hz PSD)
    p4_y0, p4_y1 = 746, 985
    mid_x = pad_l + plot_w // 2 - 14
    r_x0 = mid_x + 36

    draw.rectangle([pad_l, p4_y0, mid_x, p4_y1], fill=(20, 28, 38), outline=(52, 70, 88))
    c_seg = start_sig[int(0.025 * SR) : int(0.090 * SR)]
    lw = mid_x - pad_l
    c_mid = (p4_y0 + p4_y1) // 2
    draw.line([(pad_l, c_mid), (mid_x, c_mid)], fill=(45, 62, 78), width=1)
    pts_c = []
    for px in range(lw):
        idx = int((px / lw) * (len(c_seg) - 1))
        yy = c_mid - int(c_seg[idx] * (p4_y1 - p4_y0) * 0.44)
        pts_c.append((pad_l + px, yy))
    draw.line(pts_c, fill=(240, 184, 64), width=1)
    draw.text((pad_l + 8, p4_y0 + 6), "4A. 高压继电器吸合瞬态波形 (25ms–90ms, 含双级铁芯撞击)", fill=(230, 238, 245), font=font_sub)

    draw.rectangle([r_x0, p4_y0, W - pad_r, p4_y1], fill=(20, 28, 38), outline=(52, 70, 88))
    rw = (W - pad_r) - r_x0
    n_c = len(c_seg)
    c_spec = np.abs(np.fft.rfft(c_seg * np.hanning(n_c)))
    c_freqs = np.fft.rfftfreq(n_c, 1.0 / SR)
    c_db = 20.0 * np.log10(c_spec / (np.max(c_spec) + 1e-12) + 1e-6)
    x_150 = r_x0 + int((150.0 / 5000.0) * rw)
    x_700 = r_x0 + int((700.0 / 5000.0) * rw)
    draw.rectangle([x_150, p4_y0 + 1, x_700, p4_y1 - 1], fill=(35, 52, 46))
    draw.text((x_150 + 4, p4_y0 + 28), "150-700Hz\n铁芯主能带", fill=(103, 232, 192), font=font_sm)

    pts_p = []
    for px in range(rw):
        f_q = (px / rw) * 5000.0
        val = max(-50.0, min(0.0, float(np.interp(f_q, c_freqs, c_db))))
        yy = int(p4_y1 - ((val + 50.0) / 50.0) * (p4_y1 - p4_y0 - 26) - 6)
        pts_p.append((r_x0 + px, yy))
    draw.line(pts_p, fill=(76, 201, 204), width=2)
    for f_lbl in [0, 1000, 2000, 3000, 4000, 5000]:
        xx = r_x0 + int((f_lbl / 5000.0) * rw)
        draw.text((xx - 14, p4_y1 + 4), f"{f_lbl}Hz", fill=(140, 160, 180), font=font_sm)
    draw.text((r_x0 + 8, p4_y0 + 6), "4B. 继电器瞬态频谱 (0–5000Hz 相对 dB) — 宽带阻尼，无尖锐敲碗峰", fill=(230, 238, 245), font=font_sub)

    img.save(out_path)
    print(f"[AudioGen] Saved diagnostic chart -> {os.path.basename(out_path)}")


def build_variant(prefix, suffix, water_level, motor_level, gear_level, seeds, plot_chart=False):
    s_raw = synth_startup(5.6, water_level, motor_level, gear_level, seed=seeds[0])
    l_raw = synth_loop(4.0, water_level, motor_level, gear_level, seed=seeds[1])
    e_raw = synth_stop(4.8, water_level, motor_level, gear_level, seed=seeds[2])

    # Shared master gain computed ONLY from Loop so steady-state RMS is locked to -14.5 dBFS across all 3 clips!
    target_rms = 10.0 ** (-14.5 / 20.0)
    loop_rms_raw = float(np.sqrt(np.mean(l_raw ** 2))) + 1e-12
    master_gain = target_rms / loop_rms_raw

    s_out = write_wav_fixed_gain(os.path.join(OUT_DIR, f"{prefix}_start_{suffix}.wav"), s_raw, master_gain)
    l_out = write_wav_fixed_gain(os.path.join(OUT_DIR, f"{prefix}_loop_{suffix}.wav"), l_raw, master_gain)
    e_out = write_wav_fixed_gain(os.path.join(OUT_DIR, f"{prefix}_stop_{suffix}.wav"), e_raw, master_gain)

    # Quantitative continuity diagnostics over exact 1-blade-cycle (0.40s) steady-state seam windows
    s_tail = s_out[int(5.10 * SR) : int(5.50 * SR)]
    e_head = e_out[int(0.02 * SR) : int(0.38 * SR)]

    rms_s_tail = rms_db(s_tail)
    rms_l_all = rms_db(l_out)
    rms_e_head = rms_db(e_head)
    sc_s = spectral_centroid(s_tail)
    sc_l = spectral_centroid(l_out)
    sc_e = spectral_centroid(e_head)
    wrap_delta = abs(float(l_out[-1] - l_out[0]))
    avg_step = float(np.mean(np.abs(np.diff(l_out))))

    c_win = s_out[int(0.025 * SR) : int(0.085 * SR)]
    c_spec = np.abs(np.fft.rfft(c_win * np.hanning(len(c_win)))) ** 2
    c_freqs = np.fft.rfftfreq(len(c_win), 1.0 / SR)
    tot_e = float(np.sum(c_spec)) + 1e-12
    e_100_700 = float(np.sum(c_spec[(c_freqs >= 100) & (c_freqs <= 700)])) / tot_e * 100.0
    e_700_2500 = float(np.sum(c_spec[(c_freqs > 700) & (c_freqs <= 2500)])) / tot_e * 100.0
    e_2500_up = float(np.sum(c_spec[c_freqs > 2500])) / tot_e * 100.0

    print(f"\n=== Variant {prefix} ({suffix}) Continuity & Acoustic Report ===")
    print(f"  Start Tail RMS (5.10-5.50s): {rms_s_tail:.2f} dBFS | Spectral Centroid: {sc_s:.1f} Hz")
    print(f"  Loop Full  RMS (0.00-4.00s): {rms_l_all:.2f} dBFS | Spectral Centroid: {sc_l:.1f} Hz")
    print(f"  Stop Head  RMS (0.02-0.38s): {rms_e_head:.2f} dBFS | Spectral Centroid: {sc_e:.1f} Hz")
    print(f"  Delta RMS Start->Loop: {abs(rms_s_tail - rms_l_all):.2f} dB | Loop->Stop: {abs(rms_l_all - rms_e_head):.2f} dB")
    print(f"  Loop Wrap Step |x[-1]-x[0]|: {wrap_delta:.6f} (avg sample step: {avg_step:.6f})")
    print(f"  HV Contactor Band Energy: 100-700Hz={e_100_700:.1f}%, 700-2500Hz={e_700_2500:.1f}%, >2500Hz={e_2500_up:.1f}%")

    if plot_chart:
        full, xf1_span, xf2_span = concat_equal_power(s_out, l_out, e_out, xf1=0.45, xf2=0.35)
        metrics_text = (
            f"Start尾RMS: {rms_s_tail:.2f} dBFS | Loop RMS: {rms_l_all:.2f} dBFS | Stop头RMS: {rms_e_head:.2f} dBFS "
            f"(衔接误差 Δ={abs(rms_s_tail - rms_l_all):.2f} dB / {abs(rms_l_all - rms_e_head):.2f} dB) | "
            f"继电器能带 100-700Hz={e_100_700:.0f}% / 700-2500Hz={e_700_2500:.0f}%"
        )
        render_diagnostic_chart(full, s_out, xf1_span, xf2_span, os.path.join(OUT_DIR, "spectral_analysis.png"), metrics_text)


if __name__ == "__main__":
    build_variant("A", "nautical", water_level=0.38, motor_level=0.50, gear_level=0.22, seeds=(101, 42, 202), plot_chart=True)
    build_variant("B", "heavy_electric", water_level=0.18, motor_level=0.62, gear_level=0.30, seeds=(105, 46, 206), plot_chart=False)
