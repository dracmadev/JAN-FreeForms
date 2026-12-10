using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace PoolCreator
{
  
    public enum CoronaExpansionShape
    {
        [Tooltip("El borde exterior sigue la forma de la piscina (comportamiento original).")]
        FollowShape,
        [Tooltip("El borde exterior es un rectángulo que rodea la piscina.")]
        Rectangle,
        [Tooltip("El borde exterior es un cuadrado que rodea la piscina.")]
        Square
    }

    [RequireComponent(typeof(MeshFilter))]
    public class PoolCoronaGenerator : MonoBehaviour
    {
        [Header("Referencias")]
        public MeshFilter meshFilter;
        public MeshRenderer meshRenderer;

        [Header("Dimensiones")]
        [Tooltip("Cuánto se extiende la corona hacia fuera desde el borde de la piscina, en metros. Lo controla el slider de UI.")]
        public float width = 0.4f;
        [Tooltip("Espesor vertical de la losa (grosor \"de canto\"), en metros.")]
        public float slabHeight = 0.03f;
        [Tooltip("Ajuste vertical respecto a la altura de los puntos del contorno (la corona aparece a esa altura; sube/baja aquí si hace falta). También evita z-fighting.")]
        public float verticalOffset = 0.002f;

        [Header("Forma de la expansión")]
        [Tooltip("FollowShape: la corona se expande siguiendo la forma. Rectangle/Square: el borde exterior es un rectángulo/cuadrado a `width` de distancia del contorno (en Rectangle, del rectángulo que encierra la piscina; ejes locales de este objeto).")]
        public CoronaExpansionShape expansionShape = CoronaExpansionShape.FollowShape;

        [Tooltip("Si está activo, cuando `width` llega a `thresholdWidth` la corona deja de seguir la forma y pasa a la forma de `shapeAboveThreshold` (rectángulo/cuadrado). Por debajo del umbral se usa `expansionShape`.")]
        public bool useWidthThreshold = true;
        [Tooltip("Ancho (en metros) a partir del cual la expansión pasa a ser rectangular/cuadrada. Regulable en el Inspector o por código/UI con SetWidthThreshold.")]
        public float thresholdWidth = 1.0f;
        [Tooltip("Forma que adopta la expansión al alcanzar el umbral.")]
        public CoronaExpansionShape shapeAboveThreshold = CoronaExpansionShape.Rectangle;

        [Header("Faldón de máscara (oculta la malla de la piscina vista desde fuera)")]
        [Tooltip("Si está activo, desde el borde EXTERIOR de la corona cae hasta la profundidad de la piscina una pared invisible que solo escribe profundidad. Se dibuja antes que la malla de la piscina, así que todo lo que quede detrás de ella visto desde fuera queda tapado; desde dentro de la piscina no estorba (queda por detrás de las paredes).")]
        public bool useSkirtMask = true;
        [Tooltip("Material con el shader PoolCreator/DepthMask (el mismo del groundOccluder). Asígnalo siempre para que el shader entre en el build.")]
        public Material skirtMaterial;
        [Tooltip("Metros extra de caída por debajo del suelo de la piscina. 0 = el faldón termina exactamente a la altura del suelo de la piscina.")]
        public float skirtExtraDepth = 0.01f;
        [HideInInspector] // lo gobierna PoolBuilderController (misma profundidad que la piscina)
        public float skirtDepth = 1.5f;

        [Header("Materiales (para el desplegable de UI)")]
        [Tooltip("El índice de esta lista es el que usa el Dropdown de la UI (mismo orden que sus opciones).")]
        public Material[] availableMaterials;

        [Header("Esquinas")]
        [Tooltip("Tope de inglete: cuanto más bajo, antes se recorta el pico en esquinas muy agudas en vez de dispararse hacia fuera. 0.2 ≈ no dejar que el pico supere 5× el ancho.")]
        [Range(0.05f, 1f)]
        public float miterLimitCos = 0.2f;

        [Tooltip("Cuánto puede acercarse el vértice exterior, en tramos CÓNCAVOS, a la mitad de las aristas vecinas antes de recortar el ancho. Más bajo = corona más estrecha pero sin picos en curvas cerradas; 1 = casi sin límite.")]
        [Range(0.1f, 1f)]
        public float concaveOffsetLimit = 0.5f;

        Mesh _mesh;
        Mesh _skirtMesh;
        List<Vector3> _lastContourWorld;

        void Awake()
        {
            if (meshFilter == null) meshFilter = GetComponent<MeshFilter>();
            if (meshRenderer == null) meshRenderer = GetComponent<MeshRenderer>();
            _mesh = new Mesh { name = "PoolCoronaMesh" };
            meshFilter.mesh = _mesh;

            CreateSkirtObject();

            if (meshRenderer != null && meshRenderer.sharedMaterial == null &&
                availableMaterials != null && availableMaterials.Length > 0)
                meshRenderer.sharedMaterial = availableMaterials[0];
        }


        public void Generate(List<Vector3> contourWorld)
        {
            if (contourWorld == null || contourWorld.Count < 3) return;
            _lastContourWorld = contourWorld;

            var contourLocal = contourWorld.Select(p => transform.InverseTransformPoint(p)).ToList();
            BuildMesh(contourLocal);
        }

   
        public void SetWidth(float newWidth)
        {
            width = Mathf.Max(0.01f, newWidth);
            if (_lastContourWorld != null) Generate(_lastContourWorld);
        }

       
        CoronaExpansionShape EffectiveShape =>
            useWidthThreshold && width >= thresholdWidth ? shapeAboveThreshold : expansionShape;


        public void SetWidthThreshold(float newThreshold)
        {
            thresholdWidth = Mathf.Max(0.01f, newThreshold);
            if (_lastContourWorld != null) Generate(_lastContourWorld);
        }


        public void SetExpansionShape(int index)
        {
            expansionShape = (CoronaExpansionShape)Mathf.Clamp(index, 0, 2);
            if (_lastContourWorld != null) Generate(_lastContourWorld);
        }


        public void SetMaterialByIndex(int index)
        {
            if (availableMaterials == null || index < 0 || index >= availableMaterials.Length) return;
            if (meshRenderer != null) meshRenderer.sharedMaterial = availableMaterials[index];
        }

        public void SetMaterial(Material material)
        {
            if (meshRenderer != null) meshRenderer.sharedMaterial = material;
        }

        public void Clear()
        {
            _lastContourWorld = null;
            if (_mesh != null) _mesh.Clear();
            if (_skirtMesh != null) _skirtMesh.Clear();
        }

        float LocalScaleY => Mathf.Max(1e-4f, Mathf.Abs(transform.lossyScale.y));

        void CreateSkirtObject()
        {
            var go = new GameObject("CoronaSkirtMask");
            go.transform.SetParent(transform, false);
            go.layer = gameObject.layer;
            var mf = go.AddComponent<MeshFilter>();
            var mr = go.AddComponent<MeshRenderer>();
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            mr.receiveShadows = false;

            Material mat = skirtMaterial;
            if (mat == null)
            {
                var shader = Shader.Find("PoolCreator/DepthMask");
                if (shader != null) mat = new Material(shader);
                else Debug.LogWarning("PoolCoronaGenerator: asigna 'skirtMaterial' con el shader PoolCreator/DepthMask.", this);
            }
            mr.sharedMaterial = mat;

            _skirtMesh = new Mesh { name = "PoolCoronaSkirt" };
            mf.mesh = _skirtMesh;
        }

  
        void BuildSkirt(Vector3[] outerFlat, float topY)
        {
            if (_skirtMesh == null) return;
            _skirtMesh.Clear();
            if (!useSkirtMask) return;

            int n = outerFlat.Length;
           
            float botY = topY - (skirtDepth + skirtExtraDepth) / LocalScaleY;
            var verts = new List<Vector3>(n * 2);
            var tris = new List<int>(n * 6);
            for (int i = 0; i < n; i++)
            {
                verts.Add(new Vector3(outerFlat[i].x, topY, outerFlat[i].z));
                verts.Add(new Vector3(outerFlat[i].x, botY, outerFlat[i].z));
            }
            for (int i = 0; i < n; i++)
            {
                int j = (i + 1) % n;
                int a = i * 2, b = j * 2;
                // El shader es Cull Off: el sentido de giro da igual.
                tris.Add(a); tris.Add(a + 1); tris.Add(b);
                tris.Add(b); tris.Add(a + 1); tris.Add(b + 1);
            }
            _skirtMesh.indexFormat = verts.Count > 65000
                ? UnityEngine.Rendering.IndexFormat.UInt32
                : UnityEngine.Rendering.IndexFormat.UInt16;
            _skirtMesh.SetVertices(verts);
            _skirtMesh.SetTriangles(tris, 0);
            _skirtMesh.RecalculateBounds();
        }

        void BuildMesh(List<Vector3> contour)
        {
            int n = contour.Count;

            
            Vector3 centroid = Vector3.zero;
            foreach (var p in contour) centroid += p;
            centroid /= n;

            
            float topY = centroid.y + verticalOffset / LocalScaleY;
            float botY = topY - slabHeight / LocalScaleY;

            if (EffectiveShape != CoronaExpansionShape.FollowShape)
            {
                BuildRectangularMesh(contour, topY, botY);
                return;
            }

            Vector3[] innerFlat, outerFlat;
            BuildFollowShape(contour, centroid, out innerFlat, out outerFlat);

            n = innerFlat.Length;
            var innerTop = new Vector3[n];
            var outerTop = new Vector3[n];
            var innerBot = new Vector3[n];
            var outerBot = new Vector3[n];
            for (int i = 0; i < n; i++)
            {
                Vector3 inner = innerFlat[i];
                Vector3 outer = outerFlat[i];
                innerTop[i] = new Vector3(inner.x, topY, inner.z);
                outerTop[i] = new Vector3(outer.x, topY, outer.z);
                innerBot[i] = new Vector3(inner.x, botY, inner.z);
                outerBot[i] = new Vector3(outer.x, botY, outer.z);
            }

            
            var cumulativeLength = new float[n + 1];
            float perimeter = 0f;
            for (int i = 0; i < n; i++)
            {
                cumulativeLength[i] = perimeter;
                int nx = (i + 1) % n;
                float seg = Vector3.Distance(innerFlat[i], innerFlat[nx]);
                perimeter += seg;
            }
            cumulativeLength[n] = perimeter;
            if (perimeter < 1e-4f) perimeter = 1f;

            var verts = new List<Vector3>();
            var tris = new List<int>();
            var uvs = new List<Vector2>();

            
            AddRingStrip(verts, tris, uvs, innerTop, outerTop, cumulativeLength, perimeter, width, flip: false);
            AddRingStrip(verts, tris, uvs, innerTop, outerTop, cumulativeLength, perimeter, width, flip: true);

            AddRingStrip(verts, tris, uvs, outerBot, outerTop, cumulativeLength, perimeter, slabHeight, flip: false);
            AddRingStrip(verts, tris, uvs, outerBot, outerTop, cumulativeLength, perimeter, slabHeight, flip: true);

            
            AddRingStrip(verts, tris, uvs, innerBot, outerBot, cumulativeLength, perimeter, width, flip: true);

            BuildSkirt(outerFlat, topY);

            _mesh.Clear();
            _mesh.indexFormat = verts.Count > 65000
                ? UnityEngine.Rendering.IndexFormat.UInt32
                : UnityEngine.Rendering.IndexFormat.UInt16;
            _mesh.SetVertices(verts);
            _mesh.SetUVs(0, uvs);
            _mesh.SetTriangles(tris, 0);
            _mesh.RecalculateNormals();
            _mesh.RecalculateBounds();
        }

       
        void BuildFollowShape(List<Vector3> contour, Vector3 centroid, out Vector3[] innerFlat, out Vector3[] outerFlat)
        {
            int n = contour.Count;
            innerFlat = new Vector3[n];
            outerFlat = new Vector3[n];

            float area = 0f;
            for (int i = 0; i < n; i++)
            {
                Vector3 p0 = contour[i], p1 = contour[(i + 1) % n];
                area += p0.x * p1.z - p1.x * p0.z;
            }
            float areaSign = Mathf.Abs(area) > 1e-6f ? Mathf.Sign(area) : 0f;

            var bis = new Vector3[n];
            var cosHalf = new float[n];
            var w = new float[n];

            for (int i = 0; i < n; i++)
            {
                Vector3 prevP = contour[(i - 1 + n) % n];
                Vector3 curP = contour[i];
                Vector3 nextP = contour[(i + 1) % n];

                Vector3 n1 = EdgeOutwardNormal(prevP, curP, centroid, areaSign);
                Vector3 n2 = EdgeOutwardNormal(curP, nextP, centroid, areaSign);

                Vector3 bisector = n1 + n2;
                float ch;
                if (bisector.sqrMagnitude < 1e-8f)
                {
                    bisector = n1;
                    ch = 1f;
                }
                else
                {
                    bisector.Normalize();
                    ch = Mathf.Max(Vector3.Dot(bisector, n1), miterLimitCos);
                }
                bis[i] = bisector;
                cosHalf[i] = ch;

                w[i] = width;

               
                Vector3 d1 = curP - prevP; d1.y = 0f;
                Vector3 d2 = nextP - curP; d2.y = 0f;
                float l1 = d1.magnitude, l2 = d2.magnitude;
                if (l1 > 1e-6f && l2 > 1e-6f && Vector3.Dot(d2 / l2, n1) > 1e-4f)
                {
                    float c = Mathf.Clamp(Vector3.Dot(n1, n2), -0.999f, 1f);
                    float tanHalf = Mathf.Sqrt((1f - c) / (1f + c));       // tan(θ/2), θ = giro entre normales
                    float maxW = concaveOffsetLimit * Mathf.Min(l1, l2) / Mathf.Max(tanHalf, 1e-4f);
                    w[i] = Mathf.Min(width, maxW);
                }
            }

            for (int pass = 0; pass < 4; pass++)
            {
                var prev = (float[])w.Clone();
                for (int i = 0; i < n; i++)
                {
                    float avg = 0.5f * prev[i] + 0.25f * (prev[(i - 1 + n) % n] + prev[(i + 1) % n]);
                    w[i] = Mathf.Min(prev[i], avg);
                }
            }

            for (int i = 0; i < n; i++)
            {
                Vector3 flat = new Vector3(contour[i].x, 0f, contour[i].z);
                innerFlat[i] = flat;
                outerFlat[i] = flat + bis[i] * (w[i] / cosHalf[i]);
            }
        }

        
        void BuildRectangularMesh(List<Vector3> contour, float topY, float botY)
        {
            int n = contour.Count;
            float minX = float.MaxValue, maxX = float.MinValue, minZ = float.MaxValue, maxZ = float.MinValue;
            foreach (var p in contour)
            {
                minX = Mathf.Min(minX, p.x); maxX = Mathf.Max(maxX, p.x);
                minZ = Mathf.Min(minZ, p.z); maxZ = Mathf.Max(maxZ, p.z);
            }
            float cx = (minX + maxX) * 0.5f, cz = (minZ + maxZ) * 0.5f;
            float halfW = (maxX - minX) * 0.5f + width;
            float halfH = (maxZ - minZ) * 0.5f + width;
            if (EffectiveShape == CoronaExpansionShape.Square) halfW = halfH = Mathf.Max(halfW, halfH);
            float x0 = cx - halfW, x1 = cx + halfW, z0 = cz - halfH, z1 = cz + halfH;

            var verts = new List<Vector3>();
            var tris = new List<int>();
            var uvs = new List<Vector2>();

            
            var levels = new List<float> { z0, z1 };
            foreach (var p in contour) if (p.z > z0 && p.z < z1) levels.Add(p.z);
            levels.Sort();

            var xs = new List<float[]>();
            for (int s = 0; s < levels.Count - 1; s++)
            {
                float za = levels[s], zb = levels[s + 1];
                if (zb - za < 1e-6f) continue;
                float zm = (za + zb) * 0.5f;

                xs.Clear();
                for (int i = 0; i < n; i++)
                {
                    Vector3 a = contour[i], b = contour[(i + 1) % n];
                    if (Mathf.Approximately(a.z, b.z)) continue;
                    bool spans = (a.z <= zm && b.z > zm) || (b.z <= zm && a.z > zm);
                    if (!spans) continue;
                    float k = 1f / (b.z - a.z);
                    xs.Add(new[]
                    {
                        a.x + (zm - a.z) * k * (b.x - a.x),
                        a.x + (za - a.z) * k * (b.x - a.x),
                        a.x + (zb - a.z) * k * (b.x - a.x),
                    });
                }
                xs.Sort((p, q) => p[0].CompareTo(q[0]));

                
                float left0 = x0, left1 = x0;
                for (int i = 0; i < xs.Count; i += 2)
                {
                    AddTopQuad(verts, tris, uvs, topY, left0, za, xs[i][1], za, xs[i][2], zb, left1, zb);
                    if (i + 1 < xs.Count) { left0 = xs[i + 1][1]; left1 = xs[i + 1][2]; }
                    else { left0 = xs[i][1]; left1 = xs[i][2]; } // cantidad impar (contorno plegado): no abrimos hueco
                }
                AddTopQuad(verts, tris, uvs, topY, left0, za, x1, za, x1, zb, left1, zb);
            }

            
            var c = new[] { new Vector3(x0, 0, z0), new Vector3(x1, 0, z0), new Vector3(x1, 0, z1), new Vector3(x0, 0, z1) };
            for (int k = 0; k < 4; k++)
            {
                Vector3 p0 = c[k], p1 = c[(k + 1) % 4];
                float len = Vector3.Distance(p0, p1);
                int vi = verts.Count;
                verts.Add(new Vector3(p0.x, botY, p0.z)); verts.Add(new Vector3(p1.x, botY, p1.z));
                verts.Add(new Vector3(p0.x, topY, p0.z)); verts.Add(new Vector3(p1.x, topY, p1.z));
                uvs.Add(new Vector2(0f, 0f)); uvs.Add(new Vector2(len, 0f));
                uvs.Add(new Vector2(0f, slabHeight)); uvs.Add(new Vector2(len, slabHeight));
                tris.Add(vi); tris.Add(vi + 2); tris.Add(vi + 1);
                tris.Add(vi + 1); tris.Add(vi + 2); tris.Add(vi + 3);
                int vj = verts.Count;
                for (int q = 0; q < 4; q++) { verts.Add(verts[vi + q]); uvs.Add(uvs[vi + q]); }
                tris.Add(vj); tris.Add(vj + 1); tris.Add(vj + 2);
                tris.Add(vj + 1); tris.Add(vj + 3); tris.Add(vj + 2);
            }

            BuildSkirt(c, topY);

            _mesh.Clear();
            _mesh.indexFormat = verts.Count > 65000
                ? UnityEngine.Rendering.IndexFormat.UInt32
                : UnityEngine.Rendering.IndexFormat.UInt16;
            _mesh.SetVertices(verts);
            _mesh.SetUVs(0, uvs);
            _mesh.SetTriangles(tris, 0);
            _mesh.RecalculateNormals();
            _mesh.RecalculateBounds();
        }

       
        static void AddTopQuad(List<Vector3> verts, List<int> tris, List<Vector2> uvs, float y,
                               float ax, float az, float bx, float bz, float cx, float cz, float dx, float dz)
        {
            if (Mathf.Abs(bx - ax) < 1e-6f && Mathf.Abs(cx - dx) < 1e-6f) return;
            for (int side = 0; side < 2; side++)
            {
                int i = verts.Count;
                verts.Add(new Vector3(ax, y, az)); verts.Add(new Vector3(bx, y, bz));
                verts.Add(new Vector3(cx, y, cz)); verts.Add(new Vector3(dx, y, dz));
                uvs.Add(new Vector2(ax, az)); uvs.Add(new Vector2(bx, bz));
                uvs.Add(new Vector2(cx, cz)); uvs.Add(new Vector2(dx, dz));
                if (side == 0) { tris.Add(i); tris.Add(i + 1); tris.Add(i + 2); tris.Add(i); tris.Add(i + 2); tris.Add(i + 3); }
                else { tris.Add(i); tris.Add(i + 2); tris.Add(i + 1); tris.Add(i); tris.Add(i + 3); tris.Add(i + 2); }
            }
        }

        
        Vector3 EdgeOutwardNormal(Vector3 from, Vector3 to, Vector3 centroid, float areaSign)
        {
            Vector3 dir = to - from;
            if (dir.x * dir.x + dir.z * dir.z < 1e-8f) return Vector3.right;

            if (areaSign != 0f)
            {
                // Área > 0: el interior queda a la izquierda de la dirección, así que fuera = derecha.
                Vector3 outward = areaSign > 0f ? new Vector3(dir.z, 0f, -dir.x) : new Vector3(-dir.z, 0f, dir.x);
                return outward.normalized;
            }

            Vector3 perp = new Vector3(-dir.z, 0f, dir.x).normalized;
            Vector3 mid = (from + to) * 0.5f;
            if (Vector3.Dot(perp, mid - centroid) < 0f) perp = -perp;
            return perp;
        }

       
        void AddRingStrip(List<Vector3> verts, List<int> tris, List<Vector2> uvs,
            Vector3[] a, Vector3[] b, float[] cumulativeLength, float perimeter, float vSpan, bool flip)
        {
            int n = a.Length;
            for (int i = 0; i < n; i++)
            {
                int j = (i + 1) % n;
                float u0 = cumulativeLength[i] / perimeter;
                float u1 = (i == n - 1 ? perimeter : cumulativeLength[j]) / perimeter;

                int vi = verts.Count;
                verts.Add(a[i]); verts.Add(a[j]); verts.Add(b[i]); verts.Add(b[j]);
                uvs.Add(new Vector2(u0, 0f));
                uvs.Add(new Vector2(u1, 0f));
                uvs.Add(new Vector2(u0, vSpan));
                uvs.Add(new Vector2(u1, vSpan));

                if (!flip)
                {
                    tris.Add(vi + 0); tris.Add(vi + 2); tris.Add(vi + 1);
                    tris.Add(vi + 1); tris.Add(vi + 2); tris.Add(vi + 3);
                }
                else
                {
                    tris.Add(vi + 0); tris.Add(vi + 1); tris.Add(vi + 2);
                    tris.Add(vi + 1); tris.Add(vi + 3); tris.Add(vi + 2);
                }
            }
        }
    }
}