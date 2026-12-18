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
    [SerializeField, Min(0)] private int takePicMoneyThreshold = 500;
    [SerializeField, Min(1)] private int mguyMoneyThreshold = 1000;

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
            Destroy(gameObject);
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
            LoadFlowScene(cutScreenSceneName, SceneArrivalAction.PlayTakePicTimeline);
            return;
        }

        if (takePicResolved && !mguyPlayed && !mguyPending &&
            economy.Money >= mguyMoneyThreshold)
            mguyPending = true;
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
                ShowTakePicChoices();
                break;
            case TimelineCompletionAction.NewspaperChoice:
            case TimelineCompletionAction.FarmOwnerChoice:
                LoadSimpleScene(gameOverSceneName);
                break;
            case TimelineCompletionAction.Mguy:
                ReturnToKitchen();
                break;
            case TimelineCompletionAction.AlienAndFarmer:
                ShowFinalChoices();
                break;
        }
    }

    private void ShowTakePicChoices()
    {
        if (!SetChoiceButtons("night1", new[] { "Bao", "NTrai", "Ko" }, true))
            return;

        Button newspaper = FindChoiceButton("night1", "Bao");
        Button farmOwner = FindChoiceButton("night1", "NTrai");
        Button noAction = FindChoiceButton("night1", "Ko");
        newspaper.onClick.AddListener(ChooseNewspaper);
        farmOwner.onClick.AddListener(ChooseFarmOwner);
        noAction.onClick.AddListener(ChooseNoAction);
        BeginWaitingForChoice();
    }

    private void ShowFinalChoices()
    {
        if (!SetChoiceButtons("night2", new[] { "Bao", "NTrai" }, true))
            return;

        FindChoiceButton("night2", "Bao").onClick.AddListener(() => ChooseFinalOutcome(newspaperWinSceneName));
        FindChoiceButton("night2", "NTrai").onClick.AddListener(() => ChooseFinalOutcome(farmOwnerWinSceneName));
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

    private bool SetChoiceButtons(string groupName, string[] buttonNames, bool active)
    {
        foreach (string buttonName in buttonNames)
        {
            Button button = FindChoiceButton(groupName, buttonName);
            if (button == null)
            {
                Debug.LogError("Could not find choice button '" + groupName + "/" + buttonName + "'.", this);
                return false;
            }
        }

        foreach (string buttonName in buttonNames)
            FindChoiceButton(groupName, buttonName).gameObject.SetActive(active);

        return true;
    }

    private Button FindChoiceButton(string groupName, string buttonName)
    {
        Scene scene = SceneManager.GetActiveScene();
        foreach (Transform transform in GetSceneComponents<Transform>(scene))
        {
            if (transform.gameObject.name != groupName)
                continue;

            Transform buttonTransform = transform.Find(buttonName);
            if (buttonTransform != null)
                return buttonTransform.GetComponent<Button>();
        }

        return null;
    }

    private void HideChoiceButtons(Scene scene)
    {
        HideChoiceGroup(scene, "night1", "Bao", "NTrai", "Ko");
        HideChoiceGroup(scene, "night2", "Bao", "NTrai");
    }

    private void HideChoiceGroup(Scene scene, string groupName, params string[] buttonNames)
    {
        foreach (Transform transform in GetSceneComponents<Transform>(scene))
        {
            if (transform.gameObject.name != groupName)
                continue;

            foreach (string buttonName in buttonNames)
            {
                Transform button = transform.Find(buttonName);
                if (button != null)
                    button.gameObject.SetActive(false);
            }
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
