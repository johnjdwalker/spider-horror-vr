using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

/// <summary>Works out where the monster can walk when the level loads, so nothing needs baking by hand.</summary>
[DefaultExecutionOrder(-100)]
public class LevelNavMesh : MonoBehaviour
{
    [Tooltip("How much room a monster needs beside it. Smaller for a map with narrow doors, 0 for the usual.")]
    [SerializeField] float radius;

    NavMeshDataInstance instance;

    void Awake()
    {
        Physics.SyncTransforms();
        var sources = new List<NavMeshBuildSource>();
        NavMeshBuilder.CollectSources(transform, ~0, NavMeshCollectGeometry.PhysicsColliders, 0,
            new List<NavMeshBuildMarkup>(), sources);

        var bounds = new Bounds(transform.position, Vector3.one * 200f);
        NavMeshBuildSettings settings = NavMesh.GetSettingsByIndex(0);
        if (radius > 0f)
        {
            settings.agentRadius = radius;
            settings.overrideVoxelSize = true;
            settings.voxelSize = radius / 3f;
        }
        NavMeshData data = NavMeshBuilder.BuildNavMeshData(
            settings, sources, bounds, Vector3.zero, Quaternion.identity);
        instance = NavMesh.AddNavMeshData(data);
    }

    void OnDestroy() => instance.Remove();
}
