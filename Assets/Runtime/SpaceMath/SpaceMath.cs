using System;
using System.Runtime.CompilerServices;
using UnityEngine;

namespace SpaceStuff
{
    public static class SpaceMath
    {
        public const double gravitation = 6.6743e-11;
        public const double stefanBoltzmann = 5.67e-8; // For luminosity
        public const double kilo = 1e3;
        public const double mega = 1e6;
        public const double giga = 1e9;
        public const double astronomicalUnit = 1.495978707e11;
        public const double lightYear = 9.46073e15;
        public const double c = 2.99792458e8;

        private const int minute = 60;
        private const int hour = 3600;
        private const int day = 86400;
        private const int year = 31536000;

        private const float epsilon = 0.0001f;

        public static Vector3d Rotate(this Vector3d vector, Quaternion rotation)
        {
            float num = rotation.x * 2f;
            float num2 = rotation.y * 2f;
            float num3 = rotation.z * 2f;
            float num4 = rotation.x * num;
            float num5 = rotation.y * num2;
            float num6 = rotation.z * num3;
            float num7 = rotation.x * num2;
            float num8 = rotation.x * num3;
            float num9 = rotation.y * num3;
            float num10 = rotation.w * num;
            float num11 = rotation.w * num2;
            float num12 = rotation.w * num3;
            Vector3d result = default;
            result.x = ((1f - (num5 + num6)) * vector.x) + ((num7 - num12) * vector.y) + ((num8 + num11) * vector.z);
            result.y = ((num7 + num12) * vector.x) + ((1f - (num4 + num6)) * vector.y) + ((num9 - num10) * vector.z);
            result.z = ((num8 - num11) * vector.x) + ((num9 + num10) * vector.y) + ((1f - (num4 + num5)) * vector.z);
            return result;
        }

        /// <summary>
        /// Normalizes an angle in degrees to the range [-180, 180].
        /// </summary>
        /// <param name="angle">Angle in degrees</param>
        /// <returns>Normalized angle in degrees</returns>
        public static float NormalizeAngle(float angle)
        {
            // Convert from (-infinity, infinity) to [-180, 180]
            angle %= 360f;

            if (angle > 180f)
            {
                angle -= 360f;
            }

            if (angle < -180f)
            {
                angle += 360f;
            }

            return angle;
        }

        /// <summary>
        /// Normalizes Euler angles to the range [-180, 180] for each axis.
        /// </summary>
        /// <param name="eulerAngles">Euler angles in degrees</param>
        /// <returns>Normalized Euler angles in degrees</returns>
        public static Vector3 NormalizeEulerAngles(this Vector3 eulerAngles)
        {
            float x = NormalizeAngle(eulerAngles.x);
            float y = NormalizeAngle(eulerAngles.y);
            float z = NormalizeAngle(eulerAngles.z);
            return new Vector3(x, y, z);
        }

        /// <summary>
        /// Clamps each component of a vector between the corresponding components of min and max.
        /// </summary>
        /// <param name="vector">The vector to clamp</param>
        /// <param name="min">The minimum values for each component</param>
        /// <param name="max">The maximum values for each component</param>
        /// <returns>The clamped vector</returns>
        public static Vector3 Clamp(Vector3 vector, Vector3 min, Vector3 max)
        {
            return new Vector3(Mathf.Clamp(vector.x, min.x, max.x), Mathf.Clamp(vector.y, min.y, max.y), Mathf.Clamp(vector.z, min.z, max.z));
        }

        /// <summary>
        /// Clamps each component of a vector between min and max.
        /// </summary>
        /// <param name="vector">The vector to clamp</param>
        /// <param name="min">The minimum value for each component</param>
        /// <param name="max">The maximum value for each component</param>
        /// <returns>The clamped vector</returns>
        public static Vector3 Clamp(Vector3 vector, float min, float max)
        {
            return new Vector3(Mathf.Clamp(vector.x, min, max), Mathf.Clamp(vector.y, min, max), Mathf.Clamp(vector.z, min, max));
        }

        /// <summary>
        /// Wraps each component of a vector between the corresponding components of min and max.
        /// </summary>
        /// <param name="vector">The vector to wrap</param>
        /// <param name="min">The minimum values for each component</param>
        /// <param name="max">The maximum values for each component</param>
        /// <returns>The wrapped vector</returns>
        public static Vector3 WrapClamp(Vector3 vector, Vector3 min, Vector3 max)
        {
            Vector3 returnVector = vector;
            if (vector.x < min.x)
            {
                returnVector.x = max.x;
            }
            else if (vector.x > max.x)
            {
                returnVector.x = min.x;
            }
            if (vector.y < min.y)
            {
                returnVector.y = max.y;
            }
            else if (vector.y > max.y)
            {
                returnVector.y = min.y;
            }
            if (vector.z < min.z)
            {
                returnVector.z = max.z;
            }
            else if (vector.z > max.z)
            {
                returnVector.z = min.z;
            }
            return returnVector;
        }

        /// <summary>
        /// Wraps each component of a vector between min and max.
        /// </summary>
        /// <param name="vector">The vector to wrap</param>
        /// <param name="min">The minimum value for each component</param>
        /// <param name="max">The maximum value for each component</param>
        /// <returns>The wrapped vector</returns>
        public static Vector3 WrapClamp(Vector3 vector, float min, float max)
        {
            Vector3 returnVector = vector;
            if (vector.x < min)
            {
                returnVector.x = max;
            }
            else if (vector.x > max)
            {
                returnVector.x = min;
            }
            if (vector.y < min)
            {
                returnVector.y = max;
            }
            else if (vector.y > max)
            {
                returnVector.y = min;
            }
            if (vector.z < min)
            {
                returnVector.z = max;
            }
            else if (vector.z > max)
            {
                returnVector.z = min;
            }
            return returnVector;
        }

        /// <summary>
        /// Formats a distance in meters to the largest appropriate unit (m, km, Mm, Gm, AU, or ly) with the specified number of decimal places.
        /// </summary>
        /// <param name="distance">Distance in meters</param>
        /// <param name="decimals">Number of decimal places to display</param>
        /// <returns>Formatted distance string</returns>
        public static string DistanceToFormattedString(double distance, string format)
        {
            if (distance < kilo)
            {
                return distance.ToString(format) + "m";
            }
            else if (distance < mega)
            {
                return (distance / kilo).ToString(format) + "km";
            }
            else if (distance < c * 100.0)
            {
                return (distance / c).ToString(format) + "ls";
            }
            else if (distance < astronomicalUnit * 100.0)
            {
                return (distance / astronomicalUnit).ToString(format) + "au";
            }

            return (distance / lightYear).ToString(format) + "ly";
        }

        /// <summary>
        /// Formats a speed in meters per second to the largest appropriate unit (m/s, km/s, Mm/s, or c) with the specified number of decimal places.
        /// </summary>
        /// <param name="speed">Speed in meters per second</param>
        /// <param name="decimals">Number of decimal places to display</param>
        /// <returns>Formatted speed string</returns>
        public static string SpeedToFormattedString(double speed, string format)
        {
            double absSpeed = Math.Abs(speed);

            if (absSpeed < kilo)
            {
                return speed.ToString(format) + "m/s";
            }
            else if (absSpeed < 0.01 * c)
            {
                return (speed / kilo).ToString(format) + "km/s";
            }

            return (speed / c).ToString(format) + "c";
        }

        /// <summary>
        /// Formats a time in seconds to the largest appropriate unit (seconds, minutes, hours, days, or years) with the specified number of decimal places.
        /// </summary>
        /// <param name="seconds"></param>
        /// <param name="decimals">Number of decimal places to display</param>
        /// <returns>Formatted time string</returns>
        public static string SecondsToFormattedString(double seconds, string format)
        {
            if (seconds >= year)
            {
                return (seconds / year).ToString(format) + "years";
            }
            else if (seconds >= day)
            {
                return (seconds / day).ToString(format) + "days";
            }
            else if (seconds >= hour)
            {
                return (seconds / hour).ToString(format) + "hours";
            }
            else if (seconds >= minute)
            {
                return (seconds / minute).ToString(format) + "minutes";
            }
            return seconds.ToString(format) + "seconds";
        }

        public static Vector3d ToVector3d(this Vector3 vector)
        {
            return new Vector3d(vector.x, vector.y, vector.z);
        }

        public static Vector3 ToVector3(this Vector3d vector)
        {
            return new Vector3((float)vector.x, (float)vector.y, (float)vector.z);
        }

        public static GameObject GenerateModel(GameObject GO, int modelLayer, Material modelMaterial, int childDepth)
        {
            GameObject model = new GameObject
            {
                layer = modelLayer,
                name = GO.name + " Model"
            };
            if (GO.TryGetComponent<MeshFilter>(out var meshFilter))
            {
                MeshFilter modelMesh = model.AddComponent<MeshFilter>();
                MeshRenderer modelRenderer = model.AddComponent<MeshRenderer>();
                modelMesh.sharedMesh = meshFilter.sharedMesh;
                int materialsLength = meshFilter.GetComponent<MeshRenderer>().sharedMaterials.Length;
                Material[] modelMaterials = new Material[materialsLength];
                for (int i = 0; i < materialsLength; i++)
                {
                    modelMaterials[i] = modelMaterial;
                }
                modelRenderer.sharedMaterials = modelMaterials;
            }
            if (childDepth > 0)
            {
                foreach (Transform child in GO.transform)
                {
                    GameObject childModel = GenerateModel(child.gameObject, modelLayer, modelMaterial, childDepth - 1);
                    childModel.transform.SetLocalPositionAndRotation(child.localPosition, child.localRotation);
                    childModel.transform.SetParent(model.transform);
                }
            }

            return model;
        }

        public static Vector3d Round(this Vector3d vector, int digits)
        {
            Vector3d result = new Vector3d
            {
                x = Math.Round(vector.x, digits),
                y = Math.Round(vector.y, digits),
                z = Math.Round(vector.z, digits)
            };
            return result;
        }

        public static Vector3 Round(this Vector3 vector, int digits)
        {
            Vector3 result = new Vector3
            {
                x = (float)Math.Round(vector.x, digits),
                y = (float)Math.Round(vector.y, digits),
                z = (float)Math.Round(vector.z, digits)
            };
            return result;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static void TryRoot(double t, ref double best)
        {
            if (t > 0f)
            {
                best = Math.Min(best, t);
            }
        }

        /// <summary>
        /// Solves the quadratic equation: ax^2+bx+c=0 and returns the smallest positive real root.
        /// </summary>
        /// <param name="a"></param>
        /// <param name="b"></param>
        /// <param name="c"></param>
        /// <param name="best"></param>
        /// <returns>Smallest positive real root, or -1 if imaginary or negative.</returns>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static double SolveQuadratic(double a, double b, double c)
        {
            if (Math.Abs(a) < epsilon)
            {
                if (Math.Abs(b) < epsilon)
                {
                    return -1.0;
                }

                double x = -c / b;
                return x < 0 ? -1.0 : x;
            }
            // x = (-b +/- sqrt(b^2-4ac)) / 2a
            double discriminant = (b * b) - (4.0 * a * c);
            if (discriminant < 0.0)
            {
                return -1.0;
            }

            double sqrtD = Math.Sqrt(discriminant);
            double inv2a = 0.5 / a;
            double best = double.PositiveInfinity;
            TryRoot((-b + sqrtD) * inv2a, ref best);
            TryRoot((-b - sqrtD) * inv2a, ref best);
            return double.IsPositiveInfinity(best) ? -1.0 : best;
        }

        /// <summary>
        /// Calculates the time it will take for object A to arrive at object B given the closingAcceleration, closingVelocity, and distance from A to B
        /// </summary>
        /// <param name="closingAcceleration">m/s^2. + => accelerating towards B, - => accelerating away from B</param>
        /// <param name="closingVelocity">m/s. + => moving towards B, - => moving away from B</param>
        /// <param name="distance">Distance in meters between A and B</param>
        /// <returns>The time in seconds it will take for the object to arrive at the target, or -1 if it can never arrive.</returns>
        public static double CalculateArrivalTime(double distance, double closingVelocity, double closingAcceleration)
        {
            // dst = (1/2)At^2 + Vt
            // a = (1/2)A, b = V, c = -dst
            if (distance < epsilon)
            {
                return 0f;
            }

            return SolveQuadratic(0.5 * closingAcceleration, closingVelocity, -distance);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static void SolveBiquadratic(double p, double r, double shift, ref double best)
        {
            // x⁴ + p·x² + r = 0  →  u = x²,  u² + p·u + r = 0
            double disc = (p * p) - (4.0 * r);
            if (disc < 0.0)
            {
                return;
            }

            double sq = Math.Sqrt(disc);
            foreach (double u in new[] { (-p + sq) * 0.5, (-p - sq) * 0.5 })
            {
                if (u < 0.0)
                {
                    continue;
                }

                double xr = Math.Sqrt(u);
                TryRoot(xr + shift, ref best);
                TryRoot(-xr + shift, ref best);
            }
        }

        /// <summary>
        /// Solves   m³ + B·m² + C·m + D = 0.
        /// </summary>
        /// <param name="B"></param>
        /// <param name="C"></param>
        /// <param name="D"></param>
        /// <returns>1 or 3 real roots</returns>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static double[] SolveCubic(double B, double C, double D)
        {
            const double third = 1.0 / 3.0;
            const double twoPiThird = 2.0 * Math.PI * third;

            // Depress to  u³ + pu + q = 0  via  m = u − B/3
            double B2 = B * B;
            double p = C - (B2 * third);
            double q = D + (B * ((2.0 * B2 / 27.0) - (C * third)));
            double mShift = -B * third;

            // Δ > 0  ↔  three distinct real roots
            double delta = -((4.0 * p * p * p) + (27.0 * q * q));

            if (delta > 0.0)
            {
                // Trigonometric method (p < 0 is guaranteed when Δ > 0)
                double sqrtMp3 = Math.Sqrt(-p * third);
                double cosArg = Math.Max(-1.0, Math.Min(1.0, 1.5 * q / (p * sqrtMp3)));
                double theta = Math.Acos(cosArg) * third;
                double amp = 2.0 * sqrtMp3;
                return new[]
                {
                    (amp * Math.Cos(theta))               + mShift,
                    (amp * Math.Cos(theta - twoPiThird))  + mShift,
                    (amp * Math.Cos(theta + twoPiThird))  + mShift,
                };
            }
            else
            {
                // Cardano — one real root
                double hq = q * 0.5;
                double inner = Math.Max(0.0, (hq * hq) + (p * p * p / 27.0));
                double sqrtInner = Math.Sqrt(inner);
                return new[]
                {
                    Math.Cbrt(-hq + sqrtInner) + Math.Cbrt(-hq - sqrtInner) + mShift
                };
            }
        }

        public static double CalculateProjectileTime(Vector3d relativePosition, Vector3d relativeVelocity, Vector3d relativeAcceleration, double projectileSpeed)
        {
            // Equate projectile's displacement to the target's displacement
            // y = time
            // v_b = (x_i-x_b) + vy + (1/2)ay^2
            // 0 = -v_b + (x_i-x_b) + vy + (1/2)ay^2
            // Square both sides to remove vector component
            // ay^4 + by^3 + cy^2 + dy + e = 0
            // a = (1/4)|a|^2
            // b = dot(v, a)
            // c = |v|^2 + dot(x_i-x_b, a) - bulletSpeed^2
            // d = 2(dot(x_i-x_b, v)
            // e = |(x_i-x_b)|^2

            double a = 0.25 * relativeAcceleration.sqrMagnitude;
            double b = Vector3d.Dot(relativeVelocity, relativeAcceleration);
            double c = relativeVelocity.sqrMagnitude + Vector3d.Dot(relativePosition, relativeAcceleration) - (projectileSpeed * projectileSpeed);
            double d = 2.0 * Vector3d.Dot(relativePosition, relativeVelocity);
            double e = relativePosition.sqrMagnitude;

            if (a < epsilon)
            {
                // No relative acceleration, use quadratic instead
                return SolveQuadratic(c, d, e);
            }

            // Depress quartic to: y^4 + (b/a)y^3 + (c/a)y^2 + (d/a)y + e/a = 0
            // Let y = x-b/(4a)
            // x^4 + px^2 + qx + r = 0
            // p = (8ac - 3b^2) / (8a^2)
            // q = (b^3 - 4abc + 8(a^2)d) / (8a^3)
            // r = (16a(b^2)c - 64(a^2)bd - 3b^4 + 256(a^3)e) / 256a^4
            double inv_a = 1.0 / a;
            double inv_a2 = inv_a * inv_a;
            double b2 = b * b;
            //double p = (8.0*a*c - 3.0*b2) / (8.0*a*a);
            double p = (inv_a * c) - (0.375 * b2 * inv_a2);
            //double q = (b2*b - 4.0*a*b*c + 8.0*a*a*d) / 8*a*a*a;
            double q = (0.125 * b2 * b * inv_a2 * inv_a) - (0.5 * inv_a2 * b * c) + (d * inv_a);
            //double r = (16.0*a*b2*c - 64.0*a*a*b*d - 3.0*b2*b2 + 256.0*a*a*a*e) / 256*a*a*a*a;
            double r = (0.0625 * inv_a2 * inv_a * b2 * c) - (0.25 * inv_a2 * b * d) - (0.01171875 * inv_a2 * inv_a2 * b2 * b2) + (inv_a * e);

            double shift = -b * 0.25 * inv_a; // t = x + shift
            double t = double.PositiveInfinity;

            if (Math.Abs(q) < epsilon)
            {
                // Biquadratic shortcut
                SolveBiquadratic(p, r, shift, ref t);
                return double.IsPositiveInfinity(t) ? -1.0 : t;
            }

            // Now use Ferrari method to solve the 4 solutions
            // x^4 + px^2 + qx + r = (x^2 + sx + t)(x^2 + ux + v)
            // (s+u) = 0
            // (t+v+su) = p
            // (sv+tu) = q
            // tv = r
            // v = (2sr) / (s^3 + ps - q)
            // rs^6 + 2prs^4 + (rp^2 - 4r^2)s^2 = (q^2)r = 0
            // Find s²=m via resolvent cubic m³ + 2p·m² + (p²−4r)·m − q² = 0
            // Factor the quartic as (x² + sx + tv)(x² − sx + vv)
            // Any real root of the resolvent cubic works; the largest is most stable.
            double[] mRoots = SolveCubic(2.0 * p, (p * p) - (4.0 * r), -(q * q));
            double m = double.NegativeInfinity;
            foreach (double root in mRoots)
            {
                if (!double.IsNaN(root) && root > m)
                {
                    m = root;
                }
            }

            if (m < 0.0)
            {
                return -1.0; // quartic has no real roots
            }

            m = Math.Max(0.0, m); // numerical guard against tiny negative
            double s = Math.Sqrt(m);

            if (s < epsilon) // s ≈ 0: degenerate back to biquadratic
            {
                SolveBiquadratic(p, r, shift, ref t);
                return double.IsPositiveInfinity(t) ? -1.0 : t;
            }

            // tv = (s² + p − q/s) / 2,   vv = (s² + p + q/s) / 2
            double sp = m + p;
            double qos = q / s;
            double tv = (sp - qos) * 0.5;
            double vv = (sp + qos) * 0.5;

            // Quadratic 1: x² + sx + tv = 0,  roots x = (−s ± √(s²−4tv)) / 2
            double disc1 = m - (4.0 * tv);
            if (disc1 >= 0.0)
            {
                double sq1 = Math.Sqrt(disc1);
                TryRoot((0.5 * (-s + sq1)) + shift, ref t);
                TryRoot((0.5 * (-s - sq1)) + shift, ref t);
            }

            // Quadratic 2: x² − sx + vv = 0,  roots x = (s ± √(s²−4vv)) / 2
            double disc2 = m - (4.0 * vv);
            if (disc2 >= 0.0)
            {
                double sq2 = Math.Sqrt(disc2);
                TryRoot((0.5 * (s + sq2)) + shift, ref t);
                TryRoot((0.5 * (s - sq2)) + shift, ref t);
            }

            return double.IsPositiveInfinity(t) ? -1.0 : t;
        }

        public static double EstimateProjectileTime(Vector3d relativePosition, Vector3d relativeVelocity, Vector3d relativeAcceleration, double projectileSpeed)
        {
            double a = 0.25 * relativeAcceleration.sqrMagnitude;
            double b = Vector3d.Dot(relativeVelocity, relativeAcceleration);
            double c = relativeVelocity.sqrMagnitude + Vector3d.Dot(relativePosition, relativeAcceleration) - (projectileSpeed * projectileSpeed);
            double d = 2.0 * Vector3d.Dot(relativePosition, relativeVelocity);
            double e = relativePosition.sqrMagnitude;
            // Newton-Raphson method or Jenkins-Traub algorithm
            // x_n+1 = x_n - f(x_n)/f'(x_n)
            return -1.0;
        }

        /// <summary>
        /// Returns the square of the pixel size (diameter) of the object assumed to be a sphere with given radius on screen in pixels based on its given square distance from the camera's realPosition.
        /// </summary>
        /// <param name="sqrCameraDistance">Square distance from the camera in the actual world (using realPosition)</param>
        /// <returns>Pixel size (diameter) squared</returns>
        public static double CalculateSquarePixelSize(double sqrCameraDistance, double radius)
        {
            // screenSize = diameter * verticalScreenHeight / (2 * distance * tan(FOV/2))
            // = radius * verticalScreenHeight / (distance * tan(FOV/2))
            if (sqrCameraDistance < 0)
            {
                return -1.0;
            }

            if (sqrCameraDistance < double.Epsilon)
            {
                return Screen.height * Screen.height;
            }

            double tan = Math.Tan(Camera.main.fieldOfView * Mathf.Deg2Rad * 0.5);
            double sqrScreenSize = radius * radius * Screen.height * Screen.height / (sqrCameraDistance * tan * tan);
            return sqrScreenSize;
        }
    }
}
