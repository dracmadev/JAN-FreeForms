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

        [System.Serializable]
        public struct StairsData
        {
            public bool hasStairs;
            [Tooltip("Inicio como parámetro del spline (índice de punto + avance), igual que PoolStairsGenerator.startParam.")]
            public float startParam;
            [Tooltip("Fin como parámetro del spline (0 en presets antiguos: entonces se usa la largada).")]
            public float endParam;
            public float length;
            public StairsCornerStyle cornerStyle;
            public float cornerSize;
            public int stepCount;
            public float riserHeight;
            public float treadDepth;
            [Tooltip("Pared (0) o curva libre (1).")]
            public StairsGuideMode mode;
            [Tooltip("Curva libre: puntos de control relativos a la cuerda inicio→fin (ver StairsDefinition.freeCurvePoints).")]
            public Vector2 curveControl1;
            public Vector2 curveControl2;
        }

        [Tooltip("Escalera de obra guardada con el preset (si la tenía).")]
        public StairsData stairs;
        [Tooltip("Profundidad con la que se genera la piscina al cargar este preset.")]
        public float depth = 1.5f;

        public bool IsValid => points != null && points.Length >= 3;
    }
}
