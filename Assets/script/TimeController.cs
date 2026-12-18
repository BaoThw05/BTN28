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
    public event Action<int> DayEnding;
    private static bool sessionInitialized;
    private bool isInitialSessionScene;

    [Header("Thời gian trong game")]
    [SerializeField, Min(1f)] private float dayDurationSeconds = 600f;
    [SerializeField, Range(0f, 24f)] private float startHour = 7f;
    [SerializeField, Range(0f, 24f)] private float closingHour = 22f;
    [SerializeField, Min(0)] private int minimumDailyEarnings = 40;
    [SerializeField] private TMP_Text timeText;
    [SerializeField] private TMP_Text nightText;
    [SerializeField] private DaySummaryScreen daySummaryScreen;
    [SerializeField] private Sprite cameraHudSprite;
    [SerializeField] private GameObject farmerPrefab;
    [SerializeField] private GameObject[] customerPrefabs;
    [SerializeField, Min(1)] private int thirdNightEventNumber = 3;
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
    [SerializeField] private Color nightAmbientLight = new Color(.035f, .045f, .09f, 1f);
    [SerializeField, Min(0f)] private float maxSunLightIntensity = 1f;
    [SerializeField, Min(0f)] private float maxMoonLightIntensity = .2f;

    public float CurrentHour { get; private set; }
    public float NormalizedDay => CurrentHour / 24f;
    public float SunRotationAngle { get; private set; }
    public int NightNumber { get; private set; } = 1;
    public int ServedToday { get; private set; }
    public int CustomerQuotaToday => GetCustomerQuotaForDay(NightNumber);
    public int ThirdNightEventNumber => thirdNightEventNumber;

    private const string NightPlayerPrefsKey = "BurgerNightNumber";
    private const string NightElapsedPlayerPrefsKey = "BurgerNightElapsedSeconds";
    private const string NightStartHourPlayerPrefsKey = "BurgerNightStartHour";
    private const string ServedTodayPlayerPrefsKey = "BurgerServedToday";
    private const string EarnedTodayPlayerPrefsKey = "BurgerEarnedToday";
    private float elapsedNightSeconds;
    private float activeStartHour;
    private float previousTimeScale = 1f;
    private bool nightEndPending;
    private bool suppressNightEndScreen;
    private bool suppressNextNightAdvance;
    private CustomerAI customerWaitingForNextDay;
    private readonly List<CustomerAI> inactiveSceneCustomers = new List<CustomerAI>();
    private readonly HashSet<string> usedCustomerAppearances = new HashSet<string>(StringComparer.Ordinal);
    private int nextInactiveCustomerIndex;
    private int nextCustomerPrefabIndex;
    private DayTransitionScreen dayTransitionScreen;
    private PlayerOrderInteraction playerOrderInteraction;
    private int earnedMoneyToday;
    private CameraPurchaseUI cameraPurchaseUI;
#if UNITY_EDITOR
    private bool showDayTestButton;
#endif

    public static int GetCustomerQuotaForDay(int day)
    {
        if (day <= 1)
            return 3;
        if (day == 2)
            return 4;
        return 5;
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
            if (ServedToday >= CustomerQuotaToday && NightNumber != thirdNightEventNumber)
            {
                customerWaitingForNextDay = customer;
                customer.PauseForNextDay();
                EndNight();
                return true;
            }
        }

        if (!ActivateNextSceneCustomer(customer, ServedToday) &&
            !SpawnNextCustomer(customer, ServedToday))
        {
            // Keep gameplay moving if the configured prefab pool is unusable.
            customer.StartNextGuest(ServedToday);
        }
        return true;
    }

    private bool SpawnNextCustomer(CustomerAI currentCustomer, int guestIndex)
    {
        GameObject[] prefabs = customerPrefabs;
        if (prefabs == null || prefabs.Length == 0)
            return false;

        string currentAppearance = currentCustomer != null
            ? GetAppearanceKey(currentCustomer.gameObject.name)
            : string.Empty;
        // Prefer new appearances first, then reuse previous guests; with a
        // small prefab pool the queue must continue instead of becoming stuck.
        for (int reusePass = 0; reusePass < 3; reusePass++)
        {
            for (int offset = 0; offset < prefabs.Length; offset++)
            {
                int prefabIndex = (nextCustomerPrefabIndex + offset) % prefabs.Length;
                GameObject prefab = prefabs[prefabIndex];
                if (!prefab)
                {
                    Debug.LogWarning("Customer prefab at index " + prefabIndex +
                                     " is missing; reassign it in the TimeController.", this);
                    continue;
                }

                CustomerAI prefabCustomer;
                try
                {
                    prefabCustomer = prefab.GetComponentInChildren<CustomerAI>(true);
                }
                catch (MissingReferenceException exception)
                {
                    Debug.LogWarning("Customer prefab at index " + prefabIndex +
                                     " became unavailable while selecting the next guest: " +
                                     exception.Message, this);
                    continue;
                }

                if (prefabCustomer == null)
                {
                    Debug.LogError("Customer prefab has no CustomerAI component: " + prefab.name, prefab);
                    continue;
                }

                string appearance = GetAppearanceKey(prefab.name);
                if (reusePass < 2 && currentAppearance.Length > 0 && appearance == currentAppearance)
                    continue;

                if (reusePass == 0 && usedCustomerAppearances.Contains(appearance))
                    continue;

                Vector3 spawnPosition = currentCustomer != null
                    ? currentCustomer.transform.position
                    : Vector3.zero;
                Quaternion spawnRotation = currentCustomer != null
                    ? currentCustomer.transform.rotation
                    : Quaternion.identity;
                GameObject spawnedObject = Instantiate(prefab, spawnPosition, spawnRotation);
                CustomerAI nextCustomer = spawnedObject.GetComponentInChildren<CustomerAI>(true);
                if (nextCustomer == null)
                {
                    Debug.LogError("Spawned customer prefab has no CustomerAI: " + prefab.name, prefab);
                    Destroy(spawnedObject);
                    continue;
                }
                spawnedObject.SetActive(true);
                usedCustomerAppearances.Add(appearance);
                nextCustomer.StartNextGuest(guestIndex);

                if (currentCustomer != null)
                {
                    currentCustomer.PauseForNextDay();
                    currentCustomer.gameObject.SetActive(false);
                }

                nextCustomerPrefabIndex = (prefabIndex + 1) % prefabs.Length;
                return true;
            }
        }

        Debug.LogWarning("Customer prefab pool has no usable CustomerAI; restarting the current guest.", this);
        return false;
    }

    private bool ActivateNextSceneCustomer(CustomerAI currentCustomer, int guestIndex)
    {
        if (inactiveSceneCustomers.Count == 0)
            return false;

        int candidatesToCheck = inactiveSceneCustomers.Count;
        for (int checkedCount = 0; checkedCount < candidatesToCheck; checkedCount++)
        {
            CustomerAI nextCustomer = inactiveSceneCustomers[nextInactiveCustomerIndex];
            nextInactiveCustomerIndex = (nextInactiveCustomerIndex + 1) % inactiveSceneCustomers.Count;
            if (nextCustomer == null || nextCustomer == currentCustomer)
                continue;

            currentCustomer.PauseForNextDay();
            currentCustomer.gameObject.SetActive(false);
            ActivateParents(nextCustomer.transform);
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
        float resumedProgress = Mathf.Clamp01(elapsedNightSeconds / Mathf.Max(1f, dayDurationSeconds));
        CurrentHour = Mathf.Lerp(activeStartHour, closingHour, resumedProgress);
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
        bool isKitchenScene = gameObject.scene.name == "Kitchen";
        if (isKitchenScene)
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
        }
        UpdateClockText();
        UpdateNightText();
        UpdateDayNight();
        UpdateSkybox();
        StoryProgressionController.EnsureFor(this);
        if (isKitchenScene && elapsedNightSeconds >= dayDurationSeconds)
            EndNight();
    }

    private CustomerAI CacheInactiveSceneCustomers()
    {
        inactiveSceneCustomers.Clear();
        nextInactiveCustomerIndex = 0;
        nextCustomerPrefabIndex = 0;
        CustomerAI[] loadedCustomers = Resources.FindObjectsOfTypeAll<CustomerAI>();
        List<CustomerAI> sceneCustomers = new List<CustomerAI>();
        GameObject[] prefabs = customerPrefabs;
        foreach (CustomerAI candidate in loadedCustomers)
        {
            if (candidate == null || !candidate.gameObject.scene.IsValid() ||
                candidate.gameObject.scene != gameObject.scene)
                continue;

            if (candidate.gameObject.name.EndsWith("(Clone)", StringComparison.Ordinal))
            {
                candidate.PauseForNextDay();
                candidate.gameObject.SetActive(false);

                bool referencedByPrefabPool = false;
                if (prefabs != null)
                {
                    foreach (GameObject prefab in prefabs)
                    {
                        if (prefab == candidate.gameObject)
                        {
                            referencedByPrefabPool = true;
                            break;
                        }
                    }
                }

                if (!referencedByPrefabPool)
                    Destroy(candidate.gameObject);
                continue;
            }

            sceneCustomers.Add(candidate);
        }
        // Sort by the full Hierarchy path. Sibling index alone collides when
        // guests are nested under different parents and can reorder the queue.
        sceneCustomers.Sort((a, b) => string.CompareOrdinal(
            GetHierarchyOrderKey(a.transform), GetHierarchyOrderKey(b.transform)));
        InterleaveCustomerAppearances(sceneCustomers);
        CustomerAI[] customers = sceneCustomers.ToArray();
        usedCustomerAppearances.Clear();
        int firstCustomerIndex = 0;
        for (int i = 0; i < customers.Length; i++)
        {
            if (!IsPreferredFirstCustomer(customers[i]))
                continue;
            firstCustomerIndex = i;
            break;
        }

        // The Day 1 tutorial guest does not count toward ServedToday. Once the
        // tutorial is complete, skip that guest when restoring the queue.
        if (NightNumber == 1 && PlayerPrefs.GetInt("IsBurgerTutorialDone", 0) == 1)
            firstCustomerIndex++;
        firstCustomerIndex += ServedToday;
        if (customers.Length > 0)
            firstCustomerIndex = Mathf.Clamp(firstCustomerIndex, 0, customers.Length - 1);
        CustomerAI firstCustomer = customers.Length > 0 ? customers[firstCustomerIndex] : null;

        for (int i = 0; i <= firstCustomerIndex && i < customers.Length; i++)
        {
            if (customers[i] != null)
                usedCustomerAppearances.Add(GetAppearanceKey(customers[i].gameObject.name));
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

        for (int i = 0; i < customers.Length; i++)
        {
            CustomerAI customer = customers[i];
            if (customer == null || customer == firstCustomer)
                continue;

            if (customer.gameObject.activeInHierarchy)
            {
                customer.PauseForNextDay();
                customer.gameObject.SetActive(false);
            }

            // Customers before the restored guest were already served; only
            // keep later guests in the queue.
            if (i > firstCustomerIndex)
                inactiveSceneCustomers.Add(customer);
        }

        Debug.Log($"Customer queue prepared for Day {NightNumber}: first=" +
                  (firstCustomer != null ? firstCustomer.name : "none") +
                  $", waiting={inactiveSceneCustomers.Count}, served={ServedToday}.", this);
        return firstCustomer;
    }

    private static string GetHierarchyOrderKey(Transform target)
    {
        List<int> indices = new List<int>();
        for (Transform current = target; current != null; current = current.parent)
            indices.Add(current.GetSiblingIndex());

        System.Text.StringBuilder key = new System.Text.StringBuilder(indices.Count * 6);
        for (int i = indices.Count - 1; i >= 0; i--)
            key.Append(indices[i].ToString("D5")).Append('/');
        return key.ToString();
    }

    private static void InterleaveCustomerAppearances(List<CustomerAI> customers)
    {
        if (customers.Count < 2)
            return;

        CustomerAI preferredFirst = null;
        foreach (CustomerAI customer in customers)
        {
            if (IsPreferredFirstCustomer(customer))
            {
                preferredFirst = customer;
                break;
            }
        }

        Dictionary<string, Queue<CustomerAI>> groups = new Dictionary<string, Queue<CustomerAI>>();
        List<string> groupOrder = new List<string>();
        foreach (CustomerAI customer in customers)
        {
            if (customer == preferredFirst)
                continue;

            string appearance = GetAppearanceKey(customer.name);
            if (!groups.TryGetValue(appearance, out Queue<CustomerAI> group))
            {
                group = new Queue<CustomerAI>();
                groups.Add(appearance, group);
                groupOrder.Add(appearance);
            }
            group.Enqueue(customer);
        }

        List<CustomerAI> interleaved = new List<CustomerAI>(customers.Count);
        if (preferredFirst != null)
            interleaved.Add(preferredFirst);

        bool addedAny;
        do
        {
            addedAny = false;
            foreach (string appearance in groupOrder)
            {
                Queue<CustomerAI> group = groups[appearance];
                if (group.Count == 0)
                    continue;
                interleaved.Add(group.Dequeue());
                addedAny = true;
            }
        } while (addedAny);

        customers.Clear();
        customers.AddRange(interleaved);
    }

    private static string GetAppearanceKey(string objectName)
    {
        const string cloneSuffix = "(Clone)";
        if (objectName.EndsWith(cloneSuffix, StringComparison.Ordinal))
            objectName = objectName.Substring(0, objectName.Length - cloneSuffix.Length).TrimEnd();

        int suffixStart = objectName.LastIndexOf(" (", StringComparison.Ordinal);
        if (suffixStart >= 0 && objectName.EndsWith(")", StringComparison.Ordinal) &&
            int.TryParse(objectName.Substring(suffixStart + 2, objectName.Length - suffixStart - 3), out _))
            objectName = objectName.Substring(0, suffixStart);
        return objectName;
    }

    private static void ActivateParents(Transform target)
    {
        Transform parent = target != null ? target.parent : null;
        while (parent != null)
        {
            if (!parent.gameObject.activeSelf)
                parent.gameObject.SetActive(true);
            parent = parent.parent;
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

        bool isRestaurantScene = gameObject.scene.name == "Kitchen";
        if (isRestaurantScene && !nightEndPending && !TutorialManager.IsTutorialActive && dayDurationSeconds > 0f)
        {
            elapsedNightSeconds += Time.deltaTime;
            PlayerPrefs.SetFloat(NightElapsedPlayerPrefsKey, elapsedNightSeconds);
            float progress = Mathf.Clamp01(elapsedNightSeconds / dayDurationSeconds);
            CurrentHour = Mathf.Lerp(activeStartHour, closingHour, progress);
            if (elapsedNightSeconds >= dayDurationSeconds)
                EndNight();
        }

        UpdateClockText();
        UpdateNightText();
        UpdateDayNight();
        UpdateSkybox();
    }

    private void EndNight()
    {
        if (gameObject.scene.name != "Kitchen" || nightEndPending)
            return;

        foreach (CustomerAI customer in FindObjectsOfType<CustomerAI>(true))
            customer.DismissReviewPopup();

        nightEndPending = true;
        SetBackgroundMusicPlaying(false);
        previousTimeScale = Time.timeScale;
        CursorUIState.RequestFreeCursor(this);
        Time.timeScale = 0f;
        onNightEnded?.Invoke();
        if (NightNumber == thirdNightEventNumber)
            onThirdNightEnded?.Invoke();

        if (!nightEndPending)
            return;

        if (NightNumber == thirdNightEventNumber)
            PlayFarmerWarning(CompleteNightEnding);
        else
            CompleteNightEnding();
    }

    private void CompleteNightEnding()
    {
        if (!nightEndPending)
            return;

        if (earnedMoneyToday < minimumDailyEarnings)
        {
            ShowDaySummary(RetryCurrentNight);
            return;
        }

        DayEnding?.Invoke(NightNumber);
        if (!nightEndPending || suppressNightEndScreen)
            return;

        ShowDaySummary(BeginNextNight);
    }

    private void ShowDaySummary(Action onContinue)
    {
        if (daySummaryScreen == null)
            return;

        int totalMoney = PlayerEconomy.Instance != null ? PlayerEconomy.Instance.Money : 0;
        daySummaryScreen.ShowSummary(NightNumber, ServedToday, earnedMoneyToday,
            totalMoney, minimumDailyEarnings, onContinue);
    }

    private void RetryCurrentNight()
    {
        elapsedNightSeconds = 0f;
        ServedToday = 0;
        earnedMoneyToday = 0;
        activeStartHour = Mathf.Repeat(startHour, 24f);
        CurrentHour = activeStartHour;
        nightEndPending = false;
        suppressNightEndScreen = false;
        suppressNextNightAdvance = false;
        customerWaitingForNextDay = null;
        Time.timeScale = previousTimeScale;
        CursorUIState.ReleaseFreeCursor(this);

        PlayerPrefs.SetFloat(NightElapsedPlayerPrefsKey, 0f);
        PlayerPrefs.SetInt(ServedTodayPlayerPrefsKey, 0);
        PlayerPrefs.SetInt(EarnedTodayPlayerPrefsKey, 0);
        PlayerPrefs.SetFloat(NightStartHourPlayerPrefsKey, activeStartHour);
        PlayerPrefs.Save();

        UpdateClockText();
        UpdateNightText();
        UpdateDayNight();
        UpdateSkybox();
        SetBackgroundMusicPlaying(true);

        CustomerAI firstCustomer = CacheInactiveSceneCustomers();
        if (firstCustomer != null)
            StartCustomersForNewNight(firstCustomer);
        else if (!SpawnNextCustomer(null, ServedToday))
            Debug.LogError("Cannot restart the day because no customer scene instance or prefab is available.", this);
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

    public void PlayFarmerWarning(Action onComplete)
    {
        if (farmerPrefab == null)
        {
            Debug.LogError("Farmer warning cannot start: assign the farmer model in TimeController.", this);
            onComplete?.Invoke();
            return;
        }

        TutorialManager.PlayFarmerWarning(farmerPrefab, onComplete);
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
            NightEnded?.Invoke(NightNumber);
            if (suppressNextNightAdvance || !nightEndPending)
            {
                suppressNextNightAdvance = false;
                return;
            }
        }

        NightNumber++;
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
        if (customerWaitingForNextDay != null)
        {
            CustomerAI nextCustomer = customerWaitingForNextDay;
            customerWaitingForNextDay = null;
            if (dayTransitionScreen != null)
                dayTransitionScreen.ShowDay(NightNumber, () =>
                {
                    SetBackgroundMusicPlaying(true);
                    StartCustomersForNewNight(nextCustomer);
                });
            else
            {
                SetBackgroundMusicPlaying(true);
                StartCustomersForNewNight(nextCustomer);
            }
        }
        else
            SetBackgroundMusicPlaying(true);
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

        usedCustomerAppearances.Clear();
        usedCustomerAppearances.Add(GetAppearanceKey(firstCustomer.gameObject.name));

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

        if (!nightEndPending || suppressNightEndScreen)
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
        bool metEarningsRequirement = earnedMoneyToday >= minimumDailyEarnings;
        string message = !metEarningsRequirement
            ? $"Hôm nay kiếm được {earnedMoneyToday}$, cần ít nhất {minimumDailyEarnings}$ để qua ngày."
            : NightNumber == thirdNightEventNumber
            ? "Chủ nông trại có tin khẩn: có vật thể lạ đang xuất hiện gần trang trại!"
            : "Ca làm đã kết thúc. Nghỉ ngơi rồi chuẩn bị cho đêm tiếp theo.";
        GUI.Label(new Rect(panel.x + 28f, panel.y + 78f, panel.width - 56f, 70f), message, messageStyle);

        string buttonText = metEarningsRequirement
            ? "Bắt đầu đêm tiếp theo"
            : "Chơi lại đêm này";
        if (GUI.Button(new Rect(panel.x + 100f, panel.y + 164f, panel.width - 200f, 38f), buttonText))
        {
            if (metEarningsRequirement)
                BeginNextNight();
            else
                RetryCurrentNight();
        }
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
        // The Kitchen scene uses skybox ambient lighting. Switching to Flat
        // makes the clock-driven ambient color take effect at night instead
        // of keeping the bright daytime skybox illumination.
        RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;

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
        if (sunLight != null) sunLight.intensity = maxSunLightIntensity * daylight;
        if (moonLight != null) moonLight.intensity = maxMoonLightIntensity * (1f - daylight);
        RenderSettings.ambientLight = Color.Lerp(nightAmbientLight, dayAmbientLight, daylight);
        RenderSettings.reflectionIntensity = Mathf.Lerp(.18f, 1f, daylight);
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
