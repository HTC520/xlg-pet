"""Decode assets/music/flute.wav into a single mono PCM reference tone.

The 25 keyboard notes no longer ship as separate WAV files: they are generated
at runtime by MusicKeys.cs, which resamples this one reference tone by
playback_rate = 2^((pitch-12)/12) (pitch 12 = C4 = the original flute pitch).

flute.wav is a 4-bit MS ADPCM stereo WAV (WAVE format tag 2), which
System.Media.SoundPlayer cannot play. We reuse the validated ADPCM decoder
from decode_sing.py, downmix to mono and write standard 16-bit PCM at the
original 44032 Hz (no rate change here -- the pitch shifting happens in C#).

Usage: python tools/decode_flute.py [--if-stale]
"""
import os
import struct
import sys

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.dirname(HERE)
sys.path.insert(0, HERE)

import decode_sing as ds

SRC = os.path.join(ROOT, 'assets', 'music', 'flute.wav')
DST = os.path.join(ROOT, 'assets', 'music', 'flute_base.wav')


def is_stale():
    """True when the base PCM must be regenerated (or does not exist yet)."""
    if not os.path.exists(DST):
        return True
    newest = max(os.path.getmtime(SRC), os.path.getmtime(__file__),
                 os.path.getmtime(os.path.join(HERE, 'decode_sing.py')))
    return os.path.getmtime(DST) + 2.0 < newest


def write_base(path, rate, chans):
    """Downmix stereo ADPCM to one 16-bit PCM WAV at the original rate."""
    n = min(len(c) for c in chans)
    mono = [(chans[0][i] + chans[1][i]) * 0.5 for i in range(n)]
    dc = sum(mono) / max(1, n)
    mono = [s - dc for s in mono]

    # Remove the first/last few samples' raggedness without changing pitch.
    fade = min(int(rate * 0.004), n // 8)
    for i in range(fade):
        f = float(i + 1) / (fade + 1)
        mono[i] *= f
        mono[n - 1 - i] *= f

    pcm = [ds.clamp16(int(round(s))) for s in mono]
    payload = struct.pack('<%dh' % len(pcm), *pcm)
    header = b'RIFF' + struct.pack('<I', 36 + len(payload)) + b'WAVE'
    header += b'fmt ' + struct.pack('<IHHIIHH', 16, 1, 1, rate, rate * 2, 2, 16)
    header += b'data' + struct.pack('<I', len(payload))
    with open(path, 'wb') as f:
        f.write(header)
        f.write(payload)

    peak = max((abs(s) for s in pcm), default=0)
    rms = (sum(s * s for s in pcm) / max(1, n)) ** 0.5
    return n, peak, rms


def main():
    if '--if-stale' in sys.argv[1:] and not is_stale():
        print('flute base tone up to date -- skipping decode')
        return
    rate, spb, chans = ds.decode(SRC)
    ratio = ds.check_no_block_buzz(chans, spb, 'flute.wav')
    n, peak, rms = write_base(DST, rate, chans)
    if n < 8000 or peak < 1000 or rms < 100:
        raise SystemExit('flute decode suspicious (n=%d peak=%d rms=%.0f)' % (n, peak, rms))
    print('flute.wav -> flute_base.wav: %d frames @ %d Hz (%.3fs) peak=%d rms=%.0f boundary=%.2f'
          % (n, rate, n / float(rate), peak, rms, ratio))


if __name__ == '__main__':
    main()
