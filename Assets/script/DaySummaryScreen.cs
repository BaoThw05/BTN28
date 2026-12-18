using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public class DaySummaryScreen : MonoBehaviour
{
    [Header("UI References")]
    [SerializeField] private TMP_Text titleText;
    [SerializeField] private TMP_Text servedText;
    [SerializeField] private TMP_Text dayEarningsText;
    [SerializeField] private TMP_Text totalMoneyText;
    [SerializeField] private Button nextDayButton;
    [SerializeField] private TMP_Text nextDayButtonText;

    private Action onNextDayClicked;

    private void Awake()
    {
        ResolveReferences();
        if (nextDayButton != null)
        {
            nextDayButton.onClick.RemoveListener(HandleNextDayClick);
            nextDayButton.onClick.AddListener(HandleNextDayClick);
        }

    }

    private void ResolveReferences()
    {
        TMP_Text[] texts = GetComponentsInChildren<TMP_Text>(true);
        foreach (TMP_Text text in texts)
        {
            switch (text.gameObject.name)
            {
                case "TitleText": if (titleText == null) titleText = text; break;
                case "ServedText": if (servedText == null) servedText = text; break;
                case "DayEarningsText": if (dayEarningsText == null) dayEarningsText = text; break;
                case "TotalMoneyText": if (totalMoneyText == null) totalMoneyText = text; break;
                case "Text (TMP)": if (nextDayButtonText == null) nextDayButtonText = text; break;
            }
        }

        if (nextDayButton == null)
        {
            Button[] buttons = GetComponentsInChildren<Button>(true);
            foreach (Button button in buttons)
            {
                if (button.gameObject.name == "NextDayButton")
                {
                    nextDayButton = button;
                    break;
                }
            }
        }

        if (nextDayButtonText == null && nextDayButton != null)
            nextDayButtonText = nextDayButton.GetComponentInChildren<TMP_Text>(true);
    }

    public void ShowSummary(int dayNumber, int servedCount, int earnedToday, int totalMoney,
        int minimumDailyEarnings, Action onContinue)
    {
        // The panel starts inactive in the scene, so Awake may not have run
        // before this method is called. Resolve the child UI before updating it.
        ResolveReferences();
        onNextDayClicked = onContinue;
        if (titleText != null)
            titleText.text = $"TỔNG KẾT NGÀY {dayNumber}";
        if (servedText != null)
            servedText.text = $"Số khách đã phục vụ: {servedCount}";
        if (dayEarningsText != null)
            dayEarningsText.text = $"Tiền kiếm được: +{earnedToday}$ / yêu cầu: {minimumDailyEarnings}$";
        if (totalMoneyText != null)
            totalMoneyText.text = $"Tổng tiền hiện có: {totalMoney}$";
        if (nextDayButtonText != null)
            nextDayButtonText.text = earnedToday >= minimumDailyEarnings
                ? $"SANG NGÀY {dayNumber + 1}"
                : $"CHƠI LẠI NGÀY {dayNumber}";

        gameObject.SetActive(true);
    }

    private void HandleNextDayClick()
    {
        gameObject.SetActive(false);
        Action callback = onNextDayClicked;
        onNextDayClicked = null;
        callback?.Invoke();
    }
}
