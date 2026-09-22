using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 将文章 ArticleData.LayoutId 映射到历史验证文字使用的 VerifiedTextLayout2Asset。
/// 当前测试阶段只需要配置 qiyan_jueju；后续可继续添加其他文体。
/// </summary>
[CreateAssetMenu(
    fileName = "VerifiedTextLayoutCatalog",
    menuName = "CK 2.0/Verified Text Layout Catalog")]
public sealed class VerifiedTextLayoutCatalog : ScriptableObject
{
    [Serializable]
    public sealed class Entry
    {
        [Tooltip("必须与 ArticleData.LayoutId 和 JSON 的 layout 字段一致，例如 qiyan_jueju。")]
        public string layoutId;

        public VerifiedTextLayout2Asset layout;
    }

    [SerializeField]
    private List<Entry> entries = new List<Entry>();

    public IReadOnlyList<Entry> Entries
    {
        get { return entries; }
    }

    public bool TryGetLayout(string layoutId, out VerifiedTextLayout2Asset layout)
    {
        layout = null;
        string normalizedId = string.IsNullOrWhiteSpace(layoutId)
            ? "qiyan_jueju"
            : layoutId.Trim();

        if (entries != null)
        {
            for (int i = 0; i < entries.Count; i++)
            {
                Entry entry = entries[i];
                if (entry == null || string.IsNullOrWhiteSpace(entry.layoutId))
                {
                    continue;
                }

                if (string.Equals(entry.layoutId.Trim(), normalizedId, StringComparison.OrdinalIgnoreCase))
                {
                    layout = entry.layout;
                    return layout != null;
                }
            }
        }

        return false;
    }
}
