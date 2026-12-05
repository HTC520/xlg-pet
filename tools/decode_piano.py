"""Decode assets/music/piano.wav into a single mono PCM reference tone.

The 25 keyboard notes are generated at runtime by MusicKeys.cs, which resamples
this one reference tone by playback_rate = 2^((pitch-12)/12) (pitch 12 = C4 =
the original piano pitch).  The old reference tone was a flute sample; this
script produces the same shape of output from a real piano C4 single note.

Source: parisjava/wav-piano-sound, file wav/c2.wav, released into the public
domain (Unlicense).  https://github.com/parisjava/wav-piano-sound
It is a clean 16-bit stereo PCM piano note at 44100 Hz, ~262.5 Hz (C4),
~0.5 s long -- the same length as the old flute reference tone, so the
runtime resampling and note durations stay unchanged.

Unlike flute.wav (4-bit MS ADPCM), this source is plain PCM, so no ADPCM
decoder is needed: just downmix to mono, remove DC offset, apply tiny fades,
and write a standard 16-bit PCM WAV at the original rate.

Usage: python tools/decode_piano.py [--if-stale]
"""
import os
import struct
import sys
import wave

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.dirname(HERE)

SRC = os.path.join(ROOT, 'assets', 'music', 'piano.wav')
DST = os.path.join(ROOT, 'assets', 'music', 'piano_base.wav')


def is_stale():
    """True when the base PCM must be regenerated (or does not exist yet)."""
    if not os.path.exists(DST):
        return True
    newest = max(os.path.getmtime(SRC), os.path.getmtime(__file__))
    return os.path.getmtime(DST) + 2.0 < newest


def clamp16(v):
    if v > 32767:
        return 32767
    if v < -32768:
        return -32768
    return int(round(v))


def write_base(path, rate, chans):
    """Downmix stereo PCM to one 16-bit PCM WAV at the original rate."""
    n = min(len(c) for c in chans)
    if len(chans) == 1:
        mono = [float(s) for s in chans[0][:n]]
    else:
        mono = [sum(c[i] for c in chans) / float(len(chans)) for i in range(n)]

    # Remove DC offset without changing pitch.
    dc = sum(mono) / max(1, n)
    mono = [s - dc for s in mono]

    # Tiny fades to kill the click at the very first/last sample.  The piano
    # note already decays naturally, so keep the fades short (4 ms max).
    fade = min(int(rate * 0.004), n // 8)
    for i in range(fade):
        f = float(i + 1) / (fade + 1)
        mono[i] *= f
        mono[n - 1 - i] *= f

    pcm = [clamp16(s) for s in mono]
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
        print('piano base tone up to date -- skipping decode')
        return
    with wave.open(SRC, 'rb') as w:
        if w.getsampwidth() != 2:
            raise SystemExit('piano.wav must be 16-bit PCM')
        rate = w.getframerate()
        chans_n = w.getnchannels()
        raw = w.readframes(w.getnframes())
    vals = struct.unpack('<%dh' % (len(raw) // 2), raw)
    chans = [list(vals[i::chans_n]) for i in range(chans_n)]

    n, peak, rms = write_base(DST, rate, chans)
    if n < 8000 or peak < 1000 or rms < 100:
        raise SystemExit('piano decode suspicious (n=%d peak=%d rms=%.0f)' % (n, peak, rms))
    print('piano.wav -> piano_base.wav: %d frames @ %d Hz (%.3fs) peak=%d rms=%.0f'
          % (n, rate, n / float(rate), peak, rms))


if __name__ == '__main__':
    main()
