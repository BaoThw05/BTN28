using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using TMPro;

/// <summary>Guides the player through the first burger using dialogue, camera hints and a world arrow.</summary>
public class TutorialManager : MonoBehaviour
{
    private enum Step { IntroNPC, CheckOrder, GrillMeat, PlaceCookedMeat, GatherToppings, ChopVeggies, AssembleBurger, ServeCustomer, Completed }

    private const string CompletedKey = "IsBurgerTutorialDone";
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
    private readonly HashSet<string> toppingsPlacedOnBoard = new HashSet<string>();
    private readonly HashSet<string> toppingsChopped = new HashSet<string>();

    public static bool IsDialogueOpen => instance != null && instance.dialogueOpen;
    public static bool IsTutorialActive => instance != null && instance.available && instance.tutorialActive;
    public static bool IsCheckingOrderTutorial => IsTutorialActive && instance.step == Step.CheckOrder;

    private void Awake()
    {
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
        playerMovement = GetComponent<PlayerMovement>();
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
        if (tutorialArrow == null || !tutorialArrow.gameObject.activeSelf || arrowTarget == null)
            return;
        arrowBasePosition = GetArrowBasePosition(arrowTarget, arrowTargetOffset);
        tutorialArrow.position = arrowBasePosition + Vector3.up * (Mathf.Sin(Time.unscaledTime * 3.2f) * arrowBounceHeight);
        tutorialArrow.rotation = Quaternion.identity;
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
            dialoguePanel = FindNamedObject("DialoguePanel");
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
            case "Focus_CuttingBoard":
                focus = FindNamedObject("cuttingboard");
                break;
            case "Focus_Assembly":
                focus = FindNamedObject("crate_lid (1)");
                if (focus == null)
                    focus = FindNamedObject("crate_lid");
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
            case "RawMeat": candidates = new[] { "crate_meat", "crate_steak", "crate_ham", "fridge_A_decorated" }; break;
            case "Pan": candidates = new[] { "pan_B" }; break;
            case "Lettuce": candidates = new[] { "crate_lettuce", "Slot_Lettuce", "fridge_A_decorated" }; break;
            case "CuttingBoard": candidates = new[] { "cuttingboard" }; break;
            case "Assembly": candidates = new[] { "crate_lid (1)", "crate_lid", "kitchentable_A_large" }; break;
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
            case Step.GrillMeat:
                return type == CookingStation.StationType.Fridge || type == CookingStation.StationType.Pan ||
                       (type == CookingStation.StationType.TrashBin &&
                        (carriedIngredient == "BurntMeat" || carriedIngredient == "RawMeat"));
            case Step.PlaceCookedMeat:
                return type == CookingStation.StationType.AssemblyTable;
            case Step.GatherToppings:
                return type == CookingStation.StationType.Fridge || type == CookingStation.StationType.CuttingBoard;
            case Step.ChopVeggies:
                return type == CookingStation.StationType.CuttingBoard ||
                       (type == CookingStation.StationType.AssemblyTable && IsChoppedTutorialTopping(carriedIngredient));
            case Step.AssembleBurger:
                return type == CookingStation.StationType.BunCrate || type == CookingStation.StationType.AssemblyTable;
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
            case Step.GatherToppings: return IsTutorialTopping(item);
            default: return false;
        }
    }

    public static bool CanPickUpPlacedIngredient(string item)
    {
        if (!IsTutorialActive || instance == null)
            return true;
        return instance.step == Step.AssembleBurger ||
               (instance.step == Step.ChopVeggies && IsChoppedTutorialTopping(item));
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
        instance.StartObjective(Step.GrillMeat,
            "\u0110\u00E3 xem c\u00F4ng th\u1EE9c! Nh\u1EA5n X \u0111\u1EC3 \u0111\u00F3ng b\u1EA3ng. L\u1EA5y th\u1ECBt s\u1ED1ng, \u0111\u1EB7t l\u00EAn ch\u1EA3o v\u00E0 ch\u1EDD th\u1ECBt ch\u00EDn nh\u00E9.",
            "Focus_Pan", "RawMeat");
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
            "Th\u1ECBt \u0111\u00E3 ch\u00EDn! \u0110\u1EB7t th\u1ECBt l\u00EAn b\u00E0n l\u1EAFp r\u00E1p \u1EDF gi\u1EEFa tr\u01B0\u1EDBc nh\u00E9.",
            "Focus_Assembly", "Assembly");
    }

    public static void NotifyCookedMeatPlaced()
    {
        if (instance == null || instance.step != Step.PlaceCookedMeat)
            return;
        instance.toppingsPlacedOnBoard.Clear();
        instance.toppingsChopped.Clear();
        instance.StartObjective(Step.GatherToppings,
            "L\u1EA5y rau x\u00E0 l\u00E1ch, c\u00E0 chua, ph\u00F4 mai v\u00E0 h\u00E0nh t\u00E2y trong t\u1EE7 l\u1EA1nh. M\u1ED7i l\u1EA7n l\u1EA5y m\u1ED9t m\u00F3n, mang t\u1EDBi \u0111\u1EB7t l\u00EAn th\u1EDBt nh\u00E9.",
            "Fridge", "Fridge");
    }

    public static void NotifyPrepIngredientPickedUp(string item)
    {
        if (instance == null || instance.step != Step.GatherToppings || !IsTutorialTopping(item))
            return;
        instance.SetArrow(FindArrowTargetStatic("CuttingBoard"));
    }

    public static void NotifyToppingPlacedOnBoard(string item)
    {
        if (instance == null || instance.step != Step.GatherToppings || !IsTutorialTopping(item))
            return;
        instance.toppingsPlacedOnBoard.Add(item);
        if (instance.toppingsPlacedOnBoard.Count == 4)
        {
            if (instance.toppingsChopped.Count == 4)
            {
                instance.StartObjective(Step.AssembleBurger,
                    "\u0110\u00E3 th\u00E1i xong! L\u1EA5y hai v\u1ECF b\u00E1nh \u1EDF th\u00F9ng b\u00E1nh, r\u1ED3i mang t\u1EDBi b\u00E0n gi\u1EEFa x\u1EBFp c\u00F9ng th\u1ECBt ch\u00EDn, rau, c\u00E0 chua, ph\u00F4 mai v\u00E0 h\u00E0nh t\u00E2y \u0111\u00E3 th\u00E1i \u0111\u1EC3 r\u00E1p hamburger.",
                    "Focus_Assembly", "Assembly");
            }
            else
            {
                instance.StartObjective(Step.ChopVeggies,
                    "T\u1ED1t l\u1EAFm! Th\u00E1i l\u1EA7n l\u01B0\u1EE3t rau, c\u00E0 chua, ph\u00F4 mai v\u00E0 h\u00E0nh t\u00E2y tr\u00EAn th\u1EDBt.",
                    "Focus_CuttingBoard", "CuttingBoard");
            }
        }
        else
        {
            instance.SetArrow(FindArrowTargetStatic("Fridge"));
        }
    }

    public static void NotifyIngredientChopped(string item)
    {
        if (instance == null ||
            (instance.step != Step.GatherToppings && instance.step != Step.ChopVeggies) ||
            !IsTutorialTopping(item))
            return;
        instance.toppingsChopped.Add(item);
        if (instance.step == Step.ChopVeggies && instance.toppingsChopped.Count == 4)
        {
            instance.StartObjective(Step.AssembleBurger,
                "\u0110\u00E3 th\u00E1i xong! L\u1EA5y hai v\u1ECF b\u00E1nh \u1EDF th\u00F9ng b\u00E1nh, r\u1ED3i mang t\u1EDBi b\u00E0n gi\u1EEFa x\u1EBFp c\u00F9ng th\u1ECBt ch\u00EDn, rau, c\u00E0 chua, ph\u00F4 mai v\u00E0 h\u00E0nh t\u00E2y \u0111\u00E3 th\u00E1i \u0111\u1EC3 r\u00E1p hamburger.",
                "Focus_Assembly", "Assembly");
        }
        else
        {
            instance.SetArrow(FindArrowTargetStatic("CuttingBoard"));
        }
    }

    private static bool IsTutorialTopping(string item)
    {
        return item == "Lettuce" || item == "Tomato" || item == "Cheese" || item == "Onion";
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
