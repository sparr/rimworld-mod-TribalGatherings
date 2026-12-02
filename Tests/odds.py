#!/usr/bin/env python3
"""Compares tribal gathering outcome odds: VFE Tribals' ritual version and this mod's.

Usage: Tests/odds.py

VFE Tribals (its Defs, and the game's RitualOutcomeEffectWorker_FromQuality):
quality = participant count curve + total Intellectual curve + 0.1 at a campfire,
times 1.0 for a completed ritual. The two bad outcomes keep their weight (0.05,
0.25); the two good ones are weighted by quality (0.6 q, 0.1 q).

This mod (DESIGN.md): QualityUtility.GenerateQualityCreatedByPawn(level), whose
center comes from the skill level and whose roll is a Gaussian with width 0.6
below the center and 0.8 above, truncated to a quality category.
"""
import math

# QualityUtility.GenerateQualityCreatedByPawn: center for skill levels 0 to 20.
CENTER = [0.7, 1.1, 1.5, 1.8, 2.0, 2.2, 2.4, 2.6, 2.8, 2.95, 3.1,
          3.25, 3.4, 3.5, 3.6, 3.7, 3.8, 3.9, 4.0, 4.1, 4.2]


def phi(x):
    return 0.5 * (1 + math.erf(x / math.sqrt(2)))


def below(x, center):
    """P(roll < x) for Rand.GaussianAsymmetric(center, 0.6, 0.8)."""
    if x <= center:
        return phi((x - center) / 0.6) * 1.0
    return 0.5 + (phi((x - center) / 0.8) - 0.5)


def curve(points, x):
    if x <= points[0][0]:
        return points[0][1]
    for (x0, y0), (x1, y1) in zip(points, points[1:]):
        if x <= x1:
            return y0 + (y1 - y0) * (x - x0) / (x1 - x0)
    return points[-1][1]


def vfe(n, skill, campfire):
    q = curve([(1, 0), (5, 0.15), (10, 0.25)], n) + curve([(0, 0), (50, 0.5), (100, 1)], n * skill)
    q = min(q + (0.1 if campfire else 0), 1)
    w = [0.05, 0.25, 0.6 * q, 0.1 * q]
    return [x / sum(w) for x in w]


def mine(n, skill, campfire):
    level = 1 + round(skill / 4) + (1 if n >= 5 else 0) + (1 if n >= 10 else 0) + (1 if campfire else 0)
    c = CENTER[max(0, min(20, level))]
    # Truncation to int: below 1 is awful, [1,2) poor, [2,4) normal or good, 4 and up excellent or better.
    return [below(1, c), below(2, c) - below(1, c), below(4, c) - below(2, c), 1 - below(4, c)]


def main():
    print("attendees  skill  campfire   VFE: inef unin enco insp   this mod: inef unin enco insp")
    for n, skill in [(1, 3), (3, 4), (3, 6), (5, 6), (8, 8), (10, 10), (12, 14)]:
        for fire in (False, True):
            a, b = vfe(n, skill, fire), mine(n, skill, fire)
            fmt = lambda p: " ".join(f"{x * 100:4.0f}" for x in p)
            print(f"{n:9}  {skill:5}  {str(fire):8}   {fmt(a)}         {fmt(b)}")


if __name__ == "__main__":
    main()
