"""Writes the detector's sound files, synthesized from measurements of reference recordings.

usage: build_sounds.py [--demo <wav>]

Writes 48 kHz, 16-bit stereo WAV files next to this script: k.wav, the single beep for K alerts; ka.wav, the doubled
beep for Ka alerts; power_on.wav, the single beep twice; and laser.wav, one loopable cycle of the Laser alert's two
tones. With --demo, also writes a demo of each sound as the mod plays it: K and Ka repeating faster as strength
rises, the power-on sweep, and the Laser alert at full volume, then quieter. Needs NumPy.

Measurements, from the plan: the K and Ka tone is a 183.5 Hz buzz, strongest at harmonics 15 and 16; the doubled
beep is two 52 ms pulses with 22 ms between. Laser alternates two tones with no gap: 1210 Hz for about 170 ms, then
1008 Hz for about 130 ms, each with its own harmonic levels.
"""
import argparse
import wave
from pathlib import Path

import numpy as np

RATE = 48000
HERE = Path(__file__).resolve().parent
PEAK = 0.8  # each file's peak, full scale 1

BUZZ = 183.5
# Harmonic number and level in dB, relative to the strongest.
BUZZ_HARMONICS = {11: -12.0, 12: -11.4, 13: -11.4, 14: -12.9, 15: -1.2, 16: 0.0, 17: -12.6, 18: -28.0, 22: -28.0}
PULSE, PULSE_GAP = 0.052, 0.022
EDGE = 0.002  # raised-cosine attack and release of each pulse, s
POWER_ON_GAP = 0.3  # between the power-on sweep's two beeps, s

LASER_A, LASER_B = 1210.0, 1008.0
LASER_A_HARMONICS = {1: -10.3, 2: 0.0, 3: -9.3, 4: -12.8, 5: -30.6, 6: -28.5}
LASER_B_HARMONICS = {1: -17.3, 2: -20.5, 3: 0.0, 4: -26.1, 5: -18.1, 7: -32.9}
LASER_A_TIME, LASER_B_TIME = 0.170, 0.130
LASER_EDGE = 0.0015


def tone(f0, harmonics, seconds):
    """Sum of sine harmonics of f0, all starting at phase 0, which gives the buzz its pulse at f0."""
    t = np.arange(round(seconds * RATE)) / RATE
    out = np.zeros_like(t)
    for n, db in harmonics.items():
        out += 10 ** (db / 20) * np.sin(2 * np.pi * n * f0 * t)
    return out


def edges(x, seconds):
    """Raised-cosine fade in and out over seconds at each end."""
    n = round(seconds * RATE)
    ramp = 0.5 - 0.5 * np.cos(np.pi * np.arange(n) / n)
    x = x.copy()
    x[:n] *= ramp
    x[-n:] *= ramp[::-1]
    return x


def silence(seconds):
    return np.zeros(round(seconds * RATE))


def pulse():
    return edges(tone(BUZZ, BUZZ_HARMONICS, PULSE), EDGE)


def single():
    return pulse()


def doubled():
    return np.concatenate([pulse(), silence(PULSE_GAP), pulse()])


def power_on():
    return np.concatenate([single(), silence(POWER_ON_GAP), single()])


def laser():
    """One cycle: each tone a whole number of its periods, so the cycle loops with no click."""
    a_periods = round(LASER_A_TIME * LASER_A)
    b_periods = round(LASER_B_TIME * LASER_B)
    a = edges(tone(LASER_A, LASER_A_HARMONICS, a_periods / LASER_A), LASER_EDGE)
    b = edges(tone(LASER_B, LASER_B_HARMONICS, b_periods / LASER_B), LASER_EDGE)
    return np.concatenate([a, b])


def normalized(x):
    return x * (PEAK / np.max(np.abs(x)))


def save(path, mono):
    pcm = np.round(np.clip(mono, -1, 1) * 32767).astype("<i2")
    with wave.open(str(path), "wb") as w:
        w.setnchannels(2)
        w.setsampwidth(2)
        w.setframerate(RATE)
        w.writeframes(np.repeat(pcm, 2).tobytes())


def demo(sounds):
    """K, then Ka, from 1 to 8 strength segments, two beeps each; power-on; and 4 s of Laser, quieter after 2 s."""
    parts = []
    for name in ("k", "ka"):
        for segment in range(1, 9):
            # Beep interval from 2 s at 1 segment to 0.2 s at 8, even steps in log time.
            interval = 2.0 * (0.2 / 2.0) ** ((segment - 1) / 7)
            beep = sounds[name]
            for _ in range(2):
                parts += [beep, silence(max(0.0, interval - len(beep) / RATE))]
        parts.append(silence(1.0))
    parts += [sounds["power_on"], silence(1.0)]
    cycle = sounds["laser"]
    loop = np.tile(cycle, int(np.ceil(4.0 * RATE / len(cycle))))[: round(4.0 * RATE)]
    gain = np.where(np.arange(len(loop)) < 2.0 * RATE, 1.0, 0.4)
    parts.append(loop * gain)
    return np.concatenate(parts)


def main():
    parser = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    parser.add_argument("--demo")
    args = parser.parse_args()
    sounds = {"k": single(), "ka": doubled(), "power_on": power_on(), "laser": laser()}
    # One gain for K, Ka, and power-on, which share a tone; Laser on its own.
    buzz_gain = PEAK / max(np.max(np.abs(sounds[n])) for n in ("k", "ka", "power_on"))
    for name in ("k", "ka", "power_on"):
        sounds[name] = sounds[name] * buzz_gain
    sounds["laser"] = normalized(sounds["laser"])
    for name, x in sounds.items():
        save(HERE / f"{name}.wav", x)
    print("wrote", ", ".join(f"{n}.wav ({len(x) / RATE * 1000:.0f} ms)" for n, x in sounds.items()), "to", HERE)
    if args.demo:
        save(args.demo, demo(sounds))
        print("wrote", args.demo)


if __name__ == "__main__":
    main()
