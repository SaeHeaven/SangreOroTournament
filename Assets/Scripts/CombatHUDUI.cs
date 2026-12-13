using Unity.Netcode;
using UnityEngine;
using TMPro;

public class ComboHUDUI : MonoBehaviour
{
    public static ComboHUDUI Instance { get; private set; }

    [Header("UI References")]
    public CanvasGroup canvasGroup;
    public RectTransform animatedRoot;
    public TextMeshProUGUI hitCountText;
    public TextMeshProUGUI totalDamageText;
    public TextMeshProUGUI moveNameText;

    [Header("Visibility & Display Rules")]
    public int minHitsToShow = 2;
    public float holdAfterDropSeconds = 1.1f;
    public float fadeOutSpeed = 5f;

    [Header("Juice & Colors")]
    public float hitPunchScale = 1.35f;
    public float scaleRecoverySpeed = 14f;
    public Color activeComboColor = new Color(1f, 0.85f, 0.1f, 1f);
    public Color highComboColor = new Color(1f, 0.2f, 0.25f, 1f);
    public Color droppedComboColor = new Color(0.6f, 0.6f, 0.65f, 1f);
    public int highComboThreshold = 5;

    private ulong localFighterNetId = ulong.MaxValue;
    private float nextResolveTime = 0f;
    private bool isComboLive = false;
    private float hideTimer = 0f;
    private Vector3 currentScale = Vector3.one;
    private bool isScaleDirty = false;

    private void Awake()
    {
        Instance = this;
        if (canvasGroup != null) canvasGroup.alpha = 0f;
    }

    private void Update()
    {
        // Throttle player lookup to twice per second instead of every frame
        if (localFighterNetId == ulong.MaxValue && Time.unscaledTime >= nextResolveTime)
        {
            nextResolveTime = Time.unscaledTime + 0.5f;
            ResolveLocalFighterNetId();
        }

        // Only update RectTransform scale while actively punching back to 1.0
        if (isScaleDirty && animatedRoot != null)
        {
            currentScale = Vector3.Lerp(currentScale, Vector3.one, Time.unscaledDeltaTime * scaleRecoverySpeed);
            if ((currentScale - Vector3.one).sqrMagnitude < 0.0001f)
            {
                currentScale = Vector3.one;
                isScaleDirty = false;
            }
            animatedRoot.localScale = currentScale;
        }

        // Hold briefly after combo drops, then fade out
        if (!isComboLive && canvasGroup != null && canvasGroup.alpha > 0f)
        {
            if (hideTimer > 0f)
            {
                hideTimer -= Time.deltaTime;
            }
            else
            {
                canvasGroup.alpha = Mathf.MoveTowards(canvasGroup.alpha, 0f, Time.deltaTime * fadeOutSpeed);
            }
        }
    }

    private void ResolveLocalFighterNetId()
    {
        PlayerCombat[] combats = FindObjectsByType<PlayerCombat>(FindObjectsSortMode.None);
        foreach (var pc in combats)
        {
            bool isDummy = pc.TryGetComponent<DummyAI>(out var ai) && ai.enabled;
            if (pc.IsOwner && !isDummy && pc.IsSpawned)
            {
                localFighterNetId = pc.NetworkObjectId;
                break;
            }
        }
    }

    public void OnComboUpdated(ulong attackerNetObjId, int hitCount, int totalDamage, string moveName)
    {
        if (localFighterNetId == ulong.MaxValue) ResolveLocalFighterNetId();
        if (attackerNetObjId != localFighterNetId) return;

        isComboLive = true;

        if (hitCount < minHitsToShow) return;

        if (canvasGroup != null) canvasGroup.alpha = 1f;
        currentScale = Vector3.one * hitPunchScale;
        isScaleDirty = true;

        Color activeColor = hitCount >= highComboThreshold ? highComboColor : activeComboColor;

        if (hitCountText != null)
        {
            hitCountText.text = hitCount == 1 ? "1 HIT" : $"{hitCount} HITS";
            hitCountText.color = activeColor;
        }

        if (totalDamageText != null)
        {
            totalDamageText.text = $"{totalDamage}% DMG";
            totalDamageText.color = Color.white;
        }

        if (moveNameText != null && !string.IsNullOrEmpty(moveName))
        {
            moveNameText.text = moveName.ToUpper();
        }
    }

    public void OnComboEnded(ulong attackerNetObjId, int finalHitCount, int finalDamage)
    {
        if (attackerNetObjId != localFighterNetId) return;

        isComboLive = false;
        hideTimer = holdAfterDropSeconds;

        if (hitCountText != null) hitCountText.color = droppedComboColor;
        if (totalDamageText != null) totalDamageText.color = droppedComboColor;
    }
}