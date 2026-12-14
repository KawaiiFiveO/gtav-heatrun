"""Writes the detector's sounds, synthesized from measurements of reference recordings.

usage: build_sounds.py [--demo <wav>]

Writes k.wav, ka.wav, power_on.wav, laser.wav, one loopable cycle, and lock.wav, the bogey lock tone, which is made
up, next to this script, 48 kHz 16-bit stereo.
With --demo, also writes each sound as the mod plays it. Needs NumPy.
"""
import argparse
import wave
from pathlib import Path

import numpy as np

RATE = 48000
HERE = Path(__file__).resolve().parent
PEAK = 0.8  # full scale is 1

# Fundamental, Hz, and level of each harmonic, dB from the strongest.
BUZZ = 183.5
BUZZ_HARMONICS = {11: -12.0, 12: -11.4, 13: -11.4, 14: -12.9, 15: -1.2, 16: 0.0, 17: -12.6, 18: -28.0, 22: -28.0}
# Seconds.
PULSE, PULSE_GAP = 0.052, 0.022
EDGE = 0.002
POWER_ON_GAP = 0.3

LASER_A, LASER_B = 1210.0, 1008.0
LASER_A_HARMONICS = {1: -10.3, 2: 0.0, 3: -9.3, 4: -12.8, 5: -30.6, 6: -28.5}
LASER_B_HARMONICS = {1: -17.3, 2: -20.5, 3: 0.0, 4: -26.1, 5: -18.1, 7: -32.9}
LASER_A_TIME, LASER_B_TIME = 0.170, 0.130
LASER_EDGE = 0.0015

# Bogey lock: a high double beep; tone, Hz, with its harmonics, and pulse and gap, s.
LOCK = 3000.0
LOCK_HARMONICS = {1: 0.0, 2: -15.0, 3: -24.0}
LOCK_PULSE, LOCK_GAP = 0.045, 0.035


def tone(f0, harmonics, seconds):
    """Harmonics of f0 at phase 0; together they pulse at f0."""
    t = np.arange(round(seconds * RATE)) / RATE
    out = np.zeros_like(t)
    for n, db in harmonics.items():
        out += 10 ** (db / 20) * np.sin(2 * np.pi * n * f0 * t)
    return out


def edges(x, seconds):
    """Raised-cosine fade over seconds at each end."""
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
    """One cycle; each tone runs whole periods, so it loops with no click."""
    a_periods = round(LASER_A_TIME * LASER_A)
    b_periods = round(LASER_B_TIME * LASER_B)
    a = edges(tone(LASER_A, LASER_A_HARMONICS, a_periods / LASER_A), LASER_EDGE)
    b = edges(tone(LASER_B, LASER_B_HARMONICS, b_periods / LASER_B), LASER_EDGE)
    return np.concatenate([a, b])


def lock():
    beep = edges(tone(LOCK, LOCK_HARMONICS, LOCK_PULSE), EDGE)
    return np.concatenate([beep, silence(LOCK_GAP), beep])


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
    """K and Ka at 1 to 8 segments, power-on, bogey lock, and Laser, quieter after 2 s."""
    parts = []
    for name in ("k", "ka"):
        for segment in range(1, 9):
            # 2 s at 1 segment to 0.2 s at 8, in even steps of log time.
            interval = 2.0 * (0.2 / 2.0) ** ((segment - 1) / 7)
            beep = sounds[name]
            for _ in range(2):
                parts += [beep, silence(max(0.0, interval - len(beep) / RATE))]
        parts.append(silence(1.0))
    parts += [sounds["power_on"], silence(1.0), sounds["lock"], silence(1.0)]
    cycle = sounds["laser"]
    loop = np.tile(cycle, int(np.ceil(4.0 * RATE / len(cycle))))[: round(4.0 * RATE)]
    gain = np.where(np.arange(len(loop)) < 2.0 * RATE, 1.0, 0.4)
    parts.append(loop * gain)
    return np.concatenate(parts)


def main():
    parser = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    parser.add_argument("--demo")
    args = parser.parse_args()
    sounds = {"k": single(), "ka": doubled(), "power_on": power_on(), "laser": laser(), "lock": lock()}
    # K, Ka, and power-on share a gain.
    buzz_gain = PEAK / max(np.max(np.abs(sounds[n])) for n in ("k", "ka", "power_on"))
    for name in ("k", "ka", "power_on"):
        sounds[name] = sounds[name] * buzz_gain
    sounds["laser"] = normalized(sounds["laser"])
    sounds["lock"] = normalized(sounds["lock"])
    for name, x in sounds.items():
        save(HERE / f"{name}.wav", x)
    print("wrote", ", ".join(f"{n}.wav ({len(x) / RATE * 1000:.0f} ms)" for n, x in sounds.items()), "to", HERE)
    if args.demo:
        save(args.demo, demo(sounds))
        print("wrote", args.demo)


if __name__ == "__main__":
    main()
