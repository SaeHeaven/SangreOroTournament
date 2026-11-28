using System.Collections.Generic;
using UnityEngine;

public class PersonaPanelEntrance : MonoBehaviour
{
    [Header("Entrance Motion")]
    [Tooltip("Direction and distance (in UI pixels) elements slide in from.")]
    public Vector2 slideFromOffset = new Vector2(-180f, -25f);
    [Tooltip("Extra Z-tilt kick at the start of the slide that snaps to rest.")]
    public float entranceAngleKick = -8f;
    [Tooltip("How fast each element snaps into its resting spot.")]
    public float snapSpeed = 16f;
    [Tooltip("Delay (in seconds) between each child element cascading in.")]
    public float staggerDelay = 0.045f;

    [Header("Optional: Specific Elements (Auto-fills direct children if empty)")]
    public List<RectTransform> animatedElements = new List<RectTransform>();

    private struct ElementState
    {
        public RectTransform rect;
        public Vector2 targetPos;
        public float targetAngle;
        public float delayTimer;
    }

    private readonly List<ElementState> states = new List<ElementState>();
    private bool initialized = false;

    private void CacheElements()
    {
        if (initialized) return;

        if (animatedElements.Count == 0)
        {
            for (int i = 0; i < transform.childCount; i++)
            {
                if (transform.GetChild(i) is RectTransform childRect)
                    animatedElements.Add(childRect);
            }
        }

        foreach (var rect in animatedElements)
        {
            if (rect == null) continue;
            float angle = rect.localEulerAngles.z;
            if (angle > 180f) angle -= 360f;

            states.Add(new ElementState
            {
                rect = rect,
                targetPos = rect.anchoredPosition,
                targetAngle = angle,
                delayTimer = 0f
            });
        }

        initialized = true;
    }

    private void OnEnable()
    {
        CacheElements();

        for (int i = 0; i < states.Count; i++)
        {
            var s = states[i];
            if (s.rect == null) continue;

            s.delayTimer = i * staggerDelay;
            s.rect.anchoredPosition = s.targetPos + slideFromOffset;
            s.rect.localRotation = Quaternion.Euler(0f, 0f, s.targetAngle + entranceAngleKick);
            states[i] = s;
        }
    }

    private void Update()
    {
        float dt = Time.unscaledDeltaTime;
        float t = 1f - Mathf.Exp(-snapSpeed * dt);

        for (int i = 0; i < states.Count; i++)
        {
            var s = states[i];
            if (s.rect == null) continue;

            if (s.delayTimer > 0f)
            {
                s.delayTimer -= dt;
                states[i] = s;
                continue;
            }

            s.rect.anchoredPosition = Vector2.Lerp(s.rect.anchoredPosition, s.targetPos, t);

            float currentAngle = s.rect.localEulerAngles.z;
            if (currentAngle > 180f) currentAngle -= 360f;
            float nextAngle = Mathf.Lerp(currentAngle, s.targetAngle, t);
            s.rect.localRotation = Quaternion.Euler(0f, 0f, nextAngle);
        }
    }
}