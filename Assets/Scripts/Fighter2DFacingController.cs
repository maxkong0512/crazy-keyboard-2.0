using UnityEngine;

/// <summary>
/// Controls the horizontal facing of a multi-part 2D Fighter.
/// Attach this component to the Fighter2D root object.
/// Assign the BURLY-MAN_1_swordsman_model transform as Visual Root.
/// </summary>
[ExecuteAlways]
public sealed class Fighter2DFacingController : MonoBehaviour
{
    [Header("Visual model to mirror")]
    [SerializeField] private Transform visualRoot;

    [Header("Facing")]
    [Tooltip("When enabled, the visual model is mirrored horizontally.")]
    [SerializeField] private bool faceRight;

    [Tooltip("Enable this only if the resource's original direction is opposite to the expected direction.")]
    [SerializeField] private bool invertFacing;

    [Header("SpriteRenderer cleanup")]
    [Tooltip("Clear child SpriteRenderer Flip X so the whole model is mirrored only once by the visual root scale.")]
    [SerializeField] private bool clearChildSpriteFlipX = true;

    private void OnValidate()
    {
        ApplyFacing();
    }

    private void Awake()
    {
        ApplyFacing();
    }

    [ContextMenu("Apply Facing")]
    public void ApplyFacing()
    {
        if (visualRoot == null)
            return;

        float absoluteX = Mathf.Abs(visualRoot.localScale.x);
        if (absoluteX < 0.0001f)
            absoluteX = 1f;

        bool shouldMirror = faceRight ^ invertFacing;
        float sign = shouldMirror ? -1f : 1f;

        Vector3 scale = visualRoot.localScale;
        scale.x = absoluteX * sign;
        visualRoot.localScale = scale;

        if (clearChildSpriteFlipX)
        {
            SpriteRenderer[] renderers = visualRoot.GetComponentsInChildren<SpriteRenderer>(true);
            foreach (SpriteRenderer renderer in renderers)
            {
                renderer.flipX = false;
            }
        }
    }

    [ContextMenu("Face Left")]
    public void FaceLeft()
    {
        faceRight = false;
        ApplyFacing();
    }

    [ContextMenu("Face Right")]
    public void FaceRight()
    {
        faceRight = true;
        ApplyFacing();
    }

    public bool IsFacingRight => faceRight;
}
