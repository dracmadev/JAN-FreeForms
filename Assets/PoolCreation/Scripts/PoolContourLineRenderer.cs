using System.Collections.Generic;
using UnityEngine;

namespace PoolCreator
{
    
    [RequireComponent(typeof(LineRenderer))]
    public class PoolContourLineRenderer : MonoBehaviour
    {
        [Header("Referencias")]
        public LineRenderer lineRenderer;

        [Header("Apariencia (material por referencia)")]
        public Material lineMaterial;
        public float lineWidth = 0.03f;
        public bool tileMaterialAlongPerimeter = true;

        void Awake()
        {
            if (lineRenderer == null) lineRenderer = GetComponent<LineRenderer>();
            lineRenderer.useWorldSpace = true;
            lineRenderer.numCornerVertices = 4;
            lineRenderer.numCapVertices = 4;
            ApplyAppearance();
        }
                
        public void ApplyAppearance()
        {
            if (lineMaterial != null) lineRenderer.sharedMaterial = lineMaterial;
            lineRenderer.startWidth = lineWidth;
            lineRenderer.endWidth = lineWidth;
            lineRenderer.textureMode = tileMaterialAlongPerimeter ? LineTextureMode.Tile : LineTextureMode.Stretch;
        }

        public void SetMaterial(Material newMaterial)
        {
            lineMaterial = newMaterial;
            ApplyAppearance();
        }

        public void SetPoints(IReadOnlyList<Vector3> worldPoints, bool closed)
        {
            lineRenderer.loop = closed;
            lineRenderer.positionCount = worldPoints.Count;
            for (int i = 0; i < worldPoints.Count; i++)
                lineRenderer.SetPosition(i, worldPoints[i]);
        }

        public void Clear()
        {
            lineRenderer.loop = false;
            lineRenderer.positionCount = 0;
        }
    }
}
