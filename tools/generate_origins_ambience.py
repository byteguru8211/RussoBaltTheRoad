"""Generate the workshop ambience for the historical prologue.

Run: python tools/generate_origins_ambience.py
Writes Ogg Vorbis to unity-project/Assets/Resources/Audio/OriginsMusic/OriginsWorkshop.ogg
"""
from pathlib import Path
import subprocess
import wave

import numpy as np

ROOT = Path(__file__).resolve().parents[1]
OUT = ROOT / "unity-project" / "Assets" / "Resources" / "Audio" / "OriginsMusic"
SR = 44100
DURATION = 32.0
N = int(SR * DURATION)
rng = np.random.default_rng(1912)


def lowpass(signal, cutoff):
    alpha = 1.0 - np.exp(-2.0 * np.pi * cutoff / SR)
    out = np.empty_like(signal)
    state = 0.0
    for i, value in enumerate(signal):
        state += alpha * (value - state)
        out[i] = state
    return out


def highpass(signal, cutoff):
    return signal - lowpass(signal, cutoff)


def metal_ping(freq, duration, decay):
    n = int(duration * SR)
    t = np.arange(n) / SR
    env = np.exp(-t / decay)
    tone = (
        np.sin(2 * np.pi * freq * t)
        + 0.55 * np.sin(2 * np.pi * freq * 2.41 * t)
        + 0.32 * np.sin(2 * np.pi * freq * 3.77 * t)
        + 0.18 * np.sin(2 * np.pi * freq * 5.13 * t)
    )
    return tone * env


def add(buffer, start, sample, gain=1.0):
    i = int(start * SR)
    end = min(len(buffer), i + len(sample))
    if i >= len(buffer) or end <= i:
        return
    buffer[i:end] += sample[: end - i] * gain


def build():
    left = np.zeros(N)
    right = np.zeros(N)

    # Room tone: low brown noise plus a faint electrical hum.
    brown = np.cumsum(rng.normal(0.0, 1.0, N))
    brown -= lowpass(brown, 0.4)
    brown /= max(1e-6, np.max(np.abs(brown)))
    room = lowpass(brown, 220.0) * 0.10
    hum = np.sin(2 * np.pi * 50.0 * np.arange(N) / SR) * 0.006
    left += room + hum
    right += room * 0.96 + hum

    # Hammer blows on metal, spread across the loop.
    t = 0.9
    while t < DURATION - 1.0:
        freq = float(rng.uniform(900.0, 2600.0))
        ping = metal_ping(freq, 0.55, float(rng.uniform(0.07, 0.16)))
        pan = float(rng.uniform(-0.7, 0.7))
        gain = float(rng.uniform(0.08, 0.16))
        add(left, t, ping, gain * (1.0 - max(0.0, pan)))
        add(right, t, ping, gain * (1.0 + min(0.0, pan)))
        # A second, quieter strike right after the first reads as a hammer rebound.
        add(left, t + 0.11, ping, gain * 0.35 * (1.0 - max(0.0, pan)))
        add(right, t + 0.11, ping, gain * 0.35 * (1.0 + min(0.0, pan)))
        t += float(rng.uniform(1.4, 3.4))

    # Steam hiss bursts.
    t = 4.0
    while t < DURATION - 2.0:
        length = float(rng.uniform(1.2, 2.4))
        n = int(length * SR)
        noise = rng.normal(0.0, 1.0, n)
        hiss = highpass(lowpass(noise, 5200.0), 900.0)
        env = np.sin(np.linspace(0.0, np.pi, n)) ** 1.6
        hiss *= env / max(1e-6, np.max(np.abs(hiss)))
        pan = float(rng.uniform(-0.5, 0.5))
        add(left, t, hiss, 0.055 * (1.0 - max(0.0, pan)))
        add(right, t, hiss, 0.055 * (1.0 + min(0.0, pan)))
        t += float(rng.uniform(5.0, 9.0))

    # Distant machinery rumble.
    tt = np.arange(N) / SR
    rumble = np.sin(2 * np.pi * 62.0 * tt) * (0.5 + 0.5 * np.sin(2 * np.pi * 0.11 * tt))
    left += rumble * 0.012
    right += rumble * 0.010

    stereo = np.stack([left, right], axis=1)

    # Seamless loop: crossfade the tail into the head.
    fade = int(0.6 * SR)
    head = stereo[:fade].copy()
    tail = stereo[-fade:].copy()
    ramp = np.linspace(0.0, 1.0, fade)[:, None]
    stereo[:fade] = head * ramp + tail * (1.0 - ramp)
    stereo = stereo[:-fade]

    peak = float(np.max(np.abs(stereo))) or 1.0
    stereo *= 0.82 / peak
    return np.int16(np.clip(stereo, -1.0, 1.0) * 32767)


def main():
    import imageio_ffmpeg

    ffmpeg = imageio_ffmpeg.get_ffmpeg_exe()
    pcm = build()
    OUT.mkdir(parents=True, exist_ok=True)
    wav_path = OUT / "OriginsWorkshop.wav"
    ogg_path = OUT / "OriginsWorkshop.ogg"
    with wave.open(str(wav_path), "wb") as handle:
        handle.setnchannels(2)
        handle.setsampwidth(2)
        handle.setframerate(SR)
        handle.writeframes(pcm.tobytes())
    subprocess.run(
        [ffmpeg, "-hide_banner", "-loglevel", "error", "-y", "-i", str(wav_path),
         "-c:a", "libvorbis", "-q:a", "4", str(ogg_path)],
        check=True,
    )
    wav_path.unlink()
    print(f"Wrote {ogg_path} ({ogg_path.stat().st_size / 1024:.0f} KB)")


if __name__ == "__main__":
    main()
