using System.Collections.Generic;
using UnityEngine;

public class CombatVFXManager : MonoBehaviour
{
    public static CombatVFXManager Instance { get; private set; }

    [Header("Hand-Drawn Manga Textures (Assign PNGs Here)")]
    public Texture2D customStarTexture;
    public Texture2D customStreakTexture;
    public Texture2D customRingTexture;

    [Header("Optional Custom Prefabs (Leave Empty for Built-In Manga Sparks)")]
    public GameObject customHitSparkPrefab;
    public GameObject customBlockSparkPrefab;

    [Header("Damage & Knockback Scaling (Inspector)")]
    public float maxReferenceForce = 22f;
    public float maxReferenceDamage = 30f;

    [Header("Size & Burst Tuning")]
    public float minSparkScale = 0.75f;
    public float maxSparkScale = 2.6f;
    public int minSpikeParticles = 8;
    public int maxSpikeParticles = 26;
    public float shockwaveExpandMultiplier = 3.0f;

    [Header("HDR Emissive Glow Tuning (Triggers URP Bloom)")]
    [Tooltip("Glow multiplier for light jabs (1.0 = unlit, >1.5 = triggers Bloom).")]
    [Range(1f, 10f)]
    public float lightEmissionIntensity = 2.5f;
    [Tooltip("Glow multiplier for heavy hits.")]
    [Range(1f, 15f)]
    public float heavyEmissionIntensity = 6.0f;
    [Tooltip("Glow multiplier for headshots / crits.")]
    [Range(1f, 18f)]
    public float critEmissionIntensity = 8.5f;

    [Header("Spatial Shockwave Distortion (Scales ONLY with Knockback Force)")]
    public bool enableDistortion = true;
    [Tooltip("Minimum knockback force required to spawn the distortion ripple.")]
    public float distortionForceThreshold = 5.0f;
    [Tooltip("Knockback force at which the distortion ring reaches 100% max size and warp strength.")]
    public float maxDistortionForce = 25.0f;
    [Tooltip("Subtle warp strength at minimum force threshold.")]
    [Range(0.005f, 0.1f)]
    public float minDistortionStrength = 0.02f;
    [Tooltip("Extreme warp strength at max knockback force.")]
    [Range(0.02f, 0.25f)]
    public float maxDistortionStrength = 0.12f;
    [Tooltip("World-space diameter at minimum force threshold.")]
    public float minDistortionRadius = 1.4f;
    [Tooltip("World-space diameter at max knockback force.")]
    public float maxDistortionRadius = 6.0f;

    [Header("Color Tiers (Light -> Medium -> Heavy -> Critical)")]
    public Color lightHitColor = new Color(1f, 0.96f, 0.82f, 1f);
    public Color mediumHitColor = new Color(1f, 0.58f, 0.1f, 1f);
    public Color heavyHitColor = new Color(1f, 0.12f, 0.18f, 1f);
    public Color headshotCritColor = new Color(1f, 0.05f, 0.42f, 1f);
    public Color blockedHitColor = new Color(0.25f, 0.85f, 1f, 1f);

    [Header("Pool Settings")]
    public int initialPoolSize = 16;

    private readonly Queue<ProceduralHitSpark> sparkPool = new();
    private Material cachedSparkMat;
    private Material cachedStreakMat;
    private Material cachedRingMat;
    private Material cachedDistortionMat;

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }
        Instance = this;

        CreateMaterials();
        WarmPool();
    }

    private void CreateMaterials()
    {
        Shader particleShader = Shader.Find("Universal Render Pipeline/Particles/Unlit");
        if (particleShader == null) particleShader = Shader.Find("Particles/Standard Unlit");

        Texture2D starTex = customStarTexture != null ? customStarTexture : GenerateStarburstTexture(128);
        cachedSparkMat = CreateTransparentParticleMat(particleShader, starTex);

        Texture2D streakTex = customStreakTexture != null ? customStreakTexture : starTex;
        cachedStreakMat = CreateTransparentParticleMat(particleShader, streakTex);

        Texture2D ringTex = customRingTexture != null ? customRingTexture : GenerateShockwaveRingTexture(128);
        cachedRingMat = CreateTransparentParticleMat(particleShader, ringTex);

        Shader distortionShader = Shader.Find("Soulknocked/ImpactDistortion");
        if (distortionShader != null)
        {
            cachedDistortionMat = new Material(distortionShader);
        }
    }

   private Material CreateTransparentParticleMat(Shader shader, Texture2D tex)
    {
        Material mat = new Material(shader);
        mat.SetTexture("_BaseMap", tex);
        mat.mainTexture = tex;

        // Enable true URP Emission channel (black pixels = 0 emission, white pixels = HDR glow)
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

    private void WarmPool()
    {
        for (int i = 0; i < initialPoolSize; i++)
        {
            sparkPool.Enqueue(CreateNewSparkInstance());
        }
    }

    private ProceduralHitSpark CreateNewSparkInstance()
    {
        GameObject root = new GameObject("PooledHitSpark");
        root.transform.SetParent(transform);
        root.SetActive(false);

        ProceduralHitSpark spark = root.AddComponent<ProceduralHitSpark>();
        spark.Initialize(cachedSparkMat, cachedStreakMat, cachedRingMat, cachedDistortionMat);
        return spark;
    }

    public void SpawnImpactVFX(Vector3 impactPoint, Vector3 knockbackDir, int damage, float knockbackForce, bool isHeadshot = false, bool isBlocked = false)
    {
        GameObject customPrefab = isBlocked ? customBlockSparkPrefab : customHitSparkPrefab;
        if (customPrefab != null)
        {
            Quaternion rot = knockbackDir.sqrMagnitude > 0.001f ? Quaternion.LookRotation(knockbackDir) : Quaternion.identity;
            GameObject obj = Instantiate(customPrefab, impactPoint, rot);
            float tCustom = Mathf.Clamp01(Mathf.Max(damage / maxReferenceDamage, knockbackForce / maxReferenceForce));
            obj.transform.localScale = Vector3.one * Mathf.Lerp(minSparkScale, maxSparkScale, tCustom);
            Destroy(obj, 1.5f);
            return;
        }

        ProceduralHitSpark spark = sparkPool.Count > 0 ? sparkPool.Dequeue() : CreateNewSparkInstance();

        float damageRatio = Mathf.Clamp01(damage / Mathf.Max(1f, maxReferenceDamage));
        float forceRatio = Mathf.Clamp01(knockbackForce / Mathf.Max(0.1f, maxReferenceForce));
        float sparkIntensity01 = Mathf.Clamp01((damageRatio * 0.45f) + (forceRatio * 0.55f));

        Color baseColor;
        float emissionMult;

        if (isBlocked)
        {
            baseColor = blockedHitColor;
            emissionMult = lightEmissionIntensity;
        }
        else if (isHeadshot)
        {
            baseColor = headshotCritColor;
            sparkIntensity01 = Mathf.Clamp01(sparkIntensity01 + 0.25f);
            emissionMult = critEmissionIntensity;
        }
        else if (sparkIntensity01 < 0.35f)
        {
            baseColor = Color.Lerp(lightHitColor, mediumHitColor, sparkIntensity01 / 0.35f);
            emissionMult = Mathf.Lerp(lightEmissionIntensity, heavyEmissionIntensity * 0.7f, sparkIntensity01 / 0.35f);
        }
        else
        {
            baseColor = Color.Lerp(mediumHitColor, heavyHitColor, (sparkIntensity01 - 0.35f) / 0.65f);
            emissionMult = Mathf.Lerp(heavyEmissionIntensity * 0.7f, heavyEmissionIntensity, (sparkIntensity01 - 0.35f) / 0.65f);
        }

        // True HDR color applied to material _BaseColor (avoids ParticleSystem [0,1] clamp)
        Color hdrMaterialColor = new Color(
            baseColor.r * emissionMult,
            baseColor.g * emissionMult,
            baseColor.b * emissionMult,
            1f
        );

        float finalScale = Mathf.Lerp(minSparkScale, maxSparkScale, sparkIntensity01);
        int spikeCount = Mathf.RoundToInt(Mathf.Lerp(minSpikeParticles, maxSpikeParticles, sparkIntensity01));

        // --- DISTORTION SCALES STRICTLY WITH KNOCKBACK FORCE ONLY ---
        bool triggerDistortion = enableDistortion && !isBlocked && knockbackForce >= distortionForceThreshold;
        float distortionForce01 = Mathf.Clamp01(Mathf.InverseLerp(distortionForceThreshold, Mathf.Max(distortionForceThreshold + 0.1f, maxDistortionForce), knockbackForce));
        float distortionPower = Mathf.Lerp(minDistortionStrength, maxDistortionStrength, distortionForce01);
        float distortionSize = Mathf.Lerp(minDistortionRadius, maxDistortionRadius, distortionForce01);

        spark.Play(
            impactPoint,
            knockbackDir,
            hdrMaterialColor,
            baseColor,
            finalScale,
            spikeCount,
            shockwaveExpandMultiplier,
            sparkIntensity01 >= 0.40f || isHeadshot || isBlocked,
            sparkIntensity01 >= 0.55f || isHeadshot,
            triggerDistortion,
            distortionPower,
            distortionSize,
            () => sparkPool.Enqueue(spark)
        );
    }

    private Texture2D GenerateStarburstTexture(int size)
    {
        Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
        tex.wrapMode = TextureWrapMode.Clamp;
        float half = size * 0.5f;

        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float nx = (x - half) / half;
                float ny = (y - half) / half;
                float dist = Mathf.Sqrt(nx * nx + ny * ny);

                float cross = Mathf.Pow(Mathf.Max(0f, 1f - Mathf.Abs(nx * ny) * 14f), 3f);
                float radial = Mathf.Clamp01(1f - dist);
                float core = Mathf.Pow(radial, 4f);
                float alpha = Mathf.Clamp01((cross * radial * 1.4f) + core);

                tex.SetPixel(x, y, new Color(1f, 1f, 1f, alpha));
            }
        }
        tex.Apply();
        return tex;
    }

    private Texture2D GenerateShockwaveRingTexture(int size)
    {
        Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
        tex.wrapMode = TextureWrapMode.Clamp;
        float half = size * 0.5f;

        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float nx = (x - half) / half;
                float ny = (y - half) / half;
                float dist = Mathf.Sqrt(nx * nx + ny * ny);

                float ring = Mathf.Clamp01(1f - Mathf.Abs(dist - 0.78f) * 9f);
                ring = Mathf.Pow(ring, 1.5f);

                tex.SetPixel(x, y, new Color(1f, 1f, 1f, ring));
            }
        }
        tex.Apply();
        return tex;
    }
}

public class ProceduralHitSpark : MonoBehaviour
{
    private ParticleSystem coreFlashPS;
    private ParticleSystem crossSlashPS;
    private ParticleSystem directionalSpikesPS;
    private ParticleSystem shockwaveRingPS;
    private ParticleSystem distortionWavePS;

    private Material instanceCoreMat;
    private Material instanceStreakMat;
    private Material instanceRingMat;
    private Material instanceDistortionMat;

    private System.Action onFinishedCallback;
    private float lifeTimer;

    public void Initialize(Material sparkMat, Material streakMat, Material ringMat, Material sharedDistortionMat)
    {
        Gradient fadeGrad = new Gradient();
        fadeGrad.SetKeys(
            new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
            new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0f, 1f) }
        );

        instanceCoreMat = new Material(sparkMat);
        instanceStreakMat = new Material(streakMat);
        instanceRingMat = new Material(ringMat);

        // 1. Emissive Starburst Core
        GameObject coreObj = new GameObject("CoreFlash");
        coreObj.transform.SetParent(transform, false);
        coreFlashPS = coreObj.AddComponent<ParticleSystem>();
        var coreMain = coreFlashPS.main;
        coreMain.playOnAwake = false;
        coreMain.loop = false;
        coreMain.startLifetime = 0.16f;
        coreMain.startSpeed = 0f;
        coreMain.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
        coreMain.simulationSpace = ParticleSystemSimulationSpace.World;
        var coreEmission = coreFlashPS.emission;
        coreEmission.enabled = false;
        var coreSize = coreFlashPS.sizeOverLifetime;
        coreSize.enabled = true;
        coreSize.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.EaseInOut(0f, 0.35f, 1f, 1.45f));
        var coreColor = coreFlashPS.colorOverLifetime;
        coreColor.enabled = true;
        coreColor.color = fadeGrad;
        coreObj.GetComponent<ParticleSystemRenderer>().material = instanceCoreMat;

        // 2. Heavy Manga Cross-Flare
        GameObject crossObj = new GameObject("MangaCrossSlash");
        crossObj.transform.SetParent(transform, false);
        crossSlashPS = crossObj.AddComponent<ParticleSystem>();
        var crossMain = crossSlashPS.main;
        crossMain.playOnAwake = false;
        crossMain.loop = false;
        crossMain.startLifetime = 0.14f;
        crossMain.startSpeed = 0f;
        crossMain.startSize3D = true;
        crossMain.simulationSpace = ParticleSystemSimulationSpace.World;
        var crossEmission = crossSlashPS.emission;
        crossEmission.enabled = false;
        var crossSize = crossSlashPS.sizeOverLifetime;
        crossSize.enabled = true;
        crossSize.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.EaseInOut(0f, 0.4f, 1f, 1.6f));
        var crossColor = crossSlashPS.colorOverLifetime;
        crossColor.enabled = true;
        crossColor.color = fadeGrad;
        crossObj.GetComponent<ParticleSystemRenderer>().material = instanceStreakMat;

        // 3. Directional Ink Streaks
        GameObject spikesObj = new GameObject("DirectionalSpikes");
        spikesObj.transform.SetParent(transform, false);
        directionalSpikesPS = spikesObj.AddComponent<ParticleSystem>();
        var spikeMain = directionalSpikesPS.main;
        spikeMain.playOnAwake = false;
        spikeMain.loop = false;
        spikeMain.startLifetime = new ParticleSystem.MinMaxCurve(0.14f, 0.25f);
        spikeMain.startSpeed = new ParticleSystem.MinMaxCurve(4f, 12f);
        spikeMain.startSize = new ParticleSystem.MinMaxCurve(0.2f, 0.45f);
        spikeMain.gravityModifier = 0.35f;
        spikeMain.simulationSpace = ParticleSystemSimulationSpace.World;
        var spikeEmission = directionalSpikesPS.emission;
        spikeEmission.enabled = false;
        var spikeShape = directionalSpikesPS.shape;
        spikeShape.enabled = true;
        spikeShape.shapeType = ParticleSystemShapeType.Cone;
        spikeShape.angle = 42f;
        spikeShape.radius = 0.05f;
        var spikeColor = directionalSpikesPS.colorOverLifetime;
        spikeColor.enabled = true;
        spikeColor.color = fadeGrad;
        var spikeRenderer = spikesObj.GetComponent<ParticleSystemRenderer>();
        spikeRenderer.material = instanceStreakMat;
        spikeRenderer.renderMode = ParticleSystemRenderMode.Stretch;
        spikeRenderer.lengthScale = 3.5f;

        // 4. Expanding Shockwave Ring
        GameObject ringObj = new GameObject("ShockwaveRing");
        ringObj.transform.SetParent(transform, false);
        shockwaveRingPS = ringObj.AddComponent<ParticleSystem>();
        var ringMain = shockwaveRingPS.main;
        ringMain.playOnAwake = false;
        ringMain.loop = false;
        ringMain.startLifetime = 0.20f;
        ringMain.startSpeed = 0f;
        ringMain.simulationSpace = ParticleSystemSimulationSpace.World;
        var ringEmission = shockwaveRingPS.emission;
        ringEmission.enabled = false;
        var ringSize = shockwaveRingPS.sizeOverLifetime;
        ringSize.enabled = true;
        ringSize.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.EaseInOut(0f, 0.2f, 1f, 1.6f));
        var ringColor = shockwaveRingPS.colorOverLifetime;
        ringColor.enabled = true;
        ringColor.color = fadeGrad;
        ringObj.GetComponent<ParticleSystemRenderer>().material = instanceRingMat;

        // 5. Spatial Screen-Warping Distortion Wave
        if (sharedDistortionMat != null)
        {
            GameObject distObj = new GameObject("SpatialDistortionWave");
            distObj.transform.SetParent(transform, false);
            distortionWavePS = distObj.AddComponent<ParticleSystem>();
            var distMain = distortionWavePS.main;
            distMain.playOnAwake = false;
            distMain.loop = false;
            distMain.startLifetime = 0.24f;
            distMain.startSpeed = 0f;
            distMain.simulationSpace = ParticleSystemSimulationSpace.World;
            var distEmission = distortionWavePS.emission;
            distEmission.enabled = false;

            var distSize = distortionWavePS.sizeOverLifetime;
            distSize.enabled = true;
            distSize.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.EaseInOut(0f, 0.15f, 1f, 1.0f));

            var distColor = distortionWavePS.colorOverLifetime;
            distColor.enabled = true;
            distColor.color = fadeGrad;

            instanceDistortionMat = new Material(sharedDistortionMat);
            var distRenderer = distObj.GetComponent<ParticleSystemRenderer>();
            distRenderer.material = instanceDistortionMat;
            distRenderer.sortingOrder = 50;
        }
    }

    public void Play(
        Vector3 pos,
        Vector3 knockbackDir,
        Color hdrMaterialColor,
        Color baseColor,
        float scale,
        int spikeCount,
        float ringMult,
        bool showRing,
        bool showCrossSlash,
        bool showDistortion,
        float distortionStrength,
        float distortionRadius,
        System.Action onFinished)
    {
        transform.position = pos;
        transform.rotation = knockbackDir.sqrMagnitude > 0.001f ? Quaternion.LookRotation(knockbackDir) : Quaternion.identity;
        onFinishedCallback = onFinished;
        lifeTimer = 0.34f;
        gameObject.SetActive(true);

        // Push HDR color directly into material _BaseColor so white pixels glow via Bloom
        instanceCoreMat.SetColor("_BaseColor", hdrMaterialColor);
        instanceStreakMat.SetColor("_BaseColor", hdrMaterialColor);
        instanceRingMat.SetColor("_BaseColor", hdrMaterialColor);

        // 1. HDR Emissive Core Star
        var coreMain = coreFlashPS.main;
        coreMain.startColor = Color.white;
        coreMain.startSize = 0.95f * scale;
        coreFlashPS.Emit(1);

        // 2. Manga Cross-Slash
        if (showCrossSlash)
        {
            var crossMain = crossSlashPS.main;
            crossMain.startColor = Color.white;
            crossMain.startSizeX = 0.32f * scale;
            crossMain.startSizeY = 2.6f * scale;
            crossMain.startSizeZ = 0.32f * scale;

            var emitParams = new ParticleSystem.EmitParams();
            emitParams.rotation = 45f * Mathf.Deg2Rad;
            crossSlashPS.Emit(emitParams, 1);

            emitParams.rotation = -45f * Mathf.Deg2Rad;
            crossSlashPS.Emit(emitParams, 1);
        }

        // 3. Directional Streaks
        var spikeMain = directionalSpikesPS.main;
        spikeMain.startColor = Color.white;
        spikeMain.startSpeed = new ParticleSystem.MinMaxCurve(4.5f * scale, 11f * scale);
        directionalSpikesPS.Emit(spikeCount);

        // 4. Shockwave Ring
        if (showRing)
        {
            var ringMain = shockwaveRingPS.main;
            ringMain.startColor = Color.white;
            ringMain.startSize = 0.75f * scale * ringMult;
            shockwaveRingPS.Emit(1);
        }

        // 5. Spatial Distortion Bubble (Scaled purely by Knockback Force)
        if (showDistortion && distortionWavePS != null && instanceDistortionMat != null)
        {
            instanceDistortionMat.SetFloat("_DistortionStrength", distortionStrength);
            instanceDistortionMat.SetColor("_TintColor", new Color(baseColor.r, baseColor.g, baseColor.b, 0.22f));

            var distMain = distortionWavePS.main;
            distMain.startSize = distortionRadius;
            distortionWavePS.Emit(1);
        }
        // Keep base albedo clean and drive HDR glow through _EmissionColor
        instanceCoreMat.SetColor("_BaseColor", baseColor);
        instanceCoreMat.SetColor("_EmissionColor", hdrMaterialColor);

        instanceStreakMat.SetColor("_BaseColor", baseColor);
        instanceStreakMat.SetColor("_EmissionColor", hdrMaterialColor);

        instanceRingMat.SetColor("_BaseColor", baseColor);
        instanceRingMat.SetColor("_EmissionColor", hdrMaterialColor);
    }

    private void Update()
    {
        lifeTimer -= Time.deltaTime;
        if (lifeTimer <= 0f)
        {
            gameObject.SetActive(false);
            onFinishedCallback?.Invoke();
        }
    }
}