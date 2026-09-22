using System;
using System.Collections.Generic;
using UnityEngine;

[CreateAssetMenu(
    fileName = "SentenceFocusLayoutCatalog",
    menuName = "Sentence Focus/Layout Catalog")]
public sealed class SentenceFocusLayoutCatalog : ScriptableObject
{
    [Serializable]
    public sealed class Entry
    {
        public string layoutId;
        public SentenceFocusLayoutAsset layout;
    }

    [SerializeField] private List<Entry> entries = new List<Entry>();

    public bool TryGetLayout(string layoutId, out SentenceFocusLayoutAsset layout)
    {
        string requestedId = string.IsNullOrWhiteSpace(layoutId)
            ? SentenceFocusArticleData.DefaultLayoutId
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

                if (string.Equals(entry.layoutId.Trim(), requestedId, StringComparison.OrdinalIgnoreCase))
                {
                    layout = entry.layout;
                    return layout != null;
                }
            }
        }

        layout = null;
        return false;
    }
}
