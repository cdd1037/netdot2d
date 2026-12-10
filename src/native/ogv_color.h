#ifndef NETDOT2D_OGV_COLOR_H
#define NETDOT2D_OGV_COLOR_H

#include <stdint.h>
#if (defined(__aarch64__) && !defined(__AARCH64EB__)) || defined(_M_ARM64)
#if defined(_MSC_VER) && !defined(__clang__)
#include <arm64_neon.h>
#else
#include <arm_neon.h>
#endif
#include <string.h>
#define OGV_NEON 1 // Baseline Advanced SIMD on the supported little-endian ARM64 targets.
#elif defined(__x86_64__) || defined(_M_X64)
#include <emmintrin.h>
#include <string.h>
#define OGV_SSE2 1 // Baseline ISA on x86-64.
#endif

typedef struct { int r, g, b; } Chroma;

static inline Chroma chroma(uint8_t cb, uint8_t cr)
{
    int u = cb - 128, v = cr - 128;
    return (Chroma){409 * v, -100 * u - 208 * v, 516 * u};
}

static inline uint8_t rgb_channel(int value)
{
    // Truncation of a negative value is immaterial after clipping to zero.
    unsigned x = (unsigned)(value < 0 ? 0 : value) >> 8;
    return (uint8_t)(x > 255 ? 255 : x);
}

static inline void write_pixel(uint8_t *out, uint8_t y, Chroma c)
{
    int luma = 298 * (y - 16) + 128;
    out[0] = rgb_channel(luma + c.r);
    out[1] = rgb_channel(luma + c.g);
    out[2] = rgb_channel(luma + c.b);
    out[3] = 255;
}

#ifdef OGV_SSE2
typedef struct { __m128i lo, hi; } Wide;

static inline Wide luma8(const uint8_t *y)
{
    __m128i zero = _mm_setzero_si128();
    __m128i values = _mm_sub_epi16(_mm_unpacklo_epi8(_mm_loadl_epi64((const __m128i *)y), zero),
                                  _mm_set1_epi16(16));
    __m128i coefficients = _mm_set1_epi32(298);
    __m128i rounding = _mm_set1_epi32(128);
    return (Wide){
        _mm_add_epi32(_mm_madd_epi16(_mm_unpacklo_epi16(values, zero), coefficients), rounding),
        _mm_add_epi32(_mm_madd_epi16(_mm_unpackhi_epi16(values, zero), coefficients), rounding)
    };
}

static inline __m128i convert_channel(Wide y, __m128i c)
{
    __m128i lo = _mm_srai_epi32(_mm_add_epi32(y.lo, _mm_unpacklo_epi32(c, c)), 8);
    __m128i hi = _mm_srai_epi32(_mm_add_epi32(y.hi, _mm_unpackhi_epi32(c, c)), 8);
    return _mm_packus_epi16(_mm_packs_epi32(lo, hi), _mm_setzero_si128());
}

// Four U/V samples feed eight pixels, for both 4:2:0 and 4:2:2.
static inline void write_subsampled8(uint8_t *out, const uint8_t *y, const uint8_t *cb, const uint8_t *cr)
{
    int32_t u4, v4;
    memcpy(&u4, cb, sizeof u4);
    memcpy(&v4, cr, sizeof v4);
    __m128i zero = _mm_setzero_si128();
    __m128i u = _mm_unpacklo_epi8(_mm_cvtsi32_si128(u4), zero);
    __m128i v = _mm_unpacklo_epi8(_mm_cvtsi32_si128(v4), zero);
    __m128i uv = _mm_sub_epi16(_mm_unpacklo_epi16(u, v), _mm_set1_epi16(128));
    Wide luma = luma8(y);
    __m128i r = convert_channel(luma, _mm_madd_epi16(uv, _mm_set1_epi32(409 << 16)));
    __m128i g = convert_channel(luma, _mm_madd_epi16(uv, _mm_setr_epi16(-100,-208,-100,-208,-100,-208,-100,-208)));
    __m128i b = convert_channel(luma, _mm_madd_epi16(uv, _mm_set1_epi32(516)));
    __m128i rg = _mm_unpacklo_epi8(r, g);
    __m128i ba = _mm_unpacklo_epi8(b, _mm_set1_epi8(-1));
    _mm_storeu_si128((__m128i *)out, _mm_unpacklo_epi16(rg, ba));
    _mm_storeu_si128((__m128i *)(out + 16), _mm_unpackhi_epi16(rg, ba));
}
#elif defined(OGV_NEON)
static inline int16x4_t load_chroma4(const uint8_t *source)
{
    // The last SIMD group can end exactly at the end of a chroma row.
    uint32_t bytes;
    memcpy(&bytes, source, sizeof bytes);
    uint16x8_t widened = vmovl_u8(vcreate_u8(bytes));
    return vsub_s16(vreinterpret_s16_u16(vget_low_u16(widened)), vdup_n_s16(128));
}

static inline uint8x8_t convert_channel_neon(int32x4_t ylo, int32x4_t yhi, int32x4_t c)
{
    int32x4x2_t pairs = vzipq_s32(c, c);
    uint16x4_t lo = vqshrun_n_s32(vaddq_s32(ylo, pairs.val[0]), 8);
    uint16x4_t hi = vqshrun_n_s32(vaddq_s32(yhi, pairs.val[1]), 8);
    return vqmovn_u16(vcombine_u16(lo, hi));
}

// Same eight-pixel, four-chroma layout and fixed-point rounding as SSE2.
static inline void write_subsampled8(uint8_t *out, const uint8_t *y, const uint8_t *cb, const uint8_t *cr)
{
    int16x4_t u = load_chroma4(cb), v = load_chroma4(cr);
    int16x8_t values = vsubq_s16(vreinterpretq_s16_u16(vmovl_u8(vld1_u8(y))), vdupq_n_s16(16));
    int32x4_t round = vdupq_n_s32(128);
    int32x4_t ylo = vmlal_n_s16(round, vget_low_s16(values), 298);
    int32x4_t yhi = vmlal_n_s16(round, vget_high_s16(values), 298);
    uint8x8x4_t rgba;
    rgba.val[0] = convert_channel_neon(ylo, yhi, vmull_n_s16(v, 409));
    rgba.val[1] = convert_channel_neon(ylo, yhi, vmlal_n_s16(vmull_n_s16(u, -100), v, -208));
    rgba.val[2] = convert_channel_neon(ylo, yhi, vmull_n_s16(u, 516));
    rgba.val[3] = vdup_n_u8(255);
    vst4_u8(out, rgba);
}
#endif

static void write_subsampled_row(uint8_t *out, const uint8_t *y, const uint8_t *cb, const uint8_t *cr,
                                 unsigned x, unsigned end)
{
    // A cropped region can start on the second pixel that shares a chroma sample.
    if (x & 1) {
        write_pixel(out, y[x], chroma(cb[x >> 1], cr[x >> 1]));
        x++;
        out += 4;
    }
#if defined(OGV_SSE2) || defined(OGV_NEON)
    for (; x + 8 <= end; x += 8, out += 32)
        write_subsampled8(out, y + x, cb + (x >> 1), cr + (x >> 1));
#endif
    for (; x + 2 <= end; x += 2, out += 8) {
        Chroma c = chroma(cb[x >> 1], cr[x >> 1]);
        write_pixel(out, y[x], c);
        write_pixel(out + 4, y[x + 1], c);
    }
    if (x < end) write_pixel(out, y[x], chroma(cb[x >> 1], cr[x >> 1]));
}

#endif
