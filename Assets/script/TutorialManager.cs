using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using TMPro;

/// <summary>Guides the player through the first burger using dialogue, camera hints and a world arrow.</summary>
public class TutorialManager : MonoBehaviour
{
    private const float FarmerModelYawOffset = 87.824f;
    private enum Step { IntroNPC, CheckOrder, GetBottomBun, PlaceBottomBun, GrillMeat, PlaceCookedMeat, GatherToppings, ChopVeggies, PlaceTopping, GetTopBun, PlaceTopBun, AssembleBurger, ServeCustomer, CoffeeMachine, CoffeeBrewing, FarmTrip, FarmerWarning, Completed }

    private const string CompletedKey = "IsBurgerTutorialDone";
    private const string CoffeeTutorialDoneKey = "IsDayTwoCoffeeTutorialDone";
    private const string FarmShopTutorialPendingKey = "FarmShopTutorialPending";
    private static TutorialManager instance;

    [Header("Dialogue UI (auto-found by name)")]
    [SerializeField] private GameObject dialoguePanel;
    [SerializeField] private TMP_Text speakerText;
    [SerializeField] private TMP_Text dialogueText;
    [SerializeField] private Button continueButton;
    [SerializeField] private Button closeButton;
    [SerializeField] private Button replayButton;

    [Header("Camera and arrow")]
    [SerializeField] private Transform introFocusTarget;
    [SerializeField] private Transform customerFocusTarget;
    [SerializeField] private Transform tutorialArrow;
    [SerializeField] private float introFov = 42f;
    [SerializeField] private float npcShotDistance = 3.6f;
    [SerializeField] private float npcShotHeight = 0.12f;
    [SerializeField] private float focusDuration = 0.5f;
    [SerializeField] private float arrowBounceHeight = 0.18f;

    private Camera playerCamera;
    private MouseMovement mouseMovement;
    private PlayerMovement playerMovement;
    private Step step;
    private bool available;
    private bool tutorialActive;
    private bool coffeeTutorialActive;
    private bool coffeeTutorialStartQueued;
    private System.Action coffeeTutorialCompleted;
    private System.Action farmerWarningCompleted;
    private GameObject farmerWarningInstance;
    private float farmerFootOffset;
    private float farmerFaceOffset;
    private int farmerGroundMask;
    private Coroutine farmerApproachRoutine;
    private Transform farmerLookTarget;
    private bool farmerWarningSecondLine;
    private bool farmerPreviousMovementEnabled;
    private bool farmerPreviousMouseEnabled;
    private Vector3 farmerPreviousCameraPosition;
    private Quaternion farmerPreviousCameraRotation;
    private float farmerPreviousCameraFov;
    private bool dialogueOpen;
    private bool modalWasMovementEnabled;
    private bool movementWasEnabled;
    private float normalFov = 60f;
    private Vector3 playerCameraLocalPosition;
    private Quaternion playerCameraLocalRotation;
    private Transform arrowTarget;
    private Vector3 arrowTargetOffset;
    private Vector3 arrowBasePosition;
    private Coroutine focusRoutine;
    private readonly List<Transform> additionalArrowTargets = new List<Transform>();
    private readonly List<Transform> additionalTutorialArrows = new List<Transform>();
    private static readonly string[] TutorialToppings = { "Lettuce", "Tomato", "Cheese", "Onion" };
    private int tutorialToppingIndex;

    public static bool IsDialogueOpen => instance != null && instance.dialogueOpen;
    public static bool IsTutorialActive => instance != null && instance.available && instance.tutorialActive;
    public static bool IsCheckingOrderTutorial => IsTutorialActive && instance.step == Step.CheckOrder;
    public static bool IsCoffeeTutorialComplete => PlayerPrefs.GetInt(CoffeeTutorialDoneKey, 0) == 1;

    public static void BeginCoffeeTutorial(System.Action onComplete)
    {
        if (IsCoffeeTutorialComplete)
        {
            onComplete?.Invoke();
            return;
        }

        if (instance == null)
            instance = FindObjectOfType<TutorialManager>();
        if (instance == null)
        {
            onComplete?.Invoke();
            return;
        }

        if (instance.coffeeTutorialActive || instance.coffeeTutorialStartQueued)
            return;

        instance.coffeeTutorialStartQueued = true;
        instance.StartCoroutine(instance.WaitForCoffeeTutorialUI(onComplete));
    }

    private IEnumerator WaitForCoffeeTutorialUI(System.Action onComplete)
    {
        float elapsed = 0f;
        while (!available && elapsed < 10f)
        {
            elapsed += Time.unscaledDeltaTime;
            yield return null;
        }

        coffeeTutorialStartQueued = false;
        if (IsCoffeeTutorialComplete)
        {
            onComplete?.Invoke();
            yield break;
        }
        if (!available)
        {
            Debug.LogWarning("Không thể mở hướng dẫn cà phê vì chưa tìm thấy DialoguePanel.", this);
            onComplete?.Invoke();
            yield break;
        }

        StartCoffeeTutorial(onComplete);
    }

    public static void PlayFarmerWarning(GameObject farmerPrefab, System.Action onComplete)
    {
        if (instance == null)
            instance = FindObjectOfType<TutorialManager>();
        if (instance == null || !instance.available)
        {
            Debug.LogWarning("Farmer warning skipped because TutorialManager or its dialogue UI is unavailable.");
            onComplete?.Invoke();
            return;
        }
        instance.StartFarmerWarning(farmerPrefab, onComplete);
    }

    private void StartFarmerWarning(GameObject farmerPrefab, System.Action onComplete)
    {
        farmerWarningCompleted = onComplete;
        farmerWarningSecondLine = false;
        step = Step.FarmerWarning;
        tutorialActive = true;
        dialogueOpen = true;
        farmerPreviousMovementEnabled = playerMovement != null && playerMovement.enabled;
        farmerPreviousMouseEnabled = mouseMovement != null && mouseMovement.enabled;
        if (playerMovement != null)
            playerMovement.enabled = false;
        if (mouseMovement != null)
            mouseMovement.enabled = false;
        CursorUIState.RequestFreeCursor(this);

        if (playerCamera != null)
        {
            farmerPreviousCameraPosition = playerCamera.transform.position;
            farmerPreviousCameraRotation = playerCamera.transform.rotation;
            farmerPreviousCameraFov = playerCamera.fieldOfView;
        }

        if (farmerPrefab != null)
        {
            farmerLookTarget = playerMovement != null
                ? playerMovement.transform
                : playerCamera != null ? playerCamera.transform : transform;
            Vector3 playerPosition = farmerLookTarget.position;
            Transform orderPoint = FindNamedObject("OrderPoint")?.transform;
            Vector3 fallbackForward = playerCamera != null ? playerCamera.transform.forward : farmerLookTarget.forward;
            fallbackForward.y = 0f;
            if (fallbackForward.sqrMagnitude < 0.001f)
                fallbackForward = farmerLookTarget.forward;
            fallbackForward.Normalize();
            Vector3 arrivalPosition = orderPoint != null
                ? orderPoint.position
                : playerPosition + fallbackForward * 2.8f;
            Transform window = FindNamedObject("wall_orderwindow")?.transform;
            if (window != null && orderPoint != null)
            {
                // Center on the serving window while keeping the guest's distance from the counter.
                Vector3 across = Vector3.ProjectOnPlane(window.right, Vector3.up).normalized;
                arrivalPosition += across * Vector3.Dot(window.position - arrivalPosition, across);
            }
            if (orderPoint == null)
                arrivalPosition.y = playerPosition.y;
            Vector3 towardPlayer = playerPosition - arrivalPosition;
            towardPlayer.y = 0f;
            if (towardPlayer.sqrMagnitude < 0.001f)
                towardPlayer = -(playerCamera != null ? playerCamera.transform.forward : farmerLookTarget.forward);
            towardPlayer.Normalize();
            Vector3 spawnPosition = arrivalPosition - towardPlayer * 3.4f;
            Quaternion facingPlayer = Quaternion.LookRotation(towardPlayer, Vector3.up) *
                                      Quaternion.Euler(0f, FarmerModelYawOffset, 0f);
            // A stale FBX prefab reference can resolve to the asset instead of its root GameObject.
            try
            {
                farmerWarningInstance = Instantiate(farmerPrefab, spawnPosition, facingPlayer);
            }
            catch (System.InvalidCastException)
            {
                Debug.LogWarning("Invalid farmer model reference. Continuing the warning as dialogue only.", this);
                farmerWarningInstance = null;
                ShowFarmerGreeting();
                return;
            }
            MeasureFarmer(farmerWarningInstance.transform);
            PlaceFarmerOnGround(spawnPosition);
            SetArrow(null);
            HideUI();
            farmerApproachRoutine = StartCoroutine(ApproachFarmer(arrivalPosition));
            return;
        }

        ShowFarmerGreeting();
    }

    private void MeasureFarmer(Transform model)
    {
        // Skinned renderer bounds may include every animation pose. Measure the current pose once.
        float bottom = float.PositiveInfinity;
        float top = float.NegativeInfinity;
        Mesh pose = new Mesh();
        foreach (Renderer part in model.GetComponentsInChildren<Renderer>())
        {
            if (!part.enabled) continue;
            if (part is SkinnedMeshRenderer skin && skin.sharedMesh != null)
            {
                skin.BakeMesh(pose);
                foreach (Vector3 vertex in pose.vertices)
                {
                    float y = skin.transform.TransformPoint(vertex).y;
                    bottom = Mathf.Min(bottom, y);
                    top = Mathf.Max(top, y);
                }
            }
            else if (part is MeshRenderer)
            {
                bottom = Mathf.Min(bottom, part.bounds.min.y);
                top = Mathf.Max(top, part.bounds.max.y);
            }
        }
        Destroy(pose);

        float height = top - bottom;
        farmerFootOffset = 0f;
        farmerFaceOffset = 1.6f;
        if (height <= 0.001f) return;

        const float standingHeight = 1.8f;
        float scale = standingHeight / height;
        model.localScale *= scale;
        farmerFootOffset = (model.position.y - bottom) * scale;
        farmerFaceOffset = standingHeight * 0.89f - farmerFootOffset;
    }

    private void PlaceFarmerOnGround(Vector3 position)
    {
        if (Physics.Raycast(position + Vector3.up * 3f, Vector3.down, out RaycastHit hit,
                8f, farmerGroundMask, QueryTriggerInteraction.Ignore))
            position.y = hit.point.y;
        position.y += farmerFootOffset;
        farmerWarningInstance.transform.position = position;
    }

    private IEnumerator ApproachFarmer(Vector3 arrivalPosition)
    {
        if (farmerWarningInstance == null)
            yield break;

        Vector3 startPosition = farmerWarningInstance.transform.position;
        startPosition.y = arrivalPosition.y;
        Quaternion startRotation = farmerWarningInstance.transform.rotation;
        float elapsed = 0f;
        const float walkDuration = 1.8f;
        while (elapsed < walkDuration && farmerWarningInstance != null)
        {
            elapsed += Time.unscaledDeltaTime;
            float progress = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(elapsed / walkDuration));
            PlaceFarmerOnGround(Vector3.Lerp(startPosition, arrivalPosition, progress));
            Vector3 faceDirection = farmerLookTarget != null
                ? farmerLookTarget.position - farmerWarningInstance.transform.position
                : Vector3.zero;
            faceDirection.y = 0f;
            if (faceDirection.sqrMagnitude > 0.001f)
                farmerWarningInstance.transform.rotation = Quaternion.LookRotation(faceDirection, Vector3.up) *
                                                          Quaternion.Euler(0f, FarmerModelYawOffset, 0f);
            else
                farmerWarningInstance.transform.rotation = startRotation;
            yield return null;
        }

        if (farmerWarningInstance != null)
        {
            PlaceFarmerOnGround(arrivalPosition);
            ShowFarmerGreeting();
        }
        farmerApproachRoutine = null;
    }

    private void ShowFarmerGreeting()
    {
        SetDialogue("Bạn", "Ông chủ nông trại, có chuyện gì vậy?", true);
        SetArrow(null);
        if (farmerWarningInstance != null)
        {
            Transform faceFocus = farmerWarningInstance.transform.Find("FarmerFocusPoint");
            if (faceFocus == null)
            {
                GameObject focusObject = new GameObject("FarmerFocusPoint");
                faceFocus = focusObject.transform;
                faceFocus.SetParent(farmerWarningInstance.transform, false);
                faceFocus.position = farmerWarningInstance.transform.position + Vector3.up * farmerFaceOffset;
            }
            StartFocus(faceFocus, introFov, false, true);
        }
    }

    private void FinishFarmerWarning()
    {
        HideUI();
        SetArrow(null);
        if (focusRoutine != null)
        {
            StopCoroutine(focusRoutine);
            focusRoutine = null;
        }
        if (farmerApproachRoutine != null)
        {
            StopCoroutine(farmerApproachRoutine);
            farmerApproachRoutine = null;
        }
        StartCoroutine(RestoreFarmerWarningCamera());
    }

    private IEnumerator RestoreFarmerWarningCamera()
    {
        if (playerCamera != null)
        {
            Vector3 startPosition = playerCamera.transform.position;
            Quaternion startRotation = playerCamera.transform.rotation;
            float startFov = playerCamera.fieldOfView;
            float elapsed = 0f;
            while (elapsed < focusDuration)
            {
                elapsed += Time.unscaledDeltaTime;
                float t = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(elapsed / Mathf.Max(0.01f, focusDuration)));
                playerCamera.transform.position = Vector3.Lerp(startPosition, farmerPreviousCameraPosition, t);
                playerCamera.transform.rotation = Quaternion.Slerp(startRotation, farmerPreviousCameraRotation, t);
                playerCamera.fieldOfView = Mathf.Lerp(startFov, farmerPreviousCameraFov, t);
                yield return null;
            }
            playerCamera.transform.position = farmerPreviousCameraPosition;
            playerCamera.transform.rotation = farmerPreviousCameraRotation;
            playerCamera.fieldOfView = farmerPreviousCameraFov;
        }

        if (farmerWarningInstance != null)
            Destroy(farmerWarningInstance);
        farmerWarningInstance = null;
        dialogueOpen = false;
        tutorialActive = false;
        CursorUIState.ReleaseFreeCursor(this);
        if (playerMovement != null)
            playerMovement.enabled = farmerPreviousMovementEnabled;
        if (mouseMovement != null)
        {
            mouseMovement.enabled = farmerPreviousMouseEnabled;
            mouseMovement.SyncLookAnglesToCamera();
        }
        System.Action callback = farmerWarningCompleted;
        farmerWarningCompleted = null;
        callback?.Invoke();
    }

    private void StartCoffeeTutorial(System.Action onComplete)
    {
        coffeeTutorialStartQueued = false;
        coffeeTutorialCompleted = onComplete;
        coffeeTutorialActive = true;
        tutorialActive = true;
        movementWasEnabled = playerMovement != null && playerMovement.enabled;
        modalWasMovementEnabled = movementWasEnabled;
        GameObject machine = FindNamedObject("Cafe_Coffee_Machine_1");
        Transform focus = machine != null ? machine.transform : FindFocus("CoffeeMachine");
        StartObjective(Step.CoffeeMachine,
            "Ngày 2 bắt đầu! Hôm nay có 4 khách. Hãy tới máy pha cà phê, bấm E hoặc click để pha món mới nhé.",
            "CoffeeMachine", "CoffeeMachine", focus);
    }

    private void CompleteCoffeeTutorial()
    {
        if (focusRoutine != null)
        {
            StopCoroutine(focusRoutine);
            focusRoutine = null;
        }
        tutorialActive = false;
        coffeeTutorialActive = false;

        step = Step.FarmTrip;
        tutorialActive = true;
        dialogueOpen = true;
        if (playerMovement != null)
            playerMovement.enabled = false;
        CursorUIState.RequestFreeCursor(this);
        SetDialogue("Hướng dẫn", "Pha cà phê xong rồi! Bấm Tiếp tục, ra ngoài tới nông trại và mua nguyên liệu cho các món tiếp theo nhé.", true);
        Transform door = FindNamedObject("doorTown")?.transform;
        SetArrow(door);
        if (door != null)
            StartFocus(door, normalFov, false, false);
    }

    private void CompleteFarmTripBriefing()
    {
        // Continue can be clicked before the camera finishes turning toward the door.
        if (focusRoutine != null)
        {
            StopCoroutine(focusRoutine);
            focusRoutine = null;
        }
        PlayerPrefs.SetInt(CoffeeTutorialDoneKey, 1);
        PlayerPrefs.SetInt(FarmShopTutorialPendingKey, 1);
        PlayerPrefs.SetInt("FarmShopTutorialStage", 1);
        PlayerPrefs.Save();
        HideUI();
        SetArrow(null);
        dialogueOpen = false;
        tutorialActive = false;
        step = Step.Completed;
        CursorUIState.ReleaseFreeCursor(this);
        if (playerMovement != null)
            playerMovement.enabled = movementWasEnabled;
        if (mouseMovement != null)
            mouseMovement.SyncLookAnglesToCamera();
        System.Action callback = coffeeTutorialCompleted;
        coffeeTutorialCompleted = null;
        callback?.Invoke();
    }

    public static void ReleaseCompletedTutorialControls()
    {
        if (instance == null || instance.tutorialActive || instance.dialogueOpen)
            return;

        CursorUIState.ReleaseFreeCursor(instance);
        if (CursorUIState.IsUIOpen || FridgeUI.IsOpen || Time.timeScale <= 0f)
            return;

        if (instance.mouseMovement != null)
        {
            instance.mouseMovement.SyncLookAnglesToCamera();
            instance.mouseMovement.enabled = true;
        }
        if (instance.playerMovement != null)
            instance.playerMovement.enabled = true;
    }

    public static void NotifyCoffeeBrewingStarted()
    {
        if (instance == null || !instance.coffeeTutorialActive || instance.step != Step.CoffeeMachine)
            return;
        instance.step = Step.CoffeeBrewing;
        instance.SetDialogue("Hướng dẫn", "Máy đang pha cà phê. Chờ khói tan để hoàn thành hướng dẫn nhé.", false);
        instance.SetArrow(null);
    }

    public static void NotifyCoffeeReady()
    {
        if (instance != null && instance.coffeeTutorialActive && instance.step == Step.CoffeeBrewing)
            instance.CompleteCoffeeTutorial();
    }

    private void Awake()
    {
        farmerGroundMask = LayerMask.GetMask("Ground", "streets");
        if (instance != null && instance != this)
        {
            Destroy(this);
            return;
        }
        instance = this;
    }

    private void Start()
    {
        playerCamera = Camera.main;
        mouseMovement = playerCamera != null ? playerCamera.GetComponent<MouseMovement>() : null;
        if (mouseMovement == null)
            mouseMovement = FindObjectOfType<MouseMovement>();
        playerMovement = FindObjectOfType<PlayerMovement>();
        normalFov = playerCamera != null ? playerCamera.fieldOfView : 60f;
        if (playerCamera != null)
        {
            playerCameraLocalPosition = playerCamera.transform.localPosition;
            playerCameraLocalRotation = playerCamera.transform.localRotation;
        }

        FindDialogueObjects();
        available = dialoguePanel != null && dialogueText != null && continueButton != null;
        if (!available)
        {
            Debug.LogWarning("Tutorial UI requires DialoguePanel, DialogueText and ContinueButton.", this);
            return;
        }

        if (introFocusTarget == null)
            introFocusTarget = ResolveIntroFocusTarget();
        if (speakerText == null)
            speakerText = FindChildComponent<TMP_Text>(dialoguePanel.transform, "SpeakerText");
        if (closeButton == null)
            closeButton = FindChildComponent<Button>(dialoguePanel.transform, "CloseButton");
        if (closeButton == null)
            closeButton = FindChildComponent<Button>(dialoguePanel.transform, "exit");
        if (replayButton == null)
            replayButton = FindReplayButton();

        if (tutorialArrow == null)
            tutorialArrow = FindNamedObject("TutorialArrow")?.transform;
        if (tutorialArrow == null)
            tutorialArrow = CreateArrow().transform;

        continueButton.onClick.AddListener(ContinueTutorial);
        if (closeButton != null)
            closeButton.onClick.AddListener(SkipTutorial);
        if (replayButton != null)
            replayButton.onClick.AddListener(ReplayTutorial);
        HideUI();

        // The player can leave for Town and load Kitchen again during the
        // same day. Do not replay the Day 1 introduction on that return.
        if (PlayerPrefs.GetInt(CompletedKey, 0) == 1)
        {
            tutorialActive = false;
            return;
        }

        StartCoroutine(BeginTutorialAfterDayTransition());
    }

    private IEnumerator BeginTutorialAfterDayTransition()
    {
        // Let TimeController.Start display the Day 1 card first.
        yield return null;
        while (DayTransitionScreen.IsTransitioning)
            yield return null;

        tutorialActive = true;
        ShowModal(Step.IntroNPC,
            "Chào mừng tới tiệm Burger! Hôm nay khách khá đông, để tôi chỉ bạn cách làm chiếc bánh đầu tiên nhé.",
            introFocusTarget, true);
    }

    private Transform ResolveIntroFocusTarget()
    {
        string[] counterTargets = { "Focus_Intro", "TutorialFocusPoints", "OrderPoint", "kitchentable_A_large" };
        foreach (string targetName in counterTargets)
        {
            GameObject target = FindNamedObject(targetName);
            if (target != null)
                return target.transform;
        }
        return null;
    }

    private void Update()
    {
        float bounce = Mathf.Sin(Time.unscaledTime * 3.2f) * arrowBounceHeight;
        if (tutorialArrow != null && tutorialArrow.gameObject.activeSelf && arrowTarget != null)
        {
            arrowBasePosition = GetArrowBasePosition(arrowTarget, arrowTargetOffset);
            tutorialArrow.position = arrowBasePosition + Vector3.up * bounce;
            tutorialArrow.rotation = Quaternion.identity;
        }
        for (int i = 0; i < additionalArrowTargets.Count; i++)
        {
            Transform target = additionalArrowTargets[i];
            Transform arrow = additionalTutorialArrows[i];
            if (target == null || arrow == null || !arrow.gameObject.activeSelf)
                continue;
            arrow.position = GetArrowBasePosition(target, Vector3.zero) + Vector3.up * bounce;
            arrow.rotation = Quaternion.identity;
        }
    }

    private void OnDestroy()
    {
        if (continueButton != null)
            continueButton.onClick.RemoveListener(ContinueTutorial);
        if (closeButton != null)
            closeButton.onClick.RemoveListener(SkipTutorial);
        if (replayButton != null)
            replayButton.onClick.RemoveListener(ReplayTutorial);
        if (dialogueOpen)
        {
            CursorUIState.ReleaseFreeCursor(this);
            if (playerMovement != null)
                playerMovement.enabled = movementWasEnabled;
        }
        if (instance == this)
            instance = null;
    }

    private void FindDialogueObjects()
    {
        if (dialoguePanel == null)
            dialoguePanel = FindNamedObjectInScene(gameObject.scene, "DialoguePanel");
        if (dialoguePanel == null)
            return;
        if (dialogueText == null)
            dialogueText = FindChildComponent<TMP_Text>(dialoguePanel.transform, "DialogueText");
        if (speakerText == null)
            speakerText = FindChildComponent<TMP_Text>(dialoguePanel.transform, "SpeakerText");
        if (continueButton == null)
            continueButton = FindChildComponent<Button>(dialoguePanel.transform, "ContinueButton");
        if (closeButton == null)
            closeButton = FindChildComponent<Button>(dialoguePanel.transform, "CloseButton");
    }

    private static GameObject FindNamedObjectInScene(Scene scene, string name)
    {
        if (!scene.IsValid() || !scene.isLoaded)
            return null;

        foreach (GameObject root in scene.GetRootGameObjects())
        {
            foreach (Transform candidate in root.GetComponentsInChildren<Transform>(true))
                if (candidate.name == name)
                    return candidate.gameObject;
        }

        return null;
    }

    private static GameObject FindNamedObject(string name)
    {
        foreach (Transform candidate in FindObjectsOfType<Transform>(true))
            if (candidate.name == name)
                return candidate.gameObject;
        return null;
    }

    private static T FindChildComponent<T>(Transform root, string name) where T : Component
    {
        if (root == null)
            return null;
        foreach (T candidate in root.GetComponentsInChildren<T>(true))
            if (candidate.name == name)
                return candidate;
        return null;
    }

    private static Button FindReplayButton()
    {
        string[] names = { "TutorialReplayButton", "HelpButton", "QuestionButton", "TutorialButton", "?" };
        foreach (string name in names)
        {
            GameObject candidate = FindNamedObject(name);
            Button button = candidate != null ? candidate.GetComponent<Button>() : null;
            if (button != null)
                return button;
        }
        return null;
    }

    private void ShowModal(Step newStep, string message, Transform target, bool focusNpc)
    {
        if (!available)
            return;
        step = newStep;
        dialogueOpen = true;
        modalWasMovementEnabled = playerMovement != null && playerMovement.enabled;
        movementWasEnabled = modalWasMovementEnabled;
        if (playerMovement != null)
            playerMovement.enabled = false;
        CursorUIState.RequestFreeCursor(this);
        SetDialogue("Hướng dẫn", message, true);
        SetArrow(null);
        if (target != null)
            StartFocus(target, focusNpc ? introFov : normalFov, false, focusNpc);
    }

    private void StartObjective(Step newStep, string message, string focusName, string arrowName,
        Transform explicitFocus = null)
    {
        if (!available)
            return;
        step = newStep;
        dialogueOpen = true;
        movementWasEnabled = modalWasMovementEnabled;
        if (playerMovement != null)
            playerMovement.enabled = false;
        CursorUIState.RequestFreeCursor(this);
        SetDialogue("Hướng dẫn", message, false);

        Transform focus = explicitFocus != null ? explicitFocus : FindFocus(focusName);
        if (arrowName == "PackagingTargets")
            SetPackagingArrows();
        else
            SetArrow(FindArrowTarget(arrowName));
        if (focus == null)
        {
            EndCameraHint();
            return;
        }
        RestorePlayerCameraPose();
        bool zoomToOrder = newStep == Step.CheckOrder;
        StartFocus(focus, zoomToOrder ? introFov : normalFov, true, false, zoomToOrder);
    }

    private void SetDialogue(string speaker, string message, bool showContinue)
    {
        if (speakerText != null)
            speakerText.text = speaker;
        dialogueText.text = message;
        dialoguePanel.SetActive(true);
        continueButton.gameObject.SetActive(showContinue);
        if (closeButton != null)
            closeButton.gameObject.SetActive(true);
    }

    private void HideUI()
    {
        if (dialoguePanel != null)
            dialoguePanel.SetActive(false);
        if (tutorialArrow != null)
            tutorialArrow.gameObject.SetActive(false);
        foreach (Transform arrow in additionalTutorialArrows)
            if (arrow != null)
                arrow.gameObject.SetActive(false);
    }

    private void StartFocus(Transform target, float targetFov, bool resumeAfterHint,
        bool cinematicNpcShot, bool keepFocusedFov = false)
    {
        if (focusRoutine != null)
            StopCoroutine(focusRoutine);
        focusRoutine = StartCoroutine(FocusCamera(target, targetFov, resumeAfterHint,
            cinematicNpcShot, keepFocusedFov));
    }

    private IEnumerator FocusCamera(Transform target, float targetFov, bool resumeAfterHint,
        bool cinematicNpcShot, bool keepFocusedFov)
    {
        if (playerCamera == null || target == null)
        {
            if (resumeAfterHint)
                EndCameraHint();
            yield break;
        }

        Vector3 position = playerCamera.transform.position;
        Vector3 startPosition = position;
        Quaternion startRotation = playerCamera.transform.rotation;
        float startFov = playerCamera.fieldOfView;
        Vector3 focusPoint = GetFocusPoint(target);
        Vector3 shotDirection = position - focusPoint;
        if (shotDirection.sqrMagnitude < 0.0001f)
            shotDirection = -playerCamera.transform.forward;
        Vector3 targetPosition = cinematicNpcShot
            ? focusPoint + shotDirection.normalized * npcShotDistance + Vector3.up * npcShotHeight
            : position;
        Vector3 lookDirection = focusPoint - targetPosition;
        if (lookDirection.sqrMagnitude < 0.0001f)
            lookDirection = playerCamera.transform.forward;
        Quaternion targetRotation = Quaternion.LookRotation(lookDirection, Vector3.up);
        float elapsed = 0f;
        while (elapsed < focusDuration)
        {
            elapsed += Time.unscaledDeltaTime;
            float t = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(elapsed / Mathf.Max(0.01f, focusDuration)));
            playerCamera.transform.position = Vector3.Lerp(startPosition, targetPosition, t);
            playerCamera.transform.rotation = Quaternion.Slerp(startRotation, targetRotation, t);
            playerCamera.fieldOfView = Mathf.Lerp(startFov, targetFov, t);
            yield return null;
        }
        playerCamera.transform.position = targetPosition;
        playerCamera.transform.rotation = targetRotation;
        playerCamera.fieldOfView = targetFov;
        if (mouseMovement != null)
            mouseMovement.SyncLookAnglesToCamera();

        if (resumeAfterHint)
            EndCameraHint(!keepFocusedFov);
        focusRoutine = null;
    }

    private void EndCameraHint(bool restoreFov = true)
    {
        if (restoreFov && playerCamera != null)
            playerCamera.fieldOfView = normalFov;
        dialogueOpen = false;
        CursorUIState.ReleaseFreeCursor(this);
        if (playerMovement != null)
            playerMovement.enabled = movementWasEnabled;
        if (mouseMovement != null)
            mouseMovement.SyncLookAnglesToCamera();
        focusRoutine = null;
    }

    private void RestorePlayerCameraPose()
    {
        if (playerCamera == null)
            return;
        playerCamera.transform.localPosition = playerCameraLocalPosition;
        playerCamera.transform.localRotation = playerCameraLocalRotation;
        playerCamera.fieldOfView = normalFov;
        if (mouseMovement != null)
            mouseMovement.SyncLookAnglesToCamera();
    }

    private void ContinueTutorial()
    {
        if (step == Step.FarmerWarning)
        {
            if (!farmerWarningSecondLine)
            {
                farmerWarningSecondLine = true;
                SetDialogue("Chủ nông trại",
                    "Đêm nay đừng ra ngoài trang trại. Có thứ nguy hiểm đang lảng vảng quanh đây. Hãy ở trong nhà cho tới sáng!",
                    true);
            }
            else
                FinishFarmerWarning();
            return;
        }

        switch (step)
        {
            case Step.IntroNPC:
                CustomerAI customer = FindObjectOfType<CustomerAI>();
                if (customer != null)
                    customer.SetTutorialOrder("Burger");
                StartObjective(Step.CheckOrder,
                    "C\u00F3 kh\u00E1ch m\u1EDBi t\u1EDBi r\u1ED3i! H\u00E3y l\u1EA1i g\u1EA7n qu\u1EA7y thu ng\u00E2n, b\u1EA5m E \u0111\u1EC3 nh\u1EADn \u0111\u01A1n r\u1ED3i b\u1EA5m E l\u1EA7n n\u1EEFa \u0111\u1EC3 xem c\u00F4ng th\u1EE9c.",
                    "Focus_Customer", "Customer", customerFocusTarget);
                break;
            case Step.Completed:
                FinishTutorial();
                break;
            case Step.FarmTrip:
                CompleteFarmTripBriefing();
                break;
        }
    }

    private void FinishTutorial()
    {
        StartCoroutine(FinishTutorialRoutine());
    }

    private IEnumerator FinishTutorialRoutine()
    {
        HideUI();
        SetArrow(null);
        if (focusRoutine != null)
        {
            StopCoroutine(focusRoutine);
            focusRoutine = null;
        }
        RestorePlayerCameraPose();
        if (playerCamera != null)
        {
            float startFov = playerCamera.fieldOfView;
            float elapsed = 0f;
            while (elapsed < focusDuration)
            {
                elapsed += Time.unscaledDeltaTime;
                float t = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(elapsed / Mathf.Max(0.01f, focusDuration)));
                playerCamera.fieldOfView = Mathf.Lerp(startFov, normalFov, t);
                yield return null;
            }
            playerCamera.fieldOfView = normalFov;
        }
        dialogueOpen = false;
        tutorialActive = false;
        PlayerPrefs.SetInt(CompletedKey, 1);
        PlayerPrefs.Save();
        CursorUIState.ReleaseFreeCursor(this);
        if (playerMovement != null)
            playerMovement.enabled = movementWasEnabled;
        if (mouseMovement != null)
            mouseMovement.SyncLookAnglesToCamera();
        if (mouseMovement != null)
            mouseMovement.SyncLookAnglesToCamera();
    }

    private void SkipTutorial()
    {
        if (step == Step.FarmerWarning)
        {
            FinishFarmerWarning();
            return;
        }
        if (coffeeTutorialActive)
        {
            CompleteCoffeeTutorial();
            return;
        }
        if (step == Step.FarmTrip)
        {
            CompleteFarmTripBriefing();
            return;
        }
        FinishTutorial();
    }

    public void ReplayTutorial()
    {
        PlayerPrefs.DeleteKey(CompletedKey);
        PlayerPrefs.Save();
        tutorialActive = true;
        if (focusRoutine != null)
            StopCoroutine(focusRoutine);
        dialogueOpen = false;
        CursorUIState.ReleaseFreeCursor(this);
        if (playerMovement != null)
            playerMovement.enabled = movementWasEnabled;
        StartModalAgain();
    }

    private void StartModalAgain()
    {
        if (introFocusTarget == null)
            introFocusTarget = ResolveIntroFocusTarget();
        ShowModal(Step.IntroNPC,
            "Chào mừng tới tiệm Burger! Hôm nay khách khá đông, để tôi chỉ bạn cách làm chiếc bánh đầu tiên nhé.",
            introFocusTarget, true);
    }

    private Transform FindFocus(string name)
    {
        GameObject focus = FindNamedObject(name);
        if (focus != null)
            return focus.transform;
        switch (name)
        {
            case "Focus_Pan":
                focus = FindNamedObject("pan_B");
                break;
            case "Focus_BunCrate":
                focus = FindNamedObject("crate_buns");
                break;
            case "Focus_Assembly":
                focus = FindNamedObject("Tray_With_Napkin_Red");
                if (focus == null)
                    focus = FindNamedObject("crate_lid (1)");
                if (focus == null)
                    focus = FindNamedObject("crate_lid");
                break;
            case "Focus_CuttingBoard":
                focus = FindNamedObject("cuttingboard");
                break;
            case "Focus_Customer":
                CustomerAI customer = FindObjectOfType<CustomerAI>();
                return customer != null ? customer.transform : null;
            case "Fridge":
                focus = FindNamedObject("fridge_A_decorated");
                break;
        }
        return focus != null ? focus.transform : null;
    }

    private Transform FindArrowTarget(string name)
    {
        string[] candidates;
        switch (name)
        {
            case "CoffeeMachine": candidates = new[] { "Cafe_Coffee_Machine_1" }; break;
            case "RawMeat": candidates = new[] { "crate_meat", "crate_steak", "crate_ham", "fridge_A_decorated" }; break;
            case "Pan": candidates = new[] { "pan_B" }; break;
            case "BunCrate": candidates = new[] { "crate_buns" }; break;
            case "Lettuce": candidates = new[] { "crate_lettuce", "Slot_Lettuce", "fridge_A_decorated" }; break;
            case "CuttingBoard": candidates = new[] { "cuttingboard" }; break;
            case "Assembly": candidates = new[] { "Tray_With_Napkin_Red", "crate_lid (1)", "crate_lid", "kitchentable_A_large" }; break;
            case "Customer":
                CustomerAI customer = FindObjectOfType<CustomerAI>();
                if (customer != null)
                    return customer.transform;
                GameObject customerFocus = FindNamedObject("Focus_Customer");
                return customerFocus != null ? customerFocus.transform : FindNamedObject("OrderPoint")?.transform;
            case "Fridge": candidates = new[] { "fridge_A_decorated" }; break;
            default: candidates = new[] { name }; break;
        }
        foreach (string candidate in candidates)
        {
            GameObject found = FindNamedObject(candidate);
            if (found != null)
                return found.transform;
        }
        return null;
    }

    private void SetArrow(Transform target)
    {
        additionalArrowTargets.Clear();
        foreach (Transform arrow in additionalTutorialArrows)
            if (arrow != null)
                arrow.gameObject.SetActive(false);
        arrowTarget = target;
        if (tutorialArrow == null)
            return;
        tutorialArrow.gameObject.SetActive(target != null);
        if (target != null)
        {
            arrowTargetOffset = Vector3.zero;
            arrowBasePosition = GetArrowBasePosition(target, arrowTargetOffset);
            tutorialArrow.position = arrowBasePosition;
        }
    }

    private void SetPackagingArrows()
    {
        SetArrow(null);
        List<Transform> targets = new List<Transform>();
        foreach (Transform candidate in FindObjectsOfType<Transform>(true))
        {
            bool isParcelBox = candidate.name == "ParcelBox_Red";
            bool isRedPlate = candidate.name.StartsWith("Tray_With_Napkin_Red", System.StringComparison.Ordinal) ||
                              candidate.name == "crate_lid (1)";
            if ((isParcelBox || isRedPlate) && !targets.Contains(candidate))
                targets.Add(candidate);
        }

        if (targets.Count == 0)
            return;

        arrowTarget = targets[0];
        if (tutorialArrow != null)
        {
            tutorialArrow.gameObject.SetActive(true);
            tutorialArrow.position = GetArrowBasePosition(arrowTarget, Vector3.zero);
        }
        for (int i = 1; i < targets.Count; i++)
        {
            while (additionalTutorialArrows.Count < i)
                additionalTutorialArrows.Add(CreateArrow().transform);
            Transform arrow = additionalTutorialArrows[i - 1];
            arrow.gameObject.SetActive(true);
            arrow.position = GetArrowBasePosition(targets[i], Vector3.zero);
            additionalArrowTargets.Add(targets[i]);
        }
    }

    private static Vector3 GetArrowBasePosition(Transform target, Vector3 offset)
    {
        CustomerAI customer = target.GetComponentInParent<CustomerAI>();
        if (customer != null)
            return customer.LookTarget + Vector3.up * 1.1f + offset;
        CookingStation station = target.GetComponentInParent<CookingStation>();
        if (station != null)
            return station.SurfacePoint + Vector3.up * 0.65f + offset;
        Renderer[] renderers = target.GetComponentsInChildren<Renderer>(true);
        if (renderers.Length == 0)
            return target.position + Vector3.up + offset;
        Bounds bounds = renderers[0].bounds;
        foreach (Renderer renderer in renderers)
            if (renderer != null)
                bounds.Encapsulate(renderer.bounds);
        return new Vector3(bounds.center.x, bounds.max.y + 0.65f, bounds.center.z) + offset;
    }

    private static Vector3 GetFocusPoint(Transform target)
    {
        CustomerAI customer = target.GetComponentInParent<CustomerAI>();
        if (customer != null)
            return customer.LookTarget;
        CookingStation station = target.GetComponentInParent<CookingStation>();
        if (station != null)
            return station.LookTarget;
        Renderer[] renderers = target.GetComponentsInChildren<Renderer>(true);
        if (renderers.Length > 0)
        {
            Bounds bounds = renderers[0].bounds;
            for (int i = 1; i < renderers.Length; i++)
                if (renderers[i] != null)
                    bounds.Encapsulate(renderers[i].bounds);
            return bounds.center + Vector3.up * bounds.extents.y * 0.45f;
        }
        return target.position;
    }

    private GameObject CreateArrow()
    {
        GameObject root = new GameObject("TutorialArrow");
        Shader shader = Shader.Find("Universal Render Pipeline/Lit");
        if (shader == null)
            shader = Shader.Find("Standard");
        Material material = shader != null ? new Material(shader) : null;
        if (material != null)
        {
            material.color = new Color(1f, 0.78f, 0.08f);
            if (material.HasProperty("_EmissionColor"))
            {
                material.EnableKeyword("_EMISSION");
                material.SetColor("_EmissionColor", new Color(1f, 0.55f, 0.02f) * 1.5f);
            }
        }
        CreateArrowPart(root.transform, "Stem", PrimitiveType.Cylinder,
            new Vector3(0f, 0f, 0f), new Vector3(0.09f, 0.38f, 0.09f), Quaternion.identity, material);
        CreateArrowPart(root.transform, "LeftHead", PrimitiveType.Cube,
            new Vector3(-0.09f, -0.18f, 0f), new Vector3(0.07f, 0.22f, 0.07f),
            Quaternion.Euler(0f, 0f, -42f), material);
        CreateArrowPart(root.transform, "RightHead", PrimitiveType.Cube,
            new Vector3(0.09f, -0.18f, 0f), new Vector3(0.07f, 0.22f, 0.07f),
            Quaternion.Euler(0f, 0f, 42f), material);
        root.SetActive(false);
        return root;
    }

    private static void CreateArrowPart(Transform root, string name, PrimitiveType type,
        Vector3 position, Vector3 scale, Quaternion rotation, Material material)
    {
        GameObject part = GameObject.CreatePrimitive(type);
        part.name = name;
        part.transform.SetParent(root, false);
        part.transform.localPosition = position;
        part.transform.localScale = scale;
        part.transform.localRotation = rotation;
        Collider collider = part.GetComponent<Collider>();
        if (collider != null)
            Destroy(collider);
        Renderer renderer = part.GetComponent<Renderer>();
        if (renderer != null && material != null)
            renderer.material = material;
    }

    public static bool CanUseStation(CookingStation.StationType type, string carriedIngredient = null)
    {
        if (!IsTutorialActive || instance == null)
            return true;
        switch (instance.step)
        {
            case Step.GetBottomBun:
            case Step.GetTopBun:
                return type == CookingStation.StationType.BunCrate;
            case Step.PlaceBottomBun:
            case Step.PlaceCookedMeat:
            case Step.PlaceTopping:
            case Step.PlaceTopBun:
            case Step.AssembleBurger:
                return type == CookingStation.StationType.AssemblyTable;
            case Step.GrillMeat:
                return type == CookingStation.StationType.Fridge || type == CookingStation.StationType.Pan ||
                       (type == CookingStation.StationType.TrashBin &&
                        (carriedIngredient == "BurntMeat" || carriedIngredient == "RawMeat"));
            case Step.GatherToppings:
                return type == CookingStation.StationType.Fridge || type == CookingStation.StationType.CuttingBoard;
            case Step.ChopVeggies:
                return type == CookingStation.StationType.CuttingBoard;
            case Step.CoffeeMachine:
                return type == CookingStation.StationType.CoffeeMachine;
            case Step.CoffeeBrewing:
            case Step.ServeCustomer:
                return false;
            default:
                return false;
        }
    }

    public static bool CanTakeIngredient(string item)
    {
        if (!IsTutorialActive || instance == null)
            return true;
        switch (instance.step)
        {
            case Step.GrillMeat: return item == "RawMeat";
            case Step.GatherToppings: return item == instance.GetCurrentTutorialTopping();
            default: return false;
        }
    }

    public static bool CanPickUpPlacedIngredient(string item)
    {
        if (!IsTutorialActive || instance == null)
            return true;
        return (instance.step == Step.PlaceTopping && item == "Chopped" + instance.GetCurrentTutorialTopping()) ||
               (instance.step == Step.AssembleBurger && IsChoppedTutorialTopping(item));
    }

    private static bool IsChoppedTutorialTopping(string item)
    {
        return item == "ChoppedLettuce" || item == "ChoppedTomato" ||
               item == "ChoppedOnion" || item == "ChoppedCheese";
    }

    public static bool CanPickUpFood => !IsTutorialActive || instance != null &&
        (instance.step == Step.AssembleBurger || instance.step == Step.ServeCustomer);
    public static bool CanInteractCustomer => !IsTutorialActive || instance != null &&
        (instance.step == Step.CheckOrder || instance.step == Step.ServeCustomer);

    public static void NotifyOrderRecipeShown()
    {
        if (instance == null || instance.step != Step.CheckOrder)
            return;
        instance.StartObjective(Step.GetBottomBun,
            "Lấy vỏ bánh dưới từ thùng bánh rồi đặt lên bàn lắp ráp làm đế burger trước nhé.",
            "Focus_BunCrate", "BunCrate");
    }

    public static void NotifyBunPickedUp(string item)
    {
        if (instance == null)
            return;
        if (instance.step == Step.GetBottomBun && item == "BunBottom")
            instance.StartObjective(Step.PlaceBottomBun,
                "Mang vỏ bánh dưới đặt lên bàn lắp ráp.", "Focus_Assembly", "Assembly");
        else if (instance.step == Step.GetTopBun && item == "BunTop")
            instance.StartObjective(Step.PlaceTopBun,
                "Đặt vỏ bánh trên lên burger để hoàn tất.", "Focus_Assembly", "Assembly");
    }

    public static void NotifyRawMeatPickedUp()
    {
        if (instance == null || instance.step != Step.GrillMeat)
            return;
        instance.SetArrow(FindArrowTargetStatic("Pan"));
    }

    public static void NotifyMeatTaken()
    {
        if (instance == null || instance.step != Step.GrillMeat)
            return;
        instance.StartObjective(Step.PlaceCookedMeat,
            "Thịt đã chín! Đặt thịt lên đế bánh ở bàn lắp ráp.",
            "Focus_Assembly", "Assembly");
    }

    public static void NotifyIngredientPlacedOnTable(string item)
    {
        if (instance == null)
            return;
        if (instance.step == Step.PlaceBottomBun && item == "BunBottom")
            instance.StartObjective(Step.GrillMeat,
                "Đế bánh đã sẵn sàng. Lấy thịt sống trong tủ lạnh, đặt lên chảo và chờ thịt chín.", "Focus_Pan", "RawMeat");
        else if (instance.step == Step.PlaceCookedMeat && item == "CookedMeat")
        {
            instance.tutorialToppingIndex = 0;
            instance.StartToppingPickupObjective();
        }
        else if (instance.step == Step.PlaceTopping && item == "Chopped" + instance.GetCurrentTutorialTopping())
        {
            instance.tutorialToppingIndex++;
            if (instance.tutorialToppingIndex >= TutorialToppings.Length)
                instance.StartObjective(Step.GetTopBun,
                    "Đã đủ nguyên liệu! Lấy vỏ bánh còn lại từ thùng bánh.", "Focus_BunCrate", "BunCrate");
            else
                instance.StartToppingPickupObjective();
        }
        else if (instance.step == Step.PlaceTopBun && item == "BunTop")
            instance.StartObjective(Step.AssembleBurger,
                "Burger đã xếp đủ lớp. Hoàn tất đóng gói với các dĩa đỏ và hộp ParcelBox_Red rồi mang ra quầy giao khách.", "Focus_Assembly", "PackagingTargets");
    }

    public static void NotifyCookedMeatPlaced()
    {
        NotifyIngredientPlacedOnTable("CookedMeat");
    }

    public static void NotifyPrepIngredientPickedUp(string item)
    {
        if (instance == null || instance.step != Step.GatherToppings || item != instance.GetCurrentTutorialTopping())
            return;
        instance.SetArrow(FindArrowTargetStatic("CuttingBoard"));
    }

    public static void NotifyToppingPlacedOnBoard(string item)
    {
        if (instance == null || instance.step != Step.GatherToppings || item != instance.GetCurrentTutorialTopping())
            return;
        instance.StartObjective(Step.ChopVeggies,
            "Đặt " + IngredientTutorialName(item) + " lên thớt rồi nhấn E để thái riêng món này.",
            "Focus_CuttingBoard", "CuttingBoard");
    }

    public static void NotifyIngredientChopped(string item)
    {
        if (instance == null || instance.step != Step.ChopVeggies || item != instance.GetCurrentTutorialTopping())
            return;
        instance.StartObjective(Step.PlaceTopping,
            "Đã thái xong " + IngredientTutorialName(item) + ". Nhặt món đã thái khỏi thớt trước nhé.",
            "Focus_CuttingBoard", "CuttingBoard");
    }

    public static void NotifyPlacedIngredientPickedUp(string item)
    {
        if (instance == null || instance.step != Step.PlaceTopping ||
            item != "Chopped" + instance.GetCurrentTutorialTopping())
            return;
        instance.StartObjective(Step.PlaceTopping,
            "Mang " + IngredientTutorialName(instance.GetCurrentTutorialTopping()) + " đã thái tới bàn ráp và đặt lên burger.",
            "Focus_Assembly", "Assembly");
    }

    private string GetCurrentTutorialTopping() => tutorialToppingIndex < TutorialToppings.Length
        ? TutorialToppings[tutorialToppingIndex]
        : null;

    private void StartToppingPickupObjective()
    {
        string topping = GetCurrentTutorialTopping();
        StartObjective(Step.GatherToppings,
            "Lấy " + IngredientTutorialName(topping) + " trong tủ lạnh, mang ra thớt, thái riêng rồi đặt lên đế burger.",
            "Fridge", "Fridge");
    }

    private static string IngredientTutorialName(string item)
    {
        switch (item)
        {
            case "Lettuce": return "rau xà lách";
            case "Tomato": return "cà chua";
            case "Cheese": return "phô mai";
            case "Onion": return "hành tây";
            default: return item;
        }
    }
    public static void NotifyBurgerPickedUp()
    {
        if (instance == null || instance.step != Step.AssembleBurger)
            return;
        CustomerAI tutorialCustomer = FindObjectOfType<CustomerAI>();
        if (tutorialCustomer != null)
            tutorialCustomer.SetTutorialOrder("Burger");
        instance.StartObjective(Step.ServeCustomer,
            "Chiếc bánh hoàn hảo! Mang ra quầy giao cho vị khách đang chờ để nhận tiền vàng.",
            "Focus_Customer", "Customer");
    }

    public static void NotifyFoodDelivered()
    {
        if (instance == null || instance.step != Step.ServeCustomer)
            return;
        // Serving the tutorial customer completes onboarding and returns control
        // to normal gameplay without leaving the dialogue panel open.
        instance.step = Step.Completed;
        instance.FinishTutorial();
    }

    public static void NotifyTutorialCustomerDeparted()
    {
        if (instance == null || !instance.tutorialActive || instance.step == Step.Completed)
            return;

        instance.step = Step.Completed;
        instance.FinishTutorial();
    }

    private static Transform FindArrowTargetStatic(string name)
    {
        return instance != null ? instance.FindArrowTarget(name) : null;
    }
}
