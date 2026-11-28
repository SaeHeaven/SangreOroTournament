using System.Collections.Generic;
using UnityEngine;

public class GhostTrailPool : MonoBehaviour
{
    public static GhostTrailPool Instance;

    [Header("Pool Setup")]
    public Material ghostMaterial;
    public int initialPoolSize = 25;

    [Header("Velocity Trail Tuning")]
    [Tooltip("Minimum character velocity (m/s) required to start emitting ghost trails.")]
    public float velocityThreshold = 10.5f;

    [Tooltip("Velocity (m/s) at which ghost trail reaches peak opacity/alpha.")]
    public float maxVelocity = 35.0f;

    [Tooltip("Base color tint of the ghost trail (Alpha will scale dynamically).")]
    public Color trailColor = new Color(0f, 0.8f, 1f, 1f);

    [Tooltip("Time interval in seconds between ghost snapshot spawns.")]
    public float spawnInterval = 0.035f;

    [Tooltip("Duration each ghost snapshot stays visible before fading out.")]
    public float ghostFadeLifetime = 0.22f;

    [Header("Alpha Scaling Limits")]
    [Range(0f, 1f)] public float minAlpha = 0.20f;
    [Range(0f, 1f)] public float maxAlpha = 0.85f;

    private readonly List<GhostTrailInstance> pool = new List<GhostTrailInstance>();
    private readonly List<Mesh> meshPool = new List<Mesh>();

    private void Awake()
    {
        if (Instance == null) Instance = this;
        else Destroy(gameObject);

        InitializePool();
    }

    private void InitializePool()
    {
        GameObject poolRoot = new GameObject("GhostPool_Container");
        poolRoot.transform.SetParent(transform);

        for (int i = 0; i < initialPoolSize; i++)
        {
            GameObject obj = new GameObject($"Ghost_Node_{i}");
            obj.transform.SetParent(poolRoot.transform);

            GhostTrailInstance ghost = obj.AddComponent<GhostTrailInstance>();
            obj.SetActive(false);

            pool.Add(ghost);
            meshPool.Add(new Mesh());
        }
    }

    /// <summary>
    /// Bakes and spawns a single ghost trail snapshot for all active SkinnedMeshRenderers on a character.
    /// </summary>
    public void SpawnGhostSnapshot(GameObject character, Color color, float lifetime)
    {
        if (character == null) return;

        SkinnedMeshRenderer[] skinnedRenderers = character.GetComponentsInChildren<SkinnedMeshRenderer>();
        if (skinnedRenderers.Length == 0) return;

        for (int i = 0; i < skinnedRenderers.Length; i++)
        {
            SkinnedMeshRenderer rend = skinnedRenderers[i];
            if (rend == null || !rend.gameObject.activeInHierarchy) continue;

            GhostTrailInstance ghost = GetAvailableGhost();
            Mesh mesh = GetAvailableMesh();

            rend.BakeMesh(mesh);
            ghost.ActivateGhost(
                mesh,
                rend.transform.position,
                rend.transform.rotation,
                ghostMaterial,
                color,
                lifetime
            );
        }
    }

    private GhostTrailInstance GetAvailableGhost()
    {
        for (int i = 0; i < pool.Count; i++)
        {
            if (!pool[i].gameObject.activeInHierarchy)
                return pool[i];
        }

        GameObject obj = new GameObject($"Ghost_Node_{pool.Count}");
        obj.transform.SetParent(transform);
        GhostTrailInstance newGhost = obj.AddComponent<GhostTrailInstance>();
        obj.SetActive(false);

        pool.Add(newGhost);
        meshPool.Add(new Mesh());
        return newGhost;
    }

    private Mesh GetAvailableMesh()
    {
        int index = pool.FindIndex(g => !g.gameObject.activeInHierarchy);
        if (index >= 0 && index < meshPool.Count)
            return meshPool[index];

        return new Mesh();
    }
}