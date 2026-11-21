using System;
using System.Numerics;
using Vortice.Mathematics;

namespace LQAUTO.Core;

public interface IPrimitiveOverlayRenderer
{
    void DrawLine(float x1, float y1, float x2, float y2, Color4 color, float thickness);

    void DrawEllipse(float x, float y, float radiusX, float radiusY, Color4 color, float thickness);

    void FillEllipse(float x, float y, float radiusX, float radiusY, Color4 color);

    void DrawPath(ReadOnlySpan<Vector2> points, Color4 color, float thickness, bool close = false);

    void FillPath(ReadOnlySpan<Vector2> points, Color4 color);
}
