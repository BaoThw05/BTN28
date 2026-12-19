using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>Tiền và số lượng vật phẩm của người chơi trong phiên chơi hiện tại.</summary>
public class PlayerEconomy : MonoBehaviour
{
    private const string MoneyPlayerPrefsKey = "BurgerMoney";
    private const string InventoryItemKeyPrefix = "BurgerInventory_";
    private const string FridgeStockKeyPrefix = "BurgerFridgeStock_";
    private const string MeatShopItemId = "shop_meat";
    public static PlayerEconomy Instance { get; private set; }
    private static bool sessionInitialized;

    [Min(0)] public int startingMoney = 100;
    public int Money { get; private set; }
    public IReadOnlyDictionary<ShopItem, int> Inventory => inventory;
    public IReadOnlyList<ShopItem> InventoryOrder => inventoryOrder;

    private readonly Dictionary<ShopItem, int> inventory = new Dictionary<ShopItem, int>();
    private readonly List<ShopItem> inventoryOrder = new List<ShopItem>();
    public event Action Changed;

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }
        Instance = this;
        Money = sessionInitialized && PlayerPrefs.HasKey(MoneyPlayerPrefsKey)
            ? Mathf.Max(0, PlayerPrefs.GetInt(MoneyPlayerPrefsKey))
            : Mathf.Max(0, startingMoney);
        sessionInitialized = true;
        SaveMoney();
    }

    private void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }

    public bool CanAfford(ShopItem item) => item != null && item.price >= 0 && Money >= item.price;

    public bool TryPurchase(ShopItem item)
    {
        return TryPurchase(item, 1);
    }

    public bool TryPurchase(ShopItem item, int quantity)
    {
        if (item == null || quantity <= 0 || item.price < 0) return false;

        long totalPrice = (long)item.price * quantity;
        if (totalPrice > int.MaxValue || Money < totalPrice) return false;

        int currentCount = GetItemCount(item);
        if (currentCount > int.MaxValue - quantity) return false;
        int stock = GetFridgeStock(item.itemId);
        if (stock > int.MaxValue - quantity) return false;

        if (currentCount == 0) inventoryOrder.Add(item);
        Money -= (int)totalPrice;
        inventory[item] = currentCount + quantity;
        PlayerPrefs.SetInt(GetFridgeStockKey(item.itemId), stock + quantity);
        SaveItemCount(item, currentCount + quantity);
        SaveMoney();
        Changed?.Invoke();
        return true;
    }

    public int GetItemCount(ShopItem item)
    {
        if (item == null)
            return 0;
        if (inventory.TryGetValue(item, out int count))
            return count;

        count = Mathf.Max(0, PlayerPrefs.GetInt(GetInventoryItemKey(item.itemId), 0));
        if (count > 0)
        {
            inventory[item] = count;
            if (!inventoryOrder.Contains(item))
                inventoryOrder.Add(item);
        }
        return count;
    }

    public bool HasItem(ShopItem item, int quantity = 1)
    {
        return item != null && quantity > 0 && GetItemCount(item) >= quantity;
    }

    /// <summary>Thêm số lượng vật phẩm, ví dụ phần thưởng hoặc vật phẩm nhặt được.</summary>
    public bool TryAddItem(ShopItem item, int quantity = 1)
    {
        if (item == null || quantity <= 0) return false;

        int currentCount = GetItemCount(item);
        if (currentCount > int.MaxValue - quantity) return false;

        if (currentCount == 0) inventoryOrder.Add(item);
        inventory[item] = currentCount + quantity;
        SaveItemCount(item, currentCount + quantity);
        Changed?.Invoke();
        return true;
    }

    /// <summary>Xóa số lượng vật phẩm; thất bại nếu inventory không đủ số lượng yêu cầu.</summary>
    public bool TryRemoveItem(ShopItem item, int quantity = 1)
    {
        if (!HasItem(item, quantity)) return false;

        int remaining = GetItemCount(item) - quantity;
        if (remaining == 0)
        {
            inventory.Remove(item);
            inventoryOrder.Remove(item);
        }
        else
            inventory[item] = remaining;

        SaveItemCount(item, remaining);

        Changed?.Invoke();
        return true;
    }

    public void ClearInventory()
    {
        foreach (ShopItem item in inventoryOrder)
            if (item != null && !string.IsNullOrWhiteSpace(item.itemId))
                PlayerPrefs.DeleteKey(GetInventoryItemKey(item.itemId));
        if (inventory.Count == 0) return;
        inventory.Clear();
        inventoryOrder.Clear();
        Changed?.Invoke();
    }

    public bool TryAddMoney(int amount)
    {
        if (amount < 0 || Money > int.MaxValue - amount) return false;
        Money += amount;
        SaveMoney();
        Changed?.Invoke();
        return true;
    }

    public bool TrySpendMoney(int amount)
    {
        if (amount < 0 || Money < amount) return false;
        Money -= amount;
        SaveMoney();
        Changed?.Invoke();
        return true;
    }

    /// <summary>Dùng khi tạo economy lúc chạy để giữ số tiền khởi đầu của hệ thống cũ.</summary>
    public void InitializeMoney(int amount)
    {
        Money = Mathf.Max(0, amount);
        SaveMoney();
        Changed?.Invoke();
    }

    public static void ResetSessionMoney()
    {
        PlayerPrefs.DeleteKey(MoneyPlayerPrefsKey);
        string[] shopItemIds =
        {
            "shop_burger_bun", "shop_cheese", "shop_lettuce", MeatShopItemId,
            "shop_onion", "shop_tomato"
        };
        foreach (string itemId in shopItemIds)
        {
            PlayerPrefs.DeleteKey(GetInventoryItemKey(itemId));
            PlayerPrefs.DeleteKey(GetFridgeStockKey(itemId));
        }
        sessionInitialized = false;
    }

    public static int GetFridgeStock(string itemId)
    {
        string key = GetFridgeStockKey(itemId);
        if (PlayerPrefs.HasKey(key)) return Mathf.Max(0, PlayerPrefs.GetInt(key));
        // Older saves stored non-meat purchases only in the shop inventory.
        int bought = Mathf.Clamp(PlayerPrefs.GetInt(GetInventoryItemKey(itemId), 0), 0, int.MaxValue - 5);
        return 5 + bought;
    }

    public static bool TryConsumeFridgeStock(string itemId)
    {
        string key = GetFridgeStockKey(itemId);
        int stock = GetFridgeStock(itemId);
        if (stock <= 0)
            return false;

        PlayerPrefs.SetInt(key, stock - 1);
        string inventoryKey = GetInventoryItemKey(itemId);
        int bought = PlayerPrefs.GetInt(inventoryKey, 0);
        if (bought > 0)
        {
            ShopItem item = Instance != null
                ? Instance.inventoryOrder.Find(entry => entry != null && entry.itemId == itemId)
                : null;
            if (item != null) Instance.TryRemoveItem(item);
            else PlayerPrefs.SetInt(inventoryKey, bought - 1);
        }
        PlayerPrefs.Save();
        return true;
    }

    private static string GetInventoryItemKey(string itemId) => InventoryItemKeyPrefix + itemId;
    private static string GetFridgeStockKey(string itemId) => FridgeStockKeyPrefix + itemId;

    private static void SaveItemCount(ShopItem item, int count)
    {
        if (item == null || string.IsNullOrWhiteSpace(item.itemId))
            return;

        string key = GetInventoryItemKey(item.itemId);
        if (count > 0)
            PlayerPrefs.SetInt(key, count);
        else
            PlayerPrefs.DeleteKey(key);
        PlayerPrefs.Save();
    }

    private void SaveMoney()
    {
        PlayerPrefs.SetInt(MoneyPlayerPrefsKey, Money);
        PlayerPrefs.Save();
    }
}
