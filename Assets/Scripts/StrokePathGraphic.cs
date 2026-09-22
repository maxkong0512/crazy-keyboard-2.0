using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

[RequireComponent(typeof(CanvasRenderer))]
public sealed class StrokePathGraphic : Graphic
{
    [SerializeField, Min(0.5f)] private float strokeWidth = 6f;
    private readonly List<Vector2> points = new List<Vector2>();

    public void SetPath(IReadOnlyList<Vector2> sourcePoints, float width)
    {
        points.Clear();
        if (sourcePoints != null)
        {
            for (int i = 0; i < sourcePoints.Count; i++)
            {
                points.Add(sourcePoints[i]);
            }
        }

        strokeWidth = Mathf.Max(0.5f, width);
        SetVerticesDirty();
    }

    protected override void OnPopulateMesh(VertexHelper vertexHelper)
    {
        vertexHelper.Clear();
        if (points.Count < 2) return;

        float halfWidth = strokeWidth * 0.5f;
        for (int i = 0; i < points.Count - 1; i++)
        {
            Vector2 start = points[i];
            Vector2 end = points[i + 1];
            Vector2 direction = (end - start).normalized;
            if (direction.sqrMagnitude < 0.0001f) continue;

            Vector2 normal = new Vector2(-direction.y, direction.x) * halfWidth;
            int vertexStart = vertexHelper.currentVertCount;
            AddVertex(vertexHelper, start - normal);
            AddVertex(vertexHelper, start + normal);
            AddVertex(vertexHelper, end + normal);
            AddVertex(vertexHelper, end - normal);
            vertexHelper.AddTriangle(vertexStart, vertexStart + 1, vertexStart + 2);
            vertexHelper.AddTriangle(vertexStart, vertexStart + 2, vertexStart + 3);
        }
    }

    private void AddVertex(VertexHelper vertexHelper, Vector2 position)
    {
        UIVertex vertex = UIVertex.simpleVert;
        vertex.color = color;
        vertex.position = position;
        vertexHelper.AddVert(vertex);
    }
}
