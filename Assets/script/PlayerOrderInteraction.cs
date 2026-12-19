using System.Collections.Generic;
using System.Collections;
using TMPro;
using UnityEngine;

[RequireComponent(typeof(TutorialManager))]
public class PlayerOrderInteraction : MonoBehaviour
{
    [Header("Interaction")]
    [SerializeField] private Camera playerCamera;
    [SerializeField] private float foodPickupDistance = 3f;
    [SerializeField] private float stationLookDistance = 8f;
    [SerializeField] private float stationLookAngle = 35f;
    [SerializeField] private float stationUseDistance = 5.5f;
    [SerializeField] private float customerLookDistance = 10f;
    [SerializeField] private float customerLookAngle = 25f;

    [Header("Preparation animation (optional)")]
    [SerializeField] private Animator preparationAnimator;
    [SerializeField, Min(0.1f)] private float choppingDuration = 2.5f;
    [SerializeField, Min(0.1f)] private float meatCookDuration = 4f;
    [SerializeField, Min(0.1f)] private float meatBurnWindow = 6f;
    [SerializeField] private GameObject cartoonSmokeBurstPrefab;
    [SerializeField] private GameObject burntMeatFirePrefab;

    [Header("Restaurant Prefabs (giữ model gốc)")]
    [SerializeField] private GameObject bunCratePrefab;
    [SerializeField] private GameObject rawMeatPrefab;
    [SerializeField] private GameObject lettucePrefab;
    [SerializeField] private GameObject tomatoPrefab;
    [SerializeField] private GameObject onionPrefab;
    [SerializeField] private GameObject cheesePrefab;
    [SerializeField] private GameObject choppingLettucePrefab;
    [SerializeField] private GameObject choppingOnionPrefab;
    [SerializeField] private GameObject choppingCheesePrefab;
    [SerializeField] private GameObject choppedLettucePrefab;
    [SerializeField] private GameObject slicedTomatoPrefab;
    [SerializeField] private GameObject choppedOnionPrefab;
    [SerializeField] private GameObject choppedCheesePrefab;
    [SerializeField] private GameObject bunBottomPrefab;
    [SerializeField] private GameObject bunTopPrefab;
    [SerializeField] private GameObject assembledBurgerPrefab;
    [SerializeField] private GameObject packagedBurgerPrefab;
    [SerializeField] private GameObject servingTrayPrefab;
    [SerializeField] private GameObject trashBinPrefab;
    [SerializeField] private GameObject coffeeCupPrefab;
    [SerializeField, Min(0.1f)] private float coffeeBrewDuration = 3f;
    [SerializeField, Min(0.1f)] private float coffeeCupOutputScale = 1.6f;

    [Header("Audio Clips")]
    [SerializeField] private AudioClip backgroundMusicClip;
    [SerializeField] private AudioClip choppingSoundClip;
    [SerializeField] private AudioClip fryingLoopClip;
    [SerializeField] private AudioClip coffeeBrewingLoopClip;

    [Header("Audio Sources (created automatically if empty)")]
    [SerializeField] private AudioSource backgroundMusicSource;
    [SerializeField] private AudioSource effectsSource;
    [SerializeField] private AudioSource fryingAudioSource;
    [SerializeField] private AudioSource coffeeAudioSource;

    [Header("Money")]
    [SerializeField] private int startingMoney;
    [SerializeField] private TMP_Text moneyText;

    private readonly HashSet<string> ingredients = new HashSet<string>();
    private readonly HashSet<string> ingredientsOnCuttingBoard = new HashSet<string>();
    private readonly Dictionary<string, GameObject> ingredientVisuals = new Dictionary<string, GameObject>();
    private string carriedFood;
    private GameObject carriedVisual;
    private string carriedIngredient;
    private GameObject carriedIngredientVisual;
    private Vector3 carriedIngredientOriginalScale;
    private Transform assemblyTable;
    private Transform cuttingBoard;
    private Transform coffeeMachine;
    private Transform coffeeServingSurface;
    private Transform preparationModelRoot;
    private CustomerAI activeOrder;
    private bool lastDeliveredFoodContainsBurntMeat;
    private PlayerEconomy economy;
    private bool meatOnPan;
    private bool meatCooked;
    private bool meatBurnt;
    private bool isChopping;
    private bool isBrewingCoffee;
    private float meatCookTimer;
    private float meatBurnTimer;
    private GameObject panMeatVisual;
    private Renderer panMeatRenderer;
    private CookingStation activePanStation;
    private float smokeBurstTimer;
    private string actionMessage;
    private float actionMessageUntil;

    public bool HasFood => !string.IsNullOrEmpty(carriedFood);
    public bool IsFoodReady => HasFood;
    public int Money => economy != null ? economy.Money : startingMoney;
    public bool LastDeliveredFoodContainsBurntMeat => lastDeliveredFoodContainsBurntMeat;

    private void Start()
    {
        if (playerCamera == null)
            playerCamera = Camera.main;
        if (moneyText == null)
        {
            foreach (TMP_Text candidate in FindObjectsOfType<TMP_Text>(true))
            {
                if (string.Equals(candidate.gameObject.name, "moneyText", System.StringComparison.OrdinalIgnoreCase))
                {
                    moneyText = candidate;
                    break;
                }
            }
        }
        FindPreparationAnimator();
        ConfigureAudioSources();
        economy = PlayerEconomy.Instance;
        if (economy == null)
        {
            economy = gameObject.AddComponent<PlayerEconomy>();
            economy.InitializeMoney(startingMoney);
        }
        economy.Changed += UpdateMoneyText;
        UpdateMoneyText();
        ConfigureCookingStations();
        if (GetComponent<TutorialManager>() == null)
            gameObject.AddComponent<TutorialManager>();

    }

    private void OnDestroy()
    {
        if (economy != null)
            economy.Changed -= UpdateMoneyText;
        SoundSettings.UnregisterMusicSource(backgroundMusicSource);
        StopLoop(fryingAudioSource);
        StopLoop(coffeeAudioSource);
    }

    private void ConfigureAudioSources()
    {
        backgroundMusicSource = EnsureAudioSource(backgroundMusicSource, "BackgroundMusicSource");
        effectsSource = EnsureAudioSource(effectsSource, "EffectsSource");
        fryingAudioSource = EnsureAudioSource(fryingAudioSource, "FryingAudioSource");
        coffeeAudioSource = EnsureAudioSource(coffeeAudioSource, "CoffeeAudioSource");

        backgroundMusicSource.clip = backgroundMusicClip;
        backgroundMusicSource.loop = true;
        SoundSettings.RegisterMusicSource(backgroundMusicSource);
        ApplySoundSettings();
        effectsSource.loop = false;
        fryingAudioSource.loop = true;
        coffeeAudioSource.loop = true;
        if (backgroundMusicClip != null && !backgroundMusicSource.isPlaying)
            backgroundMusicSource.Play();
    }

    public void ApplySoundSettings()
    {
        backgroundMusicSource.volume = SoundSettings.Music;
        effectsSource.volume = fryingAudioSource.volume = coffeeAudioSource.volume = SoundSettings.Effects;
    }

    private AudioSource EnsureAudioSource(AudioSource source, string sourceName)
    {
        if (source == null)
        {
            Transform child = transform.Find(sourceName);
            GameObject sourceObject = child != null ? child.gameObject : new GameObject(sourceName);
            if (child == null)
                sourceObject.transform.SetParent(transform, false);
            source = sourceObject.GetComponent<AudioSource>();
            if (source == null)
                source = sourceObject.AddComponent<AudioSource>();
        }

        source.playOnAwake = false;
        source.spatialBlend = 0f;
        source.dopplerLevel = 0f;
        return source;
    }

    private static void PlayLoop(AudioSource source, AudioClip clip)
    {
        if (source == null || clip == null)
            return;
        if (source.isPlaying && source.clip == clip)
            return;
        source.Stop();
        source.clip = clip;
        source.loop = true;
        source.Play();
    }

    private static void StopLoop(AudioSource source)
    {
        if (source != null && source.isPlaying)
            source.Stop();
    }

    public void SetBackgroundMusicPlaying(bool shouldPlay)
    {
        if (backgroundMusicSource == null || backgroundMusicClip == null)
            return;

        if (shouldPlay)
        {
            if (!backgroundMusicSource.isPlaying)
                backgroundMusicSource.Play();
        }
        else if (backgroundMusicSource.isPlaying)
        {
            backgroundMusicSource.Stop();
        }
    }

    private void ConfigureCookingStations()
    {
        GameObject fridge = GameObject.Find("fridge_A_decorated");
        if (fridge != null)
        {
            GetOrAddStation(fridge, CookingStation.StationType.Fridge);
            FridgeInteraction fridgeInteraction = fridge.GetComponent<FridgeInteraction>();
            if (fridgeInteraction == null)
                fridgeInteraction = fridge.AddComponent<FridgeInteraction>();
            fridgeInteraction.Initialize(this, playerCamera, new string[]
            {
                "RawMeat", "Lettuce", "Tomato", "Onion", "Cheese", "BurgerBun"
            }, new GameObject[]
            {
                rawMeatPrefab, lettucePrefab, tomatoPrefab, onionPrefab, cheesePrefab, bunBottomPrefab
            });
        }
        ConfigureStation("pan_B", CookingStation.StationType.Pan);
        GameObject coffeeMachineObject = GameObject.Find("Cafe_Coffee_Machine_1");
        if (coffeeMachineObject != null)
        {
            coffeeMachine = coffeeMachineObject.transform;
            GetOrAddStation(coffeeMachineObject, CookingStation.StationType.CoffeeMachine);
            EnsureClickableSurfaceCollider(coffeeMachineObject);
        }
        coffeeServingSurface = GameObject.Find("crate_lid")?.transform;
        if (coffeeServingSurface == null)
            coffeeServingSurface = GameObject.Find("crate_lid (1)")?.transform;
        ConfigureTrashBin();

        // Use one assembly target only. Registering both duplicate crate lids as
        // stations lets the nearer lid steal clicks intended for crate_lid (1).
        GameObject assemblyLid = GameObject.Find("crate_lid (1)");
        if (assemblyLid == null)
            assemblyLid = GameObject.Find("crate_lid");

        if (assemblyLid != null)
        {
            assemblyTable = assemblyLid.transform;
            GetOrAddStation(assemblyLid, CookingStation.StationType.AssemblyTable);
            EnsureClickableSurfaceCollider(assemblyLid);
        }

        GameObject cuttingBoardObject = GameObject.Find("cuttingboard");
        if (cuttingBoardObject != null)
        {
            cuttingBoard = cuttingBoardObject.transform;
            GetOrAddStation(cuttingBoardObject, CookingStation.StationType.CuttingBoard);
        }

        GameObject bunCrate = GameObject.Find("crate_buns");
        if (bunCrate == null)
        {
            GameObject fridgeObject = GameObject.Find("fridge_A_decorated");
            GameObject stove = GameObject.Find("stove_multi");
            GameObject kitchenRoot = GameObject.Find("Kitchen");
            if (fridgeObject != null)
            {
                Transform placement = stove != null ? stove.transform : fridgeObject.transform;
                if (bunCratePrefab == null)
                    return;
                bunCrate = Instantiate(bunCratePrefab,
                    placement.position + placement.right * 1.45f,
                    placement.rotation);
                bunCrate.name = "crate_buns";
                if (kitchenRoot != null)
                    bunCrate.transform.SetParent(kitchenRoot.transform, true);
                GetOrAddStation(bunCrate, CookingStation.StationType.BunCrate);
            }
        }
        else
        {
            GetOrAddStation(bunCrate, CookingStation.StationType.BunCrate);
        }
    }

    private void ConfigureTrashBin()
    {
        // Prefer the waste bin already placed in the Kitchen scene.
        GameObject bin = GameObject.Find("waste bin_004");
        if (bin == null)
            bin = GameObject.Find("waste bin_003");
        if (bin == null && trashBinPrefab != null)
        {
            GameObject stove = GameObject.Find("stove_multi");
            GameObject kitchenRoot = GameObject.Find("Kitchen");
            Vector3 position = stove != null
                ? stove.transform.position - stove.transform.right * 1.6f
                : transform.position - transform.forward * 1.5f;
            bin = Instantiate(trashBinPrefab, position, Quaternion.identity);
            bin.name = "waste bin_004";
            if (kitchenRoot != null)
                bin.transform.SetParent(kitchenRoot.transform, true);

            // Place the bin on the floor at the chosen spot when the floor has a collider.
            Vector3 rayOrigin = position + Vector3.up * 3f;
            if (Physics.Raycast(rayOrigin, Vector3.down, out RaycastHit floorHit, 8f,
                    Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
            {
                Bounds binBounds = GetBounds(bin.transform);
                bin.transform.position += Vector3.up * (floorHit.point.y - binBounds.min.y);
            }
        }

        if (bin != null)
        {
            GetOrAddStation(bin, CookingStation.StationType.TrashBin);
            EnsureClickableSurfaceCollider(bin);
        }
    }

    private void FindPreparationAnimator()
    {
        if (preparationAnimator == null)
        {
            Animator[] animators = GetComponentsInChildren<Animator>(true);
            int cuttingState = Animator.StringToHash("Cutting Vegetables");
            foreach (Animator candidate in animators)
            {
                if (candidate.name.Contains("PFB_Chibi_Base") || candidate.HasState(0, cuttingState))
                {
                    preparationAnimator = candidate;
                    break;
                }
            }

            if (preparationAnimator == null && animators.Length > 0)
                preparationAnimator = animators[0];
        }

        if (preparationAnimator == null)
            return;

        preparationModelRoot = preparationAnimator.transform;
        while (preparationModelRoot.parent != null && preparationModelRoot.parent != transform)
            preparationModelRoot = preparationModelRoot.parent;

    }

    private static void ConfigureStation(string objectName, CookingStation.StationType type)
    {
        GameObject stationObject = GameObject.Find(objectName);
        if (stationObject != null)
            GetOrAddStation(stationObject, type);
    }

    private static void GetOrAddStation(GameObject target, CookingStation.StationType type)
    {
        CookingStation station = target.GetComponent<CookingStation>();
        if (station == null)
            station = target.AddComponent<CookingStation>();
        station.Configure(type);
    }

    private void Update()
    {
        UpdateMeatCooking();
        UpdateCartoonSmoke();
        // A modal story choice owns the pointer. Do not let a click outside
        // its buttons also interact with customers, doors, or stations.
        if (CursorUIState.IsUIOpen || FridgeUI.IsOpen || isChopping || TutorialManager.IsDialogueOpen)
            return;
        bool pressedInteract = Input.GetKeyDown(KeyCode.E);
        bool clicked = Input.GetMouseButtonDown(0);
        if (!pressedInteract && !clicked)
            return;

        // Ưu tiên shop trước nhặt đồ/đặt đồ để cùng một click không bị hành động khác lấy mất.
        if (clicked && ShopNpc.TryOpenShopAtCamera(playerCamera))
            return;

        // The machine has many small decorative parts; use its visible bounds
        // so E and mouse clicks also work when the center reticle is on a tray.
        if (TryInteractWithCoffeeMachine(pressedInteract, clicked))
            return;

        if (clicked && !HasFood && string.IsNullOrEmpty(carriedIngredient))
        {
            if (TryPickUpFood() || TryPickUpPlacedIngredient())
                return;
        }

        if (clicked)
        {
            CustomerAI clickedCustomer = FindClickedCustomer();
            if (clickedCustomer != null)
            {
                clickedCustomer.Interact(this);
                return;
            }
        }

        CookingStation station = clicked ? FindClickedStation() : null;
        if (station == null && (pressedInteract || clicked))
            station = FindLookedAtStation();
        if (station != null)
        {
            station.Interact(this);
            return;
        }

        if (clicked)
        {
            CustomerAI lookedAtCustomer = FindLookedAtCustomer();
            if (lookedAtCustomer != null)
            {
                lookedAtCustomer.Interact(this);
                return;
            }
        }

        if (clicked && !string.IsNullOrEmpty(carriedIngredient))
            ShowActionMessage("Nhắm vào mặt bàn, thớt hoặc chảo rồi click để thả nguyên liệu.", 2f);

        if (pressedInteract && !HasFood && TryPickUpFood())
            return;

        if (pressedInteract)
        {
            CustomerAI customer = FindLookedAtCustomer();
            if (customer != null)
                customer.Interact(this);
        }
    }

    public string ConsumeFood()
    {
        string food = carriedFood;
        FoodItem deliveredItem = carriedVisual != null ? carriedVisual.GetComponent<FoodItem>() : null;
        lastDeliveredFoodContainsBurntMeat = deliveredItem != null && deliveredItem.ContainsBurntMeat;
        carriedFood = null;
        if (carriedVisual != null)
            Destroy(carriedVisual);
        carriedVisual = null;
        activeOrder = null;
        return food;
    }

    public void AcceptOrder(CustomerAI customer)
    {
        activeOrder = customer;
    }

    public void AddMoney(int amount)
    {
        if (economy == null) economy = PlayerEconomy.Instance;
        if (economy != null && economy.TryAddMoney(Mathf.Max(0, amount)))
            Debug.Log("Tiền hiện có: " + economy.Money + "$", this);
    }

    public void InteractWithStation(CookingStation station)
    {
        if (!TutorialManager.CanUseStation(station.Type, carriedIngredient))
        {
            ShowActionMessage("Hãy làm theo hướng dẫn hiện trên màn hình trước nhé.", 2f);
            return;
        }

        switch (station.Type)
        {
            case CookingStation.StationType.Fridge:
                FridgeInteraction fridge = station.GetComponent<FridgeInteraction>();
                if (fridge != null)
                    fridge.OpenFridgeUI();
                break;
            case CookingStation.StationType.BunCrate:
                TakeBuns();
                break;
            case CookingStation.StationType.AssemblyTable:
                assemblyTable = station.transform;
                if (!string.IsNullOrEmpty(carriedIngredient))
                    PlaceCarriedIngredientOnTable();
                else
                    AssembleBurger();
                break;
            case CookingStation.StationType.CuttingBoard:
                if (!string.IsNullOrEmpty(carriedIngredient))
                    PlaceCarriedIngredientOnCuttingBoard();
                else if (!TryStartChopping())
                    ShowActionMessage("Lấy rau, cà chua, hành hoặc phô mai đặt lên thớt trước.", 2.5f);
                break;
            case CookingStation.StationType.Pan:
                UsePan(station);
                break;
            case CookingStation.StationType.CoffeeMachine:
                StartCoffeeBrew();
                break;
            case CookingStation.StationType.TrashBin:
                DiscardCarriedItem();
                break;
        }
    }

    private void StartCoffeeBrew()
    {
        if (!TutorialManager.CanUseStation(CookingStation.StationType.CoffeeMachine, carriedIngredient))
        {
            ShowActionMessage("Hãy hoàn thành hướng dẫn trước khi pha cà phê nhé.", 2f);
            return;
        }
        if (isBrewingCoffee)
        {
            ShowActionMessage("Máy đang pha cà phê, chờ một chút nhé.", 2f);
            return;
        }
        if (HasFood || !string.IsNullOrEmpty(carriedIngredient))
        {
            ShowActionMessage("Đặt món đang cầm xuống trước khi pha cà phê.", 2f);
            return;
        }
        if (coffeeCupPrefab == null || coffeeServingSurface == null)
        {
            ShowActionMessage("Chưa gán prefab ly cà phê hoặc bàn crate_lid.", 3f);
            return;
        }
        StartCoroutine(BrewCoffee());
        TutorialManager.NotifyCoffeeBrewingStarted();
    }

    private bool TryInteractWithCoffeeMachine(bool pressedInteract, bool clicked)
    {
        if (coffeeMachine == null || playerCamera == null || (!pressedInteract && !clicked) ||
            Vector3.Distance(transform.position, coffeeMachine.position) > stationUseDistance + 2f)
            return false;

        Vector2 pointerPosition = Cursor.lockState == CursorLockMode.Locked
            ? new Vector2(Screen.width * 0.5f, Screen.height * 0.5f)
            : Input.mousePosition;
        Renderer[] renderers = coffeeMachine.GetComponentsInChildren<Renderer>(true);
        foreach (Renderer itemRenderer in renderers)
        {
            if (itemRenderer == null || !itemRenderer.enabled)
                continue;

            Bounds bounds = itemRenderer.bounds;
            Vector3 center = bounds.center;
            Vector3 extents = bounds.extents;
            float minX = float.PositiveInfinity;
            float minY = float.PositiveInfinity;
            float maxX = float.NegativeInfinity;
            float maxY = float.NegativeInfinity;
            bool hasVisibleCorner = false;
            for (int x = -1; x <= 1; x += 2)
            for (int y = -1; y <= 1; y += 2)
            for (int z = -1; z <= 1; z += 2)
            {
                Vector3 corner = center + Vector3.Scale(extents, new Vector3(x, y, z));
                Vector3 screenPoint = playerCamera.WorldToScreenPoint(corner);
                if (screenPoint.z <= 0f)
                    continue;

                hasVisibleCorner = true;
                minX = Mathf.Min(minX, screenPoint.x);
                minY = Mathf.Min(minY, screenPoint.y);
                maxX = Mathf.Max(maxX, screenPoint.x);
                maxY = Mathf.Max(maxY, screenPoint.y);
            }

            if (hasVisibleCorner && pointerPosition.x >= minX - 12f && pointerPosition.x <= maxX + 12f &&
                pointerPosition.y >= minY - 12f && pointerPosition.y <= maxY + 12f)
            {
                StartCoffeeBrew();
                return true;
            }
        }
        return false;
    }

    private IEnumerator BrewCoffee()
    {
        isBrewingCoffee = true;
        PlayLoop(coffeeAudioSource, coffeeBrewingLoopClip);
        ShowActionMessage("Đang pha cà phê...", coffeeBrewDuration);
        float elapsed = 0f;
        while (elapsed < coffeeBrewDuration)
        {
            if (cartoonSmokeBurstPrefab != null && coffeeMachine != null)
                SpawnCartoonSmokeBurst(cartoonSmokeBurstPrefab, coffeeMachine, false, false, true);
            float wait = Mathf.Min(0.75f, coffeeBrewDuration - elapsed);
            yield return new WaitForSeconds(wait);
            elapsed += wait;
        }

        StopLoop(coffeeAudioSource);
        GameObject cup = InstantiatePrefab(coffeeCupPrefab);
        if (cup != null)
        {
            cup.transform.localScale *= coffeeCupOutputScale;
            cup = PlaceVisualOnSurface("Coffee", cup, coffeeServingSurface);
            FoodItem foodItem = cup.GetComponent<FoodItem>();
            if (foodItem == null)
                foodItem = cup.AddComponent<FoodItem>();
            foodItem.SetFoodName("Coffee");
            ShowActionMessage("Cà phê đã pha xong! Lấy ly trên crate_lid để giao khách.", 3f);
            TutorialManager.NotifyCoffeeReady();
        }
        isBrewingCoffee = false;
    }

    private void DiscardCarriedItem()
    {
        if (!string.IsNullOrEmpty(carriedIngredient))
        {
            ingredients.Remove(carriedIngredient);
            ingredientsOnCuttingBoard.Remove(carriedIngredient);
            if (carriedIngredientVisual != null)
                Destroy(carriedIngredientVisual);
            carriedIngredientVisual = null;
            carriedIngredient = null;
            ShowActionMessage("Đã vứt nguyên liệu vào thùng rác.", 2f);
            return;
        }

        if (HasFood)
        {
            if (carriedVisual != null)
                Destroy(carriedVisual);
            carriedVisual = null;
            carriedFood = null;
            ShowActionMessage("Đã vứt món ăn vào thùng rác.", 2f);
            return;
        }

        if (meatOnPan && panMeatVisual != null)
        {
            StopLoop(fryingAudioSource);
            Destroy(panMeatVisual);
            panMeatVisual = null;
            panMeatRenderer = null;
            activePanStation = null;
            meatOnPan = false;
            meatCooked = false;
            meatBurnt = false;
            ingredients.Remove("RawMeat");
            ingredients.Remove("CookedMeat");
            ingredients.Remove("BurntMeat");
            ShowActionMessage("Đã vứt miếng thịt trong chảo.", 2f);
            return;
        }

        ShowActionMessage("Hãy cầm món hoặc nguyên liệu muốn vứt trước.", 2f);
    }

    private CookingStation FindLookedAtStation()
    {
        if (playerCamera == null)
            return null;

        CookingStation best = null;
        float bestAngle = stationLookAngle;
        foreach (CookingStation station in FindObjectsOfType<CookingStation>())
        {
            if (station == null)
                continue;
            if (Vector3.Distance(transform.position, station.transform.position) > stationUseDistance)
                continue;
            Vector3 toStation = station.LookTarget - playerCamera.transform.position;
            float distance = toStation.magnitude;
            if (distance <= 0.01f || distance > stationLookDistance)
                continue;
            float angle = Vector3.Angle(playerCamera.transform.forward, toStation);
            if (angle <= bestAngle)
            {
                best = station;
                bestAngle = angle;
            }
        }
        return best;
    }

    private CookingStation FindClickedStation()
    {
        if (playerCamera == null)
            return null;

        Ray ray = Cursor.lockState == CursorLockMode.Locked
            ? new Ray(playerCamera.transform.position, playerCamera.transform.forward)
            : playerCamera.ScreenPointToRay(Input.mousePosition);
        RaycastHit[] hits = Physics.RaycastAll(ray, stationLookDistance, Physics.DefaultRaycastLayers,
            QueryTriggerInteraction.Ignore);
        System.Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));

        foreach (RaycastHit hit in hits)
        {
            CookingStation station = hit.collider.GetComponentInParent<CookingStation>();
            if (station != null && Vector3.Distance(transform.position, station.transform.position) <= stationUseDistance)
                return station;
        }

        return null;
    }

    private void TakeFridgeIngredient()
    {
        if (!string.IsNullOrEmpty(carriedIngredient) || HasFood)
        {
            ShowActionMessage("Place the ingredient you are carrying first.", 2f);
            return;
        }
        string[] fridgeItems = { "RawMeat", "Lettuce", "Tomato", "Onion", "Cheese" };
        foreach (string item in fridgeItems)
        {
            if (ingredients.Contains(item))
                continue;
            GameObject prefab = GetIngredientPrefab(item);
            if (prefab == null)
            {
                ShowActionMessage("Missing ingredient prefab: " + item, 2f);
                return;
            }
            ingredients.Add(item);
            PickUpIngredient(item, prefab);
            ShowActionMessage("Carry " + IngredientLabel(item) + " to the assembly table.", 2f);
            return;
        }
        ShowActionMessage("All fridge ingredients have been collected.", 2f);
    }

    public bool TryPickUpFridgeIngredient(string item, GameObject prefab)
    {
        if (!TutorialManager.CanTakeIngredient(item))
        {
            ShowActionMessage("Hãy lấy nguyên liệu đang được mũi tên chỉ dẫn trước.", 2f);
            return false;
        }

        if (string.IsNullOrEmpty(item) || prefab == null ||
            !string.IsNullOrEmpty(carriedIngredient) || HasFood || ingredients.Contains(item))
            return false;

        ingredients.Add(item);
        PickUpIngredient(item, prefab);
        if (item == "RawMeat")
            TutorialManager.NotifyRawMeatPickedUp();
        else
            TutorialManager.NotifyPrepIngredientPickedUp(item);
        ShowActionMessage("Đã lấy " + IngredientLabel(item) + ". Nhìn tới trạm rồi click chuột trái hoặc nhấn E để đặt.", 3f);
        return true;
    }

    public bool NeedsBunTop => ingredients.Contains("BunBottom") && !ingredients.Contains("BunTop");

    public bool TakeBuns()
    {
        if (!string.IsNullOrEmpty(carriedIngredient) || HasFood)
        {
            ShowActionMessage("Place the ingredient you are carrying first.", 2f);
            return false;
        }
        string bun = !ingredients.Contains("BunBottom") ? "BunBottom" :
                     !ingredients.Contains("BunTop") ? "BunTop" : null;
        if (bun == null)
        {
            ShowActionMessage("Both burger buns have been collected.", 2f);
            return false;
        }
        GameObject prefab = bun == "BunBottom" ? bunBottomPrefab : bunTopPrefab;
        if (prefab == null)
        {
            ShowActionMessage("Missing burger bun prefab: " + bun, 2f);
            return false;
        }
        // One purchased bun supplies both halves, including the last top at zero stock.
        if (bun == "BunBottom" && !PlayerEconomy.TryConsumeFridgeStock("shop_burger_bun"))
        {
            ShowActionMessage("Đã hết vỏ bánh. Hãy mua thêm ở cửa hàng.", 2f);
            return false;
        }
        ingredients.Add(bun);
        PickUpIngredient(bun, prefab);
        TutorialManager.NotifyBunPickedUp(bun);
        ShowActionMessage("Carry " + IngredientLabel(bun) + " to the assembly table.", 2f);
        return true;
    }

    private void UsePan(CookingStation station)
    {
        if (!meatOnPan)
        {
            if (carriedIngredient != "RawMeat" || carriedIngredientVisual == null)
            {
                ShowActionMessage("Take raw meat from the fridge first.", 2f);
                return;
            }
            ingredients.Remove("RawMeat");
            meatOnPan = true;
            meatCooked = false;
            meatBurnt = false;
            meatCookTimer = meatCookDuration;
            meatBurnTimer = meatBurnWindow;
            activePanStation = station;
            PlayLoop(fryingAudioSource, fryingLoopClip);
            panMeatVisual = carriedIngredientVisual;
            carriedIngredientVisual = null;
            carriedIngredient = null;
            panMeatVisual.transform.SetParent(null, true);
            panMeatVisual.transform.localScale = carriedIngredientOriginalScale;
            panMeatRenderer = panMeatVisual.GetComponentInChildren<Renderer>();
            MoveVisualToPan(panMeatVisual, station);
            ShowActionMessage("Frying meat: red is raw, brown is cooked, black is burnt.", 3f);
            return;
        }

        if (!meatCooked && !meatBurnt)
        {
            ShowActionMessage("The meat is still raw. Wait for it to turn brown.", 2f);
            return;
        }
        if (!string.IsNullOrEmpty(carriedIngredient) || HasFood)
        {
            ShowActionMessage("Place what you are carrying before taking the meat.", 2f);
            return;
        }

        meatOnPan = false;
        StopLoop(fryingAudioSource);
        if (meatBurnt)
        {
            ingredients.Add("BurntMeat");
            if (panMeatVisual != null)
            {
                carriedIngredientOriginalScale = panMeatVisual.transform.localScale;
                CarryExistingIngredient("BurntMeat", panMeatVisual);
                ShowActionMessage("Thịt bị cháy. Bạn vẫn có thể ráp và giao, nhưng khách sẽ đánh giá thấp.", 3f);
            }
            else
            {
                ShowActionMessage("Thịt bị cháy. Lấy thịt mới từ tủ lạnh.", 2f);
            }
        }
        else
        {
            ingredients.Add("CookedMeat");
            if (panMeatVisual != null)
            {
                carriedIngredientOriginalScale = panMeatVisual.transform.localScale;
                CarryExistingIngredient("CookedMeat", panMeatVisual);
            }
            ShowActionMessage("Thịt đã chín, click khung giữa để đặt.", 2f);
            TutorialManager.NotifyMeatTaken();
        }
        panMeatVisual = null;
        panMeatRenderer = null;
        activePanStation = null;
    }

    private void UpdateMeatCooking()
    {
        if (!meatOnPan)
            return;
        if (!meatCooked)
        {
            meatCookTimer -= Time.deltaTime;
            if (meatCookTimer <= 0f)
            {
                meatCooked = true;
                SetPanMeatColor(new Color(0.42f, 0.19f, 0.06f));
                ShowActionMessage("Thịt đã chín màu nâu! Nhấn E lấy khỏi chảo.", 3f);
            }
        }
        else if (!meatBurnt)
        {
            meatBurnTimer -= Time.deltaTime;
            if (meatBurnTimer <= 0f)
            {
                meatBurnt = true;
                SetPanMeatColor(new Color(0.06f, 0.045f, 0.035f));
                ShowActionMessage("Thịt cháy đen! Nhấn E lấy khỏi chảo.", 3f);
            }
        }
    }

    private void UpdateCartoonSmoke()
    {
        GameObject activeEffectPrefab = null;
        Transform activeSurface = null;
        bool isBurntFire = false;

        if (isChopping)
        {
            activeEffectPrefab = cartoonSmokeBurstPrefab;
            activeSurface = cuttingBoard;
        }
        else if (meatOnPan && meatBurnt && activePanStation != null)
        {
            activeEffectPrefab = burntMeatFirePrefab;
            activeSurface = activePanStation.transform;
            isBurntFire = true;
        }

        if (activeEffectPrefab == null || activeSurface == null)
        {
            smokeBurstTimer = 0f;
            return;
        }

        smokeBurstTimer -= Time.deltaTime;
        if (smokeBurstTimer > 0f)
            return;

        smokeBurstTimer = isChopping ? 0.9f : 0.8f;
        SpawnCartoonSmokeBurst(activeEffectPrefab, activeSurface,
            isChopping, isBurntFire);
    }

    private void SpawnCartoonSmokeBurst(GameObject smokePrefab, Transform surface,
        bool isCuttingBoard, bool isBurntFire, bool isCoffeeMachine = false)
    {
        Bounds bounds = isCuttingBoard || isCoffeeMachine ? GetBounds(surface) : GetPanBounds(surface);
        Vector3 center = new Vector3(bounds.center.x, bounds.max.y + 0.08f, bounds.center.z);
        if (isCoffeeMachine)
        {
            center.y = bounds.center.y;
            Vector3 towardCamera = playerCamera != null
                ? playerCamera.transform.position - center
                : -surface.forward;
            towardCamera.y = 0f;
            if (towardCamera.sqrMagnitude > 0.001f)
                center += towardCamera.normalized * 0.45f;
        }
        float radiusX = isCuttingBoard || isCoffeeMachine ? Mathf.Min(bounds.extents.x * 0.35f, 0.4f) : 0.22f;
        float radiusZ = isCuttingBoard || isCoffeeMachine ? Mathf.Min(bounds.extents.z * 0.35f, 0.3f) : 0.22f;

        int burstCount = isCoffeeMachine ? 1 : 2;
        for (int i = 0; i < burstCount; i++)
        {
            float side = i == 0 ? -1f : 1f;
            Vector3 position = isCoffeeMachine
                ? center
                : center + new Vector3(
                    side * Random.Range(radiusX * 0.55f, radiusX),
                    Random.Range(0f, 0.08f),
                    Random.Range(-radiusZ, radiusZ));
            GameObject burst = Instantiate(smokePrefab, position,
                Quaternion.Euler(0f, Random.Range(0f, 360f), 0f));
            burst.name = isBurntFire ? "BurntMeatFire" : isCoffeeMachine ? "CoffeeCartoonSteam" : "CartoonSmokeBurst";
            burst.transform.localScale *= isBurntFire ? 0.38f : isCoffeeMachine ? 0.24f : 0.32f;

            float lifetime = 0.8f;
            ParticleSystem[] particleSystems = burst.GetComponentsInChildren<ParticleSystem>(true);
            foreach (ParticleSystem particleSystem in particleSystems)
            {
                ParticleSystem.MainModule main = particleSystem.main;
                main.loop = false;
                lifetime = Mathf.Max(lifetime, main.duration + main.startLifetime.constantMax);
                particleSystem.Play(true);
            }
            Destroy(burst, lifetime + 0.25f);
        }
    }

    private static Bounds GetPanBounds(Transform pan)
    {
        Bounds bounds = GetBounds(pan);
        Renderer[] renderers = pan.GetComponentsInChildren<Renderer>(true);
        float largestRoundPart = 0f;
        foreach (Renderer candidate in renderers)
        {
            if (candidate == null || !candidate.enabled)
                continue;

            Bounds candidateBounds = candidate.bounds;
            float wide = Mathf.Max(candidateBounds.size.x, candidateBounds.size.z);
            float narrow = Mathf.Min(candidateBounds.size.x, candidateBounds.size.z);
            if (wide > 0.001f && narrow / wide >= 0.72f && narrow > largestRoundPart)
            {
                largestRoundPart = narrow;
                bounds = candidateBounds;
            }
        }
        return bounds;
    }

    private void MoveVisualToPan(GameObject meatVisual, CookingStation station)
    {
        meatVisual.transform.SetParent(null, true);
        Bounds panBounds = GetBounds(station.transform);
        Vector3 panCenter = station.transform.position;
        Renderer[] panParts = station.GetComponentsInChildren<Renderer>(true);
        float largestRoundPart = 0f;
        foreach (Renderer panPart in panParts)
        {
            if (panPart == null || !panPart.enabled)
                continue;

            Bounds partBounds = panPart.bounds;
            float wide = Mathf.Max(partBounds.size.x, partBounds.size.z);
            float narrow = Mathf.Min(partBounds.size.x, partBounds.size.z);
            if (wide <= 0.001f)
                continue;

            float roundness = narrow / wide;
            if (roundness >= 0.72f && narrow > largestRoundPart)
            {
                largestRoundPart = narrow;
                panBounds = partBounds;
            }
        }

        meatVisual.transform.rotation = Quaternion.Euler(0f, station.transform.eulerAngles.y, 0f);
        Bounds rawMeatBounds = GetBounds(meatVisual.transform);
        // Leave room for the inner rim so the patty sits inside the pan instead of above it.
        float panDiameter = Mathf.Min(panBounds.size.x, panBounds.size.z) * 0.62f;
        float meatDiameter = Mathf.Max(rawMeatBounds.size.x, rawMeatBounds.size.z);
        if (meatDiameter > 0.001f && panDiameter > 0f)
        {
            float fitScale = panDiameter / meatDiameter;
            meatVisual.transform.localScale *= fitScale;
        }

        Vector3 surface = panCenter;
        surface.y = panBounds.min.y + panBounds.size.y * 0.08f;
        meatVisual.transform.position = surface;
        Bounds meatBounds = GetBounds(meatVisual.transform);
        meatVisual.transform.position += new Vector3(
            panCenter.x - meatBounds.center.x,
            surface.y - meatBounds.min.y + 0.005f,
            panCenter.z - meatBounds.center.z);
        SetPanMeatColor(new Color(0.72f, 0.08f, 0.06f));
    }

    private void PickUpIngredient(string item, GameObject prefab)
    {
        carriedIngredient = item;
        carriedIngredientVisual = InstantiatePrefab(prefab);
        if (carriedIngredientVisual == null)
        {
            carriedIngredient = null;
            return;
        }
        carriedIngredientVisual.name = item + "_Carried";
        carriedIngredientOriginalScale = carriedIngredientVisual.transform.localScale;
        foreach (Collider itemCollider in carriedIngredientVisual.GetComponentsInChildren<Collider>())
            itemCollider.enabled = false;
        foreach (Rigidbody itemBody in carriedIngredientVisual.GetComponentsInChildren<Rigidbody>())
        {
            itemBody.useGravity = false;
            itemBody.detectCollisions = false;
            itemBody.isKinematic = true;
        }
        if (playerCamera != null)
        {
            carriedIngredientVisual.transform.SetParent(playerCamera.transform, false);
            carriedIngredientVisual.transform.localPosition = new Vector3(0.4f, -0.3f, 1.15f);
            carriedIngredientVisual.transform.localRotation = Quaternion.identity;
            Bounds heldBounds = GetBounds(carriedIngredientVisual.transform);
            float largestDimension = Mathf.Max(heldBounds.size.x, heldBounds.size.y, heldBounds.size.z);
            if (largestDimension > 0.35f)
                carriedIngredientVisual.transform.localScale *= 0.35f / largestDimension;
        }
    }

    private void CarryExistingIngredient(string item, GameObject visual)
    {
        if (visual == null || playerCamera == null)
            return;

        carriedIngredient = item;
        carriedIngredientVisual = visual;
        visual.transform.SetParent(playerCamera.transform, false);
        visual.transform.localPosition = new Vector3(0.4f, -0.3f, 1.15f);
        visual.transform.localRotation = Quaternion.identity;
        foreach (Collider itemCollider in visual.GetComponentsInChildren<Collider>(true))
            itemCollider.enabled = false;
    }

    private void PlaceCarriedIngredientOnTable()
    {
        if (assemblyTable == null)
        {
            ShowActionMessage("Assembly table not found.", 2f);
            return;
        }
        if (carriedIngredientVisual != null)
        {
            carriedIngredientVisual.transform.SetParent(null, true);
            carriedIngredientVisual.transform.localScale = carriedIngredientOriginalScale;
        }
        if (carriedIngredientVisual != null)
            ingredientVisuals[carriedIngredient] = PlaceVisualOnSurface(carriedIngredient, carriedIngredientVisual, assemblyTable);
        ingredients.Add(carriedIngredient);
        ArrangeBurgerLayersOnLid();
        TutorialManager.NotifyIngredientPlacedOnTable(carriedIngredient);
        ShowActionMessage("Đã đặt " + IngredientLabel(carriedIngredient) + " lên nắp thùng để ráp burger.", 2f);
        carriedIngredient = null;
        carriedIngredientVisual = null;
    }

    private void PlaceCarriedIngredientOnCuttingBoard()
    {
        if (!IsChoppableIngredient(carriedIngredient))
        {
            ShowActionMessage("Thớt dùng để thái rau, cà chua, hành và phô mai.", 2f);
            return;
        }
        if (cuttingBoard == null)
        {
            ShowActionMessage("Không tìm thấy thớt trong Kitchen.", 2f);
            return;
        }

        string item = carriedIngredient;
        if (carriedIngredientVisual != null)
        {
            carriedIngredientVisual.transform.SetParent(null, true);
            carriedIngredientVisual.transform.localScale = carriedIngredientOriginalScale;
            ingredientVisuals[item] = PlaceVisualOnSurface(item, carriedIngredientVisual, cuttingBoard);
        }
        ingredientsOnCuttingBoard.Add(item);
        ingredients.Add(item);
        TutorialManager.NotifyToppingPlacedOnBoard(item);
        ShowActionMessage("Đặt " + IngredientLabel(item) + " lên thớt. Nhấn E để dùng dao thái.", 2.5f);
        carriedIngredient = null;
        carriedIngredientVisual = null;
    }

    private bool TryStartChopping()
    {
        string[] rawIngredients = { "Lettuce", "Tomato", "Onion", "Cheese" };
        foreach (string rawItem in rawIngredients)
        {
            if (!ingredientsOnCuttingBoard.Contains(rawItem))
                continue;

            StartCoroutine(ChopIngredient(rawItem));
            return true;
        }
        return false;
    }

    private System.Collections.IEnumerator ChopIngredient(string rawItem)
    {
        isChopping = true;
        string choppedItem = "Chopped" + rawItem;
        ShowActionMessage("Dang thai " + IngredientLabel(rawItem) + "...", choppingDuration);

        if (preparationAnimator == null)
            FindPreparationAnimator();

        PlayerMovement movement = GetComponent<PlayerMovement>();
        bool movementWasEnabled = movement != null && movement.enabled;
        bool canMovePreparationModel = preparationModelRoot != null &&
                                       preparationModelRoot != transform &&
                                       playerCamera != null &&
                                       !playerCamera.transform.IsChildOf(preparationModelRoot);
        Vector3 originalModelPosition = canMovePreparationModel
            ? preparationModelRoot.position
            : Vector3.zero;
        Quaternion originalModelRotation = canMovePreparationModel
            ? preparationModelRoot.rotation
            : Quaternion.identity;
        Renderer[] modelRenderers = preparationModelRoot != null
            ? preparationModelRoot.GetComponentsInChildren<Renderer>(true)
            : new Renderer[0];
        bool[] originalRendererStates = new bool[modelRenderers.Length];
        for (int i = 0; i < modelRenderers.Length; i++)
        {
            originalRendererStates[i] = modelRenderers[i].enabled;
            string meshName = modelRenderers[i].gameObject.name;
            bool isHandMesh = meshName.Contains("CHR_Chibi_Body_Arm") ||
                              meshName.Contains("CHR_Chibi_Body_Hand");
            modelRenderers[i].enabled = isHandMesh;
        }

        if (canMovePreparationModel && cuttingBoard != null)
        {
            Bounds boardBounds = GetBounds(cuttingBoard);
            preparationModelRoot.position = new Vector3(boardBounds.center.x, boardBounds.max.y, boardBounds.center.z)
                + cuttingBoard.forward * 0.8f;
            preparationModelRoot.rotation = Quaternion.LookRotation(-cuttingBoard.forward, Vector3.up);
        }

        if (movement != null)
            movement.enabled = false;

        GameObject choppingPrefab = GetChoppingPrefab(rawItem);
        if (choppingPrefab != null &&
            ingredientVisuals.TryGetValue(rawItem, out GameObject rawVisual) && rawVisual != null)
        {
            GameObject choppingVisual = InstantiatePrefab(choppingPrefab);
            if (choppingVisual != null)
            {
                choppingVisual = PlaceVisualOnSurface(rawItem, choppingVisual, cuttingBoard);
                ingredientVisuals[rawItem] = choppingVisual;
                Destroy(rawVisual);
            }
        }

        if (preparationAnimator != null)
        {
            int stateHash = Animator.StringToHash("Cutting Vegetables");
            if (preparationAnimator.HasState(0, stateHash))
                preparationAnimator.Play(stateHash, 0, 0f);
            else
                Debug.LogWarning("Preparation Animator has no 'Cutting Vegetables' state. Assign the ChibiAnimator controller.", preparationAnimator);
        }

        float chopElapsed = 0f;
        float chopSoundInterval = 0.65f;
        while (chopElapsed < choppingDuration)
        {
            if (effectsSource != null && choppingSoundClip != null)
                effectsSource.PlayOneShot(choppingSoundClip);

            float wait = Mathf.Min(chopSoundInterval, choppingDuration - chopElapsed);
            yield return new WaitForSeconds(wait);
            chopElapsed += wait;
        }

        if (preparationAnimator != null)
        {
            int idleStateHash = Animator.StringToHash("HumanM@Idle01");
            if (preparationAnimator.HasState(0, idleStateHash))
                preparationAnimator.Play(idleStateHash, 0, 0f);
        }

        if (canMovePreparationModel)
        {
            preparationModelRoot.position = originalModelPosition;
            preparationModelRoot.rotation = originalModelRotation;
        }

        ingredients.Remove(rawItem);
        ingredients.Add(choppedItem);
        ingredientsOnCuttingBoard.Remove(rawItem);
        if (ingredientVisuals.TryGetValue(rawItem, out GameObject visual) && visual != null)
        {
            ingredientVisuals.Remove(rawItem);
            GameObject choppedPrefab = GetChoppedPrefab(rawItem);
            GameObject choppedVisual = choppedPrefab != null ? InstantiatePrefab(choppedPrefab) : null;
            if (choppedVisual != null)
            {
                // Chopping finishes on the cutting board. The player picks up
                // the prepared ingredient and carries it to the crate lid.
                Transform resultSurface = cuttingBoard;
                if (resultSurface != null)
                    choppedVisual = PlaceVisualOnSurface(choppedItem, choppedVisual, resultSurface);
                else
                    choppedVisual.transform.SetPositionAndRotation(visual.transform.position, visual.transform.rotation);
                choppedVisual.name = choppedItem + "_Ingredient";
                ingredientVisuals[choppedItem] = choppedVisual;
                Destroy(visual);
            }
            else
            {
                ingredientVisuals[choppedItem] = visual;
                visual.name = choppedItem + "_Ingredient";
            }
        }

        for (int i = 0; i < modelRenderers.Length; i++)
        {
            if (modelRenderers[i] != null)
                modelRenderers[i].enabled = originalRendererStates[i];
        }

        if (movement != null)
            movement.enabled = movementWasEnabled;

        ShowActionMessage("Da thai xong " + IngredientLabel(rawItem) + ".", 2f);
        TutorialManager.NotifyIngredientChopped(rawItem);
        isChopping = false;
    }

    private GameObject GetIngredientPrefab(string item)
    {
        switch (item)
        {
            case "RawMeat": return rawMeatPrefab;
            case "Lettuce": return lettucePrefab;
            case "Tomato": return tomatoPrefab;
            case "Onion": return onionPrefab;
            case "Cheese": return cheesePrefab;
            default: return null;
        }
    }

    private GameObject GetChoppedPrefab(string rawItem)
    {
        switch (rawItem)
        {
            case "Lettuce": return choppedLettucePrefab;
            case "Tomato": return slicedTomatoPrefab;
            case "Onion": return choppedOnionPrefab;
            case "Cheese": return choppedCheesePrefab;
            default: return null;
        }
    }

    private GameObject GetChoppingPrefab(string rawItem)
    {
        switch (rawItem)
        {
            case "Lettuce": return choppingLettucePrefab;
            case "Onion": return choppingOnionPrefab;
            case "Cheese": return choppingCheesePrefab;
            default: return null;
        }
    }

    public GameObject GetIngredientDisplayPrefab(string item)
    {
        switch (item)
        {
            case "RawMeat":
            case "CookedMeat": return rawMeatPrefab;
            case "Lettuce": return lettucePrefab;
            case "Tomato": return tomatoPrefab;
            case "Onion": return onionPrefab;
            case "Cheese": return cheesePrefab;
            case "ChoppedLettuce": return choppedLettucePrefab;
            case "ChoppedTomato": return slicedTomatoPrefab;
            case "ChoppedOnion": return choppedOnionPrefab;
            case "ChoppedCheese": return choppedCheesePrefab;
            case "BunBottom": return bunBottomPrefab;
            case "BunTop": return bunTopPrefab;
            case "Coffee": return coffeeCupPrefab;
            default: return null;
        }
    }

    private GameObject SpawnIngredientOnTable(string item, GameObject prefab)
    {
        if (assemblyTable == null)
            return InstantiatePrefab(prefab);

        GameObject visual = InstantiatePrefab(prefab);
        if (visual == null)
            return null;
        return PlaceVisualOnTable(item, visual);
    }

    private GameObject PlaceVisualOnTable(string item, GameObject visual)
    {
        return PlaceVisualOnSurface(item, visual, assemblyTable);
    }

    private void ArrangeBurgerLayersOnLid()
    {
        if (assemblyTable == null)
            return;

        string[] recipeOrder =
        {
            "BunBottom", "CookedMeat", "ChoppedLettuce", "ChoppedTomato",
            "ChoppedOnion", "ChoppedCheese", "BunTop"
        };
        Bounds lidBounds = GetBounds(assemblyTable);
        float nextLayerY = lidBounds.max.y + 0.025f;

        foreach (string item in recipeOrder)
        {
            if (!ingredientVisuals.TryGetValue(item, out GameObject visual) || visual == null)
                continue;

            Bounds layerBounds = GetBounds(visual.transform);
            visual.transform.position = new Vector3(lidBounds.center.x, visual.transform.position.y, lidBounds.center.z);
            layerBounds = GetBounds(visual.transform);
            visual.transform.position += Vector3.up * (nextLayerY - layerBounds.min.y);
            nextLayerY = GetBounds(visual.transform).max.y + 0.005f;
        }
    }

    private static void EnsureClickableSurfaceCollider(GameObject surface)
    {
        if (surface == null)
            return;

        Renderer[] renderers = surface.GetComponentsInChildren<Renderer>(true);
        if (renderers.Length == 0)
            return;

        // Always put a collider on the station root. A child collider might only
        // cover a small decorative part and can make the tabletop impossible to click.
        BoxCollider box = surface.GetComponent<BoxCollider>();
        if (box == null)
            box = surface.AddComponent<BoxCollider>();

        Bounds worldBounds = renderers[0].bounds;
        for (int i = 1; i < renderers.Length; i++)
            worldBounds.Encapsulate(renderers[i].bounds);

        Vector3 min = new Vector3(float.PositiveInfinity, float.PositiveInfinity, float.PositiveInfinity);
        Vector3 max = new Vector3(float.NegativeInfinity, float.NegativeInfinity, float.NegativeInfinity);
        Vector3 center = worldBounds.center;
        Vector3 extents = worldBounds.extents;
        for (int x = -1; x <= 1; x += 2)
        for (int y = -1; y <= 1; y += 2)
        for (int z = -1; z <= 1; z += 2)
        {
            Vector3 corner = center + Vector3.Scale(extents, new Vector3(x, y, z));
            Vector3 localCorner = surface.transform.InverseTransformPoint(corner);
            min = Vector3.Min(min, localCorner);
            max = Vector3.Max(max, localCorner);
        }

        box.center = (min + max) * 0.5f;
        Vector3 size = max - min;
        box.size = new Vector3(Mathf.Max(0.1f, size.x), Mathf.Max(0.08f, size.y), Mathf.Max(0.1f, size.z));
        box.isTrigger = false;
        box.enabled = true;
    }

    private GameObject PlaceVisualOnSurface(string item, GameObject visual, Transform surface)
    {
        visual.name = item + "_Ingredient";
        visual.transform.SetParent(null, true);
        Bounds tableBounds = GetBounds(surface);
        Vector3[] slots =
        {
            new Vector3(-0.45f, 0f, -0.32f), new Vector3(0f, 0f, -0.32f), new Vector3(0.45f, 0f, -0.32f),
            new Vector3(-0.45f, 0f, 0.32f), new Vector3(0f, 0f, 0.32f), new Vector3(0.45f, 0f, 0.32f),
            new Vector3(0f, 0f, 0f)
        };
        int slot = ingredientVisuals.Count % slots.Length;
        bool isBoard = surface == cuttingBoard;
        Vector3 slotOffset = isBoard || item == "Burger"
            ? Vector3.zero
            : surface.right * slots[slot].x + surface.forward * slots[slot].z;
        Vector3 tableSurface = new Vector3(tableBounds.center.x, tableBounds.max.y + 0.02f, tableBounds.center.z);
        visual.transform.position = tableSurface + slotOffset;
        visual.transform.rotation = isBoard ? surface.rotation : Quaternion.identity;
        if (item == "Burger")
        {
            Bounds burgerBounds = GetBounds(visual.transform);
            float burgerFootprint = Mathf.Max(burgerBounds.size.x, burgerBounds.size.z);
            float lidFootprint = Mathf.Min(tableBounds.size.x, tableBounds.size.z);
            float targetFootprint = lidFootprint * 0.82f;
            if (burgerFootprint > 0.001f && targetFootprint > 0f)
            {
                float fitScale = Mathf.Clamp(targetFootprint / burgerFootprint, 0.8f, 5f);
                visual.transform.localScale *= fitScale;
                burgerBounds = GetBounds(visual.transform);
                visual.transform.position += new Vector3(
                    tableBounds.center.x - burgerBounds.center.x,
                    0f,
                    tableBounds.center.z - burgerBounds.center.z);
            }
        }
        if (isBoard)
        {
            Bounds ingredientBounds = GetBounds(visual.transform);
            float ingredientFootprint = Mathf.Max(ingredientBounds.size.x, ingredientBounds.size.z);
            float boardFootprint = Mathf.Min(tableBounds.size.x, tableBounds.size.z);
            float targetFootprint = boardFootprint * 0.62f;
            if (ingredientFootprint > targetFootprint && ingredientFootprint > 0.001f)
                visual.transform.localScale *= targetFootprint / ingredientFootprint;
        }
        Bounds visualBounds = GetBounds(visual.transform);
        visual.transform.position += Vector3.up * (tableSurface.y - visualBounds.min.y);

        Collider[] colliders = visual.GetComponentsInChildren<Collider>(true);
        foreach (Collider itemCollider in colliders)
            Destroy(itemCollider);
        AddClickableCollider(visual);

        return visual;
    }

    private static void AddClickableCollider(GameObject visual)
    {
        if (visual == null)
            return;

        Bounds bounds = GetBounds(visual.transform);
        BoxCollider box = visual.AddComponent<BoxCollider>();
        box.center = visual.transform.InverseTransformPoint(bounds.center);
        Vector3 localSize = visual.transform.InverseTransformVector(bounds.size);
        box.size = new Vector3(Mathf.Max(0.08f, Mathf.Abs(localSize.x)),
            Mathf.Max(0.08f, Mathf.Abs(localSize.y)), Mathf.Max(0.08f, Mathf.Abs(localSize.z)));
    }

    private static bool IsChoppableIngredient(string item)
    {
        return item == "Lettuce" || item == "Tomato" || item == "Onion" || item == "Cheese";
    }

    private static Bounds GetBounds(Transform root)
    {
        Renderer[] renderers = root.GetComponentsInChildren<Renderer>();
        if (renderers.Length == 0)
            return new Bounds(root.position, Vector3.one);
        Bounds bounds = renderers[0].bounds;
        for (int i = 1; i < renderers.Length; i++)
            bounds.Encapsulate(renderers[i].bounds);
        return bounds;
    }

    private void SetPanMeatColor(Color color)
    {
        if (panMeatRenderer != null)
            panMeatRenderer.material.color = color;
    }

    private void AssembleBurger()
    {
        if (HasFood)
        {
            ShowActionMessage("Tay đang cầm món. Giao món cho khách trước.", 2f);
            return;
        }
        if (!ingredients.Contains("BunBottom") || !ingredients.Contains("BunTop"))
        {
            ShowActionMessage("Cần có vỏ bánh dưới và vỏ bánh trên để ráp hamburger.", 2.5f);
            return;
        }
        bool usesBurntMeat = ingredients.Contains("BurntMeat");
        string meatIngredient = usesBurntMeat ? "BurntMeat" : "CookedMeat";
        if (!ingredients.Contains(meatIngredient))
        {
            ShowActionMessage("Cần có thịt chín để ráp hamburger.", 2.5f);
            return;
        }

        List<string> recipe = new List<string> { "BunBottom", meatIngredient };
        string[] toppings = { "ChoppedLettuce", "ChoppedTomato", "ChoppedOnion", "ChoppedCheese" };
        foreach (string topping in toppings)
        {
            if (ingredients.Contains(topping))
                recipe.Add(topping);
        }
        recipe.Add("BunTop");
        string builtFoodName = GetBuiltBurgerName(recipe);
        if (assemblyTable == null || (packagedBurgerPrefab == null && assembledBurgerPrefab == null))
        {
            ShowActionMessage("Assembly table or burger prefab is missing.", 2.5f);
            return;
        }
        foreach (string item in recipe)
            ingredients.Remove(item);
        foreach (string item in recipe)
        {
            if (ingredientVisuals.TryGetValue(item, out GameObject visual) && visual != null)
                Destroy(visual);
            ingredientVisuals.Remove(item);
        }
        GameObject finishedBurger = InstantiatePrefab(
            packagedBurgerPrefab != null ? packagedBurgerPrefab : assembledBurgerPrefab);
        if (finishedBurger != null)
        {
            if (servingTrayPrefab != null)
                AddServingTray(finishedBurger);
            finishedBurger = PlaceVisualOnSurface("Burger", finishedBurger, assemblyTable);
            FoodItem foodItem = finishedBurger.GetComponent<FoodItem>();
            if (foodItem == null)
                foodItem = finishedBurger.AddComponent<FoodItem>();
            foodItem.SetFoodName(builtFoodName);
            foodItem.SetContainsBurntMeat(usesBurntMeat);
        }
        ShowActionMessage("Burger đã được đóng hộp và đặt lên đĩa. Click để mang giao khách.", 3f);
    }

    private static string GetBuiltBurgerName(List<string> recipe)
    {
        bool lettuce = recipe.Contains("ChoppedLettuce");
        bool tomato = recipe.Contains("ChoppedTomato");
        bool onion = recipe.Contains("ChoppedOnion");
        bool cheese = recipe.Contains("ChoppedCheese");

        if (lettuce && tomato && onion && cheese)
            return "Burger";
        if (lettuce && tomato && !onion && !cheese)
            return "BurgerLettuceTomato";
        if (cheese && !tomato && !onion)
            return "CheeseBurger";
        if (!lettuce && !tomato && !onion && !cheese)
            return "BeefBurger";

        return "CustomBurger";
    }

    private void AddServingTray(GameObject packagedFood)
    {
        GameObject tray = InstantiatePrefab(servingTrayPrefab);
        if (tray == null)
            return;

        Bounds foodBounds = GetBounds(packagedFood.transform);
        Bounds trayBounds = GetBounds(tray.transform);
        float foodFootprint = Mathf.Max(foodBounds.size.x, foodBounds.size.z);
        float trayFootprint = Mathf.Min(trayBounds.size.x, trayBounds.size.z);
        if (foodFootprint > 0.001f && trayFootprint > 0.001f)
        {
            float fitScale = Mathf.Clamp(trayFootprint * 0.76f / foodFootprint, 0.75f, 3f);
            packagedFood.transform.localScale *= fitScale;
            foodBounds = GetBounds(packagedFood.transform);
        }

        Vector3 trayPosition = tray.transform.position;
        trayPosition.x += foodBounds.center.x - trayBounds.center.x;
        trayPosition.z += foodBounds.center.z - trayBounds.center.z;
        trayPosition.y += foodBounds.min.y - trayBounds.max.y + 0.01f;
        tray.transform.position = trayPosition;
        tray.transform.SetParent(packagedFood.transform, true);
    }

    private bool TryPickUpFood()
    {
        if (playerCamera == null || !TutorialManager.CanPickUpFood)
            return false;
        Ray ray = new Ray(playerCamera.transform.position, playerCamera.transform.forward);
        RaycastHit[] hits = Physics.RaycastAll(ray, foodPickupDistance, Physics.DefaultRaycastLayers,
            QueryTriggerInteraction.Ignore);
        System.Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));
        foreach (RaycastHit hit in hits)
        {
            FoodItem item = hit.collider.GetComponentInParent<FoodItem>();
            if (item == null)
                continue;

            carriedFood = item.FoodName;
            carriedVisual = item.gameObject;
            carriedVisual.transform.SetParent(playerCamera.transform, false);
            carriedVisual.transform.localPosition = new Vector3(0.35f, -0.3f, 0.7f);
            carriedVisual.transform.localRotation = Quaternion.identity;
            foreach (Collider itemCollider in carriedVisual.GetComponentsInChildren<Collider>(true))
                itemCollider.enabled = false;
            ShowActionMessage("Đã lấy " + carriedFood + ".", 2f);
            TutorialManager.NotifyBurgerPickedUp();
            return true;
        }
        return false;
    }

    private bool TryPickUpPlacedIngredient()
    {
        if (playerCamera == null || ingredientVisuals.Count == 0)
            return false;

        Ray ray = new Ray(playerCamera.transform.position, playerCamera.transform.forward);
        RaycastHit[] hits = Physics.RaycastAll(ray, foodPickupDistance, Physics.DefaultRaycastLayers,
            QueryTriggerInteraction.Ignore);
        System.Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));

        foreach (RaycastHit hit in hits)
        {
            foreach (KeyValuePair<string, GameObject> entry in ingredientVisuals)
            {
                GameObject visual = entry.Value;
                if (visual == null || (hit.transform != visual.transform && !hit.transform.IsChildOf(visual.transform)))
                    continue;

                string item = entry.Key;
                if (!TutorialManager.CanPickUpPlacedIngredient(item))
                    continue;
                ingredients.Remove(item);
                ingredientsOnCuttingBoard.Remove(item);
                carriedIngredientOriginalScale = visual.transform.localScale;
                ingredientVisuals.Remove(item);
                CarryExistingIngredient(item, visual);
                float largestDimension = Mathf.Max(GetBounds(visual.transform).size.x,
                    GetBounds(visual.transform).size.y, GetBounds(visual.transform).size.z);
                if (largestDimension > 0.35f)
                    visual.transform.localScale *= 0.35f / largestDimension;
                TutorialManager.NotifyPlacedIngredientPickedUp(item);
                ShowActionMessage("Đã lấy " + IngredientLabel(item) + ". Click chuột trái vào bàn giữa để đặt.", 2.5f);
                return true;
            }
        }
        return false;
    }

    private CustomerAI FindLookedAtCustomer()
    {
        CustomerAI best = null;
        float bestAngle = customerLookAngle;
        foreach (CustomerAI customer in FindObjectsOfType<CustomerAI>())
        {
            if (customer == null || !customer.IsNearPlayer(transform))
                continue;
            Vector3 toCustomer = customer.LookTarget - playerCamera.transform.position;
            float distance = toCustomer.magnitude;
            if (distance <= 0.01f || distance > customerLookDistance)
                continue;
            float angle = Vector3.Angle(playerCamera.transform.forward, toCustomer);
            if (angle <= bestAngle)
            {
                best = customer;
                bestAngle = angle;
            }
        }
        return best;
    }

    private CustomerAI FindClickedCustomer()
    {
        if (playerCamera == null)
            return null;

        Ray ray = Cursor.lockState == CursorLockMode.Locked
            ? new Ray(playerCamera.transform.position, playerCamera.transform.forward)
            : playerCamera.ScreenPointToRay(Input.mousePosition);
        RaycastHit[] hits = Physics.RaycastAll(ray, customerLookDistance, Physics.DefaultRaycastLayers,
            QueryTriggerInteraction.Ignore);
        System.Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));

        foreach (RaycastHit hit in hits)
        {
            CustomerAI customer = hit.collider.GetComponentInParent<CustomerAI>();
            if (customer != null && customer.IsNearPlayer(transform))
                return customer;
        }

        return null;
    }

    private static string IngredientLabel(string item)
    {
        switch (item)
        {
            case "RawMeat": return "thịt sống";
            case "Lettuce": return "rau";
            case "Tomato": return "cà chua";
            case "Onion": return "hành tây";
            case "Cheese": return "phô mai";
            case "ChoppedLettuce": return "rau đã thái";
            case "ChoppedTomato": return "cà chua đã thái";
            case "ChoppedOnion": return "hành tây đã thái";
            case "ChoppedCheese": return "phô mai đã thái";
            case "BunBottom": return "vỏ bánh dưới";
            case "BunTop": return "vỏ bánh trên";
            case "CookedMeat": return "thịt chín";
            default: return item;
        }
    }

    private void ShowActionMessage(string message, float duration)
    {
        actionMessage = message;
        actionMessageUntil = Time.time + duration;
    }

    private void OnGUI()
    {
        DrawAimDot();
    }

    private void DrawAimDot()
    {
        if (FridgeUI.IsOpen || DayTransitionScreen.IsTransitioning)
            return;

        if (Cursor.lockState != CursorLockMode.Locked)
            return;

        GUIStyle dotStyle = new GUIStyle(GUI.skin.label)
        {
            alignment = TextAnchor.MiddleCenter,
            fontSize = 12,
            fontStyle = FontStyle.Bold
        };
        dotStyle.normal.textColor = Color.white;
        GUI.Label(new Rect(Screen.width * 0.5f - 6f, Screen.height * 0.5f - 8f, 12f, 16f), "●", dotStyle);
    }

    private void UpdateMoneyText()
    {
        if (moneyText != null)
            moneyText.text = Money + "$";
    }

    private static GameObject InstantiatePrefab(GameObject prefab)
    {
        if (prefab == null)
            return null;

        UnityEngine.Object instance = UnityEngine.Object.Instantiate((UnityEngine.Object)prefab);
        GameObject instanceObject = instance as GameObject;
        if (instanceObject == null)
        {
            Debug.LogError("Could not instantiate prefab as a GameObject: " + prefab.name);
            if (instance != null)
                Destroy(instance);
        }
        return instanceObject;
    }
}
