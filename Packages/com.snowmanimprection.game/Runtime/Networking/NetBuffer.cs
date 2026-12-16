// Snowman Imprection - multiplayer
// Small little-endian byte writer/reader used by every network message.

using System;
using System.Text;
using UnityEngine;

namespace SnowmanImprection.Net
{
    public class NetWriter
    {
        byte[] buf = new byte[1200];
        public int Length { get; private set; }
        public byte[] Buffer => buf;

        public NetWriter Reset() { Length = 0; return this; }
        void Ensure(int n) { if (Length + n > buf.Length) Array.Resize(ref buf, Math.Max(buf.Length * 2, Length + n)); }

        public void U8(byte v) { Ensure(1); buf[Length++] = v; }
        public void Bool(bool v) => U8(v ? (byte)1 : (byte)0);
        public void U16(ushort v) { Ensure(2); buf[Length++] = (byte)v; buf[Length++] = (byte)(v >> 8); }
        public void U32(uint v) { Ensure(4); for (int i = 0; i < 4; i++) buf[Length++] = (byte)(v >> (8 * i)); }
        public void F32(float v) => U32((uint)BitConverter.SingleToInt32Bits(v));
        public void Vec3(Vector3 v) { F32(v.x); F32(v.y); F32(v.z); }
        /// Quaternion in 7 bytes ("smallest three"): index of the largest component plus the
        /// other three as 16-bit values. Plenty of precision for heads and hands.
        public void Quat(Quaternion q)
        {
            int big = 0; float bigAbs = Mathf.Abs(q.x);
            if (Mathf.Abs(q.y) > bigAbs) { big = 1; bigAbs = Mathf.Abs(q.y); }
            if (Mathf.Abs(q.z) > bigAbs) { big = 2; bigAbs = Mathf.Abs(q.z); }
            if (Mathf.Abs(q.w) > bigAbs) { big = 3; }
            float sign = q[big] < 0 ? -1f : 1f;
            U8((byte)big);
            for (int i = 0; i < 4; i++)
                if (i != big) U16((ushort)Mathf.RoundToInt((Mathf.Clamp(q[i] * sign, -0.7072f, 0.7072f) / 0.7072f * 32767f) + 32767f));
        }
        public void Bytes(byte[] src, int offset, int count) { Ensure(count); System.Buffer.BlockCopy(src, offset, buf, Length, count); Length += count; }
        public void Str(string s)
        {
            var b = Encoding.UTF8.GetBytes(s ?? "");
            int n = Math.Min(b.Length, 255); U8((byte)n); Bytes(b, 0, n);
        }
    }

    public class NetReader
    {
        byte[] buf; int pos, end;
        public int Remaining => end - pos;
        public int Position => pos;
        public byte[] Buffer => buf;

        public NetReader Set(byte[] b, int offset, int count) { buf = b; pos = offset; end = offset + count; return this; }

        public byte U8() { if (pos >= end) throw new IndexOutOfRangeException(); return buf[pos++]; }
        public bool Bool() => U8() != 0;
        public ushort U16() { ushort v = (ushort)(U8() | (U8() << 8)); return v; }
        public uint U32() { uint v = 0; for (int i = 0; i < 4; i++) v |= (uint)U8() << (8 * i); return v; }
        /// Floats from the network are checked: NaN, infinity or absurd values (from a broken or modded
        /// client) throw, and the message is dropped instead of breaking physics or interpolation.
        public float F32()
        {
            float f = BitConverter.Int32BitsToSingle((int)U32());
            if (float.IsNaN(f) || float.IsInfinity(f) || f > 1e7f || f < -1e7f) throw new InvalidOperationException("bad float");
            return f;
        }
        public Vector3 Vec3() => new Vector3(F32(), F32(), F32());
        public Quaternion Quat()
        {
            int big = U8() & 3;
            var q = new Quaternion(); float sum = 0;
            for (int i = 0; i < 4; i++)
            {
                if (i == big) continue;
                float v = (U16() - 32767f) / 32767f * 0.7072f;
                q[i] = v; sum += v * v;
            }
            q[big] = Mathf.Sqrt(Mathf.Max(0f, 1f - sum));
            return q;
        }
        public void Skip(int n) { pos += n; }
        public string Str() { int n = U8(); if (pos + n > end) throw new IndexOutOfRangeException(); var s = Encoding.UTF8.GetString(buf, pos, n); pos += n; return s; }
    }
}
