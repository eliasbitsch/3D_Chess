"""Spell sound for the B-button swarm: a soft whoosh under a rising, sparkling chime.

Synthesised, so there is no licence question: filtered noise swept upwards for the air,
a pentatonic arpeggio of bell partials for the sparkle, a little shimmer on top.
"""
import sys
import numpy as np
import wave

SR = 48000
DUR = 2.2
t = np.arange(int(SR * DUR)) / SR
rng = np.random.default_rng(3)

def env(t0, attack, decay):
    e = np.zeros_like(t)
    m = t >= t0
    tt = t[m] - t0
    e[m] = np.minimum(tt / attack, 1.0) * np.exp(-tt / decay)
    return e

# whoosh: noise through a sweeping one-pole band, swelling then fading
noise = rng.standard_normal(len(t))
cut = 400 + 5200 * (t / DUR) ** 1.5
y = np.zeros_like(noise); lp = 0.0; hp = 0.0
for i in range(len(t)):
    a = 1 - np.exp(-2 * np.pi * cut[i] / SR)
    lp += a * (noise[i] - lp)
    hp += 0.02 * (lp - hp)
    y[i] = lp - hp
whoosh = y * np.sin(np.pi * np.clip(t / (DUR * 0.85), 0, 1)) ** 2 * 0.35

# chime: rising pentatonic arpeggio, each note a small bell (inharmonic partials)
notes = [72, 74, 76, 79, 81, 84, 86, 88]
chime = np.zeros_like(t)
for k, n in enumerate(notes):
    f = 440 * 2 ** ((n - 69) / 12)
    start = 0.18 + k * 0.13
    e = env(start, 0.004, 0.55)
    for ratio, amp in ((1, 1.0), (2.76, 0.35), (5.4, 0.15)):
        chime += amp * e * np.sin(2 * np.pi * f * ratio * t)
chime *= 0.12

# shimmer: fast tremolo glitter riding on top in the second half
glitter = np.zeros_like(t)
for _ in range(60):
    t0 = rng.uniform(0.6, 1.9); f = rng.uniform(3000, 7000)
    glitter += env(t0, 0.002, 0.08) * np.sin(2 * np.pi * f * t) * rng.uniform(0.2, 0.6)
glitter *= 0.05

mix = whoosh + chime + glitter
# simple stereo spread: glitter wider than the rest
left = mix + 0.3 * glitter; right = mix - 0.3 * glitter
out = np.stack([left, right], 1)
out /= np.max(np.abs(out)) / 0.8
fade = np.minimum(1, (DUR - t) / 0.25)[:, None]
pcm = (np.clip(out * fade, -1, 1) * 32767).astype('<i2')
with wave.open(sys.argv[1], 'wb') as w:
    w.setnchannels(2); w.setsampwidth(2); w.setframerate(SR); w.writeframes(pcm.tobytes())
print("ok", sys.argv[1])
