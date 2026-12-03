using System;

namespace CustomStub
{
    internal struct HordeOrderUIBounds
    {
        internal float MinX, MinY, MaxX, MaxY;

        internal HordeOrderUIBounds(float minX, float minY, float maxX, float maxY)
        {
            MinX = minX; MinY = minY; MaxX = maxX; MaxY = maxY;
        }

        internal float Width { get { return MaxX - MinX; } }
        internal float Height { get { return MaxY - MinY; } }
        internal bool IsValid
        {
            get
            {
                return Finite(MinX) && Finite(MinY) && Finite(MaxX) && Finite(MaxY)
                    && Width > 0f && Height > 0f;
            }
        }

        internal static bool Finite(float value)
        {
            return !float.IsNaN(value) && !float.IsInfinity(value);
        }

        internal void Include(float x, float y)
        {
            MinX = Math.Min(MinX, x); MinY = Math.Min(MinY, y);
            MaxX = Math.Max(MaxX, x); MaxY = Math.Max(MaxY, y);
        }

        internal HordeOrderUIBounds Intersect(HordeOrderUIBounds other)
        {
            return new HordeOrderUIBounds(Math.Max(MinX, other.MinX), Math.Max(MinY, other.MinY),
                Math.Min(MaxX, other.MaxX), Math.Min(MaxY, other.MaxY));
        }

        internal HordeOrderUIBounds Inset(float x, float y)
        {
            x = Math.Min(x, Width * 0.25f);
            y = Math.Min(y, Height * 0.25f);
            return new HordeOrderUIBounds(MinX + x, MinY + y, MaxX - x, MaxY - y);
        }
    }

    internal static class HordeOrderUIGeometry
    {
        internal static float Fit(HordeOrderUIBounds visual, HordeOrderUIBounds available)
        {
            if (!visual.IsValid || !available.IsValid) return 1f;
            return Math.Min(1f, Math.Min(available.Width / visual.Width, available.Height / visual.Height));
        }

        internal static void Place(HordeOrderUIBounds visual, HordeOrderUIBounds available,
            float anchorX, float anchorY, float gap, out float x, out float y)
        {
            x = Clamp(anchorX - (visual.MinX + visual.MaxX) * 0.5f,
                available.MinX - visual.MinX, available.MaxX - visual.MaxX);
            y = Clamp(anchorY + gap - visual.MinY,
                available.MinY - visual.MinY, available.MaxY - visual.MaxY);
        }

        private static float Clamp(float value, float min, float max)
        {
            // A subpixel roundoff after fitting can invert the two limits.
            if (min > max) return (min + max) * 0.5f;
            return Math.Max(min, Math.Min(max, value));
        }
    }
}
