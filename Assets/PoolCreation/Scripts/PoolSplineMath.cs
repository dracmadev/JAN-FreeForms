using System.Collections.Generic;
using UnityEngine;

namespace PoolCreator
{
    public static class PoolSplineMath
    {
        
        public static List<Vector3> EvaluateClosedSpline(IReadOnlyList<PoolPoint> points, int samplesPerSegment)
        {
            var result = new List<Vector3>();
            int n = points.Count;
            if (n < 3) return result;

            for (int i = 0; i < n; i++)
            {
                PoolPoint p0 = points[i];
                PoolPoint p1 = points[(i + 1) % n];

                Vector3 a = p0.transform.position;
                Vector3 b = p0.TangentOutWorld;
                Vector3 c = p1.TangentInWorld;
                Vector3 d = p1.transform.position;

                for (int s = 0; s < samplesPerSegment; s++)
                {
                    float t = s / (float)samplesPerSegment;
                    result.Add(CubicBezier(a, b, c, d, t));
                }
            }
            return result;
        }

        
        public static List<Vector3> EvaluateOpenSpline(IReadOnlyList<PoolPoint> points, int samplesPerSegment)
        {
            var result = new List<Vector3>();
            int n = points.Count;
            if (n == 0) return result;
            if (n == 1) { result.Add(points[0].transform.position); return result; }

            for (int i = 0; i < n - 1; i++)
            {
                PoolPoint p0 = points[i];
                PoolPoint p1 = points[i + 1];

                Vector3 a = p0.transform.position;
                Vector3 b = p0.TangentOutWorld;
                Vector3 c = p1.TangentInWorld;
                Vector3 d = p1.transform.position;

                for (int s = 0; s < samplesPerSegment; s++)
                {
                    float t = s / (float)samplesPerSegment;
                    result.Add(CubicBezier(a, b, c, d, t));
                }
            }
            result.Add(points[n - 1].transform.position);
            return result;
        }

        public static Vector3 CubicBezier(Vector3 a, Vector3 b, Vector3 c, Vector3 d, float t)
        {
            float u = 1f - t;
            return u * u * u * a
                 + 3f * u * u * t * b
                 + 3f * u * t * t * c
                 + t * t * t * d;
        }
    }
}