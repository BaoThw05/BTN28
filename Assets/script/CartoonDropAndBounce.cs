using System.Collections;
using UnityEngine;

public class CartoonDropAndBounce : MonoBehaviour
{
    [Header("1. Rơi từ trên xuống")]
    [SerializeField] private float dropHeight = 400f;      // Độ cao bắt đầu rơi (pixel)
    [SerializeField] private float dropDuration = 0.35f;   // Thời gian rơi

    [Header("2. Đập nhẹ & Nảy (Squash & Stretch)")]
    [SerializeField] private float squashDuration = 0.12f; // Thời gian bẹp khi chạm đất
    [SerializeField] private float bounceDuration = 0.18f; // Thời gian nảy cao lên
    [SerializeField] private float settleDuration = 0.15f; // Thời gian về lại dáng chuẩn
    [SerializeField] private float bounceHeight = 35f;     // Độ cao nảy lại sau khi đập

    [Header("3. Lắc nhẹ bồng bềnh (Idle)")]
    [SerializeField] private bool enableIdleFloat = true;
    [SerializeField] private float floatAngle = 2.0f;      // Độ nghiêng qua lại (độ)
    [SerializeField] private float floatDistance = 6.0f;   // Độ nhấp nhô lên xuống (pixel)
    [SerializeField] private float floatSpeed = 2.5f;

    private RectTransform rectTransform;
    private Vector2 targetPos;
    private Vector3 targetScale;

    private void Awake()
    {
        rectTransform = GetComponent<RectTransform>();
        targetPos = rectTransform.anchoredPosition;
        targetScale = rectTransform.localScale;
    }

    private void OnEnable()
    {
        StopAllCoroutines();
        StartCoroutine(PlayDropAndBounce());
    }

    private IEnumerator PlayDropAndBounce()
    {
        Vector2 startPos = targetPos + Vector2.up * dropHeight;
        rectTransform.anchoredPosition = startPos;
        rectTransform.localScale = targetScale;
        rectTransform.localRotation = Quaternion.identity;

        // Giai đoạn 1: Rơi tăng tốc xuống (hơi kéo dài người khi đang rơi)
        float t = 0f;
        Vector3 fallingStretch = new Vector3(targetScale.x * 0.9f, targetScale.y * 1.12f, targetScale.z);
        while (t < dropDuration)
        {
            t += Time.deltaTime;
            float p = t / dropDuration;
            float easeIn = p * p; // Rơi nhanh dần như có trọng lực

            rectTransform.anchoredPosition = Vector2.Lerp(startPos, targetPos, easeIn);
            rectTransform.localScale = Vector3.Lerp(targetScale, fallingStretch, easeIn);
            yield return null;
        }
        rectTransform.anchoredPosition = targetPos;

        // Giai đoạn 2: Đập xuống -> Bẹp ngang ra (Squash)
        t = 0f;
        Vector3 squashScale = new Vector3(targetScale.x * 1.22f, targetScale.y * 0.75f, targetScale.z);
        while (t < squashDuration)
        {
            t += Time.deltaTime;
            rectTransform.localScale = Vector3.Lerp(fallingStretch, squashScale, t / squashDuration);
            yield return null;
        }

        // Giai đoạn 3: Nảy lên một nhịp nhỏ (Stretch)
        t = 0f;
        Vector2 peakPos = targetPos + Vector2.up * bounceHeight;
        Vector3 reboundStretch = new Vector3(targetScale.x * 0.92f, targetScale.y * 1.1f, targetScale.z);
        while (t < bounceDuration)
        {
            t += Time.deltaTime;
            float p = t / bounceDuration;
            float easeOut = 1f - (1f - p) * (1f - p);

            rectTransform.anchoredPosition = Vector2.Lerp(targetPos, peakPos, easeOut);
            rectTransform.localScale = Vector3.Lerp(squashScale, reboundStretch, easeOut);
            yield return null;
        }

        // Giai đoạn 4: Hạ xuống đứng vững đúng kích thước chuẩn
        t = 0f;
        while (t < settleDuration)
        {
            t += Time.deltaTime;
            float p = t / settleDuration;

            rectTransform.anchoredPosition = Vector2.Lerp(peakPos, targetPos, p);
            rectTransform.localScale = Vector3.Lerp(reboundStretch, targetScale, p);
            yield return null;
        }
        rectTransform.anchoredPosition = targetPos;
        rectTransform.localScale = targetScale;

        // Giai đoạn 5: Bồng bềnh + nghiêng nhẹ kiểu hoạt hình
        if (enableIdleFloat)
        {
            float timer = 0f;
            while (true)
            {
                timer += Time.deltaTime * floatSpeed;
                float yOffset = Mathf.Sin(timer) * floatDistance;
                float zAngle = Mathf.Cos(timer * 0.8f) * floatAngle;

                rectTransform.anchoredPosition = targetPos + Vector2.up * yOffset;
                rectTransform.localRotation = Quaternion.Euler(0f, 0f, zAngle);
                yield return null;
            }
        }
    }
}