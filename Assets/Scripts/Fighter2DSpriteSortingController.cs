using UnityEngine;

#if UNITY_EDITOR
using UnityEditor;
#endif

/// <summary>
/// 统一设置 Fighter2D 及其所有子物体 SpriteRenderer 的 Sorting Layer 和 Order in Layer。
/// 将此组件挂载到 Fighter2D 根物体即可。
/// </summary>
[ExecuteAlways]
public sealed class Fighter2DSpriteSortingController : MonoBehaviour
{
    [Header("统一排序设置")]
    [Tooltip("所有 Fighter SpriteRenderer 使用的 Sorting Layer。")]
    [SerializeField] private string sortingLayerName = "Default";

    [Tooltip("Fighter 的基础 Order in Layer。数值越大，通常越显示在上层。")]
    [SerializeField] private int baseOrderInLayer = 15;

    [Tooltip("保留各个身体部件之间原有的相对 Order 差异。推荐开启。")]
    [SerializeField] private bool preserveRelativeOrder = true;

    [Header("自动应用")]
    [Tooltip("组件启用时自动应用排序。")]
    [SerializeField] private bool applyOnEnable = true;

    [Tooltip("在 Inspector 修改组件参数时自动应用排序。")]
    [SerializeField] private bool applyOnValidate = true;

    public string SortingLayerName
    {
        get => sortingLayerName;
        set => sortingLayerName = value;
    }

    public int BaseOrderInLayer
    {
        get => baseOrderInLayer;
        set => baseOrderInLayer = value;
    }

    public bool PreserveRelativeOrder
    {
        get => preserveRelativeOrder;
        set => preserveRelativeOrder = value;
    }

    private void OnEnable()
    {
        if (applyOnEnable)
        {
            ApplySortingToAllChildren();
        }
    }

    private void OnValidate()
    {
        if (applyOnValidate)
        {
            ApplySortingToAllChildren();
        }
    }

    /// <summary>
    /// 将排序设置应用到 Fighter2D 根物体及其所有子物体的 SpriteRenderer。
    /// </summary>
    [ContextMenu("Apply Sorting To All Children")]
    public void ApplySortingToAllChildren()
    {
        SpriteRenderer[] renderers = GetComponentsInChildren<SpriteRenderer>(true);

        if (renderers.Length == 0)
        {
            Debug.LogWarning(
                $"[{nameof(Fighter2DSpriteSortingController)}] " +
                $"在 {name} 及其子物体中没有找到 SpriteRenderer。",
                this);
            return;
        }

        if (!SortingLayerExists(sortingLayerName))
        {
            Debug.LogWarning(
                $"[{nameof(Fighter2DSpriteSortingController)}] " +
                $"Sorting Layer '{sortingLayerName}' 不存在，将使用 Default。",
                this);
            sortingLayerName = "Default";
        }

        int minimumOriginalOrder = 0;

        if (preserveRelativeOrder)
        {
            minimumOriginalOrder = renderers[0].sortingOrder;

            for (int i = 1; i < renderers.Length; i++)
            {
                if (renderers[i].sortingOrder < minimumOriginalOrder)
                {
                    minimumOriginalOrder = renderers[i].sortingOrder;
                }
            }
        }

        foreach (SpriteRenderer renderer in renderers)
        {
            int relativeOffset = preserveRelativeOrder
                ? renderer.sortingOrder - minimumOriginalOrder
                : 0;

            renderer.sortingLayerName = sortingLayerName;
            renderer.sortingOrder = baseOrderInLayer + relativeOffset;
        }

#if UNITY_EDITOR
        if (!Application.isPlaying)
        {
            EditorUtility.SetDirty(this);

            foreach (SpriteRenderer renderer in renderers)
            {
                EditorUtility.SetDirty(renderer);
            }
        }
#endif
    }

    private static bool SortingLayerExists(string layerName)
    {
        if (string.IsNullOrWhiteSpace(layerName))
        {
            return false;
        }

        foreach (SortingLayer layer in SortingLayer.layers)
        {
            if (layer.name == layerName)
            {
                return true;
            }
        }

        return false;
    }
}

#if UNITY_EDITOR
[CustomEditor(typeof(Fighter2DSpriteSortingController))]
public sealed class Fighter2DSpriteSortingControllerEditor : Editor
{
    public override void OnInspectorGUI()
    {
        DrawDefaultInspector();

        EditorGUILayout.Space(8f);

        Fighter2DSpriteSortingController controller =
            (Fighter2DSpriteSortingController)target;

        if (GUILayout.Button("Apply Sorting To All Children", GUILayout.Height(30f)))
        {
            Undo.RegisterFullObjectHierarchyUndo(
                controller.gameObject,
                "Apply Fighter Sprite Sorting");

            controller.ApplySortingToAllChildren();
        }

        EditorGUILayout.HelpBox(
            "组件会遍历 Fighter2D 根物体及所有子物体的 SpriteRenderer，统一设置 Sorting Layer 和 Order in Layer。",
            MessageType.Info);
    }
}
#endif
