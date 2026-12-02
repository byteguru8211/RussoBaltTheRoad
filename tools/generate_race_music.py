"""Build the modern racing soundtrack: 20 original electronic tracks (no licensed material).

Run: python tools/generate_race_music.py
Writes Ogg Vorbis files to unity-project/Assets/Resources/Audio/RaceMusic and a
manifest next to them so the playlist can be regenerated or audited later.
"""
from pathlib import Path
import json
import subprocess
import wave

import numpy as np
from scipy import signal

ROOT = Path(__file__).resolve().parents[1]
OUT = ROOT / "unity-project" / "Assets" / "Resources" / "Audio" / "RaceMusic"
SR = 44100
TABLES = {}
NOISE_CACHE = {}


def midi_hz(note):
    return 440.0 * 2.0 ** ((note - 69) / 12.0)


# --- oscillators -----------------------------------------------------------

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
    peak = float(np.max(np.abs(out)))
    table = out / peak if peak > 0 else out
    TABLES[key] = table
    return table


def synth_note(freq, duration, kind="saw", harmonics=14, tau=None, attack=0.004,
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


# --- filters and effects ---------------------------------------------------

def lowpass(x, cutoff, order=2):
    b, a = signal.butter(order, min(cutoff, SR * 0.45) / (SR / 2), "low")
    return signal.lfilter(b, a, x)


def highpass(x, cutoff, order=2):
    b, a = signal.butter(order, max(20.0, cutoff) / (SR / 2), "high")
    return signal.lfilter(b, a, x)


def bandpass(x, low, high, order=2):
    b, a = signal.butter(order, [low / (SR / 2), high / (SR / 2)], "band")
    return signal.lfilter(b, a, x)


def drive(x, amount=1.4):
    return np.tanh(x * amount)


def reverb(x, tail=1.4, mix=0.22, rng=None):
    n = int(tail * SR)
    t = np.arange(n) / SR
    impulse = rng.standard_normal(n) * np.exp(-t * 3.2)
    impulse = lowpass(impulse, 5000)
    fade = max(1, int(0.015 * SR))
    impulse[:fade] *= np.linspace(0.0, 1.0, fade)
    impulse /= np.sqrt(np.sum(impulse ** 2)) or 1.0
    wet = signal.fftconvolve(x, impulse)[:len(x)]
    return x * (1.0 - mix) + wet * mix * 2.2


def sidechain(times, length, depth=0.7, decay=0.085):
    envelope = np.ones(length)
    n = int(0.5 * SR)
    shape = 1.0 - depth * np.exp(-np.arange(n) / (SR * decay))
    for start in times:
        i = int(start * SR)
        if i >= length:
            break
        end = min(length, i + n)
        envelope[i:end] = np.minimum(envelope[i:end], shape[:end - i])
    return envelope


# --- drums -----------------------------------------------------------------

def kick(rng, duration=0.55, punch=1.0):
    n = int(duration * SR)
    t = np.arange(n) / SR
    freq = 47.0 + 130.0 * np.exp(-t * 26.0)
    body = np.sin(2 * np.pi * np.cumsum(freq) / SR) * np.exp(-t * 6.5)
    click = rng.standard_normal(n) * np.exp(-t * 320.0) * 0.35
    return drive((body + click) * punch, 1.5)


def snare(rng, duration=0.28):
    n = int(duration * SR)
    t = np.arange(n) / SR
    noise = bandpass(rng.standard_normal(n), 1100, 7200) * np.exp(-t * 21.0)
    tone = np.sin(2 * np.pi * 188 * t) * np.exp(-t * 30.0) * 0.5
    return drive(noise * 0.85 + tone, 1.2)


def clap(rng, duration=0.3):
    n = int(duration * SR)
    t = np.arange(n) / SR
    noise = bandpass(rng.standard_normal(n), 900, 5200)
    bursts = np.zeros(n)
    for offset in (0.0, 0.011, 0.023):
        j = int(offset * SR)
        bursts[j:] += np.exp(-np.arange(n - j) / (SR * 0.011))
    return noise * np.exp(-t * 17.0) * (0.55 + 0.45 * bursts) * 0.8


def hat(rng, duration=0.07, open_hat=False):
    n = int(duration * SR)
    t = np.arange(n) / SR
    noise = highpass(rng.standard_normal(n), 7000)
    return noise * np.exp(-t * (13.0 if open_hat else 52.0)) * 0.55


def crash(rng, duration=1.6):
    n = int(duration * SR)
    t = np.arange(n) / SR
    noise = highpass(rng.standard_normal(n), 4200)
    return noise * np.exp(-t * 2.4) * 0.35


def tom(rng, freq=140.0, duration=0.3):
    n = int(duration * SR)
    t = np.arange(n) / SR
    body = np.sin(2 * np.pi * freq * t) * np.exp(-t * 11.0)
    return drive(body + hat(rng, duration) * 0.15, 1.3)


# --- musical material ------------------------------------------------------

PROGRESSIONS = [
    [(0, "m"), (8, "M"), (3, "M"), (10, "M")],
    [(0, "m"), (5, "m"), (10, "M"), (3, "M")],
    [(0, "m"), (3, "M"), (8, "M"), (7, "m")],
    [(0, "m"), (10, "M"), (8, "M"), (5, "m")],
    [(0, "m"), (7, "m"), (8, "M"), (10, "M")],
]

STYLES = ("electro", "dnb", "hybrid")

SPECS = [
    dict(id="01_neon_grid", style="electro", bpm=128, root=57, prog=0, seed=1101),
    dict(id="02_asphalt_heat", style="electro", bpm=126, root=50, prog=1, seed=1102),
    dict(id="03_turbo_dawn", style="hybrid", bpm=140, root=52, prog=0, seed=1103),
    dict(id="04_night_shift", style="electro", bpm=132, root=55, prog=3, seed=1104),
    dict(id="05_redline", style="dnb", bpm=172, root=53, prog=2, seed=1105),
    dict(id="06_slipstream", style="dnb", bpm=174, root=48, prog=0, seed=1106),
    dict(id="07_pit_lane", style="electro", bpm=124, root=60, prog=4, seed=1107),
    dict(id="08_grand_prix", style="hybrid", bpm=138, root=57, prog=2, seed=1108),
    dict(id="09_chrome_sky", style="electro", bpm=130, root=54, prog=0, seed=1109),
    dict(id="10_nitro_pulse", style="dnb", bpm=176, root=51, prog=1, seed=1110),
    dict(id="11_midnight_sprint", style="electro", bpm=127, root=58, prog=3, seed=1111),
    dict(id="12_victory_lane", style="hybrid", bpm=142, root=50, prog=0, seed=1112),
    dict(id="13_dust_and_steel", style="hybrid", bpm=136, root=55, prog=1, seed=1113),
    dict(id="14_overdrive", style="electro", bpm=134, root=52, prog=2, seed=1114),
    dict(id="15_thunder_valley", style="hybrid", bpm=144, root=57, prog=3, seed=1115),
    dict(id="16_apex_hunter", style="dnb", bpm=170, root=49, prog=4, seed=1116),
    dict(id="17_engine_heart", style="electro", bpm=129, root=56, prog=1, seed=1117),
    dict(id="18_finish_line", style="hybrid", bpm=139, root=53, prog=0, seed=1118),
    dict(id="19_full_throttle", style="dnb", bpm=173, root=54, prog=2, seed=1119),
    dict(id="20_last_lap", style="electro", bpm=131, root=59, prog=4, seed=1120),
]

BARS = 32


def section_flags(bar):
    """Which layers play in a given bar: intro, build, main, breakdown, main, outro."""
    if bar < 4:
        return dict(kick=False, snare=False, bass=False, arp=True, pad=True, hat=True, lead=False)
    if bar < 8:
        return dict(kick=True, snare=bar >= 6, bass=bar >= 5, arp=True, pad=True, hat=True, lead=False)
    if bar < 16:
        return dict(kick=True, snare=True, bass=True, arp=True, pad=True, hat=True, lead=True)
    if bar < 20:
        return dict(kick=False, snare=False, bass=False, arp=True, pad=True, hat=bar >= 18, lead=True)
    if bar < 28:
        return dict(kick=True, snare=True, bass=True, arp=True, pad=True, hat=True, lead=True)
    return dict(kick=True, snare=bar < 30, bass=True, arp=True, pad=True, hat=True, lead=bar < 30)


def render(spec):
    rng = np.random.default_rng(spec["seed"])
    style = spec["style"]
    beat = 60.0 / spec["bpm"]
    step = beat / 4.0
    bar = beat * 4.0
    length = int((BARS * bar + 1.6) * SR)

    pad = np.zeros(length)
    bass = np.zeros(length)
    arp = np.zeros(length)
    drums = np.zeros(length)
    lead = np.zeros(length)
    fx = np.zeros(length)
    kick_times = []
    progression = PROGRESSIONS[spec["prog"]]

    def chord_at(bar_index):
        degree, quality = progression[bar_index % len(progression)]
        intervals = (0, 3, 7) if quality == "m" else (0, 4, 7)
        return spec["root"] + degree, intervals

    def place(buffer, samples, bar_index, sixteenth, gain=1.0):
        start = int((bar_index * bar + sixteenth * step) * SR)
        if start >= length or start < 0 or len(samples) == 0:
            return
        end = min(length, start + len(samples))
        buffer[start:end] += samples[:end - start] * gain

    if style == "electro":
        kick_steps = [0, 4, 8, 12]
        snare_steps = [4, 12]
        hat_steps = list(range(0, 16))
    elif style == "dnb":
        kick_steps = [0, 10]
        snare_steps = [4, 12]
        hat_steps = list(range(0, 16))
    else:
        kick_steps = [0, 8, 14]
        snare_steps = [4, 12]
        hat_steps = [0, 2, 4, 6, 8, 10, 12, 14]

    arp_order = [0, 2, 1, 2, 0, 2, 1, 2]

    for bar_index in range(BARS):
        flags = section_flags(bar_index)
        root_note, intervals = chord_at(bar_index)

        # pad: sustained chord, opens up in the main sections
        if flags["pad"]:
            pad_gain = 0.20 if bar_index >= 8 else 0.15
            for interval in intervals:
                note = root_note + interval + 12
                tone = synth_note(midi_hz(note), bar * 1.03, "saw", 12, detune=0.007,
                                  attack=bar * 0.16, release=bar * 0.25)
                place(pad, tone, bar_index, 0, pad_gain)

        # bass
        if flags["bass"]:
            if style == "electro":
                pattern = [(0, 0), (2, 0), (4, 0), (6, 0), (8, 12), (10, 0), (12, 7), (14, 0)]
                note_len = step * 1.9
            elif style == "dnb":
                pattern = [(0, 0), (3, 0), (6, 0), (8, 0), (11, 0), (14, 12)]
                note_len = step * 2.6
            else:
                pattern = [(i, 12 if i % 8 == 4 else 0) for i in range(0, 16, 2)]
                note_len = step * 1.9
            for sixteenth, offset in pattern:
                freq = midi_hz(root_note - 12 + offset)
                tone = synth_note(freq, note_len, "saw", 18, tau=note_len * 0.9, attack=0.004)
                sub = synth_note(freq * 0.5, note_len, "sine", 1, tau=note_len * 0.9, attack=0.004)
                place(bass, drive(tone * 0.75 + sub * 0.55, 1.7), bar_index, sixteenth, 0.34)

        # arpeggio hook
        if flags["arp"]:
            for sixteenth in range(0, 16, 2):
                interval = intervals[arp_order[(sixteenth // 2) % len(arp_order)]]
                octave = 24 if (bar_index + sixteenth // 4) % 3 == 2 else 12
                note = root_note + interval + octave
                tone = synth_note(midi_hz(note), step * 1.6, "square", 8, tau=step * 0.75)
                place(arp, lowpass(tone, 5200), bar_index, sixteenth, 0.15)

        # lead hook in the full sections
        if flags["lead"]:
            for sixteenth, interval, octave in (
                (0, intervals[0], 24), (6, intervals[2], 24), (8, intervals[1], 24),
                (12, intervals[0], 36),
            ):
                note = root_note + interval + octave
                tone = synth_note(midi_hz(note), step * 3.4, "saw", 10, detune=0.004,
                                  tau=step * 2.6, attack=0.01)
                place(lead, tone, bar_index, sixteenth, 0.13)

        # drums
        if flags["kick"]:
            for sixteenth in kick_steps:
                place(drums, kick(rng), bar_index, sixteenth, 0.95)
                kick_times.append(bar_index * bar + sixteenth * step)
        if flags["snare"]:
            for sixteenth in snare_steps:
                place(drums, snare(rng), bar_index, sixteenth, 0.5)
                place(drums, clap(rng), bar_index, sixteenth, 0.32)
        if flags["hat"]:
            for sixteenth in hat_steps:
                accent = 0.9 if sixteenth % 4 == 0 else 0.55
                open_hat = style != "dnb" and sixteenth % 8 == 6
                place(drums, hat(rng, open_hat=open_hat), bar_index, sixteenth,
                      0.28 * accent)
        if style == "hybrid" and bar_index % 4 == 3 and flags["kick"]:
            place(drums, tom(rng, 150.0), bar_index, 12, 0.4)
            place(drums, tom(rng, 110.0), bar_index, 14, 0.4)

        if bar_index in (8, 20, 28):
            place(drums, crash(rng), bar_index, 0, 0.5)

    # transitions: one-bar noise riser into the two drops, low impact on the drop
    for riser_bar in (7, 19):
        n = int(bar * SR)
        t = np.arange(n) / SR
        sweep = highpass(rng.standard_normal(n), 900)
        place(fx, sweep * (t / t[-1]) ** 2.4 * 0.32, riser_bar, 0)
    for hit_bar in (8, 20):
        n = int(0.9 * SR)
        t = np.arange(n) / SR
        boom = np.sin(2 * np.pi * 44 * t) * np.exp(-t * 5.5)
        place(fx, drive(boom, 1.3) * 0.6, hit_bar, 0)

    # sidechain the tonal layers against the kick, then space and master
    duck = sidechain(kick_times, length)
    arp *= 0.55 + 0.45 * duck
    pad *= 0.5 + 0.5 * duck
    bass *= 0.72 + 0.28 * duck
    lead *= 0.75 + 0.25 * duck

    low = bass + drums * 0.9
    mid = arp + lead + pad
    mid_width = np.roll(mid, int(0.011 * SR)) * 0.16
    mono = low + mid + fx
    left = mono + mid_width
    right = mono - mid_width

    stereo = np.stack([left, right], axis=1)
    stereo = highpass(stereo.T, 28).T
    stereo = drive(stereo * 0.9, 1.15)
    peak = float(np.max(np.abs(stereo))) or 1.0
    stereo *= 0.89 / peak

    fade_in = int(0.06 * SR)
    stereo[:fade_in] *= np.linspace(0.0, 1.0, fade_in)[:, None]
    fade_out = int(1.3 * SR)
    stereo[-fade_out:] *= np.linspace(1.0, 0.0, fade_out)[:, None]
    return np.int16(np.clip(stereo, -1.0, 1.0) * 32767)


def write_track(spec, pcm, ffmpeg):
    OUT.mkdir(parents=True, exist_ok=True)
    wav_path = OUT / f"{spec['id']}.wav"
    ogg_path = OUT / f"{spec['id']}.ogg"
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
    return dict(file=ogg_path.name, seconds=round(len(pcm) / SR, 1),
                kilobytes=round(ogg_path.stat().st_size / 1024, 1))


def main():
    import imageio_ffmpeg
    ffmpeg = imageio_ffmpeg.get_ffmpeg_exe()
    OUT.mkdir(parents=True, exist_ok=True)
    for stale in list(OUT.glob("*.wav")):
        stale.unlink()
    manifest = []
    for spec in SPECS:
        pcm = render(spec)
        info = write_track(spec, pcm, ffmpeg)
        info.update(style=spec["style"], bpm=spec["bpm"], seed=spec["seed"])
        manifest.append(info)
        print(f"{info['file']:<24} {info['seconds']:>5}s {info['kilobytes']:>7}kB  {info['style']} {info['bpm']}bpm")
    (OUT.parent / "race_music_manifest.json").write_text(
        json.dumps({"generator": "tools/generate_race_music.py", "tracks": manifest}, indent=2),
        encoding="utf-8",
    )
    print(f"tracks: {len(manifest)}, total {sum(t['kilobytes'] for t in manifest) / 1024:.1f} MB")


if __name__ == "__main__":
    main()
