using UnityEngine;

namespace PoolCreator
{
    public class PoolPoint : MonoBehaviour
    {
        [Header("Referencias (asignar en el prefab)")]
        public Transform tangentInHandle;
        public Transform tangentOutHandle;
        public Renderer pointRenderer;       
        public Material normalMaterial;      // material cuando el punto NO está seleccionado
        public Material selectedMaterial;    // material cuando el punto SÍ está seleccionado
        public LineRenderer tangentInLine;   // opcional
        public LineRenderer tangentOutLine;  // opcional

        [Header("Curva")]
        [Range(0f, 1f)]
        [Tooltip("Redondez de la curva SOLO en este punto (0 = esquina recta, 1 = máximo redondeo permitido). La controla el slider de UI cuando este punto está seleccionado.")]
        public float roundness = 0.7f;

        [Header("Handles (solo visual, ya no interactivos)")]
        [Tooltip("Distancia mínima a la que se DIBUJAN los handles respecto al punto. No cambia la forma real de la curva.")]
        public float minHandleDisplayDistance = 0.15f;

        public bool IsSelected { get; private set; }


        Vector3 _outOffset;
        Vector3 _inOffset;
        Vector3 _dirHint = Vector3.right;

        public Vector3 TangentOutWorld => transform.position + _outOffset;
        public Vector3 TangentInWorld => transform.position + _inOffset;

        void Reset()
        {
            if (tangentInHandle == null) tangentInHandle = transform.Find("TangentIn");
            if (tangentOutHandle == null) tangentOutHandle = transform.Find("TangentOut");
            if (pointRenderer == null) pointRenderer = GetComponentInChildren<Renderer>();
        }

        void Awake()
        {
            if (pointRenderer != null && normalMaterial != null)
                pointRenderer.sharedMaterial = normalMaterial;
        }

        void LateUpdate()
        {
            RefreshHandles();

            if (tangentInLine != null)
            {
                tangentInLine.SetPosition(0, transform.position);
                tangentInLine.SetPosition(1, tangentInHandle.position);
            }
            if (tangentOutLine != null)
            {
                tangentOutLine.SetPosition(0, transform.position);
                tangentOutLine.SetPosition(1, tangentOutHandle.position);
            }
        }

        public void SetSelected(bool selected)
        {
            IsSelected = selected;

            
            if (pointRenderer != null && normalMaterial != null && selectedMaterial != null)
                pointRenderer.sharedMaterial = selected ? selectedMaterial : normalMaterial;

            // Los handles de tangente se muestran/ocultan según la selección (solo visual).
            if (tangentInHandle != null) tangentInHandle.gameObject.SetActive(selected);
            if (tangentOutHandle != null) tangentOutHandle.gameObject.SetActive(selected);
            if (tangentInLine != null) tangentInLine.enabled = selected;
            if (tangentOutLine != null) tangentOutLine.enabled = selected;
            RefreshHandles();
        }

        public void SetAutoTangents(Vector3 prevWorldPos, Vector3 nextWorldPos, float maxFactor)
        {
            Vector3 pos = transform.position;
            Vector3 dir = nextWorldPos - prevWorldPos;
            if (dir.sqrMagnitude > 1e-6f) _dirHint = dir.normalized;

            float factor = roundness * maxFactor;
            _outOffset = _dirHint * (Vector3.Distance(pos, nextWorldPos) * factor);
            _inOffset = -_dirHint * (Vector3.Distance(pos, prevWorldPos) * factor);
            RefreshHandles();
        }


        public void RefreshHandles()
        {
            if (tangentOutHandle != null)
                tangentOutHandle.position = transform.position + HandleOffset(_outOffset, _dirHint);
            if (tangentInHandle != null)
                tangentInHandle.position = transform.position + HandleOffset(_inOffset, -_dirHint);
        }

        Vector3 HandleOffset(Vector3 offset, Vector3 fallbackDir)
        {
            float mag = offset.magnitude;
            Vector3 dir = mag > 1e-4f ? offset / mag : fallbackDir;
            return dir * Mathf.Max(mag, minHandleDisplayDistance);
        }
    }
}