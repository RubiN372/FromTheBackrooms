using UnityEngine;

public class BatteryPickup : MonoBehaviour
{
    [SerializeField] private BatteryItem item;

    private void OnTriggerEnter2D(Collider2D other)
    {
        if (!other.CompareTag("Player"))
        {
            return;
        }

        if (item == null)
        {
            Debug.LogError("Battery pickup has no BatteryItem assigned.", this);
            return;
        }

        if (Inventory.instance == null)
        {
            Debug.LogWarning("Cannot collect a battery because the inventory is unavailable.", this);
            return;
        }

        if (Inventory.instance.Add(item))
        {
            Destroy(gameObject);
        }
    }
}
