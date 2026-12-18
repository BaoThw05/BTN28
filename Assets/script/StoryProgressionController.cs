using System;
using System.Collections;
using UnityEngine;
using UnityEngine.Playables;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

public sealed class StoryProgressionController : MonoBehaviour
{
    private enum SceneArrivalAction
    {
        None,
        PlayCutScreenTimeline,
        PlayTakePicTimeline,
        PlayAlienAndFarmerTimeline,
        PlayMguyTimeline,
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
        AlienAndFarmer
    }

    private static StoryProgressionController instance;

    [Header("Story money thresholds")]
    [SerializeField, Min(0)] private int takePicMoneyThreshold = 160;
    [SerializeField, Min(1)] private int mguyMoneyThreshold = 200;

    [Header("Scene names")]
    [SerializeField] private string kitchenSceneName = "Kitchen";
    [SerializeField] private string cutScreenSceneName = "cutScreen";
    [SerializeField] private string mguySceneName = "Mguy";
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
    private bool takePicResolved;
    private bool mguyPending;
    private bool mguyPlayed;
    private int alienAndFarmerDay;
    private bool waitingForChoice;
    private float timeScaleBeforeChoice;

    public static void EnsureFor(TimeController controller)
    {
        if (instance == null)
        {
            GameObject managerObject = new GameObject(nameof(StoryProgressionController));
            instance = managerObject.AddComponent<StoryProgressionController>();
        }

        instance.RegisterTimeController(controller);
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
        DontDestroyOnLoad(gameObject);
        SceneManager.sceneLoaded += OnSceneLoaded;

        if (mguyMoneyThreshold <= takePicMoneyThreshold)
            Debug.LogError("Mguy money threshold must be greater than the TakePic threshold.", this);
    }

    private void OnDestroy()
    {
        SceneManager.sceneLoaded -= OnSceneLoaded;
        if (timeController != null)
            timeController.NightEnded -= OnNightEnded;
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
            if (timeController != null)
                timeController.NightEnded -= OnNightEnded;

            timeController = controller;
            timeController.NightEnded += OnNightEnded;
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
            case SceneArrivalAction.PlayAlienAndFarmerTimeline:
                StopAllDirectors(scene);
                HideChoiceButtons(scene);
                PlayDirector(scene, "AlienNFarmer", TimelineCompletionAction.AlienAndFarmer);
                break;
            case SceneArrivalAction.PlayMguyTimeline:
                StopAllDirectors(scene);
                PlayOnlyDirector(scene, TimelineCompletionAction.Mguy);
                break;
            case SceneArrivalAction.RestoreKitchen:
                StartCoroutine(RestoreKitchenState());
                break;
        }
    }

    private void LateUpdate()
    {
        if (waitingForChoice &&
            (Cursor.lockState != CursorLockMode.None || !Cursor.visible))
            CursorUIState.RequestFreeCursor(this);
    }

    private void OnNightEnded(int day)
    {
        if (timeController == null)
            return;

        if (day == timeController.ThirdNightEventNumber && !hasMetAlien)
        {
            timeController.SuppressNightEndScreen();
            if (!timeController.BeginNextNightForStory(false))
                return;

            LoadFlowScene(cutScreenSceneName, SceneArrivalAction.PlayCutScreenTimeline);
            return;
        }

        if (day == alienAndFarmerDay)
        {
            timeController.SuppressNightEndScreen();
            timeController.SuppressNextNightAdvance();
            LoadFlowScene(cutScreenSceneName, SceneArrivalAction.PlayAlienAndFarmerTimeline);
            return;
        }

        if (mguyPending && !mguyPlayed)
        {
            timeController.SuppressNightEndScreen();
            if (!timeController.BeginNextNightForStory(true))
                return;

            mguyPlayed = true;
            alienAndFarmerDay = timeController.NightNumber;
            LoadFlowScene(mguySceneName, SceneArrivalAction.PlayMguyTimeline);
        }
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

        if (timeController != null)
            timeController.NightEnded -= OnNightEnded;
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
        takePicResolved = false;
        mguyPending = false;
        mguyPlayed = false;
        alienAndFarmerDay = 0;
        waitingForChoice = false;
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
            if (CameraPurchaseUI.HasCamera)
            {
                StartTakePic();
                return;
            }

            if (!timeController.ShowCameraPurchase(OnCameraPurchaseFinished))
                takePicStarted = false;
            return;
        }

        if (takePicResolved && !mguyPlayed && !mguyPending &&
            economy.Money >= mguyMoneyThreshold)
            mguyPending = true;
    }

    private void OnCameraPurchaseFinished(bool boughtCamera)
    {
        if (!boughtCamera)
        {
            takePicStarted = false;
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
            Debug.LogError("Expected exactly one PlayableDirector in the Mguy scene, found " +
                           directors.Length + ".", this);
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

        StartDirector(director, completion);
    }

    private void StartDirector(PlayableDirector director, TimelineCompletionAction completion)
    {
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
                ShowTakePicChoices(directorScene);
                break;
            case TimelineCompletionAction.NewspaperChoice:
            case TimelineCompletionAction.FarmOwnerChoice:
                LoadSimpleScene(gameOverSceneName);
                break;
            case TimelineCompletionAction.Mguy:
                ReturnToKitchen();
                break;
            case TimelineCompletionAction.AlienAndFarmer:
                ShowFinalChoices(directorScene);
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

        takePicResolved = true;
        EndWaitingForChoice();
        HideChoiceButtons(SceneManager.GetActiveScene());
        PlayDirectorInCurrentScene("Bao", TimelineCompletionAction.NewspaperChoice);
    }

    private void ChooseFarmOwner()
    {
        if (!waitingForChoice)
            return;

        takePicResolved = true;
        EndWaitingForChoice();
        HideChoiceButtons(SceneManager.GetActiveScene());
        PlayDirectorInCurrentScene("ChuTrai", TimelineCompletionAction.FarmOwnerChoice);
    }

    private void ChooseNoAction()
    {
        if (!waitingForChoice)
            return;

        takePicResolved = true;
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
        LoadSimpleScene(sceneName);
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
        return references != null ? references : FindInScene<StoryChoiceButtonReferences>(scene);
    }

    private void LogMissingChoiceReferences(Scene scene)
    {
        Debug.LogError("No active StoryChoiceButtonReferences component was found in scene '" +
                       scene.name + "' (loaded: " + scene.isLoaded + "). Save the cutScreen scene, " +
                       "then stop and restart Play Mode.", this);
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
