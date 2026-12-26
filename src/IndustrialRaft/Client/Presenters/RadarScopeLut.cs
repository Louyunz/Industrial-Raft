using System;

namespace IndustrialRaft.Client.Presenters
{
    /// <summary>
    /// Pure C# (zero UnityEngine dependency) polar lookup table for the PPI radar scope.
    /// Eliminates per-pixel Sqrt/Atan2 calls during software rasterization.
    /// </summary>
    public sealed class RadarScopeLut
    {
        public const int DefaultScopeSize = 384;
        public const float DefaultRadiusRatio = 0.415f;

        public const byte FlagOutside = 0;
        public const byte FlagInside = 1;
        public const byte FlagGrid = 2;

        private const double TwoPi = Math.PI * 2.0;
        private const double RadToQuantized = 65536.0 / TwoPi;

        private static RadarScopeLut _shared384;

        public static RadarScopeLut Shared384
        {
            get
            {
                if (_shared384 == null)
                {
                    _shared384 = new RadarScopeLut(DefaultScopeSize, DefaultRadiusRatio);
                }
                return _shared384;
            }
        }

        public readonly int Size;
        public readonly float RadiusPx;
        public readonly byte[] PixelFlags;
        public readonly ushort[] AngleQuantized;
        public readonly float[] NormX;
        public readonly float[] NormY;

        public RadarScopeLut(int size, float radiusRatio)
        {
            Size = size;
            float half = size * 0.5f;
            RadiusPx = size * radiusRatio;
            float invR = 1f / RadiusPx;
            int total = size * size;

            PixelFlags = new byte[total];
            AngleQuantized = new ushort[total];
            NormX = new float[total];
            NormY = new float[total];

            for (int py = 0; py < size; py++)
            {
                float ny = (py - half) * invR;
                int rowOff = py * size;
                for (int px = 0; px < size; px++)
                {
                    float nx = (px - half) * invR;
                    int idx = rowOff + px;
                    NormX[idx] = nx;
                    NormY[idx] = ny;

                    float r2 = nx * nx + ny * ny;
                    if (r2 > 1.0f)
                    {
                        PixelFlags[idx] = FlagOutside;
                        AngleQuantized[idx] = 0;
                        continue;
                    }

                    double ang = Math.Atan2(nx, ny);
                    AngleQuantized[idx] = QuantizeAngle((float)ang);

                    float r = (float)Math.Sqrt(r2);
                    if (Math.Abs(r - 0.33f) < 0.009f
                        || Math.Abs(r - 0.66f) < 0.009f
                        || Math.Abs(r - 0.99f) < 0.013f
                        || Math.Abs(nx) < 0.0065f
                        || Math.Abs(ny) < 0.0065f)
                    {
                        PixelFlags[idx] = FlagGrid;
                    }
                    else
                    {
                        PixelFlags[idx] = FlagInside;
                    }
                }
            }
        }

        public static ushort QuantizeAngle(float radians)
        {
            double wrapped = radians % TwoPi;
            if (wrapped < 0.0)
            {
                wrapped += TwoPi;
            }
            int q = (int)Math.Floor(wrapped * RadToQuantized + 0.5);
            return (ushort)(q & 0xFFFF);
        }

        public static ushort QuantizeSweepWidth(float widthRadians)
        {
            if (widthRadians <= 0f)
            {
                return 0;
            }
            int q = (int)Math.Round(widthRadians * RadToQuantized);
            if (q < 1) return 1;
            if (q > 65535) return 65535;
            return (ushort)q;
        }
    }
}
