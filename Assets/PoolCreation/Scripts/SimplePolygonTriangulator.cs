using System.Collections.Generic;
using UnityEngine;

namespace PoolCreator
{
    public static class SimplePolygonTriangulator
    {
        public static List<int> Triangulate(IReadOnlyList<Vector2> polygon)
        {
            var indices = new List<int>();
            int n = polygon.Count;
            if (n < 3) return indices;

            var remaining = new List<int>(n);
            for (int i = 0; i < n; i++) remaining.Add(i);

            // Aseguramos orientación antihoraria (CCW) invirtiendo el orden de recorrido si hace falta.
            if (SignedArea(polygon) < 0f) remaining.Reverse();

            int guard = 0;
            int maxGuard = n * n; // evita bucles infinitos con polígonos degenerados
            while (remaining.Count > 3 && guard < maxGuard)
            {
                guard++;
                bool earFound = false;

                for (int i = 0; i < remaining.Count; i++)
                {
                    int iPrev = remaining[(i - 1 + remaining.Count) % remaining.Count];
                    int iCurr = remaining[i];
                    int iNext = remaining[(i + 1) % remaining.Count];

                    Vector2 a = polygon[iPrev];
                    Vector2 b = polygon[iCurr];
                    Vector2 c = polygon[iNext];

                    if (!IsConvex(a, b, c)) continue;

                    bool anyInside = false;
                    for (int j = 0; j < remaining.Count; j++)
                    {
                        int idx = remaining[j];
                        if (idx == iPrev || idx == iCurr || idx == iNext) continue;
                        if (PointInTriangle(polygon[idx], a, b, c)) { anyInside = true; break; }
                    }
                    if (anyInside) continue;

                    // Oreja válida: la recortamos
                    indices.Add(iPrev);
                    indices.Add(iCurr);
                    indices.Add(iNext);
                    remaining.RemoveAt(i);
                    earFound = true;
                    break;
                }

                if (!earFound) break; // polígono degenerado: salimos para no bloquear el hilo
            }

            if (remaining.Count == 3)
            {
                indices.Add(remaining[0]);
                indices.Add(remaining[1]);
                indices.Add(remaining[2]);
            }
            return indices;
        }

        static float SignedArea(IReadOnlyList<Vector2> polygon)
        {
            float area = 0f;
            for (int i = 0; i < polygon.Count; i++)
            {
                Vector2 p1 = polygon[i];
                Vector2 p2 = polygon[(i + 1) % polygon.Count];
                area += (p1.x * p2.y - p2.x * p1.y);
            }
            return area * 0.5f;
        }

        static bool IsConvex(Vector2 a, Vector2 b, Vector2 c) => Cross(b - a, c - b) > 0f;

        static float Cross(Vector2 v1, Vector2 v2) => v1.x * v2.y - v1.y * v2.x;

        static bool PointInTriangle(Vector2 p, Vector2 a, Vector2 b, Vector2 c)
        {
            float d1 = Cross(b - a, p - a);
            float d2 = Cross(c - b, p - b);
            float d3 = Cross(a - c, p - c);
            bool hasNeg = d1 < 0 || d2 < 0 || d3 < 0;
            bool hasPos = d1 > 0 || d2 > 0 || d3 > 0;
            return !(hasNeg && hasPos);
        }
    }
}
