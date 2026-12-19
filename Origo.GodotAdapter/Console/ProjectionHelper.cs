using Godot;

namespace Origo.GodotAdapter.Console;

/// <summary>
///     Projects a world-space position to screen-space coordinates
///     using a Godot Camera3D transform and projection matrix.
/// </summary>
internal static class ProjectionHelper
{
    public static Vector3? ProjectWorldToScreen(
        Transform3D cameraGlobal,
        Projection cameraProj,
        Vector3 worldPos,
        Vector2 viewportSize)
    {
        if (!float.IsFinite(viewportSize.X) || !float.IsFinite(viewportSize.Y)
            || viewportSize.X <= 0f || viewportSize.Y <= 0f)
            return null;

        Vector3 localPos = cameraGlobal.AffineInverse() * worldPos;

        if (!float.IsFinite(localPos.X) || !float.IsFinite(localPos.Y) || !float.IsFinite(localPos.Z)
            || localPos.Z >= 0f)
            return null;

        Vector4 clip = cameraProj * new Vector4(localPos.X, localPos.Y, localPos.Z, 1.0f);

        if (!float.IsFinite(clip.W) || Mathf.IsZeroApprox(clip.W))
            return null;

        var ndcX = clip.X / clip.W;
        var ndcY = clip.Y / clip.W;
        var ndcZ = clip.Z / clip.W;

        if (!float.IsFinite(ndcX) || !float.IsFinite(ndcY) || !float.IsFinite(ndcZ)
            || ndcX < -1f || ndcX > 1f || ndcY < -1f || ndcY > 1f || ndcZ < -1f || ndcZ > 1f)
            return null;

        var screenX = (ndcX * 0.5f + 0.5f) * viewportSize.X;
        var screenY = (0.5f - ndcY * 0.5f) * viewportSize.Y;

        return new Vector3(screenX, screenY, -localPos.Z);
    }
}
