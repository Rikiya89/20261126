using System;
using NUnit.Framework;
using Terraforge.Analysis;
using Unity.Collections;

namespace Terraforge.Tests
{
    /// <summary>T3.1: §3.7 suitability on a synthetic grid (slope supplied directly so thresholds are exact).</summary>
    public class SuitabilityTests
    {
        const int W = 20, H = 12;

        NativeArray<float> _h, _s;
        NativeArray<byte> _nd;
        Suitability _suit;

        static int I(int c, int r) => r * W + c;

        [SetUp]
        public void SetUp()
        {
            _h = new NativeArray<float>(W * H, Allocator.Persistent);
            _s = new NativeArray<float>(W * H, Allocator.Persistent);
            _nd = new NativeArray<byte>(W * H, Allocator.Persistent);
            for (int i = 0; i < W * H; i++) { _h[i] = 1000f; _s[i] = 10f; }

            // Slope threshold, exactly at and just above S_max = 15°.
            _s[I(2, 2)] = 15f;
            _s[I(3, 2)] = 15.001f;
            // Elevation band [800, 2000] m, inclusive.
            _h[I(4, 2)] = 799.9f;
            _h[I(5, 2)] = 800f;
            _h[I(6, 2)] = 2000f;
            _h[I(7, 2)] = 2000.1f;
            // Flat, level patch touching the SE border (cols 12–19, rows 6–11) → water where the whole 5×5 window is inside.
            for (int r = 6; r < H; r++) for (int c = 12; c < W; c++) _s[I(c, r)] = 0f;
            // NoData inside the water patch: excludes itself and every window touching it.
            _nd[I(18, 7)] = 1;
            _h[I(18, 7)] = float.NaN;
            _s[I(18, 7)] = float.NaN;
            // Flat but with 0.6 m relief (NE border, cols 14–19, rows 0–4) → never water.
            for (int r = 0; r <= 4; r++) for (int c = 14; c < W; c++) { _s[I(c, r)] = 0f; _h[I(c, r)] = (c + r) % 2 == 0 ? 1000f : 1000.6f; }

            var cols = new int[W];
            for (int c = 0; c < W; c++) cols[c] = c < 10 ? 0 : 1;
            var rows = new int[H];
            _suit = Suitability.Create(_h, _nd, _s, W, H, cols, rows, sectorCols: 2, sectorCount: 2);
            _suit.Run(SuitabilityParams.Default);
        }

        [TearDown]
        public void TearDown()
        {
            _suit?.Dispose();
            _h.Dispose(); _s.Dispose(); _nd.Dispose();
        }

        /// <summary>Independent brute-force reference of §3.7.</summary>
        byte Reference(int c, int r, SuitabilityParams p)
        {
            int i = I(c, r);
            if (_nd[i] != 0 || float.IsNaN(_s[i])) return SuitabilityClass.NoData;
            bool water = true;
            float lo = float.MaxValue, hi = float.MinValue;
            for (int dr = -2; dr <= 2 && water; dr++)
            for (int dc = -2; dc <= 2; dc++)
            {
                int j = I(Math.Clamp(c + dc, 0, W - 1), Math.Clamp(r + dr, 0, H - 1));
                if (_nd[j] != 0 || !(_s[j] < 0.5f)) { water = false; break; }
                lo = Math.Min(lo, _h[j]); hi = Math.Max(hi, _h[j]);
            }
            if (water && hi - lo < 0.5f) return SuitabilityClass.Water;
            return _s[i] <= p.SlopeMaxDeg && _h[i] >= p.ElevMinM && _h[i] <= p.ElevMaxM ? SuitabilityClass.Suitable : SuitabilityClass.Unsuitable;
        }

        [Test]
        public void T3_1_SyntheticGrid_ExpectedMask()
        {
            Assert.AreEqual(SuitabilityClass.Suitable, _suit.ClassAt(2, 2), "slope exactly S_max is suitable");
            Assert.AreEqual(SuitabilityClass.Unsuitable, _suit.ClassAt(3, 2), "slope just above S_max");
            Assert.AreEqual(SuitabilityClass.Unsuitable, _suit.ClassAt(4, 2), "below E_min");
            Assert.AreEqual(SuitabilityClass.Suitable, _suit.ClassAt(5, 2), "E_min inclusive");
            Assert.AreEqual(SuitabilityClass.Suitable, _suit.ClassAt(6, 2), "E_max inclusive");
            Assert.AreEqual(SuitabilityClass.Unsuitable, _suit.ClassAt(7, 2), "above E_max");
            Assert.AreEqual(SuitabilityClass.Suitable, _suit.ClassAt(0, 0), "border cell, plain criteria");

            Assert.AreEqual(SuitabilityClass.Water, _suit.ClassAt(14, 8), "interior of the flat patch");
            Assert.AreEqual(SuitabilityClass.Water, _suit.ClassAt(19, 11), "SE corner: clamped window stays inside the patch");
            Assert.AreEqual(SuitabilityClass.Suitable, _suit.ClassAt(12, 8), "patch edge: window reaches sloped cells → not water");
            Assert.AreEqual(SuitabilityClass.NoData, _suit.ClassAt(18, 7), "NoData");
            Assert.AreEqual(SuitabilityClass.Suitable, _suit.ClassAt(17, 8), "window touches NoData → not water");
            Assert.AreEqual(SuitabilityClass.Suitable, _suit.ClassAt(17, 2), "flat but 0.6 m relief → not water");
            Assert.AreEqual(SuitabilityClass.Suitable, _suit.ClassAt(19, 0), "NE corner, relief patch");

            for (int r = 0; r < H; r++)
            for (int c = 0; c < W; c++)
                Assert.AreEqual(Reference(c, r, SuitabilityParams.Default), _suit.ClassAt(c, r), $"cell ({c},{r})");
        }

        [Test]
        public void T3_1_SectorShare_EqualsBruteForce_AndParamsRerun()
        {
            foreach (var p in new[] { SuitabilityParams.Default, new SuitabilityParams { SlopeMaxDeg = 5f, ElevMinM = 900f, ElevMaxM = 1100f } })
            {
                _suit.Run(p);
                for (int k = 0; k < 2; k++)
                {
                    int valid = 0, good = 0;
                    for (int r = 0; r < H; r++)
                    for (int c = k * 10; c < k * 10 + 10; c++)
                    {
                        byte m = Reference(c, r, p);
                        Assert.AreEqual(m, _suit.ClassAt(c, r), $"cell ({c},{r}) params slope≤{p.SlopeMaxDeg}");
                        if (m == SuitabilityClass.NoData) continue;
                        valid++;
                        if (m == SuitabilityClass.Suitable) good++;
                    }
                    Assert.AreEqual((float)good / valid, _suit.SectorShare[k], 1e-6f, $"sector {k}");
                }
            }
            // Tighter slope limit (5°) turns the 10° background unsuitable.
            Assert.AreEqual(SuitabilityClass.Unsuitable, _suit.ClassAt(0, 0));
        }
    }
}
