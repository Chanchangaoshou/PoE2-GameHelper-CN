namespace EssenceDetector
{
    using System;
    using System.Numerics;

    /// <summary>
    ///     Pure coordinate math for PoE 2 large-map projection and 8-way direction labels.
    ///     Projection constants match GameHelper2 3.0.3-CN Radar/Helper.cs and Radar/Radar.cs.
    /// </summary>
    public static class EssenceMapProjection
    {
        public const double CameraAngleRadians = 38.7 * Math.PI / 180.0;
        public const float WorldToGridRatio = 10.86957f;
        public const float LargeMapScaleBaseline = 0.187812f;
        public const float LargeMapXBias = 0.6f;
        public const float LargeMapYBias = 0.3f;

        /// <summary>
        ///     Projects a target grid coordinate onto the Large Map screen space.
        ///     Returns false if any input coordinate or projection scalar is non-finite.
        /// </summary>
        public static bool TryProjectGridToLargeMap(
            Vector2 playerGrid,
            float playerHeight,
            Vector2 targetGrid,
            float targetHeight,
            Vector2 largeMapCenter,
            double largeMapDiagonalLength,
            float largeMapZoom,
            float scaleMultiplier,
            out Vector2 screenPos)
        {
            screenPos = Vector2.Zero;
            if (!IsFinite(playerGrid) || !IsFinite(targetGrid) || !IsFinite(largeMapCenter) ||
                !float.IsFinite(playerHeight) || !float.IsFinite(targetHeight) ||
                !double.IsFinite(largeMapDiagonalLength) || largeMapDiagonalLength <= 0 ||
                !float.IsFinite(largeMapZoom) || largeMapZoom <= 0 ||
                !float.IsFinite(scaleMultiplier) || scaleMultiplier <= 0)
            {
                return false;
            }

            var modifiedScale = scaleMultiplier * largeMapZoom * LargeMapScaleBaseline;
            if (modifiedScale <= 1e-6f)
            {
                return false;
            }

            var mapScale = 240.0 / modifiedScale;
            var cos = (float)(largeMapDiagonalLength * Math.Cos(CameraAngleRadians) / mapScale);
            var sin = (float)(largeMapDiagonalLength * Math.Sin(CameraAngleRadians) / mapScale);

            var delta = targetGrid - playerGrid;
            var deltaZ = (targetHeight - playerHeight) / WorldToGridRatio;
            var mapDelta = new Vector2(
                (delta.X - delta.Y) * cos,
                (deltaZ - (delta.X + delta.Y)) * sin);

            var result = largeMapCenter + mapDelta;
            if (!IsFinite(result))
            {
                return false;
            }

            screenPos = result;
            return true;
        }

        /// <summary>
        ///     Computes Euclidean distance in PoE grid units between two 2D grid positions.
        /// </summary>
        public static float GridDistance(Vector2 from, Vector2 to)
        {
            if (!IsFinite(from) || !IsFinite(to))
            {
                return float.NaN;
            }

            return Vector2.Distance(from, to);
        }

        /// <summary>
        ///     Computes screen-aligned 8-way compass direction from player to target using
        ///     PoE's isometric projection (dx - dy = right, -(dx + dy) = down).
        /// </summary>
        public static string GetScreenDirectionLabel(Vector2 playerGrid, Vector2 targetGrid)
        {
            if (!IsFinite(playerGrid) || !IsFinite(targetGrid))
            {
                return string.Empty;
            }

            var delta = targetGrid - playerGrid;
            if (delta.LengthSquared() < 1f)
            {
                return "脚下";
            }

            // Isometric screen axes: +screenX = right, +screenY = down
            var screenX = delta.X - delta.Y;
            var screenY = -(delta.X + delta.Y);
            var angleDeg = Math.Atan2(screenY, screenX) * 180.0 / Math.PI;
            if (angleDeg < 0)
            {
                angleDeg += 360.0;
            }

            // 0 = East (Right), 90 = South (Down), 180 = West (Left), 270 = North (Up)
            return angleDeg switch
            {
                >= 337.5 or < 22.5 => "正右 (E)",
                >= 22.5 and < 67.5 => "右下 (SE)",
                >= 67.5 and < 112.5 => "正下 (S)",
                >= 112.5 and < 157.5 => "左下 (SW)",
                >= 157.5 and < 202.5 => "正左 (W)",
                >= 202.5 and < 247.5 => "左上 (NW)",
                >= 247.5 and < 292.5 => "正上 (N)",
                _ => "右上 (NE)",
            };
        }

        public static bool IsFinite(Vector2 v) => float.IsFinite(v.X) && float.IsFinite(v.Y);
    }
}
