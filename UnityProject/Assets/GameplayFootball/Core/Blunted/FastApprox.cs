// Port of the parts of fastapprox.h used by the game.
//
// Copyright (C) 2011 Paul Mineiro
// All rights reserved.
//
// Redistribution and use in source and binary forms, with or without modification, are permitted
// provided that the following conditions are met:
//
//     * Redistributions of source code must retain the above copyright notice, this list of
//     conditions and the following disclaimer.
//
//     * Redistributions in binary form must reproduce the above copyright notice, this list of
//     conditions and the following disclaimer in the documentation and/or other materials
//     provided with the distribution.
//
//     * Neither the name of Paul Mineiro nor the names of other contributors may be used to
//     endorse or promote products derived from this software without specific prior written
//     permission.
//
// THIS SOFTWARE IS PROVIDED BY THE COPYRIGHT HOLDERS AND CONTRIBUTORS "AS IS" AND ANY EXPRESS OR
// IMPLIED WARRANTIES, INCLUDING, BUT NOT LIMITED TO, THE IMPLIED WARRANTIES OF MERCHANTABILITY AND
// FITNESS FOR A PARTICULAR PURPOSE ARE DISCLAIMED. IN NO EVENT SHALL THE COPYRIGHT OWNER OR
// CONTRIBUTORS BE LIABLE FOR ANY DIRECT, INDIRECT, INCIDENTAL, SPECIAL, EXEMPLARY, OR CONSEQUENTIAL
// DAMAGES (INCLUDING, BUT NOT LIMITED TO, PROCUREMENT OF SUBSTITUTE GOODS OR SERVICES; LOSS OF USE,
// DATA, OR PROFITS; OR BUSINESS INTERRUPTION) HOWEVER CAUSED AND ON ANY THEORY OF LIABILITY, WHETHER
// IN CONTRACT, STRICT LIABILITY, OR TORT (INCLUDING NEGLIGENCE OR OTHERWISE) ARISING IN ANY WAY OUT
// OF THE USE OF THIS SOFTWARE, EVEN IF ADVISED OF THE POSSIBILITY OF SUCH DAMAGE.
//
// Contact: Paul Mineiro <paul@mineiro.com>
//
// These are deliberately *approximate* functions (error up to ~1%). The ball's magnus effect and
// parts of the AI were tuned with them, so they must NOT be replaced by Math.Pow & co.
// The port is bit-exact: same float arithmetic, same float->uint truncation, same reinterpretation.

using System;

namespace GameplayFootball.Blunted
{
    public static class FastApprox
    {
        public static float fastpow2(float p)
        {
            float offset = (p < 0) ? 1.0f : 0.0f;
            float clipp = (p < -126) ? -126.0f : p;
            int w = (int)clipp;
            float z = clipp - w + offset;
            // C++: union { uint32_t i; float f; } v = { (uint32_t)((1 << 23) * (...)) };
            float value = (1 << 23) * (clipp + 121.2740575f + 27.7280233f / (4.84252568f - z) - 1.49012907f * z);
            uint i = FloatToUInt32(value);
            return BitConverter.Int32BitsToSingle(unchecked((int)i));
        }

        public static float fastexp(float p)
        {
            return fastpow2(1.442695040f * p);
        }

        public static float fasterpow2(float p)
        {
            float clipp = (p < -126) ? -126.0f : p;
            uint i = FloatToUInt32((1 << 23) * (clipp + 126.94269504f));
            return BitConverter.Int32BitsToSingle(unchecked((int)i));
        }

        public static float fasterexp(float p)
        {
            return fasterpow2(1.442695040f * p);
        }

        public static float fastlog2(float x)
        {
            uint vxi = unchecked((uint)BitConverter.SingleToInt32Bits(x));
            uint mxi = (vxi & 0x007FFFFF) | 0x3f000000;
            float mxf = BitConverter.Int32BitsToSingle(unchecked((int)mxi));
            float y = vxi; // uint32 -> float (round to nearest), same as C++
            y *= 1.1920928955078125e-7f;

            return y - 124.22551499f
                     - 1.498030302f * mxf
                     - 1.72587999f / (0.3520887068f + mxf);
        }

        public static float fastlog(float x)
        {
            return 0.69314718f * fastlog2(x);
        }

        public static float fasterlog2(float x)
        {
            uint vxi = unchecked((uint)BitConverter.SingleToInt32Bits(x));
            float y = vxi;
            y *= 1.1920928955078125e-7f;
            return y - 126.94269504f;
        }

        public static float fasterlog(float x)
        {
            return 0.69314718f * fasterlog2(x);
        }

        public static float fastpow(float x, float p)
        {
            return fastpow2(p * fastlog2(x));
        }

        /// <summary>
        /// float -> uint32 conversion as performed by x86-64/ARM64 C++ compilers for in-range values
        /// (truncation toward zero). Out-of-range values are undefined behaviour in C++; they cannot
        /// occur for the clipped inputs used above.
        /// </summary>
        static uint FloatToUInt32(float value)
        {
            if (value <= 0) return 0;
            if (value >= 4294967296.0f) return uint.MaxValue;
            return (uint)value;
        }
    }
}
