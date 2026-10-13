using System;
using UnityEngine;

[Serializable]
public sealed class ForwardStrikeLocalFighterResource
{
    [Tooltip("必须与用户资料中的 fighterId 一致，例如 SwordMan。")]
    public string fighterId;

    [Tooltip("开发阶段拖入对应 Fighter Prefab；不创建实例，因此不会预加载到场景中。")]
    public GameObject prefab;

    [Tooltip("可选：Prefab 放在 Assets/Resources/Prefabs 下时填写相对路径，例如 Prefabs/SwordMan。优先使用 prefab 引用。")]
    public string resourcesPath;

    [Tooltip("该角色专用出生点。切换时保留当前世界 X，仅使用该出生点的 Y，并将 VisualAnchor 与 SpawnPoint 完全重合。")]
    public Transform spawnPoint;
}
