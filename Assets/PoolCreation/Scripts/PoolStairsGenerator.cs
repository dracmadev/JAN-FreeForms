using System;
using System.Collections.Generic;
using UnityEngine;

namespace PoolCreator
{
    /// <summary>Cómo se define la curva guía de una escalera.</summary>
    public enum StairsGuideMode
    {
        [Tooltip("Pegada a la pared: un tramo del perímetro entre un inicio y un fin (puede abarcar varios lados).")]
        Wall = 0,
        [Tooltip("Curva libre: el borde del último peldaño es una curva que sale de la pared en el inicio y vuelve a ella en el fin (diagonal en una esquina, semicírculo...). Los peldaños de encima son esa curva desplazada hacia la pared.")]
        FreeCurve = 1
    }

    /// <summary>Cómo doblan los peldaños las esquinas que encuentran a lo largo de la curva guía.</summary>
    public enum StairsCornerStyle
    {
        [Tooltip("Esquina viva (inglete).")]
        Straight = 0,
        [Tooltip("Arcos concéntricos.")]
        Rounded = 1,
        [Tooltip("Chaflán: los peldaños cortan la esquina en diagonal.")]
        Diagonal = 2
    }

    /// <summary>Perfil de los peldaños: igual para cualquier curva guía.</summary>
    [Serializable]
    public class StairsProfile
    {
        [Min(1)] public int stepCount = 4;
        [Tooltip("YA NO SE USA: la altura de cada peldaño sale de la profundidad, profundidad / (peldaños + 1), para que del borde al primer peldaño, entre peldaños y del último al suelo haya siempre el mismo salto. Se conserva para no romper datos guardados.")]
        public float riserHeight = 0.25f;
        [Tooltip("Fondo de cada peldaño / huella (m), medido perpendicular a la curva guía.")]
        public float treadDepth = 0.35f;

        public StairsProfile Clone() => (StairsProfile)MemberwiseClone();
    }

    /// <summary>
    /// Una escalera = curva guía + perfil. Los "tipos" de escalera (recta en un lado, en esquina recta,
    /// redondeada o diagonal, varios lados...) son solo maneras de rellenar estos campos.
    /// </summary>
    [Serializable]
    public class StairsDefinition
    {
        public StairsGuideMode mode = StairsGuideMode.Wall;

        [Tooltip("Modo pared: inicio como parámetro del spline (parte entera = índice del PoolPoint, decimales = avance hacia el siguiente). Se guarda así para que la escalera siga en el mismo trozo de pared al mover los puntos.")]
        public float startParam = 0f;
        [Tooltip("Modo pared: fin como parámetro del spline. La escalera va de startParam a endParam en el sentido del contorno (puede dar la vuelta por el punto 0).")]
        public float endParam = 0.5f;

        public StairsCornerStyle cornerStyle = StairsCornerStyle.Rounded;
        [Tooltip("YA NO SE USA (se quitó de la UI): el tamaño de esquina del peldaño más interior es fijo, PoolStairsGenerator.cornerInnerSize. Se conserva para no romper datos guardados.")]
        public float cornerSize = 0.15f;

        public StairsProfile profile = new StairsProfile();

        [Tooltip("Curva libre: los 2 puntos de control (Bezier cúbica) del borde del último peldaño, relativos a la cuerda inicio→fin: x = avance a lo largo de la cuerda (0 = inicio, 1 = fin), y = cuánto entra en la piscina, en múltiplos del largo de la cuerda. (1/3,0) y (2/3,0) = recta.")]
        public List<Vector2> freeCurvePoints = new List<Vector2>();

        public StairsDefinition Clone()
        {
            var c = (StairsDefinition)MemberwiseClone();
            c.profile = profile.Clone();
            c.freeCurvePoints = new List<Vector2>(freeCurvePoints);
            return c;
        }
    }

    /// <summary>
    /// Genera las escaleras de obra de la piscina. Cada escalera es una curva guía (de momento, un tramo
    /// de pared entre dos parámetros del spline, que puede abarcar varios lados) más un perfil de
    /// peldaños. Cada peldaño es la curva guía desplazada hacia dentro k × huella y extruida a su altura:
    ///  - En las esquinas, el estilo decide cómo las doblan los peldaños: recta (inglete), redondeada
    ///    (arcos concéntricos) o diagonal (chaflán). Se consigue desplazando la pared hasta una línea
    ///    guía más allá del último peldaño y volviendo hacia la pared con la unión del estilo elegido.
    ///  - Lo que quedaría más cerca de otra pared que su propio desplazamiento se recorta, así ningún
    ///    peldaño atraviesa la piscina.
    /// La lista `stairs` admite varias escaleras (todas se meten en la misma malla); la UI de la fase 1
    /// edita solo la activa. Lo gobierna PoolBuilderController.
    /// </summary>
    [RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
    public partial class PoolStairsGenerator : MonoBehaviour
    {
        [Header("Referencias")]
        public MeshFilter meshFilter;
        public MeshRenderer meshRenderer;
        [Tooltip("Opcional: si se asigna, recibe la malla de la escalera (p. ej. para raycasts).")]
        public MeshCollider meshCollider;

        [Header("Escaleras (las gobierna PoolBuilderController)")]
        public List<StairsDefinition> stairs = new List<StairsDefinition>();
        [Tooltip("Índice de la escalera que edita la UI.")]
        public int activeIndex = 0;

        [Header("Límites")]
        [Tooltip("Largada mínima permitida (m).")]
        public float minLength = 0.3f;
        [Tooltip("Radio (redondeada) o chaflán (diagonal) del peldaño más interior en cada esquina, en metros; los demás crecen una huella cada uno. Fijo y pequeño: más grande deja menos sitio y los peldaños de abajo acaban con esquina recta.")]
        public float cornerInnerSize = 0.1f;
        [Tooltip("Altura de peldaño (m) que busca el botón Auto.")]
        public float targetRiserHeight = 0.18f;
        [Tooltip("Altura de peldaño (m) cómoda: por debajo / encima se avisa en la UI.")]
        public float comfortRiserMin = 0.15f;
        public float comfortRiserMax = 0.25f;
        [Tooltip("Máximo de peldaños que puede pedir el botón Auto.")]
        public int maxStepCount = 12;

        [Header("Calidad")]
        [Tooltip("Separación máxima (m) entre muestras del borde de los peldaños. Más bajo = recorte más fino contra paredes cercanas.")]
        public float sampleSpacing = 0.05f;
        [Tooltip("Grados por segmento de los arcos de las esquinas redondeadas.")]
        public float arcStepDegrees = 12f;

        enum Join { Miter, Round, Bevel }

        Mesh _mesh;
        List<Vector3> _lastContourWorld;
        int _lastSamplesPerSegment = 12;
        float _lastDepth = 1.5f;
        float _rimY;

        // Contorno 2D (x,z de mundo) y su longitud acumulada, de la última generación.
        readonly List<Vector2> _c = new List<Vector2>();
        float[] _cum = new float[0];
        float _perimeter;

        readonly List<Vector3> _verts = new List<Vector3>();
        readonly List<Vector2> _uvs = new List<Vector2>();
        readonly List<int> _tris = new List<int>();

        void Awake() => EnsureMesh();

        void EnsureMesh()
        {
            if (_mesh != null) return;
            if (meshFilter == null) meshFilter = GetComponent<MeshFilter>();
            if (meshRenderer == null) meshRenderer = GetComponent<MeshRenderer>();
            _mesh = new Mesh { name = "PoolStairsMesh" };
            meshFilter.mesh = _mesh;
        }

        // ------------------------------------------------------------------ Estado

        public bool HasStairs => stairs.Count > 0;

        /// <summary>La escalera que edita la UI (null si no hay ninguna).</summary>
        public StairsDefinition Active
        {
            get
            {
                if (stairs.Count == 0) return null;
                activeIndex = Mathf.Clamp(activeIndex, 0, stairs.Count - 1);
                return stairs[activeIndex];
            }
        }

        /// <summary>Añade una escalera y la deja activa.</summary>
        public StairsDefinition Add(StairsDefinition def)
        {
            stairs.Add(def);
            activeIndex = stairs.Count - 1;
            return def;
        }

        public void RemoveActive()
        {
            if (stairs.Count == 0) return;
            stairs.RemoveAt(Mathf.Clamp(activeIndex, 0, stairs.Count - 1));
            activeIndex = Mathf.Clamp(activeIndex, 0, Mathf.Max(0, stairs.Count - 1));
        }

        public void RemoveAll()
        {
            stairs.Clear();
            activeIndex = 0;
        }

        // ------------------------------------------------------------------ Generación

        /// <summary>Regenera con el contorno (mundo) del spline, sus muestras por tramo y la profundidad de la piscina.</summary>
        public void Generate(List<Vector3> contourWorld, int samplesPerSegment, float poolDepth)
        {
            EnsureMesh();
            if (contourWorld == null || contourWorld.Count < 3) { ClearMesh(); return; }
            _lastContourWorld = contourWorld;
            _lastSamplesPerSegment = Mathf.Max(1, samplesPerSegment);
            _lastDepth = poolDepth;

            CacheContour(contourWorld);
            _rimY = 0f;
            foreach (var p in contourWorld) _rimY += p.y;
            _rimY /= contourWorld.Count;

            BuildAll(poolDepth);
        }

        /// <summary>Vuelve a generar con el último contorno recibido (tras cambiar un parámetro).</summary>
        public void Rebuild()
        {
            if (_lastContourWorld != null) Generate(_lastContourWorld, _lastSamplesPerSegment, _lastDepth);
            else ClearMesh();
        }

        /// <summary>Borra la malla y olvida el contorno (no toca la lista de escaleras).</summary>
        public void Clear()
        {
            _lastContourWorld = null;
            ClearMesh();
        }

        // ------------------------------------------------------------------ Altura de los peldaños

        /// <summary>Profundidad (m) de la última generación.</summary>
        public float Depth => _lastDepth;

        /// <summary>Altura de cada salto con N peldaños: profundidad / (N + 1).</summary>
        public static float RiserHeight(int steps, float depth) => Mathf.Max(0.1f, depth) / (Mathf.Max(1, steps) + 1);

        /// <summary>Altura de peldaño (m) de una escalera con la profundidad actual.</summary>
        public float RiserHeightOf(StairsDefinition d) => RiserHeight(d != null && d.profile != null ? d.profile.stepCount : 1, _lastDepth);

        /// <summary>Número de peldaños cuya altura se acerca más a targetRiserHeight con la profundidad actual.</summary>
        public int AutoStepCount()
        {
            int best = 1;
            float bestErr = float.MaxValue;
            for (int n = 1; n <= Mathf.Max(1, maxStepCount); n++)
            {
                float err = Mathf.Abs(RiserHeight(n, _lastDepth) - targetRiserHeight);
                if (err < bestErr) { bestErr = err; best = n; }
            }
            return best;
        }

        public bool IsRiserComfortable(float h) => h >= comfortRiserMin - 1e-4f && h <= comfortRiserMax + 1e-4f;

        // ------------------------------------------------------------------ Modo pared: colocación

        /// <summary>Perímetro (m) de la piscina en la última generación.</summary>
        public float Perimeter => _perimeter;

        /// <summary>Largada máxima posible (m) con la forma actual.</summary>
        public float MaxLength => _perimeter > 0f ? _perimeter * 0.98f : 100f;

        /// <summary>Largada (m, siguiendo la pared) de una escalera en modo pared.</summary>
        public float GetLength(StairsDefinition d)
        {
            if (d == null || _perimeter <= 0f) return 0f;
            float l = Mathf.Repeat(ParamToArc(d.endParam) - ParamToArc(d.startParam), _perimeter);
            return Mathf.Clamp(l, minLength, MaxLength);
        }

        /// <summary>Coloca la escalera en el tramo de pared [arcStart, arcStart + length] (metros desde el punto 0).</summary>
        public void SetSpan(StairsDefinition d, float arcStart, float length)
        {
            if (d == null || _perimeter <= 0f) return;
            float L = Mathf.Clamp(length, minLength, MaxLength);
            d.startParam = ArcToParam(arcStart);
            d.endParam = ArcToParam(arcStart + L);
            FitFreeCurve(d);
        }

        /// <summary>Cambia la largada manteniendo el inicio.</summary>
        public void SetLength(StairsDefinition d, float meters)
        {
            if (d == null) return;
            SetSpan(d, ParamToArc(d.startParam), meters);
        }

        /// <summary>Mueve la escalera entera (misma largada) para que empiece a esa fracción 0..1 del perímetro.</summary>
        public void SetStartFraction(StairsDefinition d, float fraction01)
        {
            if (d == null || _perimeter <= 0f) return;
            SetSpan(d, Mathf.Repeat(fraction01, 1f) * _perimeter, GetLength(d));
        }

        /// <summary>Fracción (0..1) del perímetro donde empieza la escalera (para sincronizar un slider).</summary>
        public float GetStartFraction(StairsDefinition d)
        {
            if (d == null || _perimeter <= 0f) return 0f;
            return Mathf.Repeat(ParamToArc(d.startParam), _perimeter) / _perimeter;
        }

        /// <summary>Centra la escalera, con la largada dada, en el parámetro de spline dado (p. ej. el índice de un PoolPoint).</summary>
        public void CenterOnParam(StairsDefinition d, float splineParam, float length)
        {
            if (d == null || _perimeter <= 0f) return;
            float L = Mathf.Clamp(length, minLength, MaxLength);
            SetSpan(d, ParamToArc(splineParam) - L * 0.5f, L);
        }

        /// <summary>Hace que la escalera cubra exactamente el lado entre el PoolPoint `pointIndex` y el siguiente.</summary>
        public void FitToSide(StairsDefinition d, int pointIndex)
        {
            if (d == null || _perimeter <= 0f) return;
            float a = ParamToArc(pointIndex);
            float b = ParamToArc(pointIndex + 1);
            SetSpan(d, a, Mathf.Repeat(b - a, _perimeter));
        }

        /// <summary>Parámetro de spline del punto del perímetro más cercano a `world` (en planta).</summary>
        public float ProjectToParam(Vector3 world)
        {
            int m = _c.Count;
            if (m < 2) return 0f;
            var p = new Vector2(world.x, world.z);
            float best = float.MaxValue, bestArc = 0f;
            for (int i = 0; i < m; i++)
            {
                Vector2 a = _c[i], b = _c[(i + 1) % m];
                Vector2 ab = b - a;
                float l2 = ab.sqrMagnitude;
                float t = l2 > 1e-12f ? Mathf.Clamp01(Vector2.Dot(p - a, ab) / l2) : 0f;
                float dd = (a + ab * t - p).sqrMagnitude;
                if (dd < best) { best = dd; bestArc = _cum[i] + t * (_cum[i + 1] - _cum[i]); }
            }
            return ArcToParam(bestArc);
        }

        /// <summary>Posición (mundo, a la altura del borde) del punto del perímetro con ese parámetro de spline.</summary>
        public Vector3 ParamToWorld(float splineParam)
        {
            if (_c.Count < 2) return Vector3.zero;
            Vector2 p = PointAtArc(ParamToArc(splineParam));
            return new Vector3(p.x, _rimY, p.y);
        }

        /// <summary>Distancia (m, siguiendo la pared, en el sentido del contorno) de `fromParam` a `toParam`.</summary>
        public float ArcBetween(float fromParam, float toParam)
        {
            if (_perimeter <= 0f) return 0f;
            return Mathf.Repeat(ParamToArc(toParam) - ParamToArc(fromParam), _perimeter);
        }

        public float ParamToArcPublic(float splineParam) => ParamToArc(splineParam);

        // ------------------------------------------------------------------ Contorno

        void CacheContour(List<Vector3> contourWorld)
        {
            _c.Clear();
            foreach (var p in contourWorld)
            {
                var q = new Vector2(p.x, p.z);
                if (_c.Count == 0 || (q - _c[_c.Count - 1]).sqrMagnitude > 1e-10f) _c.Add(q);
            }
            if (_c.Count > 1 && (_c[0] - _c[_c.Count - 1]).sqrMagnitude <= 1e-10f) _c.RemoveAt(_c.Count - 1);

            int m = _c.Count;
            _cum = new float[m + 1];
            float acc = 0f;
            for (int i = 0; i < m; i++)
            {
                _cum[i] = acc;
                acc += Vector2.Distance(_c[i], _c[(i + 1) % m]);
            }
            _cum[m] = acc;
            _perimeter = acc;
        }

        // Parámetro de spline (u) <-> distancia a lo largo del contorno. La muestra i del contorno
        // corresponde exactamente a u = i / samplesPerSegment (ver PoolSplineMath.EvaluateClosedSpline).
        float ParamToArc(float u)
        {
            int m = _c.Count;
            if (m < 2 || _perimeter <= 0f) return 0f;
            float idx = Mathf.Repeat(u * _lastSamplesPerSegment, m);
            int i = Mathf.Min((int)idx, m - 1);
            float f = idx - i;
            return _cum[i] + f * (_cum[i + 1] - _cum[i]);
        }

        float ArcToParam(float arc)
        {
            int m = _c.Count;
            if (m < 2 || _perimeter <= 0f) return 0f;
            arc = Mathf.Repeat(arc, _perimeter);
            int lo = 0, hi = m - 1;
            while (lo < hi)
            {
                int mid = (lo + hi + 1) / 2;
                if (_cum[mid] <= arc) lo = mid; else hi = mid - 1;
            }
            float seg = _cum[lo + 1] - _cum[lo];
            float f = seg > 1e-8f ? (arc - _cum[lo]) / seg : 0f;
            return (lo + f) / _lastSamplesPerSegment;
        }

        Vector2 PointAtArc(float arc)
        {
            int m = _c.Count;
            arc = Mathf.Repeat(arc, _perimeter);
            int lo = 0, hi = m - 1;
            while (lo < hi)
            {
                int mid = (lo + hi + 1) / 2;
                if (_cum[mid] <= arc) lo = mid; else hi = mid - 1;
            }
            float seg = _cum[lo + 1] - _cum[lo];
            float f = seg > 1e-8f ? (arc - _cum[lo]) / seg : 0f;
            return Vector2.Lerp(_c[lo], _c[(lo + 1) % m], f);
        }

        /// <summary>Punto de un borde de peldaño + la distancia a lo largo de la pared (s) del punto de pared del que sale.</summary>
        struct EdgePt
        {
            public Vector2 p;
            public float s;
            public EdgePt(Vector2 p, float s) { this.p = p; this.s = s; }
        }

        /// <summary>Trozo de pared que ocupa la escalera, como polilínea abierta y densificada.</summary>
        List<EdgePt> BuildStretch(float s0, float L)
        {
            int m = _c.Count;
            var raw = new List<EdgePt> { new EdgePt(PointAtArc(s0), 0f) };

            float a0 = Mathf.Repeat(s0, _perimeter);
            int i0 = 0;
            while (i0 < m - 1 && _cum[i0 + 1] <= a0) i0++;

            // Vértices del contorno estrictamente dentro de (s0, s0+L), dando la vuelta si hace falta.
            float travelled = _cum[i0 + 1] - a0;
            int j = i0 + 1;
            int guard = 0;
            while (travelled < L - 1e-5f && guard++ < m + 1)
            {
                int jm = j % m;
                raw.Add(new EdgePt(_c[jm], travelled));
                travelled += _cum[jm + 1] - _cum[jm];
                j++;
            }
            raw.Add(new EdgePt(PointAtArc(s0 + L), L));

            // Densificar: tramos largos se parten para que el recorte contra paredes sea fino.
            var dense = new List<EdgePt>();
            float spacing = Mathf.Max(0.005f, sampleSpacing);
            for (int i = 0; i < raw.Count; i++)
            {
                if (dense.Count > 0 && (raw[i].p - dense[dense.Count - 1].p).sqrMagnitude < 1e-10f) continue;
                if (dense.Count > 0)
                {
                    EdgePt a = dense[dense.Count - 1];
                    int sub = Mathf.CeilToInt(Vector2.Distance(a.p, raw[i].p) / spacing);
                    for (int k = 1; k < sub; k++)
                    {
                        float f = k / (float)sub;
                        dense.Add(new EdgePt(Vector2.Lerp(a.p, raw[i].p, f), a.s + (raw[i].s - a.s) * f));
                    }
                }
                dense.Add(raw[i]);
            }
            return dense;
        }


        // ------------------------------------------------------------------ Offsets

        /// <summary>
        /// Desplaza la polilínea `P` una distancia `o` hacia el lado `side` (+1 izquierda, -1 derecha del
        /// sentido de avance). En los giros que cierran la banda se usa siempre inglete (es la geometría
        /// exacta); en los que la abren, la unión pedida: inglete (esquina viva), arco o chaflán.
        /// Cada punto conserva la `s` del punto de pared del que sale, para emparejar bordes sin torcerlos.
        /// </summary>
        List<EdgePt> OffsetPolyline(List<EdgePt> P, float o, float side, Join join)
        {
            int n = P.Count;
            var res = new List<EdgePt>(n + 16);
            var segN = new Vector2[n - 1];
            var segD = new Vector2[n - 1];
            for (int j = 0; j < n - 1; j++)
            {
                Vector2 d = P[j + 1].p - P[j].p;
                d = d.sqrMagnitude > 1e-12f ? d.normalized : (j > 0 ? segD[j - 1] : Vector2.right);
                segD[j] = d;
                segN[j] = side * new Vector2(-d.y, d.x);
            }

            res.Add(new EdgePt(P[0].p + segN[0] * o, P[0].s));
            float arcStep = Mathf.Max(1f, arcStepDegrees) * Mathf.Deg2Rad;
            for (int i = 1; i < n - 1; i++)
            {
                Vector2 n1 = segN[i - 1], n2 = segN[i];
                float dot = Vector2.Dot(n1, n2);
                if (dot > 0.99999f) { res.Add(new EdgePt(P[i].p + n1 * o, P[i].s)); continue; }

                Vector2 bis = n1 + n2;
                bis = bis.sqrMagnitude > 1e-10f ? bis.normalized : n1;
                float cosHalf = Vector2.Dot(bis, n1);

                bool closing = Cross(segD[i - 1], segD[i]) * side > 0f; // las bandas desplazadas se cruzan
                if (closing)
                {
                    res.Add(new EdgePt(P[i].p + bis * (o / Mathf.Max(cosHalf, 0.05f)), P[i].s));
                    continue;
                }

                float ang = Mathf.Atan2(Cross(n1, n2), dot);
                if (Mathf.Abs(ang) > 160f * Mathf.Deg2Rad) { res.Add(new EdgePt(P[i].p + n2 * o, P[i].s)); continue; } // giro casi de 180º: ruido, no esquina

                if (join == Join.Miter && cosHalf > 0.3f)
                {
                    res.Add(new EdgePt(P[i].p + bis * (o / cosHalf), P[i].s));
                }
                else if (join == Join.Round)
                {
                    // Paso del arco: el de arcStepDegrees, o más fino si hace falta para no separarse más
                    // de 1 mm del arco real (importa en radios grandes, p. ej. la línea guía de esquinas).
                    float tolStep = 2f * Mathf.Acos(Mathf.Clamp(1f - 0.001f / Mathf.Max(o, 0.001f), -1f, 1f));
                    float stepRad = Mathf.Max(Mathf.Min(arcStep, tolStep), 1f * Mathf.Deg2Rad);
                    int steps = Mathf.Max(1, Mathf.CeilToInt(Mathf.Abs(ang) / stepRad));
                    for (int q = 0; q <= steps; q++)
                        res.Add(new EdgePt(P[i].p + Rotate(n1, ang * q / steps) * o, P[i].s + q * 1e-5f));
                }
                else // chaflán (o inglete demasiado agudo)
                {
                    res.Add(new EdgePt(P[i].p + n1 * o, P[i].s));
                    res.Add(new EdgePt(P[i].p + n2 * o, P[i].s + 1e-5f));
                }
            }
            res.Add(new EdgePt(P[n - 1].p + segN[n - 2] * o, P[n - 1].s));
            return res;
        }

        /// Limpia un borde desplazado:
        /// 1) quita los puntos más cerca de SU trozo de pared que `o` (la "cola de golondrina" que sale
        ///    en curvas más cerradas que el fondo del peldaño) y puentea el hueco;
        /// 2) lo recorta contra el contorno de la piscina, así el peldaño muere exactamente en la pared
        ///    con la que choque (esquina contigua, brazo estrecho, pared de enfrente...).
        /// Si queda partido en varios trozos, se queda el más largo.
        /// </summary>
        List<EdgePt> CleanOffset(List<EdgePt> off, float o, List<EdgePt> wall, float preferS = float.NaN)
        {
            float minD = o - Mathf.Max(0.003f, o * 0.005f);
            var runs = new List<List<EdgePt>>();
            List<EdgePt> cur = null;
            foreach (var q in off)
            {
                if (DistanceToPolyline(q.p, wall) >= minD)
                {
                    if (cur == null) { cur = new List<EdgePt>(); runs.Add(cur); }
                    if (cur.Count == 0 || (q.p - cur[cur.Count - 1].p).sqrMagnitude > 1e-10f) cur.Add(q);
                }
                else cur = null;
            }
            if (runs.Count == 0) return new List<EdgePt>();

            var merged = new List<List<EdgePt>> { runs[0] };
            for (int r = 1; r < runs.Count; r++)
            {
                var last = merged[merged.Count - 1];
                Vector2 a = last[last.Count - 1].p, b = runs[r][0].p;
                bool ok = true;
                for (int k = 1; k <= 5 && ok; k++)
                    ok = DistanceToPolyline(Vector2.Lerp(a, b, k / 6f), wall) >= o * 0.85f;
                if (ok) last.AddRange(runs[r]);
                else merged.Add(runs[r]);
            }

            var pieces = new List<List<EdgePt>>();
            foreach (var run in merged) ClipToPool(run, pieces);
            return float.IsNaN(preferS) ? Longest(pieces) : NearestToS(pieces, preferS);
        }

        /// <summary>Parte la polilínea por sus cruces con el contorno y añade a `output` los trozos que quedan dentro.</summary>
        void ClipToPool(List<EdgePt> line, List<List<EdgePt>> output)
        {
            int m = _c.Count;
            List<EdgePt> cur = null;
            var ts = new List<float>();
            for (int i = 0; i < line.Count - 1; i++)
            {
                EdgePt A = line[i], B = line[i + 1];
                ts.Clear();
                ts.Add(0f);
                for (int e = 0; e < m; e++)
                    if (SegmentIntersect(A.p, B.p, _c[e], _c[(e + 1) % m], out float t) && t > 1e-6f && t < 1f - 1e-6f)
                        ts.Add(t);
                ts.Add(1f);
                ts.Sort();

                for (int k = 0; k < ts.Count - 1; k++)
                {
                    float t0 = ts[k], t1 = ts[k + 1];
                    if (t1 - t0 < 1e-7f) continue;
                    bool inside = PointInPool(Vector2.Lerp(A.p, B.p, (t0 + t1) * 0.5f));
                    if (!inside) { cur = null; continue; }
                    if (cur == null)
                    {
                        cur = new List<EdgePt> { Lerp(A, B, t0) };
                        output.Add(cur);
                    }
                    cur.Add(Lerp(A, B, t1));
                }
            }
        }

        /// <summary>
        /// Deja una línea guía apta para volver a desplazarla: sin puntos casi repetidos ni retrocesos
        /// (pequeños zigzags que deja el recorte y que, al desplazar con arcos, se convertirían en círculos).
        /// </summary>
        static List<EdgePt> Sanitize(List<EdgePt> line, List<EdgePt> wall)
        {
            var res = new List<EdgePt>(line.Count);
            foreach (var q in line)
            {
                if (res.Count == 0) { res.Add(q); continue; }
                Vector2 step = q.p - res[res.Count - 1].p;
                if (step.sqrMagnitude < 2.25e-4f) continue; // < 1,5 cm: micro-zigzag del recorte
                // Avance de la pared entre los puntos de origen de los dos puntos de la guía.
                float sPrev = res[res.Count - 1].s;
                if (q.s > sPrev + 1e-4f)
                {
                    Vector2 tangent = WallAt(wall, q.s) - WallAt(wall, sPrev);
                    if (Vector2.Dot(step, tangent) <= 0f) continue; // retrocede respecto a la pared
                }
                if (res.Count >= 2)
                {
                    Vector2 prev = res[res.Count - 1].p - res[res.Count - 2].p;
                    if (Vector2.Dot(prev.normalized, step.normalized) < -0.2f) continue; // giro > ~100º: pico, no esquina
                }
                res.Add(q);
            }
            return res;
        }

        /// <summary>Punto de la pared (polilínea con `s` creciente) a la distancia `s` del inicio.</summary>
        static Vector2 WallAt(List<EdgePt> wall, float s)
        {
            if (s <= wall[0].s) return wall[0].p;
            for (int i = 1; i < wall.Count; i++)
            {
                if (wall[i].s >= s)
                {
                    float span = wall[i].s - wall[i - 1].s;
                    float f = span > 1e-8f ? (s - wall[i - 1].s) / span : 1f;
                    return Vector2.Lerp(wall[i - 1].p, wall[i].p, f);
                }
            }
            return wall[wall.Count - 1].p;
        }

        static bool CoversStretch(List<EdgePt> line, float L)
        {
            if (line == null || line.Count < 2) return false;
            float tol = Mathf.Max(0.02f, L * 0.01f);
            return line[0].s <= tol && line[line.Count - 1].s >= L - tol;
        }

        static EdgePt Lerp(EdgePt a, EdgePt b, float t) => new EdgePt(Vector2.Lerp(a.p, b.p, t), a.s + (b.s - a.s) * t);

        static List<EdgePt> Longest(List<List<EdgePt>> pieces)
        {
            List<EdgePt> best = new List<EdgePt>();
            float bestLen = -1f;
            foreach (var pc in pieces)
            {
                if (pc.Count < 2) continue;
                float len = 0f;
                for (int i = 1; i < pc.Count; i++) len += Vector2.Distance(pc[i - 1].p, pc[i].p);
                if (len > bestLen) { best = pc; bestLen = len; }
            }
            return best;
        }

        /// <summary>El trozo que contiene (o tiene más cerca) el punto de origen `s`.</summary>
        static List<EdgePt> NearestToS(List<List<EdgePt>> pieces, float s)
        {
            List<EdgePt> best = new List<EdgePt>();
            float bestGap = float.MaxValue;
            foreach (var pc in pieces)
            {
                if (pc.Count < 2) continue;
                float lo = Mathf.Min(pc[0].s, pc[pc.Count - 1].s), hi = Mathf.Max(pc[0].s, pc[pc.Count - 1].s);
                float gap = s < lo ? lo - s : s > hi ? s - hi : 0f;
                if (gap < bestGap) { best = pc; bestGap = gap; }
            }
            return best;
        }

        static float DistanceToPolyline(Vector2 p, List<EdgePt> poly)
        {
            float best = float.MaxValue;
            for (int i = 0; i < poly.Count - 1; i++)
            {
                float d = SqrDistToSegment(p, poly[i].p, poly[i + 1].p);
                if (d < best) best = d;
            }
            return Mathf.Sqrt(best);
        }

        float DistanceToContour(Vector2 p)
        {
            int m = _c.Count;
            float best = float.MaxValue;
            for (int i = 0; i < m; i++)
            {
                float d = SqrDistToSegment(p, _c[i], _c[(i + 1) % m]);
                if (d < best) best = d;
            }
            return Mathf.Sqrt(best);
        }

        static float SqrDistToSegment(Vector2 p, Vector2 a, Vector2 b)
        {
            Vector2 ab = b - a;
            float l2 = ab.sqrMagnitude;
            float t = l2 > 1e-12f ? Mathf.Clamp01(Vector2.Dot(p - a, ab) / l2) : 0f;
            return (a + ab * t - p).sqrMagnitude;
        }

        bool PointInPool(Vector2 p)
        {
            bool inside = false;
            int m = _c.Count;
            for (int i = 0, j = m - 1; i < m; j = i++)
            {
                Vector2 a = _c[i], b = _c[j];
                if ((a.y > p.y) != (b.y > p.y) && p.x < (b.x - a.x) * (p.y - a.y) / (b.y - a.y) + a.x)
                    inside = !inside;
            }
            return inside;
        }

        static bool SegmentIntersect(Vector2 a, Vector2 b, Vector2 c, Vector2 d, out float t)
        {
            t = 0f;
            Vector2 r = b - a, q = d - c;
            float den = Cross(r, q);
            if (Mathf.Abs(den) < 1e-12f) return false;
            Vector2 ac = c - a;
            t = Cross(ac, q) / den;
            float u = Cross(ac, r) / den;
            return t >= 0f && t <= 1f && u >= 0f && u <= 1f;
        }

        // ------------------------------------------------------------------ Malla

        void BuildAll(float poolDepth)
        {
            _verts.Clear(); _uvs.Clear(); _tris.Clear();
            if (_c.Count >= 3 && _perimeter > 1e-4f)
            {
                foreach (var d in stairs)
                {
                    if (d == null) continue;
                    if (d.mode == StairsGuideMode.Wall) BuildWallStairs(d, poolDepth);
                    else BuildFreeStairs(d, poolDepth);
                }
            }

            for (int i = 0; i < _verts.Count; i++) _verts[i] = transform.InverseTransformPoint(_verts[i]);

            _mesh.Clear();
            _mesh.indexFormat = _verts.Count > 65000
                ? UnityEngine.Rendering.IndexFormat.UInt32
                : UnityEngine.Rendering.IndexFormat.UInt16;
            _mesh.SetVertices(_verts);
            _mesh.SetUVs(0, _uvs);
            _mesh.SetTriangles(_tris, 0);
            _mesh.RecalculateNormals();
            _mesh.RecalculateBounds();
            RefreshCollider();
        }

        void BuildWallStairs(StairsDefinition d, float poolDepth)
        {
            var prof = d.profile ?? new StairsProfile();
            float floorY = _rimY - Mathf.Max(0.1f, poolDepth);
            // N peldaños = N + 1 saltos iguales: borde -> 1º, entre peldaños y último -> suelo.
            int steps = Mathf.Max(1, prof.stepCount);
            float h = RiserHeight(steps, poolDepth);
            float t = Mathf.Max(0.05f, prof.treadDepth);

            // Lado interior: mismo criterio que PoolMeshGenerator (área con signo en XZ).
            float area = 0f;
            for (int i = 0; i < _c.Count; i++)
            {
                Vector2 a = _c[i], b = _c[(i + 1) % _c.Count];
                area += a.x * b.y - b.x * a.y;
            }
            float side = area >= 0f ? 1f : -1f;

            float L = GetLength(d);
            var wall = BuildStretch(ParamToArc(d.startParam), L);
            if (wall.Count < 2) return;

            var lines = StepEdges(wall, steps, t, side, L, d.cornerStyle, Mathf.Max(0.01f, cornerInnerSize));
            steps = lines.Count - 1;
            if (steps <= 0) return;

            for (int k = 1; k <= steps; k++)
            {
                float yTop = _rimY - k * h;
                float yNext = k == steps ? floorY : _rimY - (k + 1) * h;

                AddRibbon(lines[k - 1], lines[k], yTop);          // huella
                AddWallStrip(lines[k], yTop, yNext);               // tabica (la del último baja al suelo)

                // Tapas laterales: columna del peldaño k, del suelo a su huella, en cada extremo.
                // Si el peldaño muere contra otra pared, la tapa quedaría pegada a ella: se omite.
                var a = lines[k - 1]; var b = lines[k];
                AddCap(a[0].p, b[0].p, yTop, floorY);
                AddCap(a[a.Count - 1].p, b[b.Count - 1].p, yTop, floorY);
            }
        }

        /// <summary>
        /// Bordes de los peldaños: [0] = la curva guía (pared), [k] = borde exterior del peldaño k.
        /// Recta: desplazamiento directo con inglete. Redondeada / diagonal: se desplaza hasta una línea
        /// guía D = peldaños × huella + tamaño de esquina y se vuelve hacia la pared con arco / chaflán,
        /// así todos los peldaños doblan cada esquina de forma concéntrica (o paralela, en diagonal).
        /// </summary>
        List<List<EdgePt>> StepEdges(List<EdgePt> wall, int steps, float t, float side, float L,
                                     StairsCornerStyle style, float size)
        {
            var lines = new List<List<EdgePt>> { wall };
            Join join = style == StairsCornerStyle.Rounded ? Join.Round
                      : style == StairsCornerStyle.Diagonal ? Join.Bevel
                      : Join.Miter;
            // Ida (pared -> guía) dobla las esquinas cóncavas; vuelta (guía -> peldaño), las convexas.
            // Un chaflán en una cóncava metería el peldaño en la pared, así que ahí "diagonal" usa inglete.
            Join outJoin = style == StairsCornerStyle.Diagonal ? Join.Miter : join;

            List<EdgePt> guide = null;
            float D = steps * t + size;
            if (style != StairsCornerStyle.Straight)
            {
                guide = Sanitize(CleanOffset(OffsetPolyline(wall, D, side, outJoin), D, wall), wall);
                if (!CoversStretch(guide, L)) guide = null; // no cabe: se prueba peldaño a peldaño
            }

            for (int k = 1; k <= steps; k++)
            {
                float o = k * t;
                List<EdgePt> off = null;
                if (guide != null)
                {
                    off = CleanOffset(OffsetPolyline(guide, D - o, -side, join), o, wall);
                    if (off.Count < 2) off = null;
                }
                if (off == null && style != StairsCornerStyle.Straight)
                {
                    // Sin sitio para las esquinas concéntricas (lado corto junto a la esquina, piscina
                    // estrecha...): cada peldaño dobla la esquina por separado con el tamaño mínimo.
                    var g = Sanitize(CleanOffset(OffsetPolyline(wall, o + size, side, outJoin), o + size, wall), wall);
                    if (CoversStretch(g, L))
                    {
                        off = CleanOffset(OffsetPolyline(g, size, -side, join), o, wall);
                        if (off.Count < 2) off = null;
                    }
                }
                if (off == null) off = CleanOffset(OffsetPolyline(wall, o, side, outJoin), o, wall);
                if (off.Count < 2) break; // no cabe más hacia dentro
                lines.Add(off);
            }
            return lines;
        }

        void ClearMesh()
        {
            if (_mesh != null) _mesh.Clear();
            RefreshCollider();
        }

        void RefreshCollider()
        {
            if (meshCollider == null) return;
            meshCollider.sharedMesh = null;
            if (_mesh != null && _mesh.vertexCount > 0) meshCollider.sharedMesh = _mesh;
        }

        /// <summary>Superficie horizontal entre dos bordes, "cremallera" emparejando por la s de pared de origen.</summary>
        void AddRibbon(List<EdgePt> A, List<EdgePt> B, float y)
        {
            int i = 0, j = 0;
            while (i < A.Count - 1 || j < B.Count - 1)
            {
                bool advanceA = j >= B.Count - 1 || (i < A.Count - 1 && A[i + 1].s <= B[j + 1].s);
                if (advanceA) { AddDoubleTri(V(A[i].p, y), V(A[i + 1].p, y), V(B[j].p, y)); i++; }
                else { AddDoubleTri(V(A[i].p, y), V(B[j + 1].p, y), V(B[j].p, y)); j++; }
            }
        }

        void AddCap(Vector2 p, Vector2 q, float yTop, float yBot)
        {
            const float onWall = 2e-3f;
            if (DistanceToContour(p) < onWall && DistanceToContour(q) < onWall &&
                DistanceToContour((p + q) * 0.5f) < onWall) return;
            AddDoubleQuad(p, q, yTop, yBot);
        }

        /// <summary>Pared vertical a lo largo de una polilínea, de yTop a yBot, visible por las dos caras.</summary>
        void AddWallStrip(List<EdgePt> Q, float yTop, float yBot)
        {
            if (yTop - yBot < 1e-5f) return;
            for (int side = 0; side < 2; side++)
            {
                int start = _verts.Count;
                float u = 0f;
                for (int i = 0; i < Q.Count; i++)
                {
                    if (i > 0) u += Vector2.Distance(Q[i - 1].p, Q[i].p);
                    _verts.Add(V(Q[i].p, yTop)); _uvs.Add(new Vector2(u, yTop));
                    _verts.Add(V(Q[i].p, yBot)); _uvs.Add(new Vector2(u, yBot));
                }
                for (int i = 0; i < Q.Count - 1; i++)
                {
                    int a = start + i * 2, b = a + 2;
                    if (side == 0) { _tris.Add(a); _tris.Add(a + 1); _tris.Add(b); _tris.Add(b); _tris.Add(a + 1); _tris.Add(b + 1); }
                    else { _tris.Add(a); _tris.Add(b); _tris.Add(a + 1); _tris.Add(b); _tris.Add(b + 1); _tris.Add(a + 1); }
                }
            }
        }

        void AddDoubleQuad(Vector2 p, Vector2 q, float yTop, float yBot)
        {
            if (yTop - yBot < 1e-5f || (p - q).sqrMagnitude < 1e-10f) return;
            float w = Vector2.Distance(p, q);
            for (int side = 0; side < 2; side++)
            {
                int s = _verts.Count;
                _verts.Add(V(p, yTop)); _uvs.Add(new Vector2(0f, yTop));
                _verts.Add(V(q, yTop)); _uvs.Add(new Vector2(w, yTop));
                _verts.Add(V(p, yBot)); _uvs.Add(new Vector2(0f, yBot));
                _verts.Add(V(q, yBot)); _uvs.Add(new Vector2(w, yBot));
                if (side == 0) { _tris.Add(s); _tris.Add(s + 2); _tris.Add(s + 1); _tris.Add(s + 1); _tris.Add(s + 2); _tris.Add(s + 3); }
                else { _tris.Add(s); _tris.Add(s + 1); _tris.Add(s + 2); _tris.Add(s + 1); _tris.Add(s + 3); _tris.Add(s + 2); }
            }
        }

        void AddDoubleTri(Vector3 a, Vector3 b, Vector3 c)
        {
            if (Vector3.Cross(b - a, c - a).sqrMagnitude < 1e-14f) return; // degenerado
            for (int side = 0; side < 2; side++)
            {
                int s = _verts.Count;
                _verts.Add(a); _verts.Add(b); _verts.Add(c);
                _uvs.Add(new Vector2(a.x, a.z)); _uvs.Add(new Vector2(b.x, b.z)); _uvs.Add(new Vector2(c.x, c.z));
                if (side == 0) { _tris.Add(s); _tris.Add(s + 1); _tris.Add(s + 2); }
                else { _tris.Add(s); _tris.Add(s + 2); _tris.Add(s + 1); }
            }
        }

        // ------------------------------------------------------------------ Utilidades

        static Vector3 V(Vector2 p, float y) => new Vector3(p.x, y, p.y);
        static float Cross(Vector2 a, Vector2 b) => a.x * b.y - a.y * b.x;

        static Vector2 Rotate(Vector2 v, float rad)
        {
            float c = Mathf.Cos(rad), s = Mathf.Sin(rad);
            return new Vector2(c * v.x - s * v.y, s * v.x + c * v.y);
        }


    }
}
