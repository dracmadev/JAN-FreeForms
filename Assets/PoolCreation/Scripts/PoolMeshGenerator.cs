using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace PoolCreator
{
    [RequireComponent(typeof(MeshFilter))]
    public class PoolMeshGenerator : MonoBehaviour
    {
        [Header("Referencias")]
        public MeshFilter meshFilter;
        public MeshCollider meshCollider;

        [Header("Parámetros")]
        [Tooltip("Profundidad en METROS DE MUNDO desde el borde. La gobierna PoolBuilderController (defaultDepth / slider / presets), igual que la del faldón: no la edites aquí. Se compensa la escala (Y) del objeto y sus padres.")]
        public float depth = 1.5f;
        public PoolBuilderController poolBuilderController;
        [Header("Visibilidad de las paredes")]
        [Tooltip("Desmarcado (por defecto): la pared solo se ve desde DENTRO de la piscina — se usa el Cull Back normal de cualquier material estándar, que descarta la cara que mira hacia fuera. Márcalo solo si, en algún tramo muy curvado, reaparecen huecos al mirar desde dentro (la curva plegándose localmente sobre sí misma); eso vuelve a dibujar las dos caras en ESE tramo, como pasaba antes en toda la piscina.")]
        public bool wallsVisibleFromBothSides = false;
        [Tooltip("Si al probarlo ves la piscina \"del revés\" (paredes visibles por fuera y no por dentro), marca esto: invierte qué lado se considera \"dentro\".")]
        public bool invertWallFacing = false;

        Mesh _mesh;

        void Awake()
        {
            if (meshFilter == null) meshFilter = GetComponent<MeshFilter>();
            _mesh = new Mesh { name = "PoolMesh" };
            meshFilter.mesh = _mesh;
        }

      
        public void Generate(List<Vector3> contourWorld)
        {
            if (contourWorld == null || contourWorld.Count < 3) return;

            var contourLocal = contourWorld
                .Select(p => transform.InverseTransformPoint(p))
                .ToList();
            //depth = poolBuilderController.coronaGenerator.skirtExtraDepth;
            BuildMesh(contourLocal, depth);
        }

        public void SetDepth(float newDepth, List<Vector3> contourWorld)
        {
            depth = Mathf.Max(0.1f, newDepth);
            Generate(contourWorld);
        }

        void BuildMesh(List<Vector3> contour, float worldDepth)
        {
            
            float sy = Mathf.Max(1e-4f, Mathf.Abs(transform.lossyScale.y));
            float depth = worldDepth / sy;
            Debug.Log(depth);
            float rimY = 0f;
            foreach (var p in contour) rimY += p.y;
            rimY /= contour.Count;
            float floorY = rimY - depth;

            var verts = new List<Vector3>();
            var tris = new List<int>();

            
            var contour2D = contour.Select(p => new Vector2(p.x, p.z)).ToList();
            var floorTris = SimplePolygonTriangulator.Triangulate(contour2D);

            int floorStart = verts.Count;
            foreach (var p in contour) verts.Add(new Vector3(p.x, floorY, p.z));

            for (int i = 0; i < floorTris.Count; i += 3)
            {
                
                tris.Add(floorStart + floorTris[i]);
                tris.Add(floorStart + floorTris[i + 2]);
                tris.Add(floorStart + floorTris[i + 1]);
            }

            
            int n = contour.Count;
            Vector3 centroid = Vector3.zero;
            foreach (var p in contour) centroid += p;
            centroid /= n;

            
            float signedArea = 0f;
            for (int i = 0; i < n; i++)
            {
                Vector3 p0 = contour[i], p1 = contour[(i + 1) % n];
                signedArea += p0.x * p1.z - p1.x * p0.z;
            }
            bool useOrientation = Mathf.Abs(signedArea) > 1e-6f;

            for (int i = 0; i < n; i++)
            {
                Vector3 topA = contour[i];
                Vector3 topB = contour[(i + 1) % n];
                Vector3 botA = new Vector3(topA.x, floorY, topA.z);
                Vector3 botB = new Vector3(topB.x, floorY, topB.z);

                Vector3 edgeMid = new Vector3((topA.x + topB.x) * 0.5f, 0f, (topA.z + topB.z) * 0.5f);
                Vector3 towardCentroid = new Vector3(centroid.x - edgeMid.x, 0f, centroid.z - edgeMid.z);

                int vi = verts.Count;
                verts.Add(topA); verts.Add(topB); verts.Add(botA); verts.Add(botB);

                
                Vector3 normalA = Vector3.Cross(botA - topA, topB - topA);
                Vector3 inward = towardCentroid;
                if (useOrientation)
                {
                    Vector3 d = topB - topA;
                    inward = signedArea > 0f ? new Vector3(-d.z, 0f, d.x) : new Vector3(d.z, 0f, -d.x);
                }
                bool useWindingA = Vector3.Dot(normalA, inward) > 0f;
                if (invertWallFacing) useWindingA = !useWindingA;

                if (useWindingA)
                {
                    tris.Add(vi + 0); tris.Add(vi + 2); tris.Add(vi + 1);
                    tris.Add(vi + 1); tris.Add(vi + 2); tris.Add(vi + 3);
                }
                else
                {
                    tris.Add(vi + 0); tris.Add(vi + 1); tris.Add(vi + 2);
                    tris.Add(vi + 1); tris.Add(vi + 3); tris.Add(vi + 2);
                }

                if (wallsVisibleFromBothSides)
                {
                   
                    int vi2 = verts.Count;
                    verts.Add(topA); verts.Add(topB); verts.Add(botA); verts.Add(botB);
                    if (useWindingA)
                    {
                        tris.Add(vi2 + 0); tris.Add(vi2 + 1); tris.Add(vi2 + 2);
                        tris.Add(vi2 + 1); tris.Add(vi2 + 3); tris.Add(vi2 + 2);
                    }
                    else
                    {
                        tris.Add(vi2 + 0); tris.Add(vi2 + 2); tris.Add(vi2 + 1);
                        tris.Add(vi2 + 1); tris.Add(vi2 + 2); tris.Add(vi2 + 3);
                    }
                }
            }

            _mesh.Clear();
            _mesh.indexFormat = verts.Count > 65000
                ? UnityEngine.Rendering.IndexFormat.UInt32
                : UnityEngine.Rendering.IndexFormat.UInt16;
            _mesh.SetVertices(verts);
            _mesh.SetTriangles(tris, 0);
            _mesh.RecalculateNormals();
            _mesh.RecalculateBounds();

            if (meshCollider != null)
            {
                meshCollider.sharedMesh = null;
                meshCollider.sharedMesh = _mesh;
            }
        }
    }
}