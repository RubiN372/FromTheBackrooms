using System;
using UnityEngine;

public class FlashlightPower : MonoBehaviour
{
    [SerializeField, Min(0f)] private float maxPower = 100f;
    [SerializeField, Min(0f)] private float currentPower = 100f;
    [SerializeField, Min(0f)] private float drainPerSecond = 1f;

    public float CurrentPower => currentPower;
    public float MaxPower => maxPower;
    public event Action<float, float> OnPowerChanged;

    private void Awake()
    {
        maxPower = Mathf.Max(0f, maxPower);
        SetCurrentPower(currentPower);
    }

    public float Drain(float amount)
    {
        return SetCurrentPower(currentPower - Mathf.Max(0f, amount));
    }

    public bool RechargeHalf()
    {
        if (maxPower <= 0f || currentPower >= maxPower)
        {
            return false;
        }

        SetCurrentPower(currentPower + maxPower * 0.5f);
        return true;
    }

    public float DrainPerSecond => drainPerSecond;

    private float SetCurrentPower(float value)
    {
        float previousPower = currentPower;
        currentPower = Mathf.Clamp(value, 0f, maxPower);
        if (!Mathf.Approximately(previousPower, currentPower))
        {
            OnPowerChanged?.Invoke(currentPower, maxPower);
        }

        return currentPower;
    }

    private void OnValidate()
    {
        maxPower = Mathf.Max(0f, maxPower);
        currentPower = Mathf.Clamp(currentPower, 0f, maxPower);
        drainPerSecond = Mathf.Max(0f, drainPerSecond);
    }
}
