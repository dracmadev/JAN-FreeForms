using System.Collections.Generic;
using UnityEngine;

namespace PoolCreator
{
    /// <summary>
    /// Escalera de curva libre: el borde del ÚLTIMO peldaño (el más bajo, el que más entra en la
    /// piscina) es una Bezier cúbica que sale de la pared en startParam y vuelve a ella en endParam.
    /// Los peldaños de encima son esa curva desplazada hacia la pared una huella cada uno (recortados
    /// contra el contorno), así salen escaleras en diagonal que cortan una esquina, en abanico,
    /// semicirculares sobre una pared recta... según dónde estén los dos puntos de control.
    /// Los puntos de control se guardan relativos a la cuerda inicio→fin (ver StairsDefinition
    /// .freeCurvePoints), así la forma se conserva al mover el inicio, el fin o los puntos de la piscina.
    /// </summary>
    public partial class PoolStairsGenerator
    {
        /// <summary>Forma "diagonal": el último peldaño es la recta entre inicio y fin.</summary>
        public static readonly Vector2[] FreeCurveStraight = { new Vector2(1f / 3f, 0f), new Vector2(2f / 3f, 0f) };
        /// <summary>Forma "semicírculo": arco que entra en la piscina medio ancho de la cuerda.</summary>
        public static readonly Vector2[] FreeCurveArc = { new Vector2(0f, 0.6667f), new Vector2(1f, 0.6667f) };

        /// <summary>Se asegura de que la escalera tenga sus dos puntos de control (por defecto, recta).</summary>
        public static void EnsureFreeCurve(StairsDefinition d)
        {
            if (d.freeCurvePoints == null) d.freeCurvePoints = new List<Vector2>();
            if (d.freeCurvePoints.Count >= 2) return;
            d.freeCurvePoints.Clear();
            d.freeCurvePoints.AddRange(FreeCurveStraight);
        }

        /// <summary>Pone la forma de la curva (dos puntos de control relativos a la cuerda).</summary>
        public static void SetFreeCurveShape(StairsDefinition d, Vector2 c1, Vector2 c2)
        {
            if (d.freeCurvePoints == null) d.freeCurvePoints = new List<Vector2>();
            d.freeCurvePoints.Clear();
            d.freeCurvePoints.Add(c1);
            d.freeCurvePoints.Add(c2);
        }

        /// <summary>Posición (mundo, a la altura del borde) del punto de control i (0 o 1) de la curva libre.</summary>
        public Vector3 FreeControlWorld(StairsDefinition d, int i)
        {
            EnsureFreeCurve(d);
            if (!FreeFrame(d, out var A, out _, out var along, out var inward)) return ParamToWorld(d.startParam);
            Vector2 c = d.freeCurvePoints[Mathf.Clamp(i, 0, 1)];
            Vector2 p = A + along * c.x + inward * c.y;
            return new Vector3(p.x, _rimY, p.y);
        }

        /// <summary>Límites de los puntos de control, en unidades de cuerda: x a lo largo (0 = inicio, 1 = fin), y hacia dentro.</summary>
        [Tooltip("Cuánto puede salirse un punto de control por delante del inicio / por detrás del fin (fracción de la cuerda).")]
        public float freeControlMaxOverhang = 0f;
        [Tooltip("Cuánto puede entrar un punto de control en la piscina (fracción de la cuerda). 0.667 = semicírculo.")]
        public float freeControlMaxInward = 1f;
        [Tooltip("Cuánto puede ir un punto de control hacia el lado de la pared (fracción de la cuerda).")]
        public float freeControlMaxOutward = 0.5f;

        /// <summary>
        /// Mueve el punto de control i (0 o 1) a esa posición de mundo (se usa su planta XZ), con límites
        /// para que no salgan formas sin sentido: se recorta a una caja alrededor de la cuerda, el control
        /// del inicio no puede pasar por delante del del fin (evita lazos) y, si la curva resultante se
        /// sale del agua, el movimiento se ignora (el punto se queda en la última posición válida).
        /// </summary>
        public void SetFreeControlWorld(StairsDefinition d, int i, Vector3 world)
        {
            EnsureFreeCurve(d);
            if (!FreeFrame(d, out var A, out var B, out var along, out var inward)) return;
            i = Mathf.Clamp(i, 0, 1);
            Vector2 rel = new Vector2(world.x, world.z) - A;
            float c2 = along.sqrMagnitude;
            var c = new Vector2(Vector2.Dot(rel, along) / c2, Vector2.Dot(rel, inward) / c2);

            c.x = Mathf.Clamp(c.x, -freeControlMaxOverhang, 1f + freeControlMaxOverhang);
            c.y = Mathf.Clamp(c.y, -freeControlMaxOutward, freeControlMaxInward);
            Vector2 other = d.freeCurvePoints[1 - i];
            c.x = i == 0 ? Mathf.Min(c.x, other.x) : Mathf.Max(c.x, other.x);

            Vector2 c0 = i == 0 ? c : other, c1 = i == 1 ? c : other;
            // Se acepta si la curva queda dentro del agua. Si ya estaba fuera (p. ej. tras mover la
            // piscina), se acepta cualquier movimiento que no la empeore, para poder recuperarla.
            int now = FreeCurveOutside(d, A, along, inward, d.freeCurvePoints[0], d.freeCurvePoints[1]);
            int next = FreeCurveOutside(d, A, along, inward, c0, c1);
            if (next > now) return;
            d.freeCurvePoints[i] = c;
        }

        /// <summary>Cuántas muestras de la curva (salvo los extremos, que tocan la pared) caen fuera del agua.</summary>
        int FreeCurveOutside(StairsDefinition d, Vector2 A, Vector2 along, Vector2 inward, Vector2 r0, Vector2 r1)
        {
            Vector2 p0 = A, p3 = A + along;
            Vector2 p1 = A + along * r0.x + inward * r0.y;
            Vector2 p2 = A + along * r1.x + inward * r1.y;
            const int n = 40;
            int outside = 0;
            for (int k = 2; k <= n - 2; k++)
            {
                float u = k / (float)n, v = 1f - u;
                Vector2 p = v * v * v * p0 + 3f * v * v * u * p1 + 3f * v * u * u * p2 + u * u * u * p3;
                if (!PointInPool(p)) outside++;
            }
            return outside;
        }

        /// <summary>
        /// Tras cambiar el inicio o el fin de una escalera de curva libre: vuelve a meter sus puntos de
        /// control dentro de los límites y, si la curva se sale del agua, la va aplanando hacia la
        /// cuerda (acerca los controles a la recta inicio-fin) hasta que vuelva a caber.
        /// </summary>
        public void FitFreeCurve(StairsDefinition d)
        {
            if (d == null || d.mode != StairsGuideMode.FreeCurve) return;
            EnsureFreeCurve(d);
            var r0 = d.freeCurvePoints[0];
            var r1 = d.freeCurvePoints[1];
            r0.x = Mathf.Clamp(r0.x, -freeControlMaxOverhang, 1f + freeControlMaxOverhang);
            r1.x = Mathf.Clamp(r1.x, -freeControlMaxOverhang, 1f + freeControlMaxOverhang);
            if (r0.x > r1.x) { float m = (r0.x + r1.x) * 0.5f; r0.x = r1.x = m; }
            r0.y = Mathf.Clamp(r0.y, -freeControlMaxOutward, freeControlMaxInward);
            r1.y = Mathf.Clamp(r1.y, -freeControlMaxOutward, freeControlMaxInward);
            if (FreeFrame(d, out var A, out _, out var along, out var inward))
            {
                for (int it = 0; it < 20 && FreeCurveOutside(d, A, along, inward, r0, r1) > 0; it++)
                {
                    r0.y *= 0.85f;
                    r1.y *= 0.85f;
                }
            }
            d.freeCurvePoints[0] = r0;
            d.freeCurvePoints[1] = r1;
        }

        /// <summary>Lado interior de la piscina: +1 a la izquierda del sentido del contorno, -1 a la derecha.</summary>
        float InteriorSide()
        {
            float area = 0f;
            for (int i = 0; i < _c.Count; i++)
            {
                Vector2 a = _c[i], b = _c[(i + 1) % _c.Count];
                area += a.x * b.y - b.x * a.y;
            }
            return area >= 0f ? 1f : -1f;
        }

        /// <summary>
        /// Marco de la curva: A y B (inicio y fin sobre la pared), `along` = B - A y `inward` = la cuerda
        /// girada 90º hacia dentro de la piscina (mismo largo). Control = A + x·along + y·inward.
        /// </summary>
        bool FreeFrame(StairsDefinition d, out Vector2 A, out Vector2 B, out Vector2 along, out Vector2 inward)
        {
            A = B = along = inward = Vector2.zero;
            if (_c.Count < 3 || _perimeter <= 0f) return false;
            float sA = ParamToArc(d.startParam);
            A = PointAtArc(sA);
            B = PointAtArc(sA + GetLength(d));
            along = B - A;
            if (along.sqrMagnitude < 1e-6f) return false;
            inward = InteriorSide() * new Vector2(-along.y, along.x);
            return true;
        }

        void BuildFreeStairs(StairsDefinition d, float poolDepth)
        {
            EnsureFreeCurve(d);
            var prof = d.profile ?? new StairsProfile();
            float floorY = _rimY - Mathf.Max(0.1f, poolDepth);
            // N peldaños = N + 1 saltos iguales: borde -> 1º, entre peldaños y último -> suelo.
            int steps = Mathf.Max(1, prof.stepCount);
            float h = RiserHeight(steps, poolDepth);
            float t = Mathf.Max(0.05f, prof.treadDepth);
            var edges = FreeStepEdges(d, steps, t);
            if (edges == null) return;

            for (int k = 1; k <= steps; k++)
            {
                var e = edges[k - 1];
                if (e == null) continue; // ese peldaño queda entero dentro de la esquina: no hay nada que dibujar
                float yTop = _rimY - k * h;
                float yNext = k == steps ? floorY : _rimY - (k + 1) * h;

                // Huella: toda la zona entre el borde y la pared, a la altura del peldaño. La parte que
                // queda debajo de los peldaños superiores no se ve (está dentro del macizo).
                var poly = RegionAgainstWall(e, ParamToArc(d.startParam), GetLength(d));
                AddPolygon(poly, yTop);
                // Tabica: baja hasta la huella siguiente (la del último, hasta el suelo).
                AddWallStrip(e, yTop, yNext);
            }
        }

        /// <summary>
        /// Bordes de los peldaños de una escalera de curva libre: [k-1] = borde del peldaño k (1 = el de
        /// arriba, steps = la propia curva); null en los que quedan enteros dentro de la esquina.
        /// Devuelve null si la forma no es válida.
        /// </summary>
        List<EdgePt>[] FreeStepEdges(StairsDefinition d, int steps, float t)
        {
            EnsureFreeCurve(d);
            if (!FreeFrame(d, out var A, out var B, out var along, out var inward)) return null;

            Vector2 c1 = A + along * d.freeCurvePoints[0].x + inward * d.freeCurvePoints[0].y;
            Vector2 c2 = A + along * d.freeCurvePoints[1].x + inward * d.freeCurvePoints[1].y;

            // Curva del último peldaño, muestreada; s = distancia a lo largo de la curva.
            var curve = SampleBezier(A, c1, c2, B);
            if (curve.Count < 2) return null;
            // Si el centro de la curva cae fuera del agua (p. ej. una diagonal sobre una esquina que entra
            // en la piscina), no hay escalera posible con esa forma: no se dibuja nada.
            if (!PointInPool(curve[curve.Count / 2].p)) return null;

            // Para los desplazamientos se alarga por los dos extremos siguiendo su tangente: así los
            // bordes desplazados siempre llegan a la pared (y ClipToPool los corta justo ahí).
            float ext = Mathf.Max(2f, steps * t * 3f);
            var extended = new List<EdgePt>(curve.Count + 2);
            Vector2 tA = (curve[0].p - curve[1].p).normalized;
            Vector2 tB = (curve[curve.Count - 1].p - curve[curve.Count - 2].p).normalized;
            extended.Add(new EdgePt(curve[0].p + tA * ext, -ext));
            extended.AddRange(curve);
            extended.Add(new EdgePt(curve[curve.Count - 1].p + tB * ext, curve[curve.Count - 1].s + ext));

            float side = InteriorSide();
            float sMid = curve[curve.Count - 1].s * 0.5f; // de los trozos que queden, el del centro de la curva
            // Bordes de los peldaños: edges[k-1] = borde del peldaño k (1 = el de arriba, steps = la curva).
            var edges = new List<EdgePt>[steps];
            for (int k = 1; k <= steps; k++)
            {
                List<EdgePt> e;
                if (k == steps)
                {
                    var pieces = new List<List<EdgePt>>();
                    ClipToPool(curve, pieces);
                    e = NearestToS(pieces, sMid);
                }
                else
                {
                    float o = (steps - k) * t;
                    // Hacia la pared = el lado contrario al interior respecto al sentido inicio -> fin.
                    e = CleanOffset(OffsetPolyline(extended, o, -side, Join.Round), o, extended, sMid);
                }
                edges[k - 1] = e != null && e.Count >= 2 ? e : null;
            }
            return edges;
        }

        /// <summary>
        /// Tamaño del peldaño de arriba (el más pequeño) de una escalera de curva libre: ancho = largo de
        /// su borde y fondo = lo máximo que se separa ese borde de la pared. 0/0 si no existe.
        /// </summary>
        public void FreeTopStepSize(StairsDefinition d, out float width, out float depth)
        {
            width = depth = 0f;
            if (d == null) return;
            var prof = d.profile ?? new StairsProfile();
            var edges = FreeStepEdges(d, Mathf.Max(1, prof.stepCount), Mathf.Max(0.05f, prof.treadDepth));
            if (edges == null || edges[0] == null) return;
            var e = edges[0];
            for (int i = 0; i < e.Count; i++)
            {
                if (i > 0) width += Vector2.Distance(e[i - 1].p, e[i].p);
                depth = Mathf.Max(depth, DistanceToContour(e[i].p));
            }
        }

        /// <summary>Bezier cúbica muestreada a ~sampleSpacing, con s = longitud acumulada.</summary>
        List<EdgePt> SampleBezier(Vector2 p0, Vector2 p1, Vector2 p2, Vector2 p3)
        {
            float approx = Vector2.Distance(p0, p1) + Vector2.Distance(p1, p2) + Vector2.Distance(p2, p3);
            int n = Mathf.Clamp(Mathf.CeilToInt(approx / Mathf.Max(0.01f, sampleSpacing)), 16, 400);
            var res = new List<EdgePt>(n + 1);
            float s = 0f;
            Vector2 prev = p0;
            for (int i = 0; i <= n; i++)
            {
                float u = i / (float)n, v = 1f - u;
                Vector2 p = v * v * v * p0 + 3f * v * v * u * p1 + 3f * v * u * u * p2 + u * u * u * p3;
                s += Vector2.Distance(prev, p);
                prev = p;
                if (res.Count > 0 && (p - res[res.Count - 1].p).sqrMagnitude < 1e-10f) continue;
                res.Add(new EdgePt(p, s));
            }
            return res;
        }

        /// <summary>Punto del contorno (distancia a lo largo del perímetro) más cercano a p.</summary>
        float ProjectToArc(Vector2 p)
        {
            int m = _c.Count;
            float best = float.MaxValue, bestArc = 0f;
            for (int i = 0; i < m; i++)
            {
                Vector2 a = _c[i], b = _c[(i + 1) % m];
                Vector2 ab = b - a;
                float l2 = ab.sqrMagnitude;
                float tt = l2 > 1e-12f ? Mathf.Clamp01(Vector2.Dot(p - a, ab) / l2) : 0f;
                float dd = (a + ab * tt - p).sqrMagnitude;
                if (dd < best) { best = dd; bestArc = _cum[i] + tt * (_cum[i + 1] - _cum[i]); }
            }
            return bestArc;
        }

        /// <summary>
        /// Polígono cerrado entre un borde (que empieza y acaba en la pared) y el trozo de pared que hay
        /// entre sus extremos: el borde de ida y la pared de vuelta.
        /// </summary>
        List<Vector2> RegionAgainstWall(List<EdgePt> e, float sA, float L)
        {
            var poly = new List<Vector2>(e.Count + 16);
            foreach (var q in e) poly.Add(q.p);

            // Posición de cada extremo dentro del tramo de pared [sA, sA + L] de la escalera.
            float r0 = RelInStretch(ProjectToArc(e[0].p), sA, L);
            float r1 = RelInStretch(ProjectToArc(e[e.Count - 1].p), sA, L);
            if (r0 <= r1)
            {
                var mid = WallVerticesBetween(sA + r0, r1 - r0); // de e[0] hacia delante hasta el final de e
                mid.Reverse();                                    // y se añade al revés (vuelta por la pared)
                poly.AddRange(mid);
            }
            else
            {
                poly.AddRange(WallVerticesBetween(sA + r1, r0 - r1));
            }
            return poly;
        }

        /// <summary>Distancia desde sA (en el sentido del contorno) de la posición `s`, tolerando quedarse un poco antes de sA.</summary>
        float RelInStretch(float s, float sA, float L)
        {
            float r = Mathf.Repeat(s - sA, _perimeter);
            if (r > L && r > _perimeter - 0.05f) r -= _perimeter;
            return r;
        }

        /// <summary>Vértices del contorno estrictamente dentro de (s0, s0 + L), en el sentido del contorno.</summary>
        List<Vector2> WallVerticesBetween(float s0, float L)
        {
            var res = new List<Vector2>();
            int m = _c.Count;
            float a0 = Mathf.Repeat(s0, _perimeter);
            int i0 = 0;
            while (i0 < m - 1 && _cum[i0 + 1] <= a0) i0++;
            float travelled = _cum[i0 + 1] - a0;
            int j = i0 + 1, guard = 0;
            while (travelled < L - 1e-4f && guard++ < m + 1)
            {
                int jm = j % m;
                res.Add(_c[jm]);
                travelled += _cum[jm + 1] - _cum[jm];
                j++;
            }
            return res;
        }

        /// <summary>Cara horizontal (por las dos caras) de un polígono simple, cóncavo o no.</summary>
        void AddPolygon(List<Vector2> poly, float y)
        {
            var tris = new List<int>();
            var pts = Triangulate(poly, tris);
            for (int i = 0; i < tris.Count; i += 3)
                AddDoubleTri(V(pts[tris[i]], y), V(pts[tris[i + 1]], y), V(pts[tris[i + 2]], y));
        }

        /// <summary>
        /// Triangulación por recorte de orejas. Antes quita puntos repetidos y alineados (las muestras
        /// densas de rectas). Devuelve los puntos usados; `tris` son índices sobre ellos.
        /// </summary>
        static List<Vector2> Triangulate(List<Vector2> input, List<int> tris)
        {
            var pts = new List<Vector2>(input.Count);
            foreach (var p in input)
                if (pts.Count == 0 || (p - pts[pts.Count - 1]).sqrMagnitude > 1e-8f) pts.Add(p);
            while (pts.Count > 1 && (pts[0] - pts[pts.Count - 1]).sqrMagnitude <= 1e-8f) pts.RemoveAt(pts.Count - 1);

            // Quitar vértices alineados (o picos de ida y vuelta).
            bool changed = true;
            while (changed && pts.Count > 3)
            {
                changed = false;
                for (int i = 0; i < pts.Count && pts.Count > 3; i++)
                {
                    Vector2 a = pts[(i + pts.Count - 1) % pts.Count], b = pts[i], c = pts[(i + 1) % pts.Count];
                    float cr = Cross(b - a, c - b);
                    if (Mathf.Abs(cr) <= 1e-7f * Mathf.Max(1e-6f, (b - a).magnitude * (c - b).magnitude) + 1e-12f)
                    {
                        pts.RemoveAt(i);
                        changed = true;
                        i--;
                    }
                }
            }
            if (pts.Count < 3) return pts;

            float area = 0f;
            for (int i = 0; i < pts.Count; i++) area += Cross(pts[i], pts[(i + 1) % pts.Count]);
            var idx = new List<int>(pts.Count);
            for (int i = 0; i < pts.Count; i++) idx.Add(i);
            if (area < 0f) idx.Reverse(); // trabajar en sentido antihorario

            int guard = 0;
            while (idx.Count > 3 && guard++ < 100000)
            {
                int n = idx.Count;
                int ear = -1;
                float bestConvex = -1f;
                int fallback = -1;
                for (int i = 0; i < n; i++)
                {
                    Vector2 a = pts[idx[(i + n - 1) % n]], b = pts[idx[i]], c = pts[idx[(i + 1) % n]];
                    float cr = Cross(b - a, c - b);
                    if (cr <= 0f) continue; // reflejo
                    if (cr > bestConvex) { bestConvex = cr; fallback = i; }
                    bool empty = true;
                    for (int j = 0; j < n && empty; j++)
                    {
                        if (j == i || j == (i + n - 1) % n || j == (i + 1) % n) continue;
                        Vector2 p = pts[idx[j]];
                        if ((p - a).sqrMagnitude < 1e-10f || (p - b).sqrMagnitude < 1e-10f || (p - c).sqrMagnitude < 1e-10f) continue;
                        if (PointInTri(p, a, b, c)) empty = false;
                    }
                    if (empty) { ear = i; break; }
                }
                if (ear < 0) ear = fallback >= 0 ? fallback : 0; // polígono raro (se cruza): no quedarse colgado
                tris.Add(idx[(ear + n - 1) % n]); tris.Add(idx[ear]); tris.Add(idx[(ear + 1) % n]);
                idx.RemoveAt(ear);
            }
            if (idx.Count == 3) { tris.Add(idx[0]); tris.Add(idx[1]); tris.Add(idx[2]); }
            return pts;
        }

        static bool PointInTri(Vector2 p, Vector2 a, Vector2 b, Vector2 c)
        {
            float d1 = Cross(b - a, p - a), d2 = Cross(c - b, p - b), d3 = Cross(a - c, p - c);
            return d1 >= 0f && d2 >= 0f && d3 >= 0f;
        }
    }
}
