using System;
using UnityEngine;
using UnityEngine.Rendering.Universal;

[RequireComponent(typeof(FlashlightPower), typeof(Light2D))]
public class Flashlight2D : MonoBehaviour
{
    private FlashlightPower power;
    private Light2D light2D;

    public bool IsOn { get; private set; }
    public float CurrentPower => power.CurrentPower;
    public float MaxPower => power.MaxPower;
    public event Action<float, float> OnPowerChanged;

    private void Awake()
    {
        power = GetComponent<FlashlightPower>();
        light2D = GetComponent<Light2D>();
        power.OnPowerChanged += HandlePowerChanged;
        SetOn(false);
    }

    private void OnDestroy()
    {
        if (power != null)
        {
            power.OnPowerChanged -= HandlePowerChanged;
        }
    }

    private void Update()
    {
        if (IsOn)
        {
            power.Drain(power.DrainPerSecond * Time.deltaTime);
        }
    }

    public void SetOn(bool turnOn)
    {
        IsOn = turnOn && power.CurrentPower > 0f;
        light2D.enabled = IsOn;
    }

    public void Toggle()
    {
        SetOn(!IsOn);
    }

    public bool Recharge()
    {
        return power.RechargeHalf();
    }

    private void HandlePowerChanged(float currentPower, float maxPower)
    {
        if (currentPower <= 0f)
        {
            SetOn(false);
        }

        OnPowerChanged?.Invoke(currentPower, maxPower);
    }
}
