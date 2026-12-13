using UnityEngine;
using UnityEngine.UI;

[RequireComponent(typeof(RawImage))]
public class CRTStaticScroller : MonoBehaviour
{
    public Vector2 scrollSpeed = new Vector2(0f, 1.5f);
    public bool randomizeNoiseEveryFrame = true;

    private RawImage _rawImage;
    private Rect _uvRect;

    private void Awake()
    {
        _rawImage = GetComponent<RawImage>();
        _uvRect = _rawImage.uvRect;
    }

    private void Update()
    {
        if (randomizeNoiseEveryFrame)
        {
            _uvRect.x = Random.value;
            _uvRect.y = Random.value;
        }
        else
        {
            _uvRect.x = Mathf.Repeat(_uvRect.x + scrollSpeed.x * Time.unscaledDeltaTime, 1f);
            _uvRect.y = Mathf.Repeat(_uvRect.y + scrollSpeed.y * Time.unscaledDeltaTime, 1f);
        }

        _rawImage.uvRect = _uvRect;
    }
}