using System;
using System.Collections;
using UnityEngine;
using UnityEngine.Playables;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using TMPro;

public sealed class StoryProgressionController : MonoBehaviour
{
    private enum SceneArrivalAction
    {
        None,
        PlayCutScreenTimeline,
        PlayTakePicTimeline,
        PlayNewspaperTimeline,
        PlayFarmOwnerTimeline,
        PlayAlienAndFarmerTimeline,
        PlayMguyTimeline,
        PlayWinTimeline,
        RestoreKitchen
    }

    private enum TimelineCompletionAction
    {
        None,
        MeetAlien,
        TakePicture,
        NewspaperChoice,
        FarmOwnerChoice,
        Mguy,
        AlienAndFarmer,
        ReturnToStart
    }

    private enum DeferredChoiceAction
    {
        None,
        Newspaper,
        FarmOwner
    }

    private static StoryProgressionController instance;
    private const string DeferredChoicePlayerPrefsKey = "BurgerDeferredStoryChoice";

    [Header("Story money thresholds")]
    [SerializeField, Min(0)] private int takePicMoneyThreshold = 160;
    [SerializeField, Min(1)] private int mguyMoneyThreshold = 200;

    [Header("Scene names")]
    [SerializeField] private string kitchenSceneName = "Kitchen";
    [SerializeField] private string cutScreenSceneName = "cutScreen";
    [SerializeField] private string mguySceneName = "Mguy";
    [SerializeField] private string startSceneName = "Start";
    [SerializeField] private string gameOverSceneName = "gameOver";
    [SerializeField] private string newspaperWinSceneName = "win2";
    [SerializeField] private string farmOwnerWinSceneName = "win1_rick";

    private TimeController timeController;
    private PlayerEconomy economy;
    private PlayableDirector activeDirector;
    private TimelineCompletionAction activeTimelineCompletion;
    private SceneArrivalAction nextSceneAction;
    private string expectedSceneName;
    private int savedMoney;
    private bool hasSavedMoney;
    private bool suppressMoneyChecks;
    private bool hasMetAlien;
    private bool takePicStarted;
    private bool takePicPending;
    private bool takePicResolved;
    private bool mguyPending;
    private bool mguyPlayed;
    private int alienAndFarmerDay;
    private bool waitingForChoice;
    private float timeScaleBeforeChoice;
    private DeferredChoiceAction deferredChoiceAction;
    private GameObject storyPauseOverlay;

    public static void EnsureFor(TimeController controller)
    {
        if (instance == null)
        {
            GameObject managerObject = new GameObject(nameof(StoryProgressionController));
            instance = managerObject.AddComponent<StoryProgressionController>();
        }

        instance.RegisterTimeController(controller);
    }

    public static bool NotifyNightAdvance(TimeController controller, int day)
    {
        if (controller == null)
            return false;

        EnsureFor(controller);
        if (instance == null)
            return false;

        // The controller is persistent, while TimeController is recreated
        // whenever Kitchen is loaded. Route the day boundary through the
        // exact instance that owns the Continue button.
        instance.RegisterTimeController(controller);
        return instance.OnNightEnded(day);
    }

    public static bool TryReopenTakePicChoicesFromGameOver()
    {
        if (instance == null)
        {
            Debug.LogError("Cannot reopen the story choice because StoryProgressionController is missing.");
            return false;
        }

        if (SceneManager.GetActiveScene().name != instance.gameOverSceneName)
        {
            Debug.LogError("The story choice can only be reopened from the game-over scene.", instance);
            return false;
        }

        instance.LoadFlowScene(instance.cutScreenSceneName, SceneArrivalAction.PlayTakePicTimeline);
        return true;
    }

    private void Awake()
    {
        if (instance != null && instance != this)
        {
            Destroy(gameObject);
            return;
        }

        instance = this;
        deferredChoiceAction = (DeferredChoiceAction)PlayerPrefs.GetInt(
            DeferredChoicePlayerPrefsKey, (int)DeferredChoiceAction.None);
        DontDestroyOnLoad(gameObject);
        SceneManager.sceneLoaded += OnSceneLoaded;

        if (mguyMoneyThreshold <= takePicMoneyThreshold)
            Debug.LogError("Mguy money threshold must be greater than the TakePic threshold.", this);
    }

    private void OnDestroy()
    {
        SceneManager.sceneLoaded -= OnSceneLoaded;
        if (economy != null)
            economy.Changed -= OnMoneyChanged;
        CursorUIState.ReleaseFreeCursor(this);

        if (instance == this)
            instance = null;
    }

    private void RegisterTimeController(TimeController controller)
    {
        if (controller == null)
            return;

        if (timeController != controller)
        {
            timeController = controller;
        }

        RegisterEconomy(PlayerEconomy.Instance);
    }

    private void RegisterEconomy(PlayerEconomy currentEconomy)
    {
        if (economy == currentEconomy)
            return;

        if (economy != null)
            economy.Changed -= OnMoneyChanged;

        economy = currentEconomy;
        if (economy != null)
            economy.Changed += OnMoneyChanged;
    }

    private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        if (scene.name == "Start")
        {
            ResetStoryState();
            return;
        }

        if (scene.name == kitchenSceneName)
        {
            TimeController loadedTimeController = FindInScene<TimeController>(scene);
            if (loadedTimeController != null)
                RegisterTimeController(loadedTimeController);
        }

        if (scene.name != expectedSceneName)
            return;

        SceneArrivalAction action = nextSceneAction;
        Debug.Log("Story scene loaded: '" + scene.name + "', action: " + action + ".", this);
        expectedSceneName = null;
        nextSceneAction = SceneArrivalAction.None;

        switch (action)
        {
            case SceneArrivalAction.PlayCutScreenTimeline:
                StopAllDirectors(scene);
                HideChoiceButtons(scene);
                PlayDirector(scene, "CSMeetAlien", TimelineCompletionAction.MeetAlien);
                break;
            case SceneArrivalAction.PlayTakePicTimeline:
                StopAllDirectors(scene);
                HideChoiceButtons(scene);
                PlayDirector(scene, "TakePic", TimelineCompletionAction.TakePicture);
                break;
            case SceneArrivalAction.PlayNewspaperTimeline:
                StopAllDirectors(scene);
                HideChoiceButtons(scene);
                PlayDirector(scene, "Bao", TimelineCompletionAction.NewspaperChoice);
                break;
            case SceneArrivalAction.PlayFarmOwnerTimeline:
                StopAllDirectors(scene);
                HideChoiceButtons(scene);
                PlayDirector(scene, "ChuTrai", TimelineCompletionAction.FarmOwnerChoice);
                break;
            case SceneArrivalAction.PlayAlienAndFarmerTimeline:
                StopAllDirectors(scene);
                HideChoiceButtons(scene);
                PlayDirector(scene, "AlienNFarmer", TimelineCompletionAction.AlienAndFarmer);
                break;
            case SceneArrivalAction.PlayMguyTimeline:
                StopAllDirectors(scene);
                PlayOnlyDirector(scene, TimelineCompletionAction.Mguy);
                break;
            case SceneArrivalAction.PlayWinTimeline:
                StopAllDirectors(scene);
                PlayOnlyDirector(scene, TimelineCompletionAction.ReturnToStart);
                break;
            case SceneArrivalAction.RestoreKitchen:
                StartCoroutine(RestoreKitchenState());
                break;
        }
    }

    private void LateUpdate()
    {
        if (waitingForChoice)
        {
            if (Input.GetKeyDown(KeyCode.Escape))
                ToggleStoryPauseOverlay();

            CursorUIState.RequestFreeCursor(this);
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }
    }

    private bool OnNightEnded(int day)
    {
        if (timeController == null)
            return false;

        if (deferredChoiceAction == DeferredChoiceAction.None)
            deferredChoiceAction = (DeferredChoiceAction)PlayerPrefs.GetInt(
                DeferredChoicePlayerPrefsKey, (int)DeferredChoiceAction.None);
        Debug.Log("Story controller received end of day " + day +
                  ". Pending choice: " + deferredChoiceAction +
                  ", Mguy pending: " + mguyPending +
                  ", Mguy played: " + mguyPlayed +
                  ", money: " + (economy != null ? economy.Money : -1) + ".", this);

        if (deferredChoiceAction != DeferredChoiceAction.None)
        {
            DeferredChoiceAction choice = deferredChoiceAction;
            deferredChoiceAction = DeferredChoiceAction.None;
            mguyPlayed = true;
            mguyPending = false;
            PlayerPrefs.DeleteKey(DeferredChoicePlayerPrefsKey);
            PlayerPrefs.Save();
            timeController.SuppressNextNightAdvance();
            Debug.Log("Starting deferred choice timeline: " + choice + ".", this);
            LoadFlowScene(cutScreenSceneName, choice == DeferredChoiceAction.Newspaper
                ? SceneArrivalAction.PlayNewspaperTimeline
                : SceneArrivalAction.PlayFarmOwnerTimeline);
            return true;
        }

        // Recheck the balance at the continue button boundary as well as on
        // money changes, so a missed/reordered economy event cannot skip a
        // story event scheduled for the next day.
        CheckMoneyProgression();

        // Money can cross the threshold during a shift, but the story scene
        // starts only after the player ends the day and chooses to continue.
        if (takePicPending && !takePicResolved)
        {
            if (!timeController.BeginNextNightForStory(false))
                return true;

            takePicPending = false;
            if (CameraPurchaseUI.HasCamera)
            {
                StartTakePic();
                return true;
            }

            if (!timeController.ShowCameraPurchase(OnCameraPurchaseFinished))
            {
                takePicStarted = false;
                CheckMoneyProgression();
            }
            return true;
        }

        if (day == timeController.ThirdNightEventNumber && !hasMetAlien)
        {
            timeController.SuppressNightEndScreen();
            if (!timeController.BeginNextNightForStory(false))
                return true;

            LoadFlowScene(cutScreenSceneName, SceneArrivalAction.PlayCutScreenTimeline);
            return true;
        }

        if (day == alienAndFarmerDay)
        {
            timeController.SuppressNightEndScreen();
            timeController.SuppressNextNightAdvance();
            LoadFlowScene(cutScreenSceneName, SceneArrivalAction.PlayAlienAndFarmerTimeline);
            return true;
        }

        if (mguyPending && !mguyPlayed)
        {
            Debug.Log("Starting Mguy story event after end of day " + day + ".", this);
            timeController.SuppressNightEndScreen();
            if (!timeController.BeginNextNightForStory(true))
                return true;

            mguyPlayed = true;
            alienAndFarmerDay = timeController.NightNumber;
            LoadFlowScene(mguySceneName, SceneArrivalAction.PlayMguyTimeline);
            return true;
        }

        return false;
    }

    private void OnMoneyChanged()
    {
        if (!suppressMoneyChecks)
            CheckMoneyProgression();
    }

    private void ResetStoryState()
    {
        if (waitingForChoice)
            Time.timeScale = timeScaleBeforeChoice;

        if (economy != null)
            economy.Changed -= OnMoneyChanged;

        timeController = null;
        economy = null;
        activeDirector = null;
        activeTimelineCompletion = TimelineCompletionAction.None;
        nextSceneAction = SceneArrivalAction.None;
        expectedSceneName = null;
        savedMoney = 0;
        hasSavedMoney = false;
        suppressMoneyChecks = false;
        hasMetAlien = false;
        takePicStarted = false;
        takePicPending = false;
        takePicResolved = false;
        mguyPending = false;
        mguyPlayed = false;
        alienAndFarmerDay = 0;
        waitingForChoice = false;
        deferredChoiceAction = DeferredChoiceAction.None;
        PlayerPrefs.DeleteKey(DeferredChoicePlayerPrefsKey);
        PlayerPrefs.Save();
        CursorUIState.ReleaseFreeCursor(this);
    }

    private void CheckMoneyProgression()
    {
        if (economy == null ||
            SceneManager.GetActiveScene().name != kitchenSceneName ||
            expectedSceneName != null)
            return;

        if (hasMetAlien && !takePicStarted && !takePicResolved &&
            economy.Money >= takePicMoneyThreshold)
        {
            takePicStarted = true;
            takePicPending = true;
            return;
        }

        if (deferredChoiceAction == DeferredChoiceAction.None &&
            takePicResolved && !mguyPlayed && !mguyPending &&
            economy.Money >= mguyMoneyThreshold)
            mguyPending = true;
    }

    private void OnCameraPurchaseFinished(bool boughtCamera)
    {
        if (!boughtCamera)
        {
            takePicStarted = false;
            takePicPending = false;
            return;
        }

        StartTakePic();
    }

    private void StartTakePic()
    {
        LoadFlowScene(cutScreenSceneName, SceneArrivalAction.PlayTakePicTimeline);
    }

    private void LoadFlowScene(string sceneName, SceneArrivalAction action)
    {
        if (sceneName != kitchenSceneName && SceneManager.GetActiveScene().name == kitchenSceneName)
            SaveMoneySnapshot();
        expectedSceneName = sceneName;
        nextSceneAction = action;
        Time.timeScale = 1f;
        SceneManager.LoadScene(sceneName);
    }

    private void SaveMoneySnapshot()
    {
        PlayerEconomy currentEconomy = economy != null ? economy : PlayerEconomy.Instance;
        if (currentEconomy == null)
        {
            hasSavedMoney = false;
            Debug.LogError("Cannot preserve the player's balance because PlayerEconomy is missing.", this);
            return;
        }

        savedMoney = currentEconomy.Money;
        hasSavedMoney = true;
    }

    private IEnumerator RestoreKitchenState()
    {
        yield return null;

        // A story choice may have paused the previous scene. Always resume
        // normal Kitchen gameplay after its scene has finished loading.
        Time.timeScale = 1f;

        PlayerEconomy currentEconomy = PlayerEconomy.Instance;
        if (currentEconomy == null)
        {
            Debug.LogError("PlayerEconomy was not found after returning to the Kitchen scene.", this);
            CursorUIState.ReleaseFreeCursor(this);
            yield break;
        }

        RegisterEconomy(currentEconomy);
        if (hasSavedMoney)
        {
            suppressMoneyChecks = true;
            currentEconomy.InitializeMoney(savedMoney);
            suppressMoneyChecks = false;
        }
        hasSavedMoney = false;

        if (deferredChoiceAction == DeferredChoiceAction.None)
            deferredChoiceAction = (DeferredChoiceAction)PlayerPrefs.GetInt(
                DeferredChoicePlayerPrefsKey, (int)DeferredChoiceAction.None);

        CursorUIState.ReleaseFreeCursor(this);
        CheckMoneyProgression();
    }

    private void PlayDirectorInCurrentScene(string directorName, TimelineCompletionAction completion)
    {
        Scene scene = SceneManager.GetActiveScene();
        StopAllDirectors(scene);
        HideChoiceButtons(scene);
        PlayDirector(scene, directorName, completion);
    }

    private void PlayOnlyDirector(Scene scene, TimelineCompletionAction completion)
    {
        PlayableDirector[] directors = GetSceneComponents<PlayableDirector>(scene);
        if (directors.Length != 1)
        {
            Debug.LogError("Expected exactly one PlayableDirector in scene '" + scene.name +
                           "', found " + directors.Length + ".", this);
            if (completion == TimelineCompletionAction.ReturnToStart)
                LoadSimpleScene(startSceneName);
            else
                ReturnToKitchen();
            return;
        }

        StartDirector(directors[0], completion);
    }

    private void PlayDirector(Scene scene, string directorName, TimelineCompletionAction completion)
    {
        PlayableDirector director = null;
        foreach (PlayableDirector candidate in GetSceneComponents<PlayableDirector>(scene))
        {
            if (candidate.gameObject.name == directorName)
            {
                director = candidate;
                break;
            }
        }

        if (director == null)
        {
            Debug.LogError("Could not find the '" + directorName + "' Timeline in scene '" +
                           scene.name + "'.", this);
            if (scene.name != kitchenSceneName)
                ReturnToKitchen();
            return;
        }

        if (completion == TimelineCompletionAction.FarmOwnerChoice)
        {
            TimeController cutScreenTime = FindInScene<TimeController>(scene);
            if (cutScreenTime != null)
                cutScreenTime.SetStoryLightingHour(12f);
        }

        Debug.Log("Playing Timeline '" + directorName + "' in scene '" + scene.name + "'.", director);
        StartDirector(director, completion);
    }

    private void StartDirector(PlayableDirector director, TimelineCompletionAction completion)
    {
        // Story timelines use GameTime. A previous choice or day summary may
        // have paused the game, which would leave this scene looking frozen
        // forever even though its audio continues.
        Time.timeScale = 1f;
        if (completion == TimelineCompletionAction.TakePicture ||
            completion == TimelineCompletionAction.AlienAndFarmer)
        {
            // Their choice buttons are revealed by Timeline activation tracks
            // before the director stops, so make the pointer available from
            // the beginning of the cinematic.
            CursorUIState.RequestFreeCursor(this);
        }

        activeDirector = director;
        activeTimelineCompletion = completion;
        director.time = 0d;
        director.stopped += OnDirectorStopped;
        director.Play();
    }

    private void StopAllDirectors(Scene scene)
    {
        foreach (PlayableDirector director in GetSceneComponents<PlayableDirector>(scene))
        {
            director.stopped -= OnDirectorStopped;
            director.playOnAwake = false;
            director.Stop();
        }

        activeDirector = null;
        activeTimelineCompletion = TimelineCompletionAction.None;
    }

    private void OnDirectorStopped(PlayableDirector director)
    {
        if (director != activeDirector)
            return;

        Scene directorScene = director.gameObject.scene;
        // Unity also raises stopped when a scene is unloading. That is not a
        // completed story Timeline: its UI has already been destroyed, so do
        // not run choice callbacks against an unloaded cutScreen scene.
        if (!directorScene.IsValid() || !directorScene.isLoaded)
        {
            director.stopped -= OnDirectorStopped;
            activeDirector = null;
            activeTimelineCompletion = TimelineCompletionAction.None;
            CursorUIState.ReleaseFreeCursor(this);
            Debug.Log("Ignored Timeline stop from unloaded scene '" + directorScene.name + "'.", this);
            return;
        }

        director.stopped -= OnDirectorStopped;
        activeDirector = null;

        TimelineCompletionAction completion = activeTimelineCompletion;
        activeTimelineCompletion = TimelineCompletionAction.None;

        switch (completion)
        {
            case TimelineCompletionAction.MeetAlien:
                hasMetAlien = true;
                ReturnToKitchen();
                break;
            case TimelineCompletionAction.TakePicture:
            {
                StoryChoiceButtonReferences takePicReferences = StoryChoiceButtonReferences.FindActive();
                ShowTakePicChoices(takePicReferences != null
                    ? takePicReferences.gameObject.scene
                    : directorScene);
                break;
            }
            case TimelineCompletionAction.NewspaperChoice:
            case TimelineCompletionAction.FarmOwnerChoice:
                LoadSimpleScene(gameOverSceneName);
                break;
            case TimelineCompletionAction.Mguy:
                ReturnToKitchen();
                break;
            case TimelineCompletionAction.AlienAndFarmer:
            {
                StoryChoiceButtonReferences finalReferences = StoryChoiceButtonReferences.FindActive();
                ShowFinalChoices(finalReferences != null
                    ? finalReferences.gameObject.scene
                    : directorScene);
                break;
            }
            case TimelineCompletionAction.ReturnToStart:
                LoadSimpleScene(startSceneName);
                break;
        }
    }

    private void ShowTakePicChoices(Scene scene)
    {
        CursorUIState.RequestFreeCursor(this);
        StoryChoiceButtonReferences references = GetChoiceButtonReferences(scene);
        if (references == null)
        {
            LogMissingChoiceReferences(scene);
            CursorUIState.ReleaseFreeCursor(this);
            return;
        }
        scene = references.gameObject.scene;

        Button[] buttons =
        {
            references.Night1NewspaperButton,
            references.Night1FarmOwnerButton,
            references.Night1NoActionButton
        };
        if (!SetChoiceButtons(scene, "night1", buttons, true))
        {
            CursorUIState.ReleaseFreeCursor(this);
            return;
        }

        Button newspaper = references.Night1NewspaperButton;
        Button farmOwner = references.Night1FarmOwnerButton;
        Button noAction = references.Night1NoActionButton;
        newspaper.onClick.RemoveListener(ChooseNewspaper);
        farmOwner.onClick.RemoveListener(ChooseFarmOwner);
        noAction.onClick.RemoveListener(ChooseNoAction);
        newspaper.onClick.AddListener(ChooseNewspaper);
        farmOwner.onClick.AddListener(ChooseFarmOwner);
        noAction.onClick.AddListener(ChooseNoAction);
        BeginWaitingForChoice();
    }

    private void ShowFinalChoices(Scene scene)
    {
        CursorUIState.RequestFreeCursor(this);
        StoryChoiceButtonReferences references = GetChoiceButtonReferences(scene);
        if (references == null)
        {
            LogMissingChoiceReferences(scene);
            CursorUIState.ReleaseFreeCursor(this);
            return;
        }
        scene = references.gameObject.scene;

        Button[] buttons =
        {
            references.Night2NewspaperButton,
            references.Night2FarmOwnerButton
        };
        if (!SetChoiceButtons(scene, "night2", buttons, true))
        {
            CursorUIState.ReleaseFreeCursor(this);
            return;
        }

        Button newspaper = references.Night2NewspaperButton;
        Button farmOwner = references.Night2FarmOwnerButton;
        newspaper.onClick.RemoveListener(ChooseFinalNewspaper);
        farmOwner.onClick.RemoveListener(ChooseFinalFarmOwner);
        newspaper.onClick.AddListener(ChooseFinalNewspaper);
        farmOwner.onClick.AddListener(ChooseFinalFarmOwner);
        BeginWaitingForChoice();
    }

    private void BeginWaitingForChoice()
    {
        waitingForChoice = true;
        timeScaleBeforeChoice = Time.timeScale;
        Time.timeScale = 0f;
        CursorUIState.RequestFreeCursor(this);
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
    }

    private void ToggleStoryPauseOverlay()
    {
        if (storyPauseOverlay == null)
            CreateStoryPauseOverlay();

        if (storyPauseOverlay != null)
            storyPauseOverlay.SetActive(!storyPauseOverlay.activeSelf);
    }

    private void CreateStoryPauseOverlay()
    {
        GameObject canvasObject = new GameObject("StoryChoicePauseCanvas",
            typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
        Canvas canvas = canvasObject.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 500;
        CanvasScaler scaler = canvasObject.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        storyPauseOverlay = canvasObject;
        storyPauseOverlay.SetActive(false);

        GameObject shade = new GameObject("PauseShade", typeof(RectTransform), typeof(Image));
        shade.transform.SetParent(canvasObject.transform, false);
        RectTransform shadeRect = shade.GetComponent<RectTransform>();
        shadeRect.anchorMin = Vector2.zero;
        shadeRect.anchorMax = Vector2.one;
        shadeRect.offsetMin = Vector2.zero;
        shadeRect.offsetMax = Vector2.zero;
        shade.GetComponent<Image>().color = new Color(0f, 0f, 0f, 0.75f);

        GameObject buttonObject = new GameObject("CancelPauseButton",
            typeof(RectTransform), typeof(Image), typeof(Button));
        buttonObject.transform.SetParent(canvasObject.transform, false);
        RectTransform buttonRect = buttonObject.GetComponent<RectTransform>();
        buttonRect.anchorMin = new Vector2(0.5f, 0.5f);
        buttonRect.anchorMax = new Vector2(0.5f, 0.5f);
        buttonRect.sizeDelta = new Vector2(360f, 100f);
        buttonObject.GetComponent<Image>().color = new Color(0.85f, 0.85f, 0.85f, 1f);
        buttonObject.GetComponent<Button>().onClick.AddListener(CloseStoryPauseOverlay);

        GameObject labelObject = new GameObject("CancelPauseLabel",
            typeof(RectTransform), typeof(TextMeshProUGUI));
        labelObject.transform.SetParent(buttonObject.transform, false);
        RectTransform labelRect = labelObject.GetComponent<RectTransform>();
        labelRect.anchorMin = Vector2.zero;
        labelRect.anchorMax = Vector2.one;
        labelRect.offsetMin = Vector2.zero;
        labelRect.offsetMax = Vector2.zero;
        TextMeshProUGUI label = labelObject.GetComponent<TextMeshProUGUI>();
        label.text = "TIẾP TỤC  (ESC)";
        label.alignment = TextAlignmentOptions.Center;
        label.fontSize = 40f;
        label.raycastTarget = false;
    }

    private void CloseStoryPauseOverlay()
    {
        if (storyPauseOverlay != null)
            storyPauseOverlay.SetActive(false);
    }

    private void EndWaitingForChoice()
    {
        waitingForChoice = false;
        Time.timeScale = timeScaleBeforeChoice;
        CursorUIState.ReleaseFreeCursor(this);
    }

    private void ChooseNewspaper()
    {
        if (!waitingForChoice)
            return;

        Debug.Log("Selected Night 1 newspaper choice; returning to Kitchen for one selling day.", this);
        takePicResolved = true;
        deferredChoiceAction = DeferredChoiceAction.Newspaper;
        mguyPending = false;
        PlayerPrefs.SetInt(DeferredChoicePlayerPrefsKey, (int)deferredChoiceAction);
        PlayerPrefs.Save();
        EndWaitingForChoice();
        ReturnToKitchen();
    }

    private void ChooseFarmOwner()
    {
        if (!waitingForChoice)
            return;

        Debug.Log("Selected Night 1 farm-owner choice; returning to Kitchen for one selling day.", this);
        takePicResolved = true;
        deferredChoiceAction = DeferredChoiceAction.FarmOwner;
        mguyPending = false;
        PlayerPrefs.SetInt(DeferredChoicePlayerPrefsKey, (int)deferredChoiceAction);
        PlayerPrefs.Save();
        EndWaitingForChoice();
        ReturnToKitchen();
    }

    private void ChooseNoAction()
    {
        if (!waitingForChoice)
            return;

        Debug.Log("Selected No Action; resume normal sales and allow the Mguy threshold event.", this);
        takePicResolved = true;
        deferredChoiceAction = DeferredChoiceAction.None;
        mguyPlayed = false;
        mguyPending = economy != null && economy.Money >= mguyMoneyThreshold;
        PlayerPrefs.DeleteKey(DeferredChoicePlayerPrefsKey);
        PlayerPrefs.Save();
        EndWaitingForChoice();
        HideChoiceButtons(SceneManager.GetActiveScene());
        ReturnToKitchen();
    }

    private void ChooseFinalOutcome(string sceneName)
    {
        if (!waitingForChoice)
            return;

        EndWaitingForChoice();
        HideChoiceButtons(SceneManager.GetActiveScene());
        LoadFlowScene(sceneName, SceneArrivalAction.PlayWinTimeline);
    }

    private void ChooseFinalNewspaper()
    {
        ChooseFinalOutcome(newspaperWinSceneName);
    }

    private void ChooseFinalFarmOwner()
    {
        ChooseFinalOutcome(farmOwnerWinSceneName);
    }

    private bool SetChoiceButtons(Scene scene, string groupName, Button[] buttons, bool active)
    {
        foreach (Button button in buttons)
        {
            if (button == null)
            {
                Debug.LogError("A button reference for '" + groupName +
                               "' is not assigned on StoryChoiceButtonReferences.", this);
                return false;
            }

            if (button.gameObject.scene != scene)
            {
                Debug.LogError("A button assigned for '" + groupName +
                               "' does not belong to scene '" + scene.name + "'.", button);
                return false;
            }

        }

        foreach (Button button in buttons)
            button.gameObject.SetActive(active);

        return true;
    }

    private void HideChoiceButtons(Scene scene)
    {
        StoryChoiceButtonReferences references = GetChoiceButtonReferences(scene);
        if (references == null)
            return;

        SetButtonsInactive(
            references.Night1NewspaperButton,
            references.Night1FarmOwnerButton,
            references.Night1NoActionButton,
            references.Night2NewspaperButton,
            references.Night2FarmOwnerButton);
    }

    private StoryChoiceButtonReferences GetChoiceButtonReferences(Scene scene)
    {
        StoryChoiceButtonReferences references = StoryChoiceButtonReferences.FindForScene(scene);
        if (references == null && scene.IsValid() && scene.isLoaded)
            references = FindInScene<StoryChoiceButtonReferences>(scene);
        return references != null ? references : StoryChoiceButtonReferences.FindActive();
    }

    private void LogMissingChoiceReferences(Scene scene)
    {
        Debug.LogError("No live StoryChoiceButtonReferences component could be found for scene '" +
                       scene.name + "' (loaded: " + scene.isLoaded + ").", this);
    }

    private static void SetButtonsInactive(params Button[] buttons)
    {
        foreach (Button button in buttons)
        {
            if (button != null)
                button.gameObject.SetActive(false);
        }
    }

    private void ReturnToKitchen()
    {
        LoadFlowScene(kitchenSceneName, SceneArrivalAction.RestoreKitchen);
    }

    private void LoadSimpleScene(string sceneName)
    {
        CursorUIState.ReleaseFreeCursor(this);
        Time.timeScale = 1f;
        expectedSceneName = null;
        nextSceneAction = SceneArrivalAction.None;
        SceneManager.LoadScene(sceneName);
    }

    private static T FindInScene<T>(Scene scene) where T : Component
    {
        foreach (T component in GetSceneComponents<T>(scene))
            return component;
        return null;
    }

    private static T[] GetSceneComponents<T>(Scene scene) where T : Component
    {
        if (!scene.IsValid() || !scene.isLoaded)
            return new T[0];

        System.Collections.Generic.List<T> components = new System.Collections.Generic.List<T>();
        foreach (GameObject root in scene.GetRootGameObjects())
            components.AddRange(root.GetComponentsInChildren<T>(true));
        return components.ToArray();
    }
}
