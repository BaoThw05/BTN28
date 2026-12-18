using System;
using System.Collections;
using TMPro;
using UnityEngine;

public class DayTransitionScreen : MonoBehaviour
{
    public static bool IsTransitioning { get; private set; }

    [SerializeField] private CanvasGroup canvasGroup;
    [SerializeField] private TMP_Text dayText;
    [SerializeField, Min(0f)] private float holdDuration = 3.5f;
    [SerializeField, Min(0f)] private float nextDayHoldDuration = 1f;
    [SerializeField, Min(0.01f)] private float fadeDuration = 0.5f;

    private Coroutine transitionRoutine;

    private void Awake()
    {
        if (canvasGroup == null)
            canvasGroup = GetComponent<CanvasGroup>();
        if (canvasGroup == null)
            canvasGroup = gameObject.AddComponent<CanvasGroup>();
        if (dayText == null)
            dayText = GetComponentInChildren<TMP_Text>(true);

        TMP_FontAsset vietnameseFont = Resources.Load<TMP_FontAsset>("Fonts & Materials/LiberationSans SDF");
        TMP_FontAsset vietnameseFallback = Resources.Load<TMP_FontAsset>(
            "Fonts & Materials/LiberationSans SDF - Fallback");
        if (dayText != null)
        {
            if (vietnameseFont != null)
                dayText.font = vietnameseFont;
            if (vietnameseFallback != null && !dayText.font.fallbackFontAssetTable.Contains(vietnameseFallback))
                dayText.font.fallbackFontAssetTable.Add(vietnameseFallback);
            dayText.alignment = TextAlignmentOptions.Center;
            dayText.enableAutoSizing = true;
            dayText.fontSizeMin = 36f;
            dayText.fontSizeMax = 72f;
            dayText.color = new Color(0.28f, 0.18f, 0.12f, 1f);
            dayText.rectTransform.sizeDelta = new Vector2(800f, 180f);
        }

        canvasGroup.alpha = 0f;
        canvasGroup.interactable = false;
        canvasGroup.blocksRaycasts = false;
    }

    private void OnDisable()
    {
        if (transitionRoutine != null)
        {
            StopCoroutine(transitionRoutine);
            transitionRoutine = null;
        }

        IsTransitioning = false;
    }

    public void ShowDay(int dayNumber, Action onComplete = null)
    {
        gameObject.SetActive(true);
        if (!isActiveAndEnabled)
        {
            onComplete?.Invoke();
            return;
        }

        if (dayText != null)
            dayText.text = string.Concat("Ng", (char)0x00E0, "y ", Mathf.Max(1, dayNumber));

        if (transitionRoutine != null)
            StopCoroutine(transitionRoutine);
        transitionRoutine = StartCoroutine(PlayTransition(dayNumber == 1 ? holdDuration : nextDayHoldDuration, onComplete));
    }

    private IEnumerator PlayTransition(float duration, Action onComplete)
    {
        IsTransitioning = true;
        canvasGroup.alpha = 1f;
        canvasGroup.interactable = false;
        canvasGroup.blocksRaycasts = true;

        yield return new WaitForSecondsRealtime(duration);

        float elapsed = 0f;
        while (elapsed < fadeDuration)
        {
            elapsed += Time.unscaledDeltaTime;
            canvasGroup.alpha = Mathf.Lerp(1f, 0f, Mathf.Clamp01(elapsed / fadeDuration));
            yield return null;
        }

        canvasGroup.alpha = 0f;
        canvasGroup.blocksRaycasts = false;
        IsTransitioning = false;
        transitionRoutine = null;
        onComplete?.Invoke();
    }
}

