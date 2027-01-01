using System.Runtime.CompilerServices;
using UnityEngine;

namespace SpaceStuff
{
    public struct Quadrilateral
    {
        private static readonly Quadrilateral _zeroQuad = new Quadrilateral(Vector2.zero, Vector2.zero, Vector2.zero, Vector2.zero);

        /// <summary>
        /// Bottom left corner
        /// </summary>
        public Vector2 p1;
        /// <summary>
        /// Top left corner
        /// </summary>
        public Vector2 p2;
        /// <summary>
        /// Top right corner
        /// </summary>
        public Vector2 p3;
        /// <summary>
        /// Bottom right corner
        /// </summary>
        public Vector2 p4;

        public Quadrilateral(Vector2 p1, Vector2 p2, Vector2 p3, Vector2 p4)
        {
            this.p1 = p1;
            this.p2 = p2;
            this.p3 = p3;
            this.p4 = p4;
        }

        public static Quadrilateral zero
        {
            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            get
            {
                return _zeroQuad;
            }
        }
    }
    public static class SpaceGeometry
    {
        public static bool QuadrilateralIsZero(Quadrilateral quad)
        {
            return quad.p1 == Vector2.zero && quad.p2 == Vector2.zero && quad.p3 == Vector2.zero && quad.p4 == Vector2.zero;
        }

        /// <summary>
        /// Gets the world axis-aligned bounding box of a set of renderers relative to a camera.
        /// </summary>
        /// <param name="renderers"></param>
        /// <param name="camera"></param>
        /// <returns>The axis-aligned bounding box.</returns>
        public static Quadrilateral GetAxisAlignedBoundingBox(Renderer[] renderers, Camera camera)
        {
            if (renderers.Length == 0)
            {
                return Quadrilateral.zero;
            }

            Vector3 min = renderers[0].bounds.min;
            Vector3 max = renderers[0].bounds.max;

            for (int i = 1; i < renderers.Length; i++)
            {
                Bounds bounds = renderers[i].bounds;
                min = Vector3.Min(min, bounds.min);
                max = Vector3.Max(max, bounds.max);
            }

            Vector2 minScreen = camera.WorldToScreenPoint(min);
            Vector2 maxScreen = camera.WorldToScreenPoint(max);

            return new Quadrilateral(
                minScreen,
                new Vector2(minScreen.x, maxScreen.y),
                maxScreen,
                new Vector2(maxScreen.x, minScreen.y)
            );
        }

        /// <summary>
        /// Rotates a set of points by a given angle counterclockwise in radians around the pivot point.
        /// </summary>
        /// <param name="points">2D points to rotate</param>
        /// <param name="pivot">The point to rotate around</param>
        /// <param name="angle">Angle in radians</param>
        /// <returns>Array of rotated points.</returns>
        public static Vector2[] RotatePoints(Vector2[] points, Vector2 pivot, float angle)
        {
            Vector2[] rotatedPoints = new Vector2[points.Length];
            float cos = Mathf.Cos(angle);
            float sin = Mathf.Sin(angle);
            for (int i = 0; i < points.Length; i++)
            {
                Vector2 point = points[i] - pivot;
                rotatedPoints[i] = new Vector2((point.x * cos) - (point.y * sin), (point.x * sin) + (point.y * cos)) + pivot;
            }
            return rotatedPoints;
        }

        /// <summary>
        /// Rotates a quadrilateral by a given angle counterclockwise in radians around the pivot point.
        /// </summary>
        /// <param name="quad">Quadrilateral to rotate</param>
        /// <param name="pivot">The point to rotate around</param>
        /// <param name="angle">Angle in radians</param>
        /// <returns>Rotated quadrilateral.</returns>
        public static Quadrilateral RotateQuadrilateral(Quadrilateral quad, Vector2 pivot, float angle)
        {
            Vector2[] points = new Vector2[4] { quad.p1, quad.p2, quad.p3, quad.p4 };
            Vector2[] rotatedPoints = RotatePoints(points, pivot, angle);
            return new Quadrilateral(rotatedPoints[0], rotatedPoints[1], rotatedPoints[2], rotatedPoints[3]);
        }

        /// <summary>
        /// Gets the minimum bounding box of a set of renderers relative to a camera, rotated to better fit the renderers. This is more expensive than GetAxisAlignedBoundingBox but can provide a tighter fit.
        /// </summary>
        /// <param name="renderers"></param>
        /// <param name="camera"></param>
        /// <returns>The minimum rotated bounding box in 2D space.</returns>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static Quadrilateral GetMinimumBoundingBox(Renderer[] renderers, Camera camera)
        {
            if (renderers.Length == 0)
            {
                return Quadrilateral.zero;
            }

            Vector3[] corners = new Vector3[8];
            Vector2 min = new Vector2(float.MaxValue, float.MaxValue);
            Vector2 max = new Vector2(float.MinValue, float.MinValue);
            bool visible = false;
            Matrix4x4 viewProjection = camera.projectionMatrix * camera.worldToCameraMatrix;
            foreach (Renderer renderer in renderers)
            {
                Bounds localBounds = renderer.localBounds;
                Vector3 boundsMin = localBounds.min;
                Vector3 boundsMax = localBounds.max;

                corners[0] = new Vector3(boundsMin.x, boundsMin.y, boundsMin.z);
                corners[1] = new Vector3(boundsMin.x, boundsMin.y, boundsMax.z);
                corners[2] = new Vector3(boundsMin.x, boundsMax.y, boundsMin.z);
                corners[3] = new Vector3(boundsMin.x, boundsMax.y, boundsMax.z);
                corners[4] = new Vector3(boundsMax.x, boundsMin.y, boundsMin.z);
                corners[5] = new Vector3(boundsMax.x, boundsMin.y, boundsMax.z);
                corners[6] = new Vector3(boundsMax.x, boundsMax.y, boundsMin.z);
                corners[7] = new Vector3(boundsMax.x, boundsMax.y, boundsMax.z);

                Matrix4x4 localToClip = viewProjection * renderer.localToWorldMatrix;

                for (int i = 0; i < 8; i++)
                {
                    Vector4 clip = localToClip * new Vector4(
                        corners[i].x,
                        corners[i].y,
                        corners[i].z,
                        1f
                    );

                    if (clip.w <= 0) // Point is behind the camera
                    {
                        continue;
                    }

                    visible = true;

                    float invW = 1f / clip.w;
                    Vector2 screen = new Vector2(
                        ((clip.x * invW * 0.5f) + 0.5f) * camera.pixelWidth,
                        ((clip.y * invW * 0.5f) + 0.5f) * camera.pixelHeight
                    );

                    min = Vector2.Min(min, screen);
                    max = Vector2.Max(max, screen);
                }
            }

            if (!visible)
            {
                return Quadrilateral.zero;
            }

            return new Quadrilateral(
                min,
                new Vector2(min.x, max.y),
                max,
                new Vector2(max.x, min.y)
            );
        }

        /// <summary>
        /// Gets the minimum bounding box of an ellipsoid defined by its center, scale, and rotation relative to a camera.
        /// </summary>
        /// <param name="center"></param>
        /// <param name="scale"></param>
        /// <param name="rotation"></param>
        /// <param name="camera"></param>
        /// <returns></returns>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static Quadrilateral GetEllipsoidBoundingBox(Vector3 center, Vector3 scale, Quaternion rotation, Camera camera)
        {
            Vector3 right = rotation * Vector3.right * scale.x;
            Vector3 up = rotation * Vector3.up * scale.y;
            Vector3 forward = rotation * Vector3.forward * scale.z;

            Vector3[] corners =
            {
                center - right - up - forward,
                center - right - up + forward,
                center - right + up - forward,
                center - right + up + forward,
                center + right - up - forward,
                center + right - up + forward,
                center + right + up - forward,
                center + right + up + forward
            };

            Vector2 min = new Vector2(float.MaxValue, float.MaxValue);
            Vector2 max = new Vector2(float.MinValue, float.MinValue);
            bool visible = false;
            Matrix4x4 viewProjection = camera.projectionMatrix * camera.worldToCameraMatrix;
            for (int i = 0; i < 8; i++)
            {
                Vector4 clip = viewProjection * new Vector4(
                    corners[i].x,
                    corners[i].y,
                    corners[i].z,
                    1f
                );

                if (clip.w <= 0) // Point is behind the camera
                {
                    continue;
                }

                visible = true;

                float invW = 1f / clip.w;
                Vector2 screen = new Vector2(
                    ((clip.x * invW * 0.5f) + 0.5f) * camera.pixelWidth,
                    ((clip.y * invW * 0.5f) + 0.5f) * camera.pixelHeight
                );

                min = Vector2.Min(min, screen);
                max = Vector2.Max(max, screen);
            }

            if (!visible)
            {
                return Quadrilateral.zero;
            }

            return new Quadrilateral(
                min,
                new Vector2(min.x, max.y),
                max,
                new Vector2(max.x, min.y)
            );
        }
    }
}
