using System.Collections.Generic;
using UnityEngine;

public class LimbTrailController : MonoBehaviour
{
    [Header("Limb Swing Ribbons (Inspector)")]
    public bool enableLimbTrails = true;
    [Tooltip("Optional hand-drawn horizontal brush stroke PNG (white fill + black ink edges on transparent bg). Leave empty for built-in tapered slash.")]
    public Texture2D customTrailTexture;

    [Header("Ribbon Shape & Timing")]
    [Tooltip("How long (in seconds) the ribbon lingers behind the limb.")]
    [Range(0.05f, 0.4f)]
    public float trailDuration = 0.14f;
    [Tooltip("Minimum distance the limb must move before adding a new ribbon segment.")]
    public float minVertexDistance = 0.04f;
    public float lightTrailWidth = 0.22f;
    public float mediumTrailWidth = 0.30f;
    public float heavyTrailWidth = 0.42f;
    public float specialTrailWidth = 0.48f;

    [Header("Tier Colors & HDR Emission")]
    public Color lightTrailColor = new Color(1f, 0.95f, 0.80f, 0.9f);
    public Color mediumTrailColor = new Color(1f, 0.60f, 0.12f, 0.95f);
    public Color heavyTrailColor = new Color(1f, 0.12f, 0.18f, 1.0f);
    public Color specialTrailColor = new Color(0.75f, 0.20f, 1.0f, 1.0f);

    [Tooltip("HDR glow multiplier for Heavy & Special trails (uses your scene Bloom).")]
    [Range(1f, 10f)]
    public float heavyTrailEmission = 3.5f;

    private readonly Dictionary<BodyPartType, TrailRenderer> limbTrails = new();
    private readonly Dictionary<BodyPartType, Material> limbMaterials = new();

    public void InitializeFromHitboxes(Dictionary<BodyPartType, HitboxLimb> hitboxMap)
    {
        Shader trailShader = Shader.Find("Universal Render Pipeline/Particles/Unlit");
        if (trailShader == null) trailShader = Shader.Find("Particles/Standard Unlit");

        Texture2D trailTex = customTrailTexture != null ? customTrailTexture : GenerateTaperedSlashTexture(128, 64);

        AnimationCurve taperCurve = new AnimationCurve(
            new Keyframe(0f, 1.0f),
            new Keyframe(0.55f, 0.65f),
            new Keyframe(1f, 0.0f)
        );

        Gradient alphaFade = new Gradient();
        alphaFade.SetKeys(
            new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
            new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0.6f, 0.4f), new GradientAlphaKey(0f, 1f) }
        );

        foreach (var kvp in hitboxMap)
        {
            BodyPartType part = kvp.Key;
            HitboxLimb limb = kvp.Value;
            if (limb == null || limbTrails.ContainsKey(part)) continue;

            GameObject trailObj = new GameObject($"RibbonTrail_{part}");
            trailObj.transform.SetParent(limb.transform, false);
            trailObj.transform.localPosition = Vector3.zero;

            TrailRenderer tr = trailObj.AddComponent<TrailRenderer>();
            tr.time = trailDuration;
            tr.minVertexDistance = minVertexDistance;
            tr.widthCurve = taperCurve;
            tr.colorGradient = alphaFade;
            tr.alignment = LineAlignment.View; // Always faces camera so 3D swings never turn edge-on
            tr.textureMode = LineTextureMode.Stretch;
            tr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            tr.receiveShadows = false;
            tr.emitting = false;

            Material mat = CreateRibbonMaterial(trailShader, trailTex);
            tr.material = mat;

            limbTrails[part] = tr;
            limbMaterials[part] = mat;
        }
    }

    private Material CreateRibbonMaterial(Shader shader, Texture2D tex)
    {
        Material mat = new Material(shader);
        mat.SetTexture("_BaseMap", tex);
        mat.mainTexture = tex;

        mat.EnableKeyword("_EMISSION");
        mat.SetTexture("_EmissionMap", tex);
        mat.SetColor("_EmissionColor", Color.black);

        mat.SetFloat("_Surface", 1f);
        mat.SetFloat("_Blend", 0f);
        mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        mat.DisableKeyword("_ALPHAPREMULTIPLY_ON");
        mat.SetOverrideTag("RenderType", "Transparent");
        mat.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
        mat.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
        mat.SetInt("_ZWrite", 0);
        mat.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;

        return mat;
    }

    public void ActivateTrailsForMove(BodyPartType primaryLimb, bool useSecondaryLimb, BodyPartType secondaryLimb, AttackTier tier)
    {
        if (!enableLimbTrails) return;

        GetTierVisuals(tier, out float width, out Color baseColor, out Color emissionColor);

        ActivateSingleLimb(primaryLimb, width, baseColor, emissionColor);
        if (useSecondaryLimb)
        {
            ActivateSingleLimb(secondaryLimb, width * 0.85f, baseColor, emissionColor);
        }
    }

    private void ActivateSingleLimb(BodyPartType limb, float width, Color baseColor, Color emissionColor)
    {
        if (!limbTrails.TryGetValue(limb, out TrailRenderer tr) || tr == null) return;

        if (limbMaterials.TryGetValue(limb, out Material mat) && mat != null)
        {
            mat.SetColor("_BaseColor", baseColor);
            mat.SetColor("_EmissionColor", emissionColor);
        }

        tr.time = trailDuration;
        tr.widthMultiplier = width;
        tr.Clear(); // Wipe old points so it never draws a line from the previous position
        tr.emitting = true;
    }

    public void DeactivateAllTrails()
    {
        foreach (var tr in limbTrails.Values)
        {
            if (tr != null)
            {
                tr.emitting = false;
            }
        }
    }

    private void GetTierVisuals(AttackTier tier, out float width, out Color baseColor, out Color emissionColor)
    {
        float emissionMult;
        switch (tier)
        {
            case AttackTier.Light:
                width = lightTrailWidth;
                baseColor = lightTrailColor;
                emissionMult = 1.3f;
                break;
            case AttackTier.Medium:
                width = mediumTrailWidth;
                baseColor = mediumTrailColor;
                emissionMult = heavyTrailEmission * 0.6f;
                break;
            case AttackTier.Heavy:
                width = heavyTrailWidth;
                baseColor = heavyTrailColor;
                emissionMult = heavyTrailEmission;
                break;
            case AttackTier.Special:
                width = specialTrailWidth;
                baseColor = specialTrailColor;
                emissionMult = heavyTrailEmission * 1.25f;
                break;
            default:
                width = lightTrailWidth;
                baseColor = lightTrailColor;
                emissionMult = 1.2f;
                break;
        }

        emissionColor = new Color(
            baseColor.r * emissionMult,
            baseColor.g * emissionMult,
            baseColor.b * emissionMult,
            1f
        );
    }

    private Texture2D GenerateTaperedSlashTexture(int width, int height)
    {
        Texture2D tex = new Texture2D(width, height, TextureFormat.RGBA32, false);
        tex.wrapMode = TextureWrapMode.Clamp;

        for (int y = 0; y < height; y++)
        {
            float ny = Mathf.Abs((y / (float)(height - 1)) * 2f - 1f); // 0 at center, 1 at top/bottom edge
            for (int x = 0; x < width; x++)
            {
                float nx = x / (float)(width - 1); // 0 = tail, 1 = leading limb tip

                // Sharp leading edge, smooth tapered tail, crisp manga edge falloff
                float lengthMask = Mathf.Pow(nx, 0.65f) * Mathf.Clamp01((1f - nx) * 14f);
                float widthMask = Mathf.Clamp01(1f - Mathf.Pow(ny, 1.8f));
                float alpha = Mathf.Clamp01(lengthMask * widthMask * 1.35f);

                tex.SetPixel(x, y, new Color(1f, 1f, 1f, alpha));
            }
        }
        tex.Apply();
        return tex;
    }
}