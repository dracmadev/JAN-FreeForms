using UnityEngine;
using UnityEngine.Events;

namespace PoolCreator
{

    public class PoolGrid : MonoBehaviour
    {
        [Header("Rejilla")]
        [Tooltip("Tamaño de cada celda, en unidades del mundo. Se puede cambiar en ejecución con SetScale/SetCellSize.")]
        public float cellSize = 0.5f;
        [Tooltip("Transform que define el origen y la rotación de la rejilla. Si se deja vacío, se usa el origen y los ejes del MUNDO.")]
        public Transform gridOrigin;

        [Header("Escala por slider")]
        [Tooltip("Paso de SetScale: el valor del slider se redondea al múltiplo más cercano de este número.")]
        public float scaleStep = 5f;
        [Tooltip("Tamaño de celda mínimo permitido.")]
        public float minCellSize = 0.01f;
        [Tooltip("Se invoca al cambiar el tamaño de celda. Parámetro: ratio = tamañoNuevo / tamañoAnterior.")]
        public UnityEvent<float> onCellSizeChanged = new UnityEvent<float>();

        [Header("Visual")]
        [Tooltip("Objeto donde se crean las líneas. Debe ser el propio gridOrigin, o un hijo directo suyo sin posición/rotación local propia.")]
        public GameObject visualGridRoot;
        [Tooltip("Opcional. Si está vacío se crea automáticamente un material Unlit con 'lineColor'.")]
        public Material lineMaterial;
        public Color lineColor = new Color(1f, 0.85f, 0.2f, 1f);
        [Tooltip("Cuántas celdas se dibujan a cada lado del origen.")]
        public int visualExtentCells = 20;
        [Tooltip("Grosor de las líneas en unidades del mundo. Si no las ves, súbelo.")]
        public float lineWidth = 0.03f;
        [Tooltip("Elevación sobre el plano (eje Y local) para evitar z-fighting con el suelo.")]
        public float heightOffset = 0.01f;

        [Header("Estado inicial")]
        public bool startActive = true;

        public bool IsActive { get; private set; }

        Material _autoMaterial;

        void Awake()
        {
            IsActive = startActive;
            if (visualGridRoot == null)
            {
                Debug.LogWarning("PoolGrid: 'visualGridRoot' no está asignado. El snapping funcionará pero la rejilla no se dibujará.", this);
                return;
            }
            GenerateVisualGrid();
            visualGridRoot.SetActive(IsActive);
        }

        
        public Vector3 SnapPoint(Vector3 worldPos)
        {
            if (gridOrigin == null)
            {
                float sx = Mathf.Round(worldPos.x / cellSize) * cellSize;
                float sz = Mathf.Round(worldPos.z / cellSize) * cellSize;
                return new Vector3(sx, worldPos.y, sz);
            }

            Vector3 local = gridOrigin.InverseTransformPoint(worldPos);
            local.x = Mathf.Round(local.x / cellSize) * cellSize;
            local.z = Mathf.Round(local.z / cellSize) * cellSize;
            return gridOrigin.TransformPoint(local);
        }

        
        public Vector3 ScalePointAboutOrigin(Vector3 worldPos, float ratio)
        {
            if (gridOrigin == null)
                return new Vector3(worldPos.x * ratio, worldPos.y, worldPos.z * ratio);

            Vector3 local = gridOrigin.InverseTransformPoint(worldPos);
            local.x *= ratio;
            local.z *= ratio;
            return gridOrigin.TransformPoint(local);
        }

        
        public void SetScale(float rawValue)
        {
            float step = Mathf.Max(0.0001f, scaleStep);
            float snapped = Mathf.Max(step, Mathf.Round(rawValue / step) * step);
            SetCellSize(snapped);
        }

        /// <summary>Cambia el tamaño de celda, redibuja la rejilla y avisa con el ratio nuevo/antiguo.</summary>
        public void SetCellSize(float newSize)
        {
            newSize = Mathf.Max(minCellSize, newSize);
            if (Mathf.Approximately(newSize, cellSize)) return;

            float ratio = newSize / cellSize;
            cellSize = newSize;
            GenerateVisualGrid();
            onCellSizeChanged.Invoke(ratio);
        }

        public void SetActive(bool active)
        {
            IsActive = active;
            if (visualGridRoot != null) visualGridRoot.SetActive(active);
        }

        public void Toggle() => SetActive(!IsActive);

        Material ResolveMaterial()
        {
            if (lineMaterial != null) return lineMaterial;
            if (_autoMaterial != null) return _autoMaterial;

            Shader shader = Shader.Find("Universal Render Pipeline/Unlit");
            if (shader == null) shader = Shader.Find("Unlit/Color");
            if (shader == null) shader = Shader.Find("Sprites/Default");
            if (shader == null) return null;

            _autoMaterial = new Material(shader) { name = "PoolGrid_AutoLine" };
            if (_autoMaterial.HasProperty("_BaseColor")) _autoMaterial.SetColor("_BaseColor", lineColor);
            if (_autoMaterial.HasProperty("_Color")) _autoMaterial.SetColor("_Color", lineColor);
            return _autoMaterial;
        }

        
        [ContextMenu("Generar rejilla visual")]
        public void GenerateVisualGrid()
        {
            if (visualGridRoot == null) return;

            Material mat = ResolveMaterial();
            if (mat == null)
            {
                Debug.LogWarning("PoolGrid: no se encontró ningún shader para las líneas; asigna 'lineMaterial'.", this);
                return;
            }

            for (int i = visualGridRoot.transform.childCount - 1; i >= 0; i--)
            {
                var child = visualGridRoot.transform.GetChild(i).gameObject;
                if (Application.isPlaying)
                {
                    child.SetActive(false); // Destroy es diferido; así desaparece ya
                    Destroy(child);
                }
                else DestroyImmediate(child);
            }

            float half = visualExtentCells * cellSize;
            for (int i = -visualExtentCells; i <= visualExtentCells; i++)
            {
                float offset = i * cellSize;
                CreateLine(new Vector3(-half, heightOffset, offset), new Vector3(half, heightOffset, offset), mat); 
                CreateLine(new Vector3(offset, heightOffset, -half), new Vector3(offset, heightOffset, half), mat); 
            }
        }

        void CreateLine(Vector3 localA, Vector3 localB, Material mat)
        {
            var go = new GameObject("GridLine");
            go.transform.SetParent(visualGridRoot.transform, false);
            var lr = go.AddComponent<LineRenderer>();
            lr.useWorldSpace = false;
            lr.positionCount = 2;
            lr.SetPosition(0, localA);
            lr.SetPosition(1, localB);
            lr.startWidth = lineWidth;
            lr.endWidth = lineWidth;
            lr.sharedMaterial = mat;
            lr.numCapVertices = 0;
            lr.numCornerVertices = 0;
            lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            lr.receiveShadows = false;
        }
    }
}