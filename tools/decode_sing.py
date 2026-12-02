"""Decode the Microsoft ADPCM WAVs in assets/sing into clean standard PCM WAVs.

Stardew Valley voice clips are 4-bit MS ADPCM (WAVE format tag 2), stereo, at
odd sample rates around 44 kHz (43951..44373 Hz). System.Media.SoundPlayer only
guarantees PCM playback, so we convert them once into assets/sing/pcm/*.wav and
embed those copies in StardewPet.exe. The original clips stay untouched.

MS ADPCM block layout (IMPORTANT -- getting either of these wrong produces a
loud 345 Hz buzzing / "electrical" noise):

  * The 7-byte-per-channel block header is stored FIELD-MAJOR, not
    channel-major. For stereo the 14 bytes are::

        iCoef[L], iCoef[R],
        iDelta[L], iDelta[R],
        iSamp1[L], iSamp1[R],
        iSamp2[L], iSamp2[R],
        <126 interleaved bytes: high nibble = L, low nibble = R>

    Reading it as two consecutive 7-byte records makes iDelta come out as
    4096 and seeds both channels with garbage, so every block boundary jumps
    by thousands of samples -> an impulse train at 44100/128 ~= 345 Hz.

  * The reconstruction is `predictor + signed_nibble * iDelta` with NO shift.
    iDelta is already the quantisation step (typically starts at 16). Shifting
    it right by 8 turns almost every nibble into zero while iDelta keeps
    growing exponentially, which then slams into the 16-bit ceiling.

  Per block: 2 seed samples + 126 nibbles = 128 samples per channel
  (wSamplesPerBlock = 128). The `fact` chunk in these XNA-generated files says
  126 * block_count because XNA forgot the two seeds; wSamplesPerBlock wins.

Conversion pipeline:
  1. MS ADPCM decode -> stereo 44 kHz
  2. Downmix to mono
  3. Windowed-sinc low pass at 0.45 x 22.05 kHz  (anti-aliasing)
     A naive `mono[::2]` folds every frequency above 11 kHz back into the
     audible band, which is what produces the harsh metallic / sandy timbre.
  4. Resample at the EXACT rate ratio to standard 22050 Hz
     (keeping the original duration instead of a slightly off-pitch 22186 Hz)
  5. Remove DC offset, RMS-normalise with a peak ceiling
     (cluck clips otherwise clip at 32767 and are far louder than goat clips)
  6. 6 ms fade in/out to remove the click at the start and end

The script also verifies the decoded waveform has no block-boundary impulse
train and fails loudly if the ADPCM expansion regresses.

Usage: python tools/decode_sing.py
"""
import math
import os
import struct
import sys

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
SRC_DIR = os.path.join(ROOT, 'assets', 'sing')
DST_DIR = os.path.join(SRC_DIR, 'pcm')

DST_RATE = 22050          # standard rate, best SoundPlayer compatibility
TARGET_RMS = 4200.0       # common perceived loudness across all 14 clips
PEAK_LIMIT = 26000        # ~2 dB headroom, never clip at 32767
MIN_GAIN = 0.15
MAX_GAIN = 4.0
FADE_SEC = 0.006
FILTER_TAPS = 95          # long enough to actually reach stopband before 11 kHz

ADAPT = (230, 230, 230, 230, 307, 409, 512, 614,
         768, 614, 512, 409, 307, 230, 230, 230)

# Chinese clip name -> ASCII resource name
ALIASES = {
    '人物吃东西.wav': 'human_eat.wav',
    'Duck.wav': 'duck.wav',
}


def chunks(data):
    if data[:4] != b'RIFF' or data[8:12] != b'WAVE':
        raise ValueError('not a RIFF/WAVE file')
    pos = 12
    while pos + 8 <= len(data):
        cid = data[pos:pos + 4]
        size = struct.unpack_from('<I', data, pos + 4)[0]
        body = data[pos + 8:pos + 8 + size]
        yield cid, body
        pos += 8 + size + (size & 1)


def i16(buf, off):
    """Little-endian signed 16-bit."""
    v = struct.unpack_from('<H', buf, off)[0]
    return v - 65536 if v >= 32768 else v


def clamp16(v):
    return max(-32768, min(32767, v))


def c_div256(v):
    """C integer division truncates toward zero; Python's >> 8 floors."""
    return int(v / 256.0)


def decode(path):
    data = open(path, 'rb').read()
    fmt = None
    pcm = None
    for cid, body in chunks(data):
        if cid == b'fmt ':
            fmt = body
        elif cid == b'data':
            pcm = body
    if fmt is None or pcm is None:
        raise ValueError('missing fmt/data chunk')

    afmt, channels, rate, byte_rate, block_align, bits = struct.unpack_from('<HHIIHH', fmt, 0)
    if afmt != 2 or bits != 4:
        raise ValueError('expected 4-bit MS ADPCM, got format %s / %s bit' % (afmt, bits))
    if channels != 2:
        raise ValueError('expected stereo ADPCM, got %d channels' % channels)

    cb_size, samples_per_block, ncoeff = struct.unpack_from('<HHH', fmt, 16)
    coeffs = [struct.unpack_from('<hh', fmt, 22 + i * 4) for i in range(ncoeff)]

    # Field-major header: predictors, then deltas, then sample1, then sample2,
    # each group holding one entry per channel.
    def predictor_off(ch):
        return ch

    def delta_off(ch):
        return 2 + 2 * ch

    def samp1_off(ch):
        return 2 + 2 * channels + 2 * ch

    def samp2_off(ch):
        return 2 + 4 * channels + 2 * ch

    header_bytes = 7 * channels
    out = [[] for _ in range(channels)]
    pos = 0
    block_count = len(pcm) // block_align
    for _ in range(block_count):
        block = pcm[pos:pos + block_align]
        pos += block_align
        if len(block) < header_bytes:
            break

        state = []
        for ch in range(channels):
            pred = block[predictor_off(ch)]
            delta = max(16, i16(block, delta_off(ch)))
            s1 = i16(block, samp1_off(ch))
            s2 = i16(block, samp2_off(ch))
            state.append([pred, delta, s1, s2])
            # The two seed samples come out in reverse chronological order.
            out[ch].extend((s2, s1))

        payload = block[header_bytes:]
        for b in payload:
            for ch in range(channels):
                nib = (b >> 4) if ch == 0 else (b & 0x0F)
                pred, delta, s1, s2 = state[ch]
                c1, c2 = coeffs[pred] if pred < ncoeff else (256, 0)
                predictor = c_div256(s1 * c1 + s2 * c2)
                sn = nib - 16 if nib >= 8 else nib
                # NO >> 8 here: iDelta *is* the quantisation step.
                sample = clamp16(predictor + sn * delta)
                # Step size adapts AFTER this nibble was reconstructed.
                delta = max(16, (ADAPT[nib] * delta) >> 8)
                state[ch] = [pred, delta, sample, s1]
                out[ch].append(sample)

        # A truncated final block may contain fewer than wSamplesPerBlock samples.
        expected = 2 + len(payload)
        if expected < samples_per_block:
            for ch in range(channels):
                out[ch].extend([0] * (samples_per_block - expected))

    return rate, samples_per_block, out


def check_no_block_buzz(out, samples_per_block, name):
    """A correctly decoded stream is continuous across block boundaries.

    The two known decoder bugs made the mean jump at a block boundary 20-50x
    larger than a normal adjacent-sample jump, i.e. a buzzing impulse train.
    """
    n = min(len(c) for c in out)
    mono = [(out[0][i] + out[1][i]) * 0.5 for i in range(n)]
    diffs = [abs(mono[i] - mono[i - 1]) for i in range(1, n)]
    normal = sum(diffs) / max(1, len(diffs))
    bounds = [abs(mono[k * samples_per_block] - mono[k * samples_per_block - 1])
              for k in range(1, n // samples_per_block)]
    boundary = sum(bounds) / max(1, len(bounds))
    ratio = boundary / max(normal, 1e-9)
    clipped = sum(1 for c in out for s in c if abs(s) >= 32767)
    if ratio > 2.0 or clipped > n * 0.001:
        raise SystemExit('%s: ADPCM decode looks wrong (boundary ratio %.1f, '
                         'clipped %d) -- refusing to write buzzing audio'
                         % (name, ratio, clipped))
    return ratio


def lowpass(samples, src_rate, taps=FILTER_TAPS):
    """Windowed-sinc FIR, cutoff at 0.45 * DST_RATE, symmetric (no phase shift)."""
    fc = min(0.49, (DST_RATE * 0.45) / src_rate)
    mid = taps // 2
    kern = []
    for i in range(taps):
        x = i - mid
        v = 2.0 * fc if x == 0 else math.sin(2.0 * math.pi * fc * x) / (math.pi * x)
        w = 0.54 - 0.46 * math.cos(2.0 * math.pi * i / (taps - 1))  # Hamming
        kern.append(v * w)
    norm = sum(kern)
    kern = [k / norm for k in kern]
    length = len(samples)
    out = [0.0] * length
    for i in range(length):
        acc = 0.0
        lo = max(0, i - mid)
        hi = min(length, i + mid + 1)
        k = lo - i + mid
        for j in range(lo, hi):
            acc += samples[j] * kern[k]
            k += 1
        out[i] = acc
    return out


def resample(filtered, src_rate):
    """Linear interpolation at the exact rate ratio (source rates are not exactly 44100)."""
    count = int(round(len(filtered) * DST_RATE / src_rate))
    out = [0.0] * count
    step = float(src_rate) / DST_RATE
    for i in range(count):
        pos = i * step
        i0 = int(pos)
        frac = pos - i0
        a = filtered[i0] if i0 < len(filtered) else 0.0
        b = filtered[i0 + 1] if i0 + 1 < len(filtered) else a
        out[i] = a + (b - a) * frac
    return out


def write_pcm(path, rate, channel_data):
    n = max(len(c) for c in channel_data)

    # 1) downmix stereo -> mono (average, no integer truncation)
    mono = []
    for i in range(n):
        total = 0
        for ch in channel_data:
            total += ch[i] if i < len(ch) else 0
        mono.append(float(total) / len(channel_data))

    # 2) anti-aliasing + 3) exact-rate resample to 22050 Hz
    samples = resample(lowpass(mono, rate), rate)

    # 4) DC removal, loudness normalisation with peak ceiling
    dc = sum(samples) / max(1, len(samples))
    samples = [s - dc for s in samples]
    rms = math.sqrt(sum(s * s for s in samples) / max(1, len(samples)))
    peak_raw = max((abs(s) for s in samples), default=0.0)
    gain = max(MIN_GAIN, min(MAX_GAIN, TARGET_RMS / max(rms, 1.0)))
    if peak_raw * gain > PEAK_LIMIT:
        gain = min(gain, PEAK_LIMIT / max(peak_raw, 1.0))
    samples = [s * gain for s in samples]

    # 5) fade in/out removes the click at both ends
    fade = min(int(DST_RATE * FADE_SEC), len(samples) // 8)
    for i in range(fade):
        f = float(i + 1) / (fade + 1)
        samples[i] *= f
        samples[len(samples) - 1 - i] *= f

    pcm = [clamp16(int(round(s))) for s in samples]
    peak = max((abs(s) for s in pcm), default=0)
    out_rms = math.sqrt(sum(s * s for s in pcm) / max(1, len(pcm)))
    out_dc = sum(pcm) / max(1, len(pcm))
    clipped = sum(1 for s in pcm if abs(s) >= 32767)

    payload = struct.pack('<%dh' % len(pcm), *pcm)
    header = b'RIFF' + struct.pack('<I', 36 + len(payload)) + b'WAVE'
    header += b'fmt ' + struct.pack('<IHHIIHH', 16, 1, 1, DST_RATE, DST_RATE * 2, 2, 16)
    header += b'data' + struct.pack('<I', len(payload))
    with open(path, 'wb') as f:
        f.write(header)
        f.write(payload)
    return len(pcm), peak, out_rms, out_dc, clipped


def is_stale():
    """True when the PCM outputs must be regenerated.

    build.bat calls with --if-stale so a normal rebuild does not redo the ~1 minute
    pure-Python decode. Fresh means: every expected output exists and none of the
    source WAVs (or this script) is newer than it. A 2-second tolerance keeps a
    fresh git clone -- where every file gets the same checkout timestamp --
    from decoding once for nothing.
    """
    if not os.path.isdir(DST_DIR):
        return True
    srcs = [os.path.join(SRC_DIR, f) for f in os.listdir(SRC_DIR)
            if f.lower().endswith('.wav')]
    if not srcs:
        return True
    newest_input = max([os.path.getmtime(s) for s in srcs] + [os.path.getmtime(__file__)])
    for src in srcs:
        name = os.path.basename(src)
        dst = os.path.join(DST_DIR, ALIASES.get(name, name.lower()))
        if not os.path.exists(dst):
            return True
        if os.path.getmtime(dst) + 2.0 < newest_input:
            return True
    return False


def main():
    if '--if-stale' in sys.argv[1:] and not is_stale():
        print('voice clips up to date (%d files) -- skipping decode' % len(os.listdir(DST_DIR)))
        return
    if not os.path.isdir(SRC_DIR):
        raise SystemExit('missing ' + SRC_DIR)
    if not os.path.isdir(DST_DIR):
        os.makedirs(DST_DIR)
    files = sorted(f for f in os.listdir(SRC_DIR) if f.lower().endswith('.wav'))
    bad = 0
    for name in files:
        src = os.path.join(SRC_DIR, name)
        alias = ALIASES.get(name, name.lower())
        dst = os.path.join(DST_DIR, alias)
        rate, samples_per_block, chans = decode(src)
        ratio = check_no_block_buzz(chans, samples_per_block, name)
        count, peak, rms, dc, clipped = write_pcm(dst, rate, chans)
        ok = (3000 <= peak <= PEAK_LIMIT and rms >= 250 and
              abs(dc) <= 400 and clipped == 0)
        if not ok:
            bad += 1
        print('%-20s -> %-18s %5.2fs  peak=%5d rms=%5.0f dc=%4.0f clip=%d '
              'boundary=%.2f  %s'
              % (name, alias, count / float(DST_RATE), peak, rms, dc,
                 clipped, ratio, 'OK' if ok else 'SUSPICIOUS'))
    print('decoded %d clips into %s (%d suspicious)' % (len(files), DST_DIR, bad))
    if bad:
        raise SystemExit(1)


if __name__ == '__main__':
    main()
