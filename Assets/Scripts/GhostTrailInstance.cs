using UnityEngine;

[RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
public class GhostTrailInstance : MonoBehaviour
{
    private MeshFilter meshFilter;
    private MeshRenderer meshRenderer;
    private MaterialPropertyBlock propBlock;
    private float fadeDuration = 0.2f;
    private float elapsed = 0f;
    private Color baseColor = Color.black;
    private float startAlpha = 1.0f; // Stores peak starting opacity
    private bool isActive = false;

    private static readonly int AlphaPropID = Shader.PropertyToID("_Alpha");
    private static readonly int ColorPropID = Shader.PropertyToID("_BaseColor");

    private void Awake()
    {
        meshFilter = GetComponent<MeshFilter>();
        meshRenderer = GetComponent<MeshRenderer>();
        propBlock = new MaterialPropertyBlock();
    }

    public void ActivateGhost(Mesh bakedMesh, Vector3 pos, Quaternion rot, Material trailMat, Color color, float duration)
    {
        transform.position = pos;
        transform.rotation = rot;
        meshFilter.sharedMesh = bakedMesh;
        meshRenderer.sharedMaterial = trailMat;
        baseColor = color;
        startAlpha = color.a; // Reads initial alpha from the color's Alpha channel
        fadeDuration = duration;
        elapsed = 0f;
        isActive = true;

        propBlock.SetColor(ColorPropID, baseColor);
        propBlock.SetFloat(AlphaPropID, startAlpha);
        meshRenderer.SetPropertyBlock(propBlock);
        gameObject.SetActive(true);
    }

    private void Update()
    {
        if (!isActive) return;

        elapsed += Time.deltaTime;
        float progress = elapsed / fadeDuration;

        if (progress >= 1.0f)
        {
            isActive = false;
            gameObject.SetActive(false);
            return;
        }

        // Fade alpha smoothly from startAlpha down to zero
        float alpha = Mathf.Lerp(startAlpha, 0.0f, progress);
        propBlock.SetFloat(AlphaPropID, alpha);
        meshRenderer.SetPropertyBlock(propBlock);
    }
}