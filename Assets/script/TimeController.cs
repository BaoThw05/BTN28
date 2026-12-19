using System;
using System.Collections.Generic;
using UnityEngine;
using TMPro;
using UnityEngine.Events;
using UnityEngine.SceneManagement;

/// <summary>Nguồn thời gian duy nhất cho đồng hồ, ánh sáng ngày đêm và skybox.</summary>
public class TimeController : MonoBehaviour
{
    public static TimeController Instance { get; private set; }
    public event Action<int> NightEnded;
    private static bool sessionInitialized;
    private bool isInitialSessionScene;

    [Header("Thời gian trong game")]
    [SerializeField, Min(1f)] private float dayDurationSeconds = 600f;
    [SerializeField, Min(0)] private int minimumDailyEarnings = 40;
    [SerializeField, Range(0f, 24f)] private float startHour = 6f;
    [SerializeField] private TMP_Text timeText;
    [SerializeField] private TMP_Text nightText;
    [SerializeField] private DaySummaryScreen daySummaryScreen;
    [SerializeField] private Sprite cameraHudSprite;
    [SerializeField, Min(1)] private int thirdNightEventNumber = 3;
    [SerializeField] private GameObject farmerPrefab;
    [SerializeField] private UnityEvent onNightEnded;
    [SerializeField] private UnityEvent onThirdNightEnded;

    [Header("Mốc bình minh và hoàng hôn")]
    [SerializeField, Range(0f, 24f)] private float sunriseHour = 6f;
    [SerializeField, Range(0f, 24f)] private float sunsetHour = 18f;

    [Header("4 Skybox theo thời điểm")]
    [SerializeField] private Material midnightSkybox;
    [SerializeField] private Material dawnSkybox;
    [SerializeField] private Material daySkybox;
    [SerializeField] private Material sunsetSkybox;
    [SerializeField, Range(0f, 24f)] private float dawnSkyStartHour = 5f;
    [SerializeField, Range(0f, 24f)] private float daySkyStartHour = 8f;
    [SerializeField, Range(0f, 24f)] private float sunsetSkyStartHour = 17f;
    [SerializeField, Range(0f, 24f)] private float midnightSkyStartHour = 21f;
    [SerializeField] private Color midnightSkyTint = new Color(.55f, .62f, .85f, 1f);
    [SerializeField] private Color dawnSkyTint = new Color(1f, .72f, .55f, 1f);
    [SerializeField] private Color daySkyTint = Color.white;
    [SerializeField] private Color sunsetSkyTint = new Color(1f, .62f, .42f, 1f);

    [Header("Ánh sáng")]
    [SerializeField] private Light sunLight;
    [SerializeField] private Light moonLight;
    [SerializeField] private DayNightController dayNightController;
    [SerializeField] private Color dayAmbientLight = new Color(.65f, .65f, .65f, 1f);
    [SerializeField] private Color nightAmbientLight = new Color(.08f, .10f, .2f, 1f);
    [SerializeField, Min(0f)] private float maxSunLightIntensity = 1f;
    [SerializeField, Min(0f)] private float maxMoonLightIntensity = .2f;

    public float CurrentHour { get; private set; }
    public float NormalizedDay => CurrentHour / 24f;
    public float SunRotationAngle { get; private set; }
    public int NightNumber { get; private set; } = 1;
    public int ServedToday { get; private set; }
    private const float ClosingHour = 22f;
    private const float LastGuestHour = 21.5f;
    private bool counterClosed;
    private float ShiftSeconds => Mathf.Max(0f, ClosingHour - activeStartHour) * dayDurationSeconds / 24f;
    public int ThirdNightEventNumber => thirdNightEventNumber;

    private const string NightPlayerPrefsKey = "BurgerNightNumber";
    private const string NightElapsedPlayerPrefsKey = "BurgerNightElapsedSeconds";
    private const string NightStartHourPlayerPrefsKey = "BurgerNightStartHour";
    private const string ServedTodayPlayerPrefsKey = "BurgerServedToday";
    private const string EarnedTodayPlayerPrefsKey = "BurgerEarnedToday";
    private float elapsedNightSeconds;
    private float activeStartHour;
    private bool hasStoryLightingHourOverride;
    private float storyLightingHourOverride;
    private float previousTimeScale = 1f;
    private bool nightEndPending;
    private bool farmerWarningPlaying;
    private bool suppressNightEndScreen;
    private bool suppressNextNightAdvance;
    private CustomerAI customerWaitingForNextDay;
    private readonly List<CustomerAI> inactiveSceneCustomers = new List<CustomerAI>();
    private DayTransitionScreen dayTransitionScreen;
    private PlayerOrderInteraction playerOrderInteraction;
    private int earnedMoneyToday;
    private CameraPurchaseUI cameraPurchaseUI;
#if UNITY_EDITOR
    private bool showDayTestButton;
#endif

    private void UpdateShiftClock()
    {
        CurrentHour = elapsedNightSeconds >= ShiftSeconds
            ? ClosingHour
            : activeStartHour + elapsedNightSeconds * 24f / dayDurationSeconds;
    }

    public static void ResetSessionProgress()
    {
        sessionInitialized = false;
        PlayerPrefs.DeleteKey(NightPlayerPrefsKey);
        PlayerPrefs.DeleteKey(NightElapsedPlayerPrefsKey);
        PlayerPrefs.DeleteKey(NightStartHourPlayerPrefsKey);
        PlayerPrefs.DeleteKey(ServedTodayPlayerPrefsKey);
        PlayerPrefs.DeleteKey(EarnedTodayPlayerPrefsKey);
        PlayerPrefs.DeleteKey("IsBurgerTutorialDone");
        PlayerPrefs.DeleteKey("IsDayTwoCoffeeTutorialDone");
        PlayerPrefs.DeleteKey("FarmShopTutorialPending");
        PlayerPrefs.DeleteKey("FarmShopTutorialStage");
        PlayerPrefs.DeleteKey("HasCamera");
    }

    public bool NotifyCustomerFinished(CustomerAI customer, bool countTowardQuota)
    {
        if (customer == null)
            return false;

        if (nightEndPending)
        {
            customerWaitingForNextDay = customer;
            customer.PauseForNextDay();
            return true;
        }

        if (countTowardQuota)
        {
            ServedToday++;
            PlayerPrefs.SetInt(ServedTodayPlayerPrefsKey, ServedToday);
            PlayerPrefs.Save();
        }

        if (counterClosed)
        {
            customer.PauseForNextDay();
            customer.gameObject.SetActive(false);
            return true;
        }

        if (!ActivateNextSceneCustomer(customer, ServedToday))
            customer.StartNextGuest(ServedToday);
        return true;
    }

    public void SetStoryLightingHour(float hour)
    {
        hasStoryLightingHourOverride = true;
        storyLightingHourOverride = Mathf.Repeat(hour, 24f);
        activeStartHour = storyLightingHourOverride;
        CurrentHour = storyLightingHourOverride;
        UpdateClockText();
        UpdateDayNight();
        UpdateSkybox();
    }

    private bool ActivateNextSceneCustomer(CustomerAI currentCustomer, int guestIndex)
    {
        while (inactiveSceneCustomers.Count > 0)
        {
            int index = UnityEngine.Random.Range(0, inactiveSceneCustomers.Count);
            CustomerAI nextCustomer = inactiveSceneCustomers[index];
            if (nextCustomer == null || nextCustomer == currentCustomer ||
                (nextCustomer.transform.parent != null && !nextCustomer.transform.parent.gameObject.activeInHierarchy))
            {
                inactiveSceneCustomers.RemoveAt(index);
                continue;
            }

            // Return the departing guest to the pool for a later visit.
            inactiveSceneCustomers[index] = currentCustomer;
            currentCustomer.PauseForNextDay();
            currentCustomer.gameObject.SetActive(false);
            nextCustomer.PrepareAsNextGuest(guestIndex);
            nextCustomer.gameObject.SetActive(true);
            // Re-enable the NavMeshAgent and issue a fresh destination. The
            // queued guest may have already run Start before it was paused.
            nextCustomer.StartNextGuest(guestIndex);
            return true;
        }

        return false;
    }

    private Material activeSkyboxAsset;
    private Material activeSkyboxInstance;

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }

        Instance = this;
        isInitialSessionScene = !sessionInitialized;
        if (sessionInitialized)
        {
            // Keep the current day when travelling between Kitchen and Town.
            NightNumber = Mathf.Max(1, PlayerPrefs.GetInt(NightPlayerPrefsKey, 1));
            elapsedNightSeconds = Mathf.Max(0f, PlayerPrefs.GetFloat(NightElapsedPlayerPrefsKey, 0f));
            ServedToday = Mathf.Max(0, PlayerPrefs.GetInt(ServedTodayPlayerPrefsKey, 0));
            earnedMoneyToday = Mathf.Max(0, PlayerPrefs.GetInt(EarnedTodayPlayerPrefsKey, 0));
        }
        else
        {
            // A fresh controller can be created when returning from the Town
            // scene. MainMenu clears these keys only for a genuinely new game.
            NightNumber = Mathf.Max(1, PlayerPrefs.GetInt(NightPlayerPrefsKey, 1));
            elapsedNightSeconds = Mathf.Max(0f, PlayerPrefs.GetFloat(NightElapsedPlayerPrefsKey, 0f));
            ServedToday = Mathf.Max(0, PlayerPrefs.GetInt(ServedTodayPlayerPrefsKey, 0));
            earnedMoneyToday = Mathf.Max(0, PlayerPrefs.GetInt(EarnedTodayPlayerPrefsKey, 0));
            sessionInitialized = true;
        }
        activeStartHour = Mathf.Repeat(PlayerPrefs.GetFloat(NightStartHourPlayerPrefsKey, startHour), 24f);
        UpdateShiftClock();
        if (hasStoryLightingHourOverride)
        {
            activeStartHour = storyLightingHourOverride;
            CurrentHour = storyLightingHourOverride;
        }
        FindReferences();
        ConnectDayNightController();
    }

    private void OnDestroy()
    {
        if (Instance == this)
        {
            if (!nightEndPending)
                PlayerPrefs.SetFloat(NightElapsedPlayerPrefsKey, elapsedNightSeconds);
            PlayerPrefs.SetInt(NightPlayerPrefsKey, NightNumber);
            PlayerPrefs.SetInt(ServedTodayPlayerPrefsKey, ServedToday);
            PlayerPrefs.SetInt(EarnedTodayPlayerPrefsKey, earnedMoneyToday);
            PlayerPrefs.Save();
            Instance = null;
        }
        if (activeSkyboxInstance != null)
        {
            if (RenderSettings.skybox == activeSkyboxInstance)
                RenderSettings.skybox = activeSkyboxAsset;
            Destroy(activeSkyboxInstance);
        }
        if (nightEndPending)
        {
            Time.timeScale = previousTimeScale;
        }
        CursorUIState.ReleaseFreeCursor(this);
    }

    private void Start()
    {
        CacheInactiveSceneCustomers();
        dayTransitionScreen = FindObjectOfType<DayTransitionScreen>(true);
        if (dayTransitionScreen == null)
            dayTransitionScreen = GetComponentInChildren<DayTransitionScreen>(true);
        if (daySummaryScreen == null)
            daySummaryScreen = FindObjectOfType<DaySummaryScreen>(true);
        if (daySummaryScreen == null)
            daySummaryScreen = GetComponentInChildren<DaySummaryScreen>(true);
        playerOrderInteraction = FindObjectOfType<PlayerOrderInteraction>();
        cameraPurchaseUI = GetComponent<CameraPurchaseUI>();
        if (cameraPurchaseUI == null)
            cameraPurchaseUI = gameObject.AddComponent<CameraPurchaseUI>();
        CameraPurchaseUI.ConfigureCameraOwnedIcon(cameraHudSprite);
        if (isInitialSessionScene && dayTransitionScreen != null)
            dayTransitionScreen.ShowDay(NightNumber);
        if (NightNumber == 2 && !TutorialManager.IsCoffeeTutorialComplete)
        {
            CustomerAI firstCustomer = FindObjectOfType<CustomerAI>();
            if (firstCustomer != null)
                firstCustomer.PauseForNextDay();
            TutorialManager.BeginCoffeeTutorial(() =>
            {
                if (firstCustomer != null)
                    firstCustomer.StartNextGuest(ServedToday);
            });
        }
        UpdateClockText();
        UpdateNightText();
        UpdateDayNight();
        UpdateSkybox();
        StoryProgressionController.EnsureFor(this);
        if (SceneManager.GetActiveScene().name == "Kitchen")
            CheckClosingTime();
    }

    private void CacheInactiveSceneCustomers()
    {
        inactiveSceneCustomers.Clear();
        // Enumerate the hierarchy of this loaded scene directly. Searching
        // Resources can return prefab assets and skip instantiated customers
        // in some Editor play-mode reload states.
        List<CustomerAI> sceneCustomers = new List<CustomerAI>();
        foreach (GameObject root in gameObject.scene.GetRootGameObjects())
            sceneCustomers.AddRange(root.GetComponentsInChildren<CustomerAI>(true));
        // Keep guest order predictable: the next scene instance follows the
        // order of customer objects in the Hierarchy (sibling order).
        sceneCustomers.Sort((a, b) => a.transform.GetSiblingIndex().CompareTo(b.transform.GetSiblingIndex()));
        CustomerAI[] customers = sceneCustomers.ToArray();
        CustomerAI firstCustomer = null;
        foreach (CustomerAI customer in customers)
        {
            if (customer == null || !customer.gameObject.activeInHierarchy)
                continue;

            if (IsPreferredFirstCustomer(customer))
            {
                firstCustomer = customer;
                break;
            }
            if (firstCustomer == null)
                firstCustomer = customer;
        }

        if (firstCustomer == null)
        {
            foreach (CustomerAI customer in customers)
            {
                if (customer == null)
                    continue;
                if (IsPreferredFirstCustomer(customer))
                {
                    firstCustomer = customer;
                    break;
                }
                if (firstCustomer == null)
                    firstCustomer = customer;
            }
        }

        if (firstCustomer != null)
        {
            Transform parent = firstCustomer.transform;
            while (parent != null)
            {
                if (!parent.gameObject.activeSelf)
                    parent.gameObject.SetActive(true);
                parent = parent.parent;
            }
            Debug.Log("Activated first customer: " + firstCustomer.name, firstCustomer);
        }
        else
        {
            Debug.LogWarning("No CustomerAI scene instances were found; no customer can be activated.", this);
        }

        foreach (CustomerAI customer in customers)
        {
            if (customer == null || customer == firstCustomer)
                continue;

            if (customer.gameObject.activeInHierarchy)
            {
                customer.PauseForNextDay();
                customer.gameObject.SetActive(false);
            }
            inactiveSceneCustomers.Add(customer);
        }
    }

    private static bool IsPreferredFirstCustomer(CustomerAI customer)
    {
        return customer != null && (customer.gameObject.name == "VIASS_Dman" ||
                                    customer.gameObject.name.StartsWith("VIASS_Dman ("));
    }

    private void Update()
    {
#if UNITY_EDITOR
        if (SceneManager.GetActiveScene().name == "Kitchen" &&
            Input.GetKeyDown(KeyCode.F8) &&
            !nightEndPending &&
            !TutorialManager.IsTutorialActive &&
            !DayTransitionScreen.IsTransitioning)
        {
            if (showDayTestButton)
            {
                showDayTestButton = false;
                CursorUIState.ReleaseFreeCursor(this);
            }
            else if (!CursorUIState.IsUIOpen)
            {
                showDayTestButton = true;
                CursorUIState.RequestFreeCursor(this);
            }
        }

        if (showDayTestButton &&
            (SceneManager.GetActiveScene().name != "Kitchen" ||
             nightEndPending ||
             TutorialManager.IsTutorialActive ||
             DayTransitionScreen.IsTransitioning))
        {
            showDayTestButton = false;
            CursorUIState.ReleaseFreeCursor(this);
        }
#endif

        string sceneName = SceneManager.GetActiveScene().name;
        bool inKitchen = sceneName == "Kitchen";
        if ((inKitchen || sceneName == "Town") && !nightEndPending && !DayTransitionScreen.IsTransitioning &&
            !TutorialManager.IsTutorialActive && dayDurationSeconds > 0f)
        {
            elapsedNightSeconds = Mathf.Min(elapsedNightSeconds + Time.deltaTime, ShiftSeconds);
            PlayerPrefs.SetFloat(NightElapsedPlayerPrefsKey, elapsedNightSeconds);
            UpdateShiftClock();
            // Town shares the clock, but only Kitchen owns the closing events and summary.
            if (inKitchen)
                CheckClosingTime();
        }

        UpdateClockText();
        UpdateNightText();
        UpdateDayNight();
        UpdateSkybox();
    }

    private void CheckClosingTime()
    {
        if (!counterClosed && NightNumber == thirdNightEventNumber && CurrentHour >= LastGuestHour)
        {
            counterClosed = true;
            foreach (CustomerAI customer in FindObjectsByType<CustomerAI>(FindObjectsSortMode.None))
                customer.LeaveForClosing();
        }

        if (elapsedNightSeconds >= ShiftSeconds)
            EndNight();
    }

    private void EndNight()
    {
        if (nightEndPending)
            return;

        foreach (CustomerAI customer in FindObjectsOfType<CustomerAI>(true))
            customer.DismissReviewPopup();

        customerWaitingForNextDay = FindObjectOfType<CustomerAI>();
        if (customerWaitingForNextDay != null)
            customerWaitingForNextDay.PauseForNextDay();

        nightEndPending = true;
        SetBackgroundMusicPlaying(false);
        previousTimeScale = Time.timeScale > 0f ? Time.timeScale : 1f;
        CursorUIState.RequestFreeCursor(this);
        Time.timeScale = 0f;
        if (NightNumber == thirdNightEventNumber)
        {
            // Also clear guests when testing with F8 or skipping past 21:30.
            foreach (CustomerAI customer in FindObjectsByType<CustomerAI>(FindObjectsSortMode.None))
                customer.gameObject.SetActive(false);
            farmerWarningPlaying = true;
            TutorialManager.PlayFarmerWarning(farmerPrefab, CompleteNightEnding);
            return;
        }

        CompleteNightEnding();
    }

    private void CompleteNightEnding()
    {
        farmerWarningPlaying = false;
        onNightEnded?.Invoke();
        if (NightNumber == thirdNightEventNumber)
            onThirdNightEnded?.Invoke();

        if (daySummaryScreen != null)
        {
            int totalMoney = PlayerEconomy.Instance != null ? PlayerEconomy.Instance.Money : 0;
            daySummaryScreen.ShowSummary(NightNumber, ServedToday, earnedMoneyToday, totalMoney,
                minimumDailyEarnings, BeginNextNight);
        }
    }

    public bool ShowCameraPurchase(Action<bool> onFinished)
    {
        if (cameraPurchaseUI == null)
        {
            Debug.LogError("Cannot show the camera purchase prompt because CameraPurchaseUI is missing.", this);
            return false;
        }

        PlayerEconomy economy = PlayerEconomy.Instance;
        if (economy == null)
        {
            Debug.LogError("Cannot show the camera purchase prompt because PlayerEconomy is missing.", this);
            return false;
        }

        cameraPurchaseUI.Show(economy.Money, cost =>
            PlayerEconomy.Instance != null && PlayerEconomy.Instance.TrySpendMoney(cost), onFinished);
        return true;
    }

    public void RegisterEarnings(int amount)
    {
        earnedMoneyToday += Mathf.Max(0, amount);
        PlayerPrefs.SetInt(EarnedTodayPlayerPrefsKey, earnedMoneyToday);
        PlayerPrefs.Save();
    }

    private void BeginNextNight()
    {
        BeginNextNight(startHour, true);
    }

    public bool BeginNextNightForStory(bool startAtSunrise)
    {
        if (!nightEndPending)
        {
            Debug.LogError("Cannot advance to the next day because the current day has not ended.", this);
            return false;
        }

        BeginNextNight(startAtSunrise ? sunriseHour : startHour, false);
        return true;
    }

    public void SuppressNightEndScreen()
    {
        suppressNightEndScreen = true;
    }

    public void SuppressNextNightAdvance()
    {
        suppressNextNightAdvance = true;
    }

    private void BeginNextNight(float nextStartHour, bool notifyStory)
    {
        if (!nightEndPending)
            return;

        if (notifyStory)
        {
            suppressNextNightAdvance = false;
            bool storyHandledAdvance = StoryProgressionController.NotifyNightAdvance(this, NightNumber);
            NightEnded?.Invoke(NightNumber);
            if (storyHandledAdvance || suppressNextNightAdvance || !nightEndPending)
            {
                suppressNextNightAdvance = false;
                return;
            }
        }

        NightNumber++;
        counterClosed = false;
        PlayerPrefs.SetInt(NightPlayerPrefsKey, NightNumber);
        PlayerPrefs.Save();
        elapsedNightSeconds = 0f;
        ServedToday = 0;
        earnedMoneyToday = 0;
        PlayerPrefs.SetFloat(NightElapsedPlayerPrefsKey, 0f);
        PlayerPrefs.SetInt(ServedTodayPlayerPrefsKey, 0);
        PlayerPrefs.SetInt(EarnedTodayPlayerPrefsKey, 0);
        PlayerPrefs.Save();
        activeStartHour = Mathf.Repeat(nextStartHour, 24f);
        PlayerPrefs.SetFloat(NightStartHourPlayerPrefsKey, activeStartHour);
        CurrentHour = activeStartHour;
        nightEndPending = false;
        suppressNightEndScreen = false;
        Time.timeScale = previousTimeScale;
        CursorUIState.ReleaseFreeCursor(this);
        UpdateClockText();
        UpdateNightText();
        UpdateDayNight();
        UpdateSkybox();
        if (dayTransitionScreen != null)
            dayTransitionScreen.ShowDay(NightNumber, FinishDayTransition);
        else
            FinishDayTransition();
    }

    private void FinishDayTransition()
    {
        if (NightNumber == 3 && !FridgeUI.IsOpen && !SoundSettings.BlocksInput)
            TutorialManager.ReleaseCompletedTutorialControls();
        SetBackgroundMusicPlaying(true);
        CustomerAI nextCustomer = customerWaitingForNextDay;
        customerWaitingForNextDay = null;
        if (nextCustomer == null || !nextCustomer.isActiveAndEnabled)
        {
            CacheInactiveSceneCustomers();
            nextCustomer = FindFirstObjectByType<CustomerAI>();
        }
        Debug.Log($"Kitchen day {NightNumber} ready. Time scale: {Time.timeScale}, UI open: {CursorUIState.IsUIOpen}, customer: {nextCustomer}", this);
        StartCustomersForNewNight(nextCustomer);
    }

    private void SetBackgroundMusicPlaying(bool shouldPlay)
    {
        if (playerOrderInteraction == null)
            playerOrderInteraction = FindObjectOfType<PlayerOrderInteraction>();
        if (playerOrderInteraction != null)
            playerOrderInteraction.SetBackgroundMusicPlaying(shouldPlay);
    }

    private void StartCustomersForNewNight(CustomerAI firstCustomer)
    {
        if (firstCustomer == null)
            return;

        if (NightNumber == 2)
        {
            TutorialManager.BeginCoffeeTutorial(() => firstCustomer.StartNextGuest(ServedToday));
            return;
        }

        firstCustomer.StartNextGuest(ServedToday);
    }

    private void OnGUI()
    {
#if UNITY_EDITOR
        if (showDayTestButton &&
            SceneManager.GetActiveScene().name == "Kitchen" &&
            !nightEndPending &&
            !TutorialManager.IsTutorialActive &&
            !DayTransitionScreen.IsTransitioning)
        {
            if (GUI.Button(new Rect(Screen.width - 210f, 18f, 190f, 42f),
                    "TEST: Kết thúc ngày"))
            {
                showDayTestButton = false;
                CursorUIState.ReleaseFreeCursor(this);
                EndNight();
            }
        }
#endif

        if (!nightEndPending || farmerWarningPlaying || suppressNightEndScreen)
            return;

        if (daySummaryScreen != null && daySummaryScreen.gameObject.activeSelf)
            return;

        float width = Mathf.Min(520f, Screen.width - 40f);
        float height = 220f;
        Rect panel = new Rect((Screen.width - width) * 0.5f, (Screen.height - height) * 0.5f, width, height);
        GUI.Box(panel, GUIContent.none);
        GUIStyle titleStyle = new GUIStyle(GUI.skin.label)
        {
            alignment = TextAnchor.MiddleCenter,
            fontSize = 26,
            fontStyle = FontStyle.Bold
        };
        GUI.Label(new Rect(panel.x + 20f, panel.y + 24f, panel.width - 40f, 42f),
            "Kết thúc đêm " + NightNumber, titleStyle);

        GUIStyle messageStyle = new GUIStyle(GUI.skin.label)
        {
            alignment = TextAnchor.MiddleCenter,
            wordWrap = true,
            fontSize = 17
        };
        string message = NightNumber == thirdNightEventNumber
            ? "Chủ nông trại có tin khẩn: có vật thể lạ đang xuất hiện gần trang trại!"
            : "Ca làm đã kết thúc. Nghỉ ngơi rồi chuẩn bị cho đêm tiếp theo.";
        GUI.Label(new Rect(panel.x + 28f, panel.y + 78f, panel.width - 56f, 70f), message, messageStyle);

        if (GUI.Button(new Rect(panel.x + 100f, panel.y + 164f, panel.width - 200f, 38f), "Bắt đầu đêm tiếp theo"))
            BeginNextNight();
    }

    private void FindReferences()
    {
        if (timeText == null)
        {
            foreach (TMP_Text text in FindObjectsOfType<TMP_Text>(true))
                if (string.Equals(text.gameObject.name, "TimeText", System.StringComparison.OrdinalIgnoreCase))
                {
                    timeText = text;
                    break;
                }
        }

        if (nightText == null)
        {
            foreach (TMP_Text text in FindObjectsOfType<TMP_Text>(true))
                if (string.Equals(text.gameObject.name, "NightText", System.StringComparison.OrdinalIgnoreCase))
                {
                    nightText = text;
                    break;
                }
        }

        if (sunLight == null)
        {
            foreach (Light lightSource in FindObjectsOfType<Light>())
                if (lightSource.type == LightType.Directional)
                {
                    sunLight = lightSource;
                    break;
                }
        }
    }

    private void ConnectDayNightController()
    {
        if (dayNightController == null && sunLight != null)
            dayNightController = sunLight.GetComponent<DayNightController>();
        if (dayNightController == null)
            dayNightController = FindObjectOfType<DayNightController>();
        if (dayNightController == null && sunLight != null)
            dayNightController = sunLight.gameObject.AddComponent<DayNightController>();

        if (dayNightController != null)
            dayNightController.SetTimeController(this);
    }

    private void UpdateClockText()
    {
        if (timeText == null) return;
        int totalMinutes = Mathf.FloorToInt(CurrentHour * 60f);
        int hour = (totalMinutes / 60) % 24;
        int minute = totalMinutes % 60;
        timeText.text = hour.ToString("00") + ":" + minute.ToString("00");
    }

    private void UpdateNightText()
    {
        if (nightText != null)
            nightText.text = "Đêm " + NightNumber;
    }

    private void UpdateDayNight()
    {
        float dayLength = Mathf.Max(.01f, sunsetHour - sunriseHour);
        float nightLength = Mathf.Max(.01f, 24f - dayLength);
        float daylight;

        if (CurrentHour >= sunriseHour && CurrentHour < sunsetHour)
        {
            float dayProgress = (CurrentHour - sunriseHour) / dayLength;
            daylight = Mathf.Sin(dayProgress * Mathf.PI);
            SunRotationAngle = Mathf.Lerp(0f, 180f, dayProgress);
        }
        else
        {
            float nightProgress = CurrentHour >= sunsetHour
                ? (CurrentHour - sunsetHour) / nightLength
                : (CurrentHour + 24f - sunsetHour) / nightLength;
            daylight = 0f;
            SunRotationAngle = Mathf.Lerp(180f, 360f, nightProgress);
        }

        daylight = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(daylight));
        if (sunLight != null)
            sunLight.intensity = sunLight == moonLight
                ? Mathf.Lerp(maxMoonLightIntensity, maxSunLightIntensity, daylight)
                : maxSunLightIntensity * daylight;
        if (moonLight != null && moonLight != sunLight)
            moonLight.intensity = maxMoonLightIntensity * (1f - daylight);
        RenderSettings.ambientLight = Color.Lerp(nightAmbientLight, dayAmbientLight, daylight);
    }

    private void UpdateSkybox()
    {
        Material desiredSkybox;
        if (CurrentHour >= midnightSkyStartHour || CurrentHour < dawnSkyStartHour)
            desiredSkybox = midnightSkybox;
        else if (CurrentHour < daySkyStartHour)
            desiredSkybox = dawnSkybox;
        else if (CurrentHour < sunsetSkyStartHour)
            desiredSkybox = daySkybox;
        else if (CurrentHour < midnightSkyStartHour)
            desiredSkybox = sunsetSkybox;
        else
            desiredSkybox = midnightSkybox;

        if (desiredSkybox != null && desiredSkybox != activeSkyboxAsset)
        {
            if (activeSkyboxInstance != null) Destroy(activeSkyboxInstance);
            activeSkyboxAsset = desiredSkybox;
            activeSkyboxInstance = new Material(desiredSkybox);
            RenderSettings.skybox = activeSkyboxInstance;
            DynamicGI.UpdateEnvironment();
        }

        // Giữ nguyên asset gốc; chỉ đổi tint trên bản runtime nếu shader có hỗ trợ _Tint.
        if (activeSkyboxInstance != null && activeSkyboxInstance.HasProperty("_Tint"))
            activeSkyboxInstance.SetColor("_Tint", EvaluateSkyTint());
    }

    private Color EvaluateSkyTint()
    {
        if (CurrentHour >= midnightSkyStartHour || CurrentHour < dawnSkyStartHour)
        {
            float duration = Mathf.Max(.01f, 24f - midnightSkyStartHour + dawnSkyStartHour);
            float elapsed = CurrentHour >= midnightSkyStartHour
                ? CurrentHour - midnightSkyStartHour
                : CurrentHour + 24f - midnightSkyStartHour;
            return Color.Lerp(midnightSkyTint, dawnSkyTint, Mathf.SmoothStep(0f, 1f, elapsed / duration));
        }
        if (CurrentHour < daySkyStartHour)
        {
            float t = Mathf.InverseLerp(dawnSkyStartHour, daySkyStartHour, CurrentHour);
            return Color.Lerp(dawnSkyTint, daySkyTint, Mathf.SmoothStep(0f, 1f, t));
        }
        if (CurrentHour < sunsetSkyStartHour)
        {
            float t = Mathf.InverseLerp(daySkyStartHour, sunsetSkyStartHour, CurrentHour);
            return Color.Lerp(daySkyTint, sunsetSkyTint, Mathf.SmoothStep(0f, 1f, t));
        }

        float sunsetT = Mathf.InverseLerp(sunsetSkyStartHour, midnightSkyStartHour, CurrentHour);
        return Color.Lerp(sunsetSkyTint, midnightSkyTint, Mathf.SmoothStep(0f, 1f, sunsetT));
    }
}
