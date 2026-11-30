using UnityEngine;

[CreateAssetMenu(fileName = "Battery", menuName = "Inventory/Battery")]
public class BatteryItem : Item
{
    public override void Use()
    {
        if (GameManager.instance == null || GameManager.instance.player == null)
        {
            Debug.LogWarning("Cannot use a battery because the player is unavailable.", this);
            return;
        }

        FlashlightSwitch flashlightSwitch = GameManager.instance.player.GetComponentInChildren<FlashlightSwitch>();
        if (flashlightSwitch == null)
        {
            Debug.LogWarning("Cannot use a battery because the player has no FlashlightSwitch.", this);
            return;
        }

        flashlightSwitch.BeginBatteryRecharge(this);
    }
}
