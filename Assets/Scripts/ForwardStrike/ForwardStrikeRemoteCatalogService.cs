using System;
using System.Collections;
using UnityEngine;
using UnityEngine.Networking;

public sealed class ForwardStrikeRemoteCatalogService : MonoBehaviour
{
    [SerializeField] private string catalogPath = "ForwardStrike/catalog.json";
    public ForwardStrikeRemoteCatalogDocument Current { get; private set; }

    public IEnumerator LoadCatalog(Action<ForwardStrikeRemoteCatalogDocument, string> completed)
    {
        string url = catalogPath;
        if (!url.Contains("://"))
        {
            url = System.IO.Path.Combine(Application.streamingAssetsPath, catalogPath).Replace("\\", "/");
            if (!url.StartsWith("file://", StringComparison.OrdinalIgnoreCase)) url = "file://" + url;
        }
        using (UnityWebRequest request = UnityWebRequest.Get(url))
        {
            yield return request.SendWebRequest();
            if (request.result != UnityWebRequest.Result.Success)
            {
                completed?.Invoke(null, "读取文章目录失败：" + request.error);
                yield break;
            }
            try
            {
                Current = JsonUtility.FromJson<ForwardStrikeRemoteCatalogDocument>(request.downloadHandler.text);
                if (Current == null) { completed?.Invoke(null, "文章目录为空"); yield break; }
                completed?.Invoke(Current, string.Empty);
            }
            catch (Exception exception) { completed?.Invoke(null, "解析文章目录失败：" + exception.Message); }
        }
    }
}
