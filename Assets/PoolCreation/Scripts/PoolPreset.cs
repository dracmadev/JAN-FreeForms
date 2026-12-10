using UnityEngine;

namespace PoolCreator
{
  
    [CreateAssetMenu(fileName = "NuevoPoolPreset", menuName = "Pool Creator/Pool Preset")]
    public class PoolPreset : ScriptableObject
    {
        [System.Serializable]
        public struct PointData
        {
            [Tooltip("Posición en el momento de guardar (en la escena donde se creó el preset). Solo importa su posición RELATIVA a los demás puntos: al cargarlo, todo el grupo se traslada en bloque hasta el punto de colocación, igual que ya hace PlacePoolAt con la piscina completa.")]
            public Vector3 worldPosition;
            public float roundness;
        }

        [Tooltip("Nombre a mostrar en el Dropdown de la UI.")]
        public string displayName = "Piscina";
        public PointData[] points;
        [Tooltip("Profundidad con la que se genera la piscina al cargar este preset.")]
        public float depth = 1.5f;

        public bool IsValid => points != null && points.Length >= 3;
    }
}
