// TERRAFORGE T3.6 — SIMULATED resource field. Must stay bit-for-bit in step with Runtime/Rendering/ResourceField.cs (CPU reference).
// fBm of trilinear value noise (quintic fade) on an integer PCG hash lattice. No geological meaning.
#ifndef TF_RESOURCE_FIELD_NOISE
#define TF_RESOURCE_FIELD_NOISE

#define TF_RF_OCTAVES 4
#define TF_RF_BASE_WAVELENGTH 1500.0

uint TF_Hash(uint x)
{
    x = x * 747796405u + 2891336453u;
    uint w = ((x >> ((x >> 28u) + 4u)) ^ x) * 277803737u;
    return (w >> 22u) ^ w;
}

float TF_Lattice(uint seed, int3 c)
{
    uint h = TF_Hash(seed ^ TF_Hash((uint)c.x + TF_Hash((uint)c.y + TF_Hash((uint)c.z))));
    return (float)(h & 0x00FFFFFFu) / 16777215.0;
}

float TF_Mix(float a, float b, float t) { return a + (b - a) * t; }

float TF_ValueNoise(uint seed, float3 p)
{
    float3 i = floor(p);
    float3 f = p - i;
    float3 u = f * f * f * (f * (f * 6.0 - 15.0) + 10.0);
    int3 c = (int3)i;
    float x00 = TF_Mix(TF_Lattice(seed, c + int3(0, 0, 0)), TF_Lattice(seed, c + int3(1, 0, 0)), u.x);
    float x10 = TF_Mix(TF_Lattice(seed, c + int3(0, 1, 0)), TF_Lattice(seed, c + int3(1, 1, 0)), u.x);
    float x01 = TF_Mix(TF_Lattice(seed, c + int3(0, 0, 1)), TF_Lattice(seed, c + int3(1, 0, 1)), u.x);
    float x11 = TF_Mix(TF_Lattice(seed, c + int3(0, 1, 1)), TF_Lattice(seed, c + int3(1, 1, 1)), u.x);
    return TF_Mix(TF_Mix(x00, x10, u.y), TF_Mix(x01, x11, u.y), u.z);
}

// Local-frame metres → field value in [0, 1].
float TF_ResourceField(uint seed, float3 localM)
{
    float3 p = localM / TF_RF_BASE_WAVELENGTH;
    float sum = 0.0, amp = 0.5, norm = 0.0, freq = 1.0;
    [unroll] for (uint o = 0u; o < TF_RF_OCTAVES; o++)
    {
        sum += amp * TF_ValueNoise(seed + o * 1013904223u, p * freq);
        norm += amp;
        amp *= 0.5;
        freq *= 2.0;
    }
    return sum / norm;
}
#endif
