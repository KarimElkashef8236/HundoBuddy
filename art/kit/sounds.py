"""Cuts and cleans the recorded sounds and packs them into art/out/sounds.hbs, the one file the plugin reads (src/Art/SoundFile.cs).

    HB_SOUNDS=<folder with the recordings> python art/kit/sounds.py [folder for .wav files to look at or listen to]

Every recording is CC0 1.0 (free for everything), given away by the one who made it. Who that is, and where they are:
  dc_*   Nicholas A. Judy (TDC)          https://archive.org/details/Designers-Choice-Collection-Mechanical , -Sports , -Cloth , -Games
  bsb_*  Joseph SARDIN                   https://bigsoundbank.com  (s1092, s0808, s2530, s2531, s2532, s0628, s0541, s0795, s3061, s3062)

A sound is a few versions of the same thing, and a version is one or more layers: (recording, second, length, how).
How:  at      seconds later than the others        pitch   0.8 is lower and longer
      gain    dB against the other layers          low     Hz: less than this is taken away (hum, rumble)
      high    Hz: more than this is taken away     hold    share of the length before it begins to fade out
      raw     the second is exact. Otherwise the cut begins where the noise does, within 40 ms after it

The file: "HBS1", then deflate over everything else:
  u8 count of sounds; for each: u8 length and the name in ASCII, u8 kHz (24 or 48), u8 near (decimetres: up to there it isn't
  quieter), u8 versions; for each: u32 samples, u32 checksum
  then for each version its blocks of 64 samples: a byte for each block (predictor * 64 + step), then a signed byte for each sample.
Needs numpy and soundfile.
"""
import os, struct, sys, zlib

import numpy as np
import soundfile

HERE = os.path.dirname(os.path.abspath(__file__))
SOURCES = os.environ.get("HB_SOUNDS") or os.path.join(HERE, "..", "work", "sounds")
OUT = os.environ.get("HB_OUT") or os.path.join(HERE, "..", "out")
RATE = 48000
BLOCK = 64
NOISE = 38.0    # dB that the rounding stays below the sound around it. More is a bigger file.
QUIET = -84.0   # dB. Nobody hears what is below.

BREAKER, OVEN = "switch_breaker/bsb_circuit_breaker.mp3", "knob_oven/bsb_oven_knobs.mp3"
BUTTON, DICE, CHALK = "switch_power_button/dc_power_button.flac", "small_dice_wood/dc_dice_wood.flac", "pool_chalk/dc_cue_chalk.flac"
INDUSTRIAL, ARCADE, TUBE = "switch_industrial/bsb_industrial_switch_%d.mp3", "lever_arcade/dc_arcade_lever.flac", "plastic_tube/bsb_plastic_tube.mp3"
BELL, SLAP = "bell_counter/bsb_counter_bell_%d.mp3", "leather_glove_slap/dc_glove_slap.flac"
BOARD = "chalk_board/bsb_chalk_board.mp3"  # Used for its thumps on the wood.
RATCHET = "lever_ratchet_bsb/bsb_large_ratchet.mp3"


def cut(file, second, length, **how):
    return file, second, length, how


def slow(file, second, pitch, **how):
    """A small thing, played slowly, is a heavy one."""
    return cut(file, second, 0.36 * pitch, low=60, hold=0.35, pitch=pitch, **how)


def detent(second, wood, gain, pawl):
    """The heavy part of the lever that falls into its notch: a breaker at less than half its speed, the wood under it, and the pawl."""
    return [slow(BREAKER, second, 0.42), slow(BOARD, wood, 0.95, gain=gain), cut(BREAKER, pawl, 0.09, gain=-15, low=900, high=9000, pitch=0.86, at=0.004)]


def stop(heavy, second, lever, pitch, gain, pawl):
    return [slow(heavy, second, 0.42), slow(ARCADE, lever, pitch, gain=gain), cut(BREAKER, pawl, 0.10, gain=-17, low=700, high=8000, pitch=0.7, at=0.002)]


def clamp(heavy, second, lever, pitch, latch):
    """Heavy steel shoes that close: the blow with its ring, and the bolt that drops in."""
    return [slow(heavy, second, 0.42), slow(ARCADE, lever, pitch, gain=-4), cut(INDUSTRIAL % 2, latch, 0.16, gain=-12, low=250, pitch=0.55, at=0.09)]


# name: near (metres), loudness (dB, A-weighted, of the loudest 50 ms), versions
SOUNDS = {
    "detent": (0.8, -26.0, [detent(16.238, 9.513, -17, 4.04), detent(2.418, 19.453, -12, 9.38), detent(11.738, 9.133, -12, 13.80),
                            detent(0.293, 19.453, -12, 0.29), detent(6.963, 9.513, -14, 4.04)]),
    "stop": (0.8, -21.5, [stop(OVEN, 20.593, 1.749, 0.42, -12, 0.29), stop(BREAKER, 16.238, 1.265, 0.95, -8, 9.38), stop(OVEN, 11.913, 1.265, 0.95, -17, 13.80)]),
    "bell": (1.0, -27.0, [[cut(BELL % n, t, 1.5, low=350, high=4200, pitch=0.80, hold=0.0)] for n, t in ((4, 0.17), (3, 0.19), (2, 0.20))]),
    "switch on": (0.6, -31.0, [[cut(BREAKER, t, 0.13, low=160, high=11000, hold=0.2)] for t in (0.29, 4.04, 9.38, 13.80)]),
    "switch off": (0.6, -33.0, [[cut(BREAKER, t, 0.12, low=160, high=11000, hold=0.2, pitch=0.94)] for t in (2.42, 6.96, 11.73, 16.24)]),
    "button": (0.6, -32.0, [[cut(BUTTON, t, 0.10, low=420, high=11000, hold=0.15, pitch=0.9)] for t in (3.05, 4.565, 7.56, 25.095, 26.637)]),
    "knob": (0.6, -36.0, [[cut(OVEN, t, 0.075, low=260, high=12000, hold=0.15)] for t in (0.07, 16.68, 12.30, 7.055, 20.595)]),
    "clamp": (3.0, -20.0, [clamp(DICE, 1.046, 1.983, 0.52, 0.043), clamp(INDUSTRIAL % 2, 0.043, 1.265, 0.42, 0.043), clamp(DICE, 1.215, 1.749, 0.52, 0.043),
                           clamp(INDUSTRIAL % 1, 0.038, 1.749, 0.42, 0.043)]),
    # The butt comes down on the wood, then the shaft clicks into its clip. And the other way round.
    "cue in": (0.8, -29.0, [[cut(BOARD, w, 0.14, low=90, high=900, pitch=1.15), cut(DICE, b, 0.045, low=150, high=6000, pitch=0.42, gain=-5),
                             cut(OVEN, c, 0.06, low=350, pitch=0.62, gain=-5, at=0.10 + 0.012 * i)]
                            for i, (w, b, c) in enumerate(((11.06, 0.982, 16.68), (9.13, 1.05, 0.07), (10.61, 1.218, 7.055)))]),
    "cue out": (0.8, -31.0, [[cut(OVEN, c, 0.06, low=350, pitch=0.70, gain=-2), cut(DICE, b, 0.045, low=200, high=6000, pitch=0.50, gain=-4, at=0.055 + 0.01 * i),
                              cut(BOARD, w, 0.10, low=110, high=900, pitch=1.3, gain=-5, at=0.055 + 0.01 * i)]
                             for i, (w, b, c) in enumerate(((9.88, 1.05, 20.595), (11.06, 1.218, 12.30), (9.13, 0.982, 0.07)))]),
    "chalk": (0.6, -35.0, [[cut(CHALK, t, n, low=700, high=6000, raw=True, hold=0.6, rise=0.03)] for t, n in ((0.83, 0.27), (1.125, 0.225), (1.36, 0.265), (3.98, 0.27))]),
    # At the terminals of the lockers. The slats of the shutters run through their groove, and stop.
    "shutter": (0.6, -34.0, [[cut(RATCHET, r, 0.15, low=350, high=4500, pitch=0.42, hold=0.6, rise=0.02), cut(BOARD, w, 0.10, low=110, high=1100, gain=-3, at=0.29)]
                             for r, w in ((2.55, 9.88), (1.26, 11.06), (3.20, 9.13))]),
    "tick": (0.6, -41.0, [[cut(OVEN, t, 0.07, low=500, high=9000, hold=0.1, pitch=1.15)] for t in (0.07, 16.68, 12.30, 7.055, 20.595)]),
    # The last thing is in its locker: a heavy door falls shut, on rubber.
    "thump": (0.8, -33.0, [[cut(BOARD, w, 0.24, low=90, high=700, pitch=0.80), cut(BREAKER, b, 0.10, low=160, high=2500, pitch=0.6, gain=-14, at=0.004)]
                           for w, b in ((9.13, 4.04), (10.61, 9.38), (11.06, 13.80))]),
    # No: two low knocks on a tube, the second one lower.
    "refuse": (0.6, -33.0, [[cut(TUBE, a, 0.09, low=120, high=1300, hold=0.4, pitch=0.80), cut(TUBE, b, 0.10, low=100, high=1300, hold=0.4, pitch=0.60, at=0.14)]
                            for a, b in ((0.07, 0.17), (0.17, 0.29), (0.29, 0.07))]),
    # For the pool table (PoolBank): into the leather, and along the plastic gully.
    "leather": (1.6, -24.0, [[cut(SLAP, 0.01, 0.34, low=90, high=5000, hold=0.1, pitch=0.8)]]),
    "tube": (1.6, -26.0, [[cut(TUBE, t, 0.10, low=120, high=9000, hold=0.5)] for t in (0.07, 0.17, 0.29)]),
}

_read = {}


def recording(file):
    if file not in _read:
        samples, rate = soundfile.read(os.path.join(SOURCES, file), always_2d=True, dtype="float64")
        _read[file] = samples.mean(1), rate
    return _read[file]


def filtered(x, low, high):
    """Two steps of 12 dB an octave each. They only look back in time, so nothing is heard before the noise begins."""
    n = 1 << int(np.ceil(np.log2(len(x) + RATE // 2)))
    s = 2j * np.tan(np.pi * np.fft.rfftfreq(n, 1 / RATE)[:-1] / RATE)
    answer = np.ones(len(s), complex)
    if low:
        w = 2 * np.tan(np.pi * low / RATE)
        answer *= (s * s / (s * s + 1.414 * w * s + w * w)) ** 2
    if high and high < 0.45 * RATE:
        w = 2 * np.tan(np.pi * high / RATE)
        answer *= w * w / (s * s + 1.414 * w * s + w * w)
    return np.fft.irfft(np.fft.rfft(x, n) * np.append(answer, 0), n)[:len(x)]


def resampled(x, step):
    """Every step-th sample, also between them (a windowed sinc over 48 samples)."""
    wide = max(1.0, step)
    reach = int(24 * wide)
    at = np.arange(int(len(x) / step)) * step
    first = np.floor(at).astype(int)
    padded = np.concatenate([np.zeros(reach), x, np.zeros(reach + 2)])
    made = np.zeros(len(at))
    for k in range(-reach + 1, reach + 1):
        away = at - (first + k)
        made += padded[first + k + reach] * np.sinc(away / wide) / wide * np.cos(np.pi * away / (2 * reach + 2)) ** 2
    return made


def layer(file, second, length, how):
    x, rate = recording(file)
    begin = int(second * rate)
    if not how.get("raw"):
        near = np.abs(x[begin:begin + int(0.06 * rate)])
        begin += int(np.argmax(near > 0.12 * near.max())) - int(0.0008 * rate)
    lead = int(0.02 * rate)  # The filters settle on it.
    piece = x[max(0, begin - lead):begin + int((length + 0.02) * rate)]
    piece = np.concatenate([np.zeros(max(0, lead - begin)), piece])
    made = filtered(resampled(piece, rate / RATE * how.get("pitch", 1.0)), how.get("low"), how.get("high"))
    made = made[int(0.02 * RATE / how.get("pitch", 1.0)):][:int(length * RATE / how.get("pitch", 1.0))]
    n = len(made)
    rise = max(8, int(how.get("rise", 0.0006) * RATE))
    made[:rise] *= 0.5 - 0.5 * np.cos(np.pi * np.arange(rise) / rise)
    hold = int(how.get("hold", 0.3) * n)
    fade = np.arange(n - hold) / max(1, n - hold)
    made[hold:] *= (0.5 + 0.5 * np.cos(np.pi * fade)) * np.exp(-1.6 * fade)
    return made


def loudness(y, rate=RATE):
    """dB of the loudest 50 ms, weighted as the ear does (A)."""
    n = 1 << int(np.ceil(np.log2(len(y) + rate // 2)))
    f = np.maximum(np.fft.rfftfreq(n, 1 / rate), 1.0) ** 2
    ear = 1.2589 * 12194.0 ** 2 * f * f / ((f + 20.6 ** 2) * np.sqrt((f + 107.7 ** 2) * (f + 737.9 ** 2)) * (f + 12194.0 ** 2))
    a = np.fft.irfft(np.fft.rfft(y, n) * ear, n)[:len(y) + int(0.06 * rate)] ** 2
    k = int(0.05 * rate)
    total = np.cumsum(np.concatenate([np.zeros(k), a]))
    return 10 * np.log10(max(1e-12, (total[k:] - total[:-k]).max() / k))


def version(layers, wanted):
    parts = [(int(how.get("at", 0) * RATE), layer(f, t, n, how), how.get("gain", 0.0)) for f, t, n, how in layers]
    made = np.zeros(max(at + len(p) for at, p, _ in parts))
    for at, p, gain in parts:
        made[at:at + len(p)] += p / np.abs(p).max() * 10 ** (gain / 20)
    made *= 10 ** ((wanted - loudness(made)) / 20)
    # Only the very tip of a hit goes over the top. It is bent, not cut off: up to 0.6 nothing changes, 0.89 is never passed.
    over = np.abs(made) > 0.6
    made[over] = np.sign(made[over]) * (0.6 + 0.29 * np.tanh((np.abs(made[over]) - 0.6) / 0.29))
    # Fading out in the middle of a slow wave leaves a little more on one side. One long, flat wave, far too slow to hear, takes it back.
    slow_wave = 0.5 - 0.5 * np.cos(2 * np.pi * np.arange(len(made)) / (len(made) - 1))
    return made - slow_wave * made.sum() / slow_wave.sum()


def is_dull(y):
    """Whether half the rate loses nothing: 55 dB less above 10.5 kHz than in all."""
    power = np.abs(np.fft.rfft(y, 1 << int(np.ceil(np.log2(len(y)))))) ** 2
    f = np.linspace(0, RATE / 2, len(power))
    return 10 * np.log10(power[f > 10500].sum() / power.sum()) < -55


STEPS = [((2 + (i & 1)) << (i >> 1)) // 2 for i in range(30)]


def packed(samples):
    """Blocks of 64: how much each sample differs from what the last ones made one expect, in steps that fit the loudness."""
    x = np.round(samples * 32767).astype(int).tolist()
    x += [0] * (-len(x) % BLOCK)
    heads, body, decoded = bytearray(), bytearray(), []
    before = [0, 0]
    level = np.sqrt(np.convolve(np.square(np.array(x, float)), np.ones(BLOCK) / BLOCK, "same"))
    for b in range(0, len(x), BLOCK):
        here = max(level[b:b + BLOCK].min(), 1e-3)
        step = max(1.0, 32768 * 10 ** (QUIET / 20), here * 10 ** (-NOISE / 20)) * np.sqrt(12)
        smallest = max(i for i, s in enumerate(STEPS) if s <= max(1.0, step))
        best = None
        for order in range(3):
            for index in range(smallest, len(STEPS)):
                made, codes, (one, two) = [], [], before
                for value in x[b:b + BLOCK]:
                    expected = 0 if order == 0 else one if order == 1 else 2 * one - two
                    code = int(round((value - expected) / STEPS[index]))
                    if not -128 <= code <= 127:
                        break
                    got = max(-32768, min(32767, expected + code * STEPS[index]))
                    codes.append(code)
                    made.append(got)
                    one, two = got, one
                if len(codes) == BLOCK:
                    break
            cost = sum(np.log2(1 + abs(c)) for c in codes) + 8 * (index - smallest)
            if best is None or cost < best[0]:
                best = cost, order * 64 + index, codes, made
        _, head, codes, made = best
        heads.append(head)
        body += bytes(c & 255 for c in codes)
        decoded += made
        before = [made[-1], made[-2]]
    return bytes(heads), bytes(body), np.array(decoded[:len(samples)], float) / 32767


def checksum(samples):
    total = 0
    for value in samples:
        total = (total * 31 + (int(value) & 0xFFFF)) & 0xFFFFFFFF
    return total


def main():
    show = sys.argv[1] if len(sys.argv) > 1 else None
    head, streams, seconds = bytearray([len(SOUNDS)]), [], 0.0
    for name, (near, wanted, versions) in SOUNDS.items():
        made = [version(v, wanted) for v in versions]
        rate = 24 if all(is_dull(y) for y in made) else 48
        head += bytes([len(name)]) + name.encode("ascii") + bytes([rate, int(round(near * 10)), len(made)])
        size, worst = 0, 99.0
        for i, y in enumerate(made):
            if rate == 24:
                y = resampled(y, 2.0)
                y[-32:] *= np.linspace(1, 0, 32)
            y[0] = y[-1] = 0
            heads, body, decoded = packed(y)
            head += struct.pack("<II", len(y), checksum(np.round(decoded * 32767)))
            streams += [heads, body]
            size += len(zlib.compress(heads + body, 9))
            worst = min(worst, 10 * np.log10((y ** 2).sum() / ((y - decoded) ** 2).sum()))
            seconds += len(y) / rate / 1000
            if show:
                os.makedirs(show, exist_ok=True)
                soundfile.write(os.path.join(show, f"{name.replace(' ', '_')}_{i + 1}.wav"), decoded, rate * 1000, subtype="PCM_16")
        print(f"{name:10s} {len(made)} x {np.mean([len(y) for y in made]) / RATE * 1000:4.0f} ms, {rate} kHz, {size / 1024:5.1f} KB, "
              f"highest {20 * np.log10(max(np.abs(y).max() for y in made)):5.1f} dB, rounding {worst:.0f} dB below")
    packer = zlib.compressobj(9, zlib.DEFLATED, -15, 9)
    data = b"HBS1" + packer.compress(bytes(head) + b"".join(streams)) + packer.flush()
    path = os.path.join(OUT, "sounds.hbs")
    with open(path, "wb") as file:
        file.write(data)
    print(f"{path}: {seconds:.1f} s in {len(data) / 1024:.0f} KB")


if __name__ == "__main__":
    main()
