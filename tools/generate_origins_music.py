"""Generate the historical intro cinematic soundtrack: driving, inspiring, 1912 racing feel.

Run: python tools/generate_origins_music.py
Writes Ogg Vorbis to unity-project/Assets/Resources/Audio/OriginsMusic/OriginsIntro.ogg
"""
from pathlib import Path
import subprocess
import wave

import numpy as np
from scipy import signal

ROOT = Path(__file__).resolve().parents[1]
OUT = ROOT / "unity-project" / "Assets" / "Resources" / "Audio" / "OriginsMusic"
SR = 44100
BPM = 132
BEAT = 60.0 / BPM
BAR = BEAT * 4.0
BARS = 40
TOTAL = BARS * BAR + 2.0

TABLES = {}


def midi_hz(note):
    return 440.0 * 2.0 ** ((note - 69) / 12.0)


def wave_table(kind, freq, harmonics):
    key = (kind, round(freq, 2), harmonics)
    table = TABLES.get(key)
    if table is not None:
        return table
    size = 4096
    t = np.arange(size) / size
    out = np.zeros(size)
    nyquist = SR * 0.45
    for h in range(1, harmonics + 1):
        tone = freq * h
        if tone > nyquist:
            break
        if kind == "square" and h % 2 == 0:
            continue
        if kind == "tri":
            out += ((-1) ** ((h - 1) // 2)) * np.sin(2 * np.pi * h * t) / (h * h)
        else:
            out += np.sin(2 * np.pi * h * t) / h
    peak = float(np.max(np.abs(out))) or 1.0
    table = out / peak
    TABLES[key] = table
    return table


def synth_note(freq, duration, kind="saw", harmonics=12, tau=None, attack=0.004,
               release=0.05, detune=0.0):
    n = int(duration * SR)
    if n < 4:
        return np.zeros(0)
    t = np.arange(n) / SR
    table = wave_table(kind, freq, harmonics)
    grid = np.arange(len(table))
    index = (freq * t % 1.0) * len(table)
    out = np.interp(index, grid, table, period=len(table))
    if detune:
        index2 = (freq * (1.0 + detune) * t % 1.0) * len(table)
        out = 0.55 * out + 0.45 * np.interp(index2, grid, table, period=len(table))
    envelope = np.ones(n)
    a = max(1, int(attack * SR))
    envelope[:a] = np.linspace(0.0, 1.0, a) ** 0.6
    if tau:
        envelope *= np.exp(-t / tau)
    r = max(1, int(min(release, duration * 0.6) * SR))
    envelope[-r:] *= np.linspace(1.0, 0.0, r)
    return out * envelope


def lowpass(x, cutoff, order=2):
    b, a = signal.butter(order, min(cutoff, SR * 0.45) / (SR / 2), "low")
    return signal.lfilter(b, a, x)


def highpass(x, cutoff, order=2):
    b, a = signal.butter(order, max(20.0, cutoff) / (SR / 2), "high")
    return signal.lfilter(b, a, x)


def drive(x, amount=1.4):
    return np.tanh(x * amount)


def kick(rng, duration=0.5):
    n = int(duration * SR)
    t = np.arange(n) / SR
    freq = 50.0 + 140.0 * np.exp(-t * 24.0)
    body = np.sin(2 * np.pi * np.cumsum(freq) / SR) * np.exp(-t * 6.0)
    click = rng.standard_normal(n) * np.exp(-t * 300.0) * 0.3
    return drive((body + click), 1.5)


def snare(rng, duration=0.25):
    n = int(duration * SR)
    t = np.arange(n) / SR
    noise = highpass(rng.standard_normal(n), 1200) * np.exp(-t * 20.0)
    tone = np.sin(2 * np.pi * 200 * t) * np.exp(-t * 28.0) * 0.4
    return drive(noise * 0.7 + tone, 1.2)


def hat(rng, duration=0.06, open_hat=False):
    n = int(duration * SR)
    t = np.arange(n) / SR
    noise = highpass(rng.standard_normal(n), 7500)
    return noise * np.exp(-t * (12.0 if open_hat else 50.0)) * 0.5


def crash(rng, duration=1.8):
    n = int(duration * SR)
    t = np.arange(n) / SR
    noise = highpass(rng.standard_normal(n), 4500)
    return noise * np.exp(-t * 2.2) * 0.35


def place(buffer, samples, time_sec, gain=1.0):
    start = int(time_sec * SR)
    if start >= len(buffer) or start < 0 or len(samples) == 0:
        return
    end = min(len(buffer), start + len(samples))
    buffer[start:end] += samples[:end - start] * gain


def render():
    rng = np.random.default_rng(2024)
    length = int((TOTAL) * SR)
    drums = np.zeros(length)
    bass = np.zeros(length)
    arp = np.zeros(length)
    pad = np.zeros(length)
    lead = np.zeros(length)
    fx = np.zeros(length)

    # Chord progression: minor -> relative major, building tension
    # Am - F - C - G style (i - VI - III - VII)
    progression = [57, 53, 48, 55]  # root notes (A3, F3, C3, G3)
    intervals_minor = (0, 3, 7)
    intervals_major = (0, 4, 7)

    kick_times = []

    for bar_index in range(BARS):
        t_bar = bar_index * BAR
        # section: build intensity
        if bar_index < 4:
            intensity = 0.3
        elif bar_index < 12:
            intensity = 0.5 + (bar_index - 4) * 0.05
        elif bar_index < 24:
            intensity = 0.9
        elif bar_index < 32:
            intensity = 0.7
        else:
            intensity = 0.95

        root = progression[bar_index % 4]
        is_minor = (bar_index % 4 == 0)
        intervals = intervals_minor if is_minor else intervals_major

        # drums: kick on 1 and 3, snare on 2 and 4, hats 8ths/16ths
        if intensity >= 0.5:
            for beat_i in (0, 2):
                place(drums, kick(rng), t_bar + beat_i * BEAT, 0.9)
                kick_times.append(t_bar + beat_i * BEAT)
            for beat_i in (1, 3):
                place(drums, snare(rng), t_bar + beat_i * BEAT, 0.55)
            for sixteenth in range(16):
                place(drums, hat(rng, open_hat=(sixteenth == 14)), t_bar + sixteenth * (BEAT / 4), 0.25)
        else:
            # lighter: just hats + occasional kick
            place(drums, kick(rng), t_bar, 0.7)
            kick_times.append(t_bar)
            for sixteenth in range(0, 16, 2):
                place(drums, hat(rng), t_bar + sixteenth * (BEAT / 4), 0.18)

        # bass: driving 8th notes
        if intensity >= 0.4:
            for sixteenth in range(16):
                offset = 0 if (sixteenth % 4 != 2) else 12
                note = root - 12 + offset
                tone = synth_note(midi_hz(note), BEAT / 2, "saw", 14, tau=BEAT * 0.4, attack=0.004)
                place(bass, drive(tone, 1.6), t_bar + sixteenth * (BEAT / 4), 0.32)

        # pad: sustained chord
        if intensity >= 0.3:
            for interval in intervals:
                note = root + interval + 12
                tone = synth_note(midi_hz(note), BAR * 1.02, "saw", 10, detune=0.006,
                                  attack=BAR * 0.2, release=BAR * 0.3)
                place(pad, tone, t_bar, 0.16 * intensity)

        # arp: 16th note hook
        if intensity >= 0.5:
            arp_order = [0, 2, 1, 2, 0, 2, 1, 2]
            for i in range(16):
                interval = intervals[arp_order[i % len(arp_order)]]
                octave = 24 if (bar_index + i) % 3 == 2 else 12
                note = root + interval + octave
                tone = synth_note(midi_hz(note), BEAT / 2.5, "square", 8, tau=BEAT * 0.3)
                place(arp, lowpass(tone, 5000), t_bar + i * (BEAT / 4), 0.13)

        # lead melody in full sections
        if intensity >= 0.8:
            melody = [0, 2, 4, 7, 4, 2, 0, -3]
            for i, deg in enumerate(melody):
                note = root + intervals[deg % 3] + 24 + (deg // 3) * 12
                tone = synth_note(midi_hz(note), BEAT * 1.2, "saw", 10, detune=0.004,
                                  tau=BEAT * 0.9, attack=0.01)
                place(lead, tone, t_bar + i * (BEAT / 2), 0.12)

        # crash on section starts
        if bar_index in (0, 8, 16, 24, 32):
            place(drums, crash(rng), t_bar, 0.45)

    # riser into the final build (bar 24)
    n_riser = int(BAR * 4 * SR)
    t_riser = np.arange(n_riser) / SR
    sweep = highpass(rng.standard_normal(n_riser), 800)
    place(fx, sweep * (t_riser / t_riser[-1]) ** 2.5 * 0.35, 20 * BAR)

    # sidechain duck
    duck_len = length
    duck = np.ones(duck_len)
    n_decay = int(0.12 * SR)
    shape = 1.0 - 0.6 * np.exp(-np.arange(n_decay) / (SR * 0.04))
    for start in kick_times:
        i = int(start * SR)
        if i >= duck_len:
            break
        end = min(duck_len, i + n_decay)
        duck[i:end] = np.minimum(duck[i:end], shape[:end - i])
    arp *= 0.5 + 0.5 * duck
    pad *= 0.55 + 0.45 * duck
    bass *= 0.7 + 0.3 * duck
    lead *= 0.75 + 0.25 * duck

    # mix
    low = bass + drums * 0.9
    mid = arp + lead + pad
    mid_width = np.roll(mid, int(0.012 * SR)) * 0.18
    mono = low + mid + fx
    left = mono + mid_width
    right = mono - mid_width
    stereo = np.stack([left, right], axis=1)

    stereo = highpass(stereo.T, 30).T
    stereo = drive(stereo * 0.85, 1.1)
    peak = float(np.max(np.abs(stereo))) or 1.0
    stereo *= 0.88 / peak

    fade_in = int(0.1 * SR)
    stereo[:fade_in] *= np.linspace(0.0, 1.0, fade_in)[:, None]
    fade_out = int(2.0 * SR)
    stereo[-fade_out:] *= np.linspace(1.0, 0.0, fade_out)[:, None]

    return np.int16(np.clip(stereo, -1.0, 1.0) * 32767)


def write_ogg(pcm, ffmpeg):
    OUT.mkdir(parents=True, exist_ok=True)
    wav_path = OUT / "OriginsIntro.wav"
    ogg_path = OUT / "OriginsIntro.ogg"
    with wave.open(str(wav_path), "wb") as handle:
        handle.setnchannels(2)
        handle.setsampwidth(2)
        handle.setframerate(SR)
        handle.writeframes(pcm.tobytes())
    subprocess.run(
        [ffmpeg, "-hide_banner", "-loglevel", "error", "-y", "-i", str(wav_path),
         "-c:a", "libvorbis", "-q:a", "5", str(ogg_path)],
        check=True,
    )
    wav_path.unlink()
    print(f"Wrote {ogg_path} ({ogg_path.stat().st_size / 1024:.0f} KB)")


def main():
    import imageio_ffmpeg
    ffmpeg = imageio_ffmpeg.get_ffmpeg_exe()
    pcm = render()
    write_ogg(pcm, ffmpeg)


if __name__ == "__main__":
    main()
