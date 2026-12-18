using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.UI;
using TMPro;

public class CustomerAI : MonoBehaviour
{
    private static Sprite reviewStarSprite;
    private static int cachedDayTwoOrderNight = -1;
    private static string[] cachedDayTwoOrders;

    private enum OrderState
    {
        WalkingToCounter,
        WaitingForAcceptance,
        Preparing,
        Leaving
    }

    private Animator animator;
    public NavMeshAgent agent;
    public Transform orderPoint;

    [Header("Order Settings")]
    [Tooltip("Burger (đầy đủ), BeefBurger, CheeseBurger, hoặc BurgerLettuceTomato")]
    [SerializeField] private string requestedFood = "Burger";
    [SerializeField] private string customerDisplayName = "Linh";
    [Tooltip("Hình món cần hiển thị trong khung order của khách này")]
    [SerializeField] private Sprite foodImage;
    [SerializeField] private Sprite beefBurgerImage;
    [SerializeField] private Sprite cheeseBurgerImage;
    [SerializeField] private Sprite beefLettuceTomatoImage;
    [SerializeField] private Sprite fullBurgerImage;
    [SerializeField] private Sprite coffeeImage;
    [SerializeField] private float orderWaitTime = 90f;
    [SerializeField, Min(30f)] private float dayThreeComboWaitTime = 180f;
    [SerializeField] private float interactionDistance = 3f;
    [SerializeField] private int rewardMoney = 10;
    [SerializeField, Min(0.1f)] private float directWalkSpeed = 2.2f;
    [Tooltip("Giữ nguyên hướng nhân vật khi NavMeshAgent di chuyển, dùng cho model không có rig xoay.")]
    [SerializeField] private bool keepAgentFacingForward;
    [SerializeField] private Transform exitPoint;
    [SerializeField] private Transform player;

    [Header("UI References")]
    [SerializeField] private GameObject orderCanvasObject;
    [SerializeField] private TMP_Text orderText;
    [SerializeField] private Image foodImageDisplay;
    private Button orderCardButton;
    private Image coffeeOrderBadge;
    [SerializeField] private Slider timerSlider;
    [SerializeField] private Image timerFillImage;

    private OrderState state = OrderState.WalkingToCounter;
    private float remainingWaitTime;
    private float leavingWaitTimer;
    private Vector3 spawnPosition;
    private bool isTutorialCustomer;
    private bool pausedForNextDay;
    private bool dismissedAtClosing;
    private bool usingDirectWalkFallback;
    private bool dayThreeBurgerDelivered;
    private bool dayThreeCoffeeDelivered;
    private float normalOrderWaitTime;
    private GameObject reviewPopup;
    private GameObject ingredientsPopupCanvas;
    private GameObject ingredientsPanel;
    private readonly List<Sprite> generatedIngredientIcons = new List<Sprite>();

    public Vector3 LookTarget
    {
        get
        {
            if (!TryGetCharacterBounds(out Bounds bounds))
                return transform.position + Vector3.up * 1.5f;
            return bounds.center;
        }
    }

    public string RequestedFood => requestedFood;

    public void SetTutorialOrder(string foodName)
    {
        requestedFood = foodName;
    }

    public string[] GetRequiredIngredients()
    {
        switch (NormalizeOrderKey(requestedFood))
        {
            case "burgercoffee":
                return new[]
                {
                    "BunBottom", "CookedMeat", "ChoppedLettuce", "ChoppedTomato",
                    "ChoppedOnion", "ChoppedCheese", "BunTop", "Coffee"
                };
            case "coffee":
                return new[] { "Coffee" };
            case "beefburger":
                return new[] { "BunBottom", "CookedMeat", "BunTop" };
            case "cheeseburger":
                return new[] { "BunBottom", "CookedMeat", "ChoppedCheese", "BunTop" };
            case "burgerlettucetomato":
                return new[] { "BunBottom", "CookedMeat", "ChoppedLettuce", "ChoppedTomato", "BunTop" };
            default:
                return new[]
                {
                    "BunBottom", "CookedMeat", "ChoppedLettuce", "ChoppedTomato",
                    "ChoppedOnion", "ChoppedCheese", "BunTop"
                };
        }
    }

    private void Awake()
    {
        normalOrderWaitTime = orderWaitTime;
    }

    private void Start()
    {
        animator = FindCustomerAnimator();
        if (agent == null)
            agent = GetComponent<NavMeshAgent>();
        if (agent == null || agent.transform != transform)
            agent = GetComponent<NavMeshAgent>();
        if (agent == null)
            agent = gameObject.AddComponent<NavMeshAgent>();
        ResolveOrderPoint();
        if (agent != null && keepAgentFacingForward)
            agent.updateRotation = false;
        AlignCustomerAppearanceToGround();

        if (TutorialManager.IsCheckingOrderTutorial)
            SetTutorialOrder("Burger");

        if (player == null)
        {
            GameObject playerObject = GameObject.Find("Player");
            if (playerObject != null)
                player = playerObject.transform;
        }

        SetupOrderCardButton();

        spawnPosition = transform.position;
        if (orderCanvasObject != null)
            orderCanvasObject.SetActive(false);

        if (agent != null && agent.enabled && !agent.isOnNavMesh &&
            NavMesh.SamplePosition(transform.position, out NavMeshHit spawnHit, 10f, NavMesh.AllAreas))
        {
            agent.Warp(spawnHit.position);
        }

        if (agent != null && agent.enabled && agent.isOnNavMesh && orderPoint != null)
        {
            agent.SetDestination(orderPoint.position);
            StartWalking();
        }
        else if (orderPoint != null)
        {
            BeginDirectWalkFallback(orderPoint.position);
        }
        else
        {
            ArriveAtCounter();
        }
    }

    private Animator FindCustomerAnimator()
    {
        Animator[] childAnimators = GetComponentsInChildren<Animator>(true);
        Animator appearanceAnimator = null;
        foreach (Animator candidate in childAnimators)
        {
            if (candidate.transform == transform)
                continue;

            if (candidate.gameObject.name.Contains("PFB_Chibi_Demo"))
            {
                appearanceAnimator = candidate;
                break;
            }
        }

        if (appearanceAnimator != null)
        {
            foreach (Renderer childRenderer in GetComponentsInChildren<Renderer>(true))
            {
                bool belongsToNewAppearance = childRenderer.transform == appearanceAnimator.transform ||
                    childRenderer.transform.IsChildOf(appearanceAnimator.transform);
                if (!belongsToNewAppearance)
                    childRenderer.enabled = false;
            }
            return appearanceAnimator;
        }

        Animator rootAnimator = GetComponent<Animator>();
        if (rootAnimator != null)
            return rootAnimator;
        return childAnimators.Length > 0 ? childAnimators[0] : null;
    }

    private void AlignCustomerAppearanceToGround()
    {
        if (animator == null || animator.transform == transform)
            return;

        Renderer[] appearanceRenderers = animator.transform.GetComponentsInChildren<Renderer>(true);
        if (appearanceRenderers.Length == 0)
            return;

        Bounds bounds = appearanceRenderers[0].bounds;
        for (int i = 1; i < appearanceRenderers.Length; i++)
            bounds.Encapsulate(appearanceRenderers[i].bounds);

        float groundY = agent != null ? agent.transform.position.y + agent.baseOffset : transform.position.y;
        animator.transform.position += Vector3.up * (groundY - bounds.min.y);
    }

    private void Update()
    {
        if (pausedForNextDay)
            return;

        if (usingDirectWalkFallback)
        {
            UpdateDirectWalkFallback();
            if (pausedForNextDay)
                return;
        }

        if (ingredientsPopupCanvas != null && ingredientsPopupCanvas.activeSelf && Input.GetKeyDown(KeyCode.X))
            ingredientsPopupCanvas.SetActive(false);

        if (state == OrderState.WalkingToCounter && !usingDirectWalkFallback &&
            orderPoint != null && agent != null && agent.enabled && agent.isOnNavMesh &&
            !agent.pathPending && agent.pathStatus == NavMeshPathStatus.PathInvalid)
            BeginDirectWalkFallback(orderPoint.position);

        if (state == OrderState.WalkingToCounter && !usingDirectWalkFallback && HasReachedDestination())
            ArriveAtCounter();

        if (state == OrderState.Preparing)
        {
            if (!isTutorialCustomer || !TutorialManager.IsTutorialActive)
            {
                remainingWaitTime = Mathf.Max(0f, remainingWaitTime - Time.deltaTime);
                UpdateTimerUI();
                if (remainingWaitTime <= 0f)
                    FinishOrder(false, null, false, true);
            }
        }
        else if (state == OrderState.Leaving)
        {
            leavingWaitTimer += Time.deltaTime;
            if (!HasReachedDestination() && leavingWaitTimer < 3f)
                return;

            if (isTutorialCustomer && TutorialManager.IsTutorialActive)
            {
                TutorialManager.NotifyTutorialCustomerDeparted();
                return;
            }

            TimeController timeController = TimeController.Instance;
            if (timeController != null && timeController.NotifyCustomerFinished(this, !isTutorialCustomer && !dismissedAtClosing))
                return;

            Destroy(gameObject);
        }
    }

    public bool IsNearPlayer(Transform playerTransform)
    {
        return playerTransform != null &&
               Vector3.Distance(playerTransform.position, transform.position) <= interactionDistance;
    }

    public void Interact(PlayerOrderInteraction playerInteraction)
    {
        if (playerInteraction == null || !IsNearPlayer(playerInteraction.transform) ||
            !TutorialManager.CanInteractCustomer)
            return;

        if (state == OrderState.WaitingForAcceptance)
        {
            if (TutorialManager.IsTutorialActive)
                isTutorialCustomer = true;
            state = OrderState.Preparing;
            playerInteraction.AcceptOrder(this);
            remainingWaitTime = Mathf.Max(0f, orderWaitTime);
            ShowOrderDisplay();
            if (TutorialManager.IsCheckingOrderTutorial)
                ToggleIngredientsPanel();
            UpdateTimerUI();
            return;
        }

        if (state != OrderState.Preparing)
            return;

        if (!playerInteraction.IsFoodReady)
        {
            ToggleIngredientsPanel();
            return;
        }

        string deliveredFood = playerInteraction.ConsumeFood();
        bool containsBurntMeat = playerInteraction.LastDeliveredFoodContainsBurntMeat;
        if (NormalizeOrderKey(requestedFood) == "burgercoffee")
        {
            if (containsBurntMeat)
            {
                FinishOrder(false, playerInteraction, true);
                return;
            }

            string deliveredKey = NormalizeOrderKey(deliveredFood);
            if (deliveredKey == "coffee")
            {
                if (dayThreeCoffeeDelivered)
                {
                    FinishOrder(false, playerInteraction);
                    return;
                }
                dayThreeCoffeeDelivered = true;
            }
            else if (deliveredKey == "burger" || deliveredKey == "fullburger")
            {
                if (dayThreeBurgerDelivered)
                {
                    FinishOrder(false, playerInteraction);
                    return;
                }
                dayThreeBurgerDelivered = true;
            }
            else
            {
                FinishOrder(false, playerInteraction);
                return;
            }

            if (dayThreeBurgerDelivered && dayThreeCoffeeDelivered)
            {
                FinishOrder(true, playerInteraction);
                return;
            }

            // Keep this customer's recipe active until the other part of the combo is delivered.
            playerInteraction.AcceptOrder(this);
            remainingWaitTime = Mathf.Max(remainingWaitTime, orderWaitTime * 0.5f);
            UpdateTimerUI();
            return;
        }

        bool isCorrectFood = string.Equals(
            NormalizeFoodName(deliveredFood),
            NormalizeFoodName(requestedFood),
            System.StringComparison.OrdinalIgnoreCase);
        FinishOrder(isCorrectFood && !containsBurntMeat, playerInteraction, containsBurntMeat);
    }

    private void ArriveAtCounter()
    {
        if (state != OrderState.WalkingToCounter)
            return;

        state = OrderState.WaitingForAcceptance;
        StopAndWait();
        if (animator != null)
            animator.SetTrigger("IsOrdering");

        // Keep the existing dish frame intact, but reveal it after the player accepts.
        if (orderCanvasObject != null)
            orderCanvasObject.SetActive(false);
    }

    private void ShowOrderDisplay()
    {
        if (orderText != null)
        {
            bool isBurgerCoffeeOrder = NormalizeOrderKey(requestedFood) == "burgercoffee";
            orderText.gameObject.SetActive(isBurgerCoffeeOrder);
            if (isBurgerCoffeeOrder)
            {
                orderText.text = "BURGER + C\u00C0 PH\u00CA";
                orderText.alignment = TextAlignmentOptions.Center;
            }
        }

        if (foodImageDisplay != null)
        {
            foodImageDisplay.sprite = GetOrderImage();
            foodImageDisplay.preserveAspect = true;
            foodImageDisplay.gameObject.SetActive(foodImageDisplay.sprite != null);
            if (coffeeOrderBadge != null)
            {
                bool showCoffeeBadge = NormalizeOrderKey(requestedFood) == "burgercoffee" && coffeeImage != null;
                coffeeOrderBadge.sprite = coffeeImage;
                coffeeOrderBadge.gameObject.SetActive(showCoffeeBadge);
            }
        }
        if (timerSlider != null)
        {
            timerSlider.minValue = 0f;
            timerSlider.maxValue = Mathf.Max(0.01f, orderWaitTime);
            timerSlider.value = timerSlider.maxValue;
            timerSlider.gameObject.SetActive(true);
        }
        if (ingredientsPopupCanvas != null)
            ingredientsPopupCanvas.SetActive(false);
        if (orderCanvasObject != null)
            orderCanvasObject.SetActive(true);

    }

    private void SetupOrderCardButton()
    {
        if (foodImageDisplay == null)
            return;

        orderCardButton = foodImageDisplay.GetComponent<Button>();
        if (orderCardButton == null)
            orderCardButton = foodImageDisplay.gameObject.AddComponent<Button>();

        orderCardButton.transition = Selectable.Transition.None;
        orderCardButton.targetGraphic = foodImageDisplay;
        orderCardButton.onClick.RemoveListener(OnOrderCardClicked);
        orderCardButton.onClick.AddListener(OnOrderCardClicked);

        Transform badgeTransform = foodImageDisplay.transform.Find("CoffeeOrderBadge");
        if (badgeTransform == null)
        {
            GameObject badgeObject = new GameObject("CoffeeOrderBadge", typeof(RectTransform),
                typeof(CanvasRenderer), typeof(Image));
            badgeTransform = badgeObject.transform;
            badgeTransform.SetParent(foodImageDisplay.transform, false);
        }

        RectTransform badgeRect = badgeTransform.GetComponent<RectTransform>();
        badgeRect.anchorMin = Vector2.one;
        badgeRect.anchorMax = Vector2.one;
        badgeRect.pivot = Vector2.one;
        badgeRect.anchoredPosition = new Vector2(-2f, -2f);
        badgeRect.sizeDelta = new Vector2(38f, 38f);
        coffeeOrderBadge = badgeTransform.GetComponent<Image>();
        coffeeOrderBadge.preserveAspect = true;
        coffeeOrderBadge.raycastTarget = false;
        coffeeOrderBadge.sprite = coffeeImage;
        coffeeOrderBadge.gameObject.SetActive(false);
    }

    private void OnOrderCardClicked()
    {
        PlayerOrderInteraction playerInteraction = player != null
            ? player.GetComponent<PlayerOrderInteraction>()
            : null;
        if (playerInteraction == null)
            playerInteraction = FindObjectOfType<PlayerOrderInteraction>();
        Interact(playerInteraction);
    }

    private Sprite GetOrderImage()
    {
        Sprite orderImage;
        switch (NormalizeOrderKey(requestedFood))
        {
            case "burgercoffee": orderImage = fullBurgerImage; break;
            case "coffee": orderImage = coffeeImage; break;
            case "beefburger": orderImage = beefBurgerImage; break;
            case "cheeseburger": orderImage = cheeseBurgerImage; break;
            case "burgerlettucetomato": orderImage = beefLettuceTomatoImage; break;
            default: orderImage = fullBurgerImage; break;
        }
        return orderImage != null ? orderImage : foodImage;
    }

    private void FinishOrder(bool success, PlayerOrderInteraction playerInteraction,
        bool containsBurntMeat = false, bool timedOut = false)
    {
        if (state == OrderState.Leaving)
            return;

        if (TutorialManager.IsTutorialActive)
            isTutorialCustomer = true;

        if (!success && animator != null)
            animator.SetTrigger("IsAngry");

        state = OrderState.Leaving;
        leavingWaitTimer = 0f;
        if (success)
        {
            bool isBurgerCoffeeOrder = NormalizeOrderKey(requestedFood) == "burgercoffee";
            int reward = isBurgerCoffeeOrder
                ? (dayThreeBurgerDelivered ? 25 : 0) + (dayThreeCoffeeDelivered ? 10 : 0)
                : GetRewardForCurrentOrder();
            if (playerInteraction != null)
                playerInteraction.AddMoney(reward);
            if (TimeController.Instance != null)
                TimeController.Instance.RegisterEarnings(reward);
            TutorialManager.NotifyFoodDelivered();
        }
        else if (NormalizeOrderKey(requestedFood) == "burgercoffee")
        {
            // Each correctly delivered part is still paid when the other part
            // is wrong or burnt; the overall order review remains a failure.
            int partialReward = (dayThreeBurgerDelivered ? 25 : 0) + (dayThreeCoffeeDelivered ? 10 : 0);
            if (partialReward > 0)
            {
                if (playerInteraction != null)
                    playerInteraction.AddMoney(partialReward);
                if (TimeController.Instance != null)
                    TimeController.Instance.RegisterEarnings(partialReward);
            }
        }

        ShowAutomaticReview(success, containsBurntMeat, timedOut);

        if (timerSlider != null)
            timerSlider.gameObject.SetActive(false);
        if (ingredientsPopupCanvas != null)
            ingredientsPopupCanvas.SetActive(false);
        if (orderCanvasObject != null)
            Invoke(nameof(HideOrderDisplay), 4.5f);

        if (agent != null && agent.enabled && agent.isOnNavMesh)
        {
            Vector3 destination = exitPoint != null ? exitPoint.position : spawnPosition;
            agent.SetDestination(destination);
            StartWalking();
        }
        // Update handles departure even when the agent is unavailable so the
        // next customer still arrives instead of leaving a delayed Destroy queued.
    }

    private int GetRewardForCurrentOrder()
    {
        switch (NormalizeOrderKey(requestedFood))
        {
            case "burgercoffee": return 0;
            case "beefburger": return 10;
            case "cheeseburger": return 15;
            case "burgerlettucetomato": return 18;
            case "burger": return 25;
            default: return Mathf.Max(0, rewardMoney);
        }
    }

    public void LeaveForClosing()
    {
        HideOrderDisplay();
        DismissReviewPopup();
        if (timerSlider != null)
            timerSlider.gameObject.SetActive(false);
        // A guest already leaving has settled their order. Keep that visit counted.
        if (state == OrderState.Leaving)
            return;

        dismissedAtClosing = true;
        usingDirectWalkFallback = false;
        state = OrderState.Leaving;
        leavingWaitTimer = 0f;
        if (agent != null && agent.enabled && agent.isOnNavMesh)
        {
            agent.isStopped = false;
            agent.SetDestination(exitPoint != null ? exitPoint.position : spawnPosition);
            StartWalking();
        }
    }

    public void PauseForNextDay()
    {
        pausedForNextDay = true;
        HideOrderDisplay();
        if (agent != null && agent.enabled && agent.isOnNavMesh)
        {
            agent.ResetPath();
            agent.isStopped = true;
        }
    }

    public void DismissReviewPopup()
    {
        if (reviewPopup == null)
            return;
        Destroy(reviewPopup);
        reviewPopup = null;
    }

    public void PrepareAsNextGuest(int guestIndex)
    {
        string[] names = { "Linh", "An", "Minh", "Mai", "Nam", "Vy" };
        customerDisplayName = names[Mathf.Abs(guestIndex) % names.Length];
        int day = TimeController.Instance != null ? TimeController.Instance.NightNumber : 1;
        if (day == 2)
        {
            if (cachedDayTwoOrders == null || cachedDayTwoOrderNight != day)
                BuildDayTwoOrders(day);
            requestedFood = cachedDayTwoOrders[Mathf.Abs(guestIndex) % cachedDayTwoOrders.Length];
        }
        else if (day == 3)
        {
            requestedFood = "BurgerCoffee";
            orderWaitTime = Mathf.Max(dayThreeComboWaitTime, 30f);
        }
        else
        {
            string[] orders = { "BeefBurger", "CheeseBurger", "BurgerLettuceTomato", "Burger" };
            requestedFood = orders[Mathf.Abs(guestIndex) % orders.Length];
        }
        if (day != 3 && normalOrderWaitTime > 0f)
            orderWaitTime = normalOrderWaitTime;
        dayThreeBurgerDelivered = false;
        dayThreeCoffeeDelivered = false;
        isTutorialCustomer = false;
        pausedForNextDay = false;
        state = OrderState.WalkingToCounter;
        remainingWaitTime = 0f;
        usingDirectWalkFallback = false;
        ResolveOrderPoint();
        if (orderPoint != null)
        {
            Vector3 requestedSpawn = orderPoint.position - orderPoint.forward * 1.5f;
            if (NavMesh.SamplePosition(requestedSpawn, out NavMeshHit spawnHit, 10f, NavMesh.AllAreas))
                requestedSpawn = spawnHit.position;
            transform.position = requestedSpawn;
            spawnPosition = requestedSpawn;
        }
        if (orderCanvasObject != null)
            orderCanvasObject.SetActive(false);
    }

    private static void BuildDayTwoOrders(int day)
    {
        string[] burgerOrders = { "BeefBurger", "CheeseBurger", "BurgerLettuceTomato", "Burger" };
        cachedDayTwoOrders = new string[4];
        cachedDayTwoOrders[0] = "Coffee";
        for (int i = 1; i < cachedDayTwoOrders.Length; i++)
            cachedDayTwoOrders[i] = burgerOrders[Random.Range(0, burgerOrders.Length)];

        for (int i = cachedDayTwoOrders.Length - 1; i > 0; i--)
        {
            int swapIndex = Random.Range(0, i + 1);
            string temp = cachedDayTwoOrders[i];
            cachedDayTwoOrders[i] = cachedDayTwoOrders[swapIndex];
            cachedDayTwoOrders[swapIndex] = temp;
        }
        cachedDayTwoOrderNight = day;
    }

    public void StartNextGuest(int guestIndex)
    {
        dismissedAtClosing = false;
        pausedForNextDay = false;
        isTutorialCustomer = false;
        CancelInvoke(nameof(HideOrderDisplay));
        if (reviewPopup != null)
            Destroy(reviewPopup);
        reviewPopup = null;
        if (ingredientsPopupCanvas != null)
            ingredientsPopupCanvas.SetActive(false);
        if (orderCanvasObject != null)
            orderCanvasObject.SetActive(false);
        if (timerSlider != null)
            timerSlider.gameObject.SetActive(false);

        PrepareAsNextGuest(guestIndex);

        if (agent == null)
            agent = GetComponent<NavMeshAgent>();
        if (agent == null)
            agent = gameObject.AddComponent<NavMeshAgent>();
        if (agent != null && keepAgentFacingForward)
            agent.updateRotation = false;
        if (agent != null && agent.enabled)
        {
            if (!agent.isOnNavMesh)
            {
                if (NavMesh.SamplePosition(spawnPosition, out NavMeshHit hit, 10f, NavMesh.AllAreas))
                    agent.Warp(hit.position);
                else
                    transform.position = spawnPosition;
            }
            else
            {
                agent.Warp(spawnPosition);
            }
            agent.isStopped = false;
            if (orderPoint != null && agent.isOnNavMesh)
            {
                agent.SetDestination(orderPoint.position);
                StartWalking();
                if (!agent.pathPending && agent.pathStatus == NavMeshPathStatus.PathInvalid)
                    BeginDirectWalkFallback(orderPoint.position);
            }
            else if (orderPoint != null)
                BeginDirectWalkFallback(orderPoint.position);
            else
            {
                ArriveAtCounter();
            }
        }
        else
        {
            transform.position = spawnPosition;
            if (orderPoint != null)
                BeginDirectWalkFallback(orderPoint.position);
            else
                ArriveAtCounter();
        }
    }

    private void ResolveOrderPoint()
    {
        if (orderPoint == null)
        {
            GameObject orderPointObject = GameObject.Find("OrderPoint");
            if (orderPointObject != null)
                orderPoint = orderPointObject.transform;
        }
    }

    private void BeginDirectWalkFallback(Vector3 destination)
    {
        if (agent != null && agent.enabled)
        {
            if (agent.isOnNavMesh)
            {
                agent.ResetPath();
                agent.isStopped = true;
            }
            agent.enabled = false;
        }

        directWalkTarget = destination;
        directWalkTarget.y = transform.position.y;
        usingDirectWalkFallback = true;
        state = OrderState.WalkingToCounter;
        StartWalking();
        Debug.Log("Customer walking to order point without NavMesh: " + name, this);
    }

    private Vector3 directWalkTarget;

    private void UpdateDirectWalkFallback()
    {
        Vector3 current = transform.position;
        Vector3 target = directWalkTarget;
        target.y = current.y;
        transform.position = Vector3.MoveTowards(current, target, directWalkSpeed * Time.deltaTime);
        if ((transform.position - target).sqrMagnitude <= 0.04f)
        {
            usingDirectWalkFallback = false;
            ArriveAtCounter();
        }
    }

    private void ShowAutomaticReview(bool success, bool containsBurntMeat, bool timedOut)
    {
        bool isCombo = NormalizeOrderKey(requestedFood) == "burgercoffee";
        bool deliveredPartOfCombo = isCombo && (dayThreeBurgerDelivered || dayThreeCoffeeDelivered);
        int stars;
        if (success)
        {
            float waitRatio = normalOrderWaitTime > 0f
                ? Mathf.Clamp01(remainingWaitTime / normalOrderWaitTime)
                : 0f;
            stars = waitRatio >= 0.66f ? 5
                : waitRatio >= 0.33f ? 4
                : 3;
        }
        else
        {
            stars = containsBurntMeat ? 1
                : deliveredPartOfCombo ? 3
                : timedOut ? 1
                : 2;
        }

        string review;
        if (success)
        {
            if (stars == 5)
            {
                review = isCombo
                    ? "Phục vụ rất nhanh! Hamburger và cà phê đều hoàn hảo. Cảm ơn!"
                    : NormalizeOrderKey(requestedFood) == "coffee"
                        ? "Cà phê rất ngon và được phục vụ rất nhanh. Tuyệt vời!"
                        : "Món rất ngon và được phục vụ nhanh. Tôi sẽ quay lại!";
            }
            else if (stars == 4)
            {
                review = isCombo
                    ? "Hamburger và cà phê đúng yêu cầu. Tôi hài lòng!"
                    : "Món đúng yêu cầu, tôi hài lòng!";
            }
            else
            {
                review = "Món đúng yêu cầu, nhưng lần sau mong bạn phục vụ nhanh hơn.";
            }
        }
        else if (containsBurntMeat)
            review = "Thịt bị cháy nên món không đạt. Lần sau chú ý canh chảo nhé.";
        else if (deliveredPartOfCombo)
        {
            if (dayThreeCoffeeDelivered && !dayThreeBurgerDelivered)
                review = "Cà phê đúng món, nhưng hamburger chưa đúng. Tôi chỉ tính tiền cà phê nhé.";
            else if (dayThreeBurgerDelivered && !dayThreeCoffeeDelivered)
                review = "Hamburger đúng món, nhưng cà phê chưa xong. Tôi chỉ tính tiền hamburger nhé.";
            else
                review = "Một phần đơn hàng chưa đúng yêu cầu. Lần sau kiểm tra kỹ nhé.";
        }
        else if (timedOut)
            review = "Tôi đợi lâu nhưng món vẫn chưa xong. Lần sau nhanh hơn nhé.";
        else
            review = "Món này chưa đúng với đơn tôi gọi. Lần sau kiểm tra lại nhé.";

        if (orderText != null)
        {
            orderText.text = review;
            orderText.gameObject.SetActive(true);
        }

        ShowReviewPopup(stars, review);
    }

    private void ShowReviewPopup(int stars, string review)
    {
        if (reviewPopup != null)
            Destroy(reviewPopup);

        reviewPopup = new GameObject("AutomaticOrderReview", typeof(RectTransform),
            typeof(Canvas), typeof(CanvasScaler));
        Canvas canvas = reviewPopup.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 500;

        CanvasScaler scaler = reviewPopup.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;

        GameObject panel = new GameObject("ReviewPanel", typeof(RectTransform),
            typeof(CanvasRenderer), typeof(Image));
        panel.transform.SetParent(reviewPopup.transform, false);
        RectTransform panelRect = panel.GetComponent<RectTransform>();
        panelRect.anchorMin = new Vector2(0.5f, 0f);
        panelRect.anchorMax = new Vector2(0.5f, 0f);
        panelRect.pivot = new Vector2(0.5f, 0f);
        panelRect.anchoredPosition = new Vector2(0f, 115f);
        panelRect.sizeDelta = new Vector2(760f, 145f);
        panel.GetComponent<Image>().color = new Color(0.18f, 0.13f, 0.09f, 0.94f);

        GameObject starsRow = new GameObject("ReviewStars", typeof(RectTransform));
        starsRow.transform.SetParent(panel.transform, false);
        RectTransform starsRowRect = starsRow.GetComponent<RectTransform>();
        starsRowRect.anchorMin = new Vector2(0.5f, 1f);
        starsRowRect.anchorMax = new Vector2(0.5f, 1f);
        starsRowRect.pivot = new Vector2(0.5f, 1f);
        starsRowRect.anchoredPosition = new Vector2(0f, -12f);
        starsRowRect.sizeDelta = new Vector2(260f, 44f);

        for (int i = 0; i < 5; i++)
        {
            GameObject starObject = new GameObject("Star_" + (i + 1), typeof(RectTransform),
                typeof(CanvasRenderer), typeof(Image));
            starObject.transform.SetParent(starsRow.transform, false);
            RectTransform starRect = starObject.GetComponent<RectTransform>();
            starRect.anchorMin = new Vector2(0.5f, 0.5f);
            starRect.anchorMax = new Vector2(0.5f, 0.5f);
            starRect.pivot = new Vector2(0.5f, 0.5f);
            starRect.anchoredPosition = new Vector2((i - 2) * 48f, 0f);
            starRect.sizeDelta = new Vector2(38f, 38f);

            Image starImage = starObject.GetComponent<Image>();
            starImage.sprite = GetReviewStarSprite();
            starImage.color = i < stars
                ? new Color(1f, 0.72f, 0.12f, 1f)
                : new Color(0.42f, 0.36f, 0.28f, 1f);
            starImage.raycastTarget = false;
        }

        GameObject label = new GameObject("ReviewText", typeof(RectTransform),
            typeof(CanvasRenderer), typeof(TextMeshProUGUI));
        label.transform.SetParent(panel.transform, false);
        RectTransform labelRect = label.GetComponent<RectTransform>();
        labelRect.anchorMin = Vector2.zero;
        labelRect.anchorMax = new Vector2(1f, 0.72f);
        labelRect.offsetMin = new Vector2(20f, 4f);
        labelRect.offsetMax = new Vector2(-20f, 0f);

        TextMeshProUGUI text = label.GetComponent<TextMeshProUGUI>();
        text.font = TMP_Settings.defaultFontAsset;
        text.fontSize = 28f;
        text.alignment = TextAlignmentOptions.Center;
        text.color = new Color(1f, 0.94f, 0.78f);
        text.raycastTarget = false;
        text.text = review;

        Destroy(reviewPopup, 4.5f);
    }

    private static Sprite GetReviewStarSprite()
    {
        if (reviewStarSprite != null)
            return reviewStarSprite;

        const int textureSize = 64;
        const float center = 31.5f;
        Vector2[] points = new Vector2[10];
        for (int i = 0; i < points.Length; i++)
        {
            float angle = Mathf.Deg2Rad * (-90f + i * 36f);
            float radius = i % 2 == 0 ? 29f : 13f;
            points[i] = new Vector2(center + Mathf.Cos(angle) * radius,
                center + Mathf.Sin(angle) * radius);
        }

        Texture2D texture = new Texture2D(textureSize, textureSize, TextureFormat.RGBA32, false);
        texture.name = "CustomerReviewStarTexture";
        texture.filterMode = FilterMode.Bilinear;
        for (int y = 0; y < textureSize; y++)
        for (int x = 0; x < textureSize; x++)
        {
            bool inside = false;
            for (int i = 0, j = points.Length - 1; i < points.Length; j = i++)
            {
                bool crosses = (points[i].y > y) != (points[j].y > y) &&
                    x < (points[j].x - points[i].x) * (y - points[i].y) /
                    (points[j].y - points[i].y) + points[i].x;
                if (crosses)
                    inside = !inside;
            }
            texture.SetPixel(x, y, inside ? Color.white : Color.clear);
        }
        texture.Apply(false, true);
        reviewStarSprite = Sprite.Create(texture, new Rect(0f, 0f, textureSize, textureSize),
            new Vector2(0.5f, 0.5f), 64f);
        reviewStarSprite.name = "CustomerReviewStar";
        return reviewStarSprite;
    }

    private bool HasReachedDestination()
    {
        if (agent == null || !agent.enabled || !agent.isOnNavMesh)
            return true;

        if (agent.pathPending)
            return false;

        return agent.remainingDistance <= agent.stoppingDistance + 0.25f;
    }

    private void UpdateTimerUI()
    {
        if (timerSlider == null)
            return;

        timerSlider.value = remainingWaitTime;
        if (timerFillImage != null)
        {
            float progress = remainingWaitTime / Mathf.Max(0.01f, orderWaitTime);
            timerFillImage.color = progress > 0.5f ? Color.green :
                                   progress > 0.2f ? Color.yellow : Color.red;
        }
    }

    private void ToggleIngredientsPanel()
    {
        if (ingredientsPanel == null)
            CreateIngredientsPanel();

        if (ingredientsPopupCanvas == null)
            return;

        bool showIngredients = !ingredientsPopupCanvas.activeSelf;
        ingredientsPopupCanvas.SetActive(showIngredients);
        if (showIngredients)
            TutorialManager.NotifyOrderRecipeShown();
    }

    private void CreateIngredientsPanel()
    {
        if (orderCanvasObject == null)
            return;

        ingredientsPopupCanvas = new GameObject("IngredientsPopupCanvas", typeof(Canvas),
            typeof(CanvasScaler), typeof(GraphicRaycaster));
        Canvas popupCanvas = ingredientsPopupCanvas.GetComponent<Canvas>();
        popupCanvas.renderMode = RenderMode.ScreenSpaceOverlay;
        popupCanvas.sortingOrder = 300;

        CanvasScaler scaler = ingredientsPopupCanvas.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;

        ingredientsPanel = new GameObject("RequiredIngredients", typeof(RectTransform),
            typeof(CanvasRenderer), typeof(Image));
        ingredientsPanel.transform.SetParent(ingredientsPopupCanvas.transform, false);

        RectTransform panelRect = ingredientsPanel.GetComponent<RectTransform>();
        panelRect.anchorMin = new Vector2(0.5f, 0.5f);
        panelRect.anchorMax = new Vector2(0.5f, 0.5f);
        panelRect.pivot = new Vector2(0.5f, 0.5f);
        panelRect.anchoredPosition = Vector2.zero;
        panelRect.sizeDelta = new Vector2(760f, 560f);

        Image panelImage = ingredientsPanel.GetComponent<Image>();
        Transform orderFrame = orderCanvasObject.transform.Find("FramePanel");
        Image frameImage = orderFrame != null ? orderFrame.GetComponent<Image>() : null;
        if (frameImage != null)
            panelImage.sprite = frameImage.sprite;
        panelImage.color = Color.white;
        panelImage.raycastTarget = false;

        CreatePanelLabel("NGUY\u00CAN LI\u1EC6U C\u1EA6N", new Vector2(0f, 230f),
            new Vector2(600f, 54f), 38f, FontStyles.Bold);
        CreateIngredientGrid();
        CreatePanelLabel("Nh\u1EA5n X \u0111\u1EC3 \u0111\u00F3ng", new Vector2(0f, -250f),
            new Vector2(600f, 36f), 26f, FontStyles.Normal);

        ingredientsPopupCanvas.SetActive(false);
    }

    private void CreateIngredientGrid()
    {
        PlayerOrderInteraction playerInteraction = player != null
            ? player.GetComponent<PlayerOrderInteraction>()
            : null;
        if (playerInteraction == null)
            playerInteraction = FindObjectOfType<PlayerOrderInteraction>();

        const int previewLayer = 31;
        RenderTexture previewTexture = new RenderTexture(192, 192, 16, RenderTextureFormat.ARGB32);
        previewTexture.Create();

        GameObject cameraObject = new GameObject("IngredientPreviewCamera");
        Camera previewCamera = cameraObject.AddComponent<Camera>();
        previewCamera.enabled = false;
        previewCamera.clearFlags = CameraClearFlags.SolidColor;
        previewCamera.backgroundColor = new Color(0f, 0f, 0f, 0f);
        previewCamera.cullingMask = 1 << previewLayer;
        previewCamera.orthographic = true;
        previewCamera.orthographicSize = 0.55f;
        previewCamera.nearClipPlane = 0.05f;
        previewCamera.farClipPlane = 10f;
        previewCamera.targetTexture = previewTexture;
        previewCamera.transform.position = new Vector3(0f, 5000f, -2f);
        previewCamera.transform.rotation = Quaternion.identity;

        GameObject lightObject = new GameObject("IngredientPreviewLight");
        Light previewLight = lightObject.AddComponent<Light>();
        previewLight.type = LightType.Directional;
        previewLight.intensity = 1.3f;
        previewLight.cullingMask = 1 << previewLayer;
        lightObject.transform.rotation = Quaternion.Euler(35f, -30f, 0f);

        string[] requiredIngredients = GetRequiredIngredients();
        for (int i = 0; i < requiredIngredients.Length; i++)
        {
            int column = i % 3;
            int row = i / 3;
            float x = (column - 1) * 220f;
            float iconY = 130f - row * 145f;
            GameObject prefab = playerInteraction != null
                ? playerInteraction.GetIngredientDisplayPrefab(requiredIngredients[i])
                : null;
            Sprite icon = RenderIngredientIcon(requiredIngredients[i], prefab,
                previewCamera, previewTexture, previewLayer);

            GameObject iconObject = new GameObject("IngredientIcon_" + i, typeof(RectTransform),
                typeof(CanvasRenderer), typeof(Image));
            iconObject.transform.SetParent(ingredientsPanel.transform, false);
            RectTransform iconRect = iconObject.GetComponent<RectTransform>();
            iconRect.anchorMin = new Vector2(0.5f, 0.5f);
            iconRect.anchorMax = new Vector2(0.5f, 0.5f);
            iconRect.anchoredPosition = new Vector2(x - 45f, iconY);
            iconRect.sizeDelta = new Vector2(126f, 126f);
            Image iconImage = iconObject.GetComponent<Image>();
            iconImage.sprite = icon;
            iconImage.preserveAspect = true;
            iconImage.raycastTarget = false;

            CreatePanelLabel("x1", new Vector2(x + 82f, iconY),
                new Vector2(68f, 42f), 30f, FontStyles.Bold);
        }

        Destroy(cameraObject);
        Destroy(lightObject);
        previewTexture.Release();
        Destroy(previewTexture);
    }

    private Sprite RenderIngredientIcon(string ingredient, GameObject prefab, Camera previewCamera,
        RenderTexture target, int layer)
    {
        if (prefab == null)
            return null;

        Vector3 previewCenter = new Vector3(0f, 5000f, 0f);
        GameObject preview = Instantiate(prefab, previewCenter, Quaternion.Euler(18f, 25f, 0f));
        SetLayerRecursively(preview.transform, layer);
        foreach (Collider itemCollider in preview.GetComponentsInChildren<Collider>(true))
            itemCollider.enabled = false;
        foreach (Rigidbody itemBody in preview.GetComponentsInChildren<Rigidbody>(true))
        {
            itemBody.useGravity = false;
            itemBody.isKinematic = true;
        }
        if (ingredient == "CookedMeat")
        {
            foreach (Renderer renderer in preview.GetComponentsInChildren<Renderer>(true))
                renderer.material.color = new Color(0.42f, 0.19f, 0.06f);
        }

        Bounds bounds = GetPreviewBounds(preview.transform);
        float largestDimension = Mathf.Max(bounds.size.x, bounds.size.y, bounds.size.z);
        if (largestDimension > 0.001f)
            preview.transform.localScale *= 0.9f / largestDimension;

        bounds = GetPreviewBounds(preview.transform);
        preview.transform.position += previewCenter - bounds.center;
        previewCamera.targetTexture = target;
        previewCamera.Render();

        RenderTexture previousTarget = RenderTexture.active;
        RenderTexture.active = target;
        Texture2D texture = new Texture2D(target.width, target.height, TextureFormat.RGBA32, false);
        texture.ReadPixels(new Rect(0f, 0f, target.width, target.height), 0, 0);
        texture.Apply();
        RenderTexture.active = previousTarget;
        preview.SetActive(false);
        Destroy(preview);

        Sprite sprite = Sprite.Create(texture, new Rect(0f, 0f, texture.width, texture.height),
            new Vector2(0.5f, 0.5f), 100f);
        generatedIngredientIcons.Add(sprite);
        return sprite;
    }

    private void CreatePanelLabel(string text, Vector2 position, Vector2 size,
        float fontSize, FontStyles fontStyle)
    {
        GameObject labelObject = new GameObject("PanelLabel", typeof(RectTransform),
            typeof(CanvasRenderer), typeof(TextMeshProUGUI));
        labelObject.transform.SetParent(ingredientsPanel.transform, false);
        RectTransform labelRect = labelObject.GetComponent<RectTransform>();
        labelRect.anchorMin = new Vector2(0.5f, 0.5f);
        labelRect.anchorMax = new Vector2(0.5f, 0.5f);
        labelRect.anchoredPosition = position;
        labelRect.sizeDelta = size;

        TextMeshProUGUI label = labelObject.GetComponent<TextMeshProUGUI>();
        label.text = text;
        label.fontSize = fontSize;
        label.fontStyle = fontStyle;
        label.color = new Color(0.22f, 0.15f, 0.09f, 1f);
        label.alignment = TextAlignmentOptions.Center;
        label.raycastTarget = false;
    }

    private static Bounds GetPreviewBounds(Transform root)
    {
        Renderer[] allRenderers = root.GetComponentsInChildren<Renderer>(true);
        List<Renderer> renderers = new List<Renderer>();
        foreach (Renderer renderer in allRenderers)
        {
            if (renderer != null && renderer.enabled && renderer.gameObject.activeInHierarchy)
                renderers.Add(renderer);
        }
        if (renderers.Count == 0)
            return new Bounds(root.position, Vector3.one * 0.5f);

        Bounds bounds = renderers[0].bounds;
        for (int i = 1; i < renderers.Count; i++)
            bounds.Encapsulate(renderers[i].bounds);
        return bounds;
    }

    private static void SetLayerRecursively(Transform root, int layer)
    {
        root.gameObject.layer = layer;
        foreach (Transform child in root)
            SetLayerRecursively(child, layer);
    }

    private void OnDestroy()
    {
        foreach (Sprite icon in generatedIngredientIcons)
        {
            if (icon == null)
                continue;
            Texture2D texture = icon.texture;
            Destroy(icon);
            if (texture != null)
                Destroy(texture);
        }
    }

    private bool TryGetCharacterBounds(out Bounds bounds)
    {
        Renderer[] renderers = GetComponentsInChildren<Renderer>();
        bool foundRenderer = false;
        bounds = new Bounds(transform.position, Vector3.zero);

        foreach (Renderer childRenderer in renderers)
        {
            if (!foundRenderer)
            {
                bounds = childRenderer.bounds;
                foundRenderer = true;
            }
            else
            {
                bounds.Encapsulate(childRenderer.bounds);
            }
        }

        return foundRenderer;
    }

    private void HideOrderDisplay()
    {
        if (ingredientsPopupCanvas != null)
            ingredientsPopupCanvas.SetActive(false);
        if (orderCanvasObject != null)
            orderCanvasObject.SetActive(false);
    }

    private static string NormalizeFoodName(string foodName)
    {
        if (string.IsNullOrWhiteSpace(foodName))
            return string.Empty;

        string normalized = foodName.Trim();
        if (normalized.StartsWith("food_", System.StringComparison.OrdinalIgnoreCase))
            normalized = normalized.Substring(5);
        return normalized.Replace("_", " ").Trim();
    }

    private void StartWalking()
    {
        if (animator != null)
            animator.SetBool("IsWalking", true);
    }

    private void StopAndWait()
    {
        if (animator != null)
            animator.SetBool("IsWalking", false);
    }

    private void LateUpdate()
    {
        if (orderPoint != null && (state == OrderState.WaitingForAcceptance || state == OrderState.Preparing))
        {
            // Face the shop independently of the last path segment and prefab root rotation.
            Vector3 facing = Vector3.ProjectOnPlane(orderPoint.forward, Vector3.up);
            if (facing.sqrMagnitude > 0.0001f)
            {
                Transform appearance = animator != null ? animator.transform : transform;
                appearance.rotation = Quaternion.LookRotation(facing, Vector3.up);
            }
        }

        if (Camera.main != null && orderCanvasObject != null && orderCanvasObject.activeSelf)
            orderCanvasObject.transform.rotation = Camera.main.transform.rotation;
    }

    private static string NormalizeOrderKey(string value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return "burger";

        return value.Replace(" ", string.Empty)
            .Replace("_", string.Empty)
            .Replace("-", string.Empty)
            .ToLowerInvariant();
    }
}
