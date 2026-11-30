# Battery and flashlight setup

The battery item and pickup are provided in `Assets/Scenes/Items/Battery/`. Drag `Battery.prefab` into a scene to place a pickup; its trigger automatically adds `Battery.asset` to the existing inventory and disappears only when the item fits.

Flashlight light prefabs (`LEDFlashlight` and `UVLight`) include `FlashlightPower` and `Flashlight2D`. The player's existing `FlashlightSwitch` uses these components when a flashlight item is selected. Each flashlight inventory entry gets its own runtime item and retains its own charge when switching between entries. Tune `maxPower`, `currentPower`, and `drainPerSecond` on each light prefab; `F` toggles the selected light and it turns itself off when empty.

To recharge, open the inventory with **Tab**, click **Use** on a battery, then click **Use** on the flashlight to recharge. The battery adds half of that flashlight's maximum charge, capped at its maximum, and is consumed only when charge is restored. The inventory and player must be present in the scene as in the existing player setup. For a custom flashlight, add `FlashlightPower` and `Flashlight2D` beside its `Light2D` on the light prefab and assign that light prefab to the corresponding `Flashlight` item asset.
