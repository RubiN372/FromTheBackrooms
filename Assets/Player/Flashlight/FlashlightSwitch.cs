using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering.Universal;

public class FlashlightSwitch : MonoBehaviour
{
    public AudioClip flashLightOnSound;

    private readonly Dictionary<Item, GameObject> flashlightInstances = new Dictionary<Item, GameObject>();
    private GameObject holdedFlashlightInstance;
    private Item selectedFlashlight;
    private Flashlight2D subscribedFlashlight;
    private Item pendingBattery;

    public bool isOn = false;

    public void ResetHoldedFlashlight()
    {
        foreach (GameObject flashlightInstance in flashlightInstances.Values)
        {
            Destroy(flashlightInstance);
        }

        flashlightInstances.Clear();
        UnsubscribeFromPowerChanges();
        holdedFlashlightInstance = null;
        selectedFlashlight = null;
        pendingBattery = null;
        isOn = false;
    }

    public void ResetHoldedFlashlight(Item flashlight)
    {
        if (!flashlightInstances.TryGetValue(flashlight, out GameObject flashlightInstance))
        {
            return;
        }

        if (selectedFlashlight == flashlight)
        {
            SetFlashlightOn(false);
            UnsubscribeFromPowerChanges();
            holdedFlashlightInstance = null;
            selectedFlashlight = null;
            isOn = false;
        }

        flashlightInstances.Remove(flashlight);
        Destroy(flashlightInstance);
    }

    public void SetHoldedFlashlight(Item flashlight, GameObject flashlightPrefab)
    {
        if (flashlight == null || flashlightPrefab == null)
        {
            Debug.LogError("Cannot select a flashlight without an item and light prefab.", this);
            return;
        }

        if (holdedFlashlightInstance != null)
        {
            SetFlashlightOn(false);
            UnsubscribeFromPowerChanges();
            holdedFlashlightInstance.SetActive(false);
        }

        selectedFlashlight = flashlight;
        if (!flashlightInstances.TryGetValue(flashlight, out holdedFlashlightInstance))
        {
            holdedFlashlightInstance = Instantiate(flashlightPrefab, transform);
            flashlightInstances.Add(flashlight, holdedFlashlightInstance);
        }

        holdedFlashlightInstance.SetActive(true);
        subscribedFlashlight = holdedFlashlightInstance.GetComponent<Flashlight2D>();
        if (subscribedFlashlight != null)
        {
            subscribedFlashlight.OnPowerChanged += HandlePowerChanged;
        }

        isOn = false;
        Debug.Log("Selected flashlight: " + flashlight.name);
        TryApplyPendingBattery();
    }

    public void BeginBatteryRecharge(Item battery)
    {
        if (battery == null)
        {
            Debug.LogError("Cannot select a battery without a battery item.", this);
            return;
        }

        if (Inventory.instance == null || !Inventory.instance.items.Contains(battery))
        {
            Debug.LogWarning("Cannot select a battery that is not in the inventory.", this);
            return;
        }

        pendingBattery = battery;
        Debug.Log("Battery selected. Select a flashlight in the inventory to recharge it.", this);
    }

    private bool TryApplyPendingBattery()
    {
        if (pendingBattery == null || holdedFlashlightInstance == null)
        {
            return false;
        }

        if (Inventory.instance == null || !Inventory.instance.items.Contains(pendingBattery))
        {
            Debug.LogWarning("The selected battery is no longer in the inventory.", this);
            pendingBattery = null;
            return false;
        }

        Flashlight2D flashlightPower = holdedFlashlightInstance.GetComponent<Flashlight2D>();
        if (flashlightPower == null)
        {
            Debug.LogWarning("The selected flashlight has no Flashlight2D power component.", holdedFlashlightInstance);
            return false;
        }

        if (!flashlightPower.Recharge())
        {
            Debug.Log("The selected flashlight is already fully charged.", holdedFlashlightInstance);
            return false;
        }

        Inventory.instance.Remove(pendingBattery);
        pendingBattery = null;
        return true;
    }

    private void Awake()
    {
        isOn = false;
    }

    public void SwitchFlashlight()
    {
        if (holdedFlashlightInstance != null)
        {
            SetFlashlightOn(!isOn);

            if (isOn)
            {
                SoundInstance.InstantiateOnTransform(flashLightOnSound, transform, 0.3f, true);
            }
        }
    }

    private void SetFlashlightOn(bool turnOn)
    {
        Flashlight2D flashlight = holdedFlashlightInstance.GetComponent<Flashlight2D>();
        if (flashlight != null)
        {
            flashlight.SetOn(turnOn);
            isOn = flashlight.IsOn;
            return;
        }

        Light2D light = holdedFlashlightInstance.GetComponent<Light2D>();
        if (light != null)
        {
            light.enabled = turnOn;
        }

        isOn = turnOn;
    }

    private void UnsubscribeFromPowerChanges()
    {
        if (subscribedFlashlight != null)
        {
            subscribedFlashlight.OnPowerChanged -= HandlePowerChanged;
            subscribedFlashlight = null;
        }
    }

    private void HandlePowerChanged(float currentPower, float maxPower)
    {
        isOn = subscribedFlashlight != null && subscribedFlashlight.IsOn;
    }

    void Update()
    {
        if (Input.GetKeyDown(KeyCode.F))
        {
            SwitchFlashlight();
        }
    }
}
