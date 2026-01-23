using System.Collections;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;

public class MagicButtonEffects : MonoBehaviour, IPointerDownHandler, IPointerUpHandler, IPointerClickHandler
{
    [SerializeField] bool idleEffectOnByDefault = true;
    [SerializeField] float idleScaleAmplitude = 0.04f;
    [SerializeField] float idleScaleSpeed = 2.2f;
    [SerializeField] float idleColorAmplitude = 0.25f;
    [SerializeField] float clickScaleMultiplier = 1.12f;
    [SerializeField] float clickScaleDuration = 0.07f;

    RectTransform rectTransform;
    Image image;
    Vector3 baseScale;
    Color baseColor;
    bool idleEnabled;
    bool isClickAnimating;

    void Awake()
    {
        rectTransform = GetComponent<RectTransform>();
        image = GetComponent<Image>();
        baseScale = rectTransform.localScale;
        if (image != null) baseColor = image.color;
        idleEnabled = idleEffectOnByDefault;
    }

    void Update()
    {
        if (isClickAnimating) return;

        if (idleEnabled)
        {
            float t = Time.unscaledTime * idleScaleSpeed;
            float s = 1f + Mathf.Sin(t) * idleScaleAmplitude;
            rectTransform.localScale = baseScale * s;

            if (image != null)
            {
                float c = 1f + Mathf.Sin(t + 1.3f) * idleColorAmplitude;
                Color target = baseColor * c;
                target.a = baseColor.a;
                image.color = target;
            }
        }
        else
        {
            rectTransform.localScale = baseScale;
            if (image != null) image.color = baseColor;
        }
    }

    public void OnPointerDown(PointerEventData eventData)
    {
        StopAllCoroutines();
        StartCoroutine(ClickScaleRoutine());
    }

    public void OnPointerUp(PointerEventData eventData)
    {
    }

    public void OnPointerClick(PointerEventData eventData)
    {
        idleEnabled = !idleEnabled;
    }

    IEnumerator ClickScaleRoutine()
    {
        isClickAnimating = true;
        Vector3 upScale = baseScale * clickScaleMultiplier;
        float t = 0f;

        while (t < 1f)
        {
            t += Time.unscaledDeltaTime / clickScaleDuration;
            rectTransform.localScale = Vector3.Lerp(baseScale, upScale, t);
            yield return null;
        }

        t = 0f;
        while (t < 1f)
        {
            t += Time.unscaledDeltaTime / clickScaleDuration;
            rectTransform.localScale = Vector3.Lerp(upScale, baseScale, t);
            yield return null;
        }

        isClickAnimating = false;
    }
}
