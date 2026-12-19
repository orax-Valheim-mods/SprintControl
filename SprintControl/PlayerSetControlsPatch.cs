using BepInEx.Configuration;
using HarmonyLib;
using UnityEngine;

namespace SprintControl;

[HarmonyPatch(typeof(Player), nameof(Player.SetControls))]
internal static class PlayerSetControlsPatch
{
    private static bool _sprint = true;
    private static bool _sprintActive = true;
    private static bool _lastRunHeld;
    private static float _runPressStart;
    private static bool _runPressEligible;
    private static bool _lastShortcut;

    // True while sprint is off because the stamina threshold turned it off, not because the player
    // toggled it.
    private static bool _thresholdOff;

    // True after Run, JoyRun or HoldSprintKey is held down to 0 stamina, until it is released:
    // like the game's own Run hold, the player must press again to sprint once stamina is back.
    private static bool _holdExhausted;

    // The crouch toggle read from Player: IsCrouching() only turns true once the animator has
    // blended into the sneak pose, which is a few frames too late to stop the sprint toggle.
    private static readonly AccessTools.FieldRef<Player, bool> CrouchToggled =
        AccessTools.FieldRefAccess<Player, bool>("m_crouchToggled");

    // Read the key from Unity input directly: BepInEx's shortcut reader did not report the key here.
    private static bool IsKeyHeld(KeyboardShortcut key)
    {
        if (key.MainKey == KeyCode.None || !Input.GetKey(key.MainKey))
        {
            return false;
        }

        foreach (KeyCode modifier in key.Modifiers)
        {
            if (!Input.GetKey(modifier))
            {
                return false;
            }
        }

        return true;
    }

    private static bool StaminaBelowThreshold(Player player)
    {
        if (!SprintControl.staminaThresholdEnabled.Value)
        {
            return false;
        }

        SprintControl.StaminaReading reading = new SprintControl.StaminaReading(
            player,
            SprintControl.staminaThresholdMode,
            SprintControl.staminaThresholdPercent,
            SprintControl.staminaThresholdValue
        );
        return reading.Threshold > 0f && reading.Stamina < reading.Threshold;
    }

    private static bool StaminaReachedResumeThreshold(Player player)
    {
        if (!SprintControl.autoResume.Value)
        {
            return false;
        }

        SprintControl.StaminaReading reading = new SprintControl.StaminaReading(
            player,
            SprintControl.resumeStaminaThresholdMode,
            SprintControl.resumeStaminaThresholdPercent,
            SprintControl.resumeStaminaThresholdValue
        );
        return reading.Stamina >= reading.Threshold;
    }

    // Crouch, sneak and the walk toggle keep their vanilla behaviour instead of being overridden.
    private static bool RunSuppressed(Player player, bool crouch)
    {
        return crouch || CrouchToggled(player) || player.GetWalk();
    }

    // Reset the per-player state so a disconnect, a world reload or a respawn starts fresh.
    // The input edge trackers start from the current input, so a key held across the spawn does
    // not fire.
    internal static void ResetState()
    {
        _sprint = true;
        _sprintActive = true;
        _runPressStart = 0f;
        _runPressEligible = false;
        _thresholdOff = false;
        _holdExhausted = false;
        _lastRunHeld = ZInput.GetButton("Run") || ZInput.GetButton("JoyRun");
        _lastShortcut = SprintControl.staminaThresholdShortcut.Value.IsPressed();
    }

    private static void Prefix(Player __instance, ref bool run, bool crouch)
    {
        // Track Run on every path, including while the mod is off, so a key held across rest,
        // crouch, walk or Enable changes cannot fire a stale toggle later.
        bool enabled = SprintControl.enable.Value;
        Vector3 moveDir = __instance.GetMoveDir();
        bool runSuppressed = RunSuppressed(__instance, crouch);
        bool runHeld = ZInput.GetButton("Run") || ZInput.GetButton("JoyRun");
        if (runHeld && !_lastRunHeld)
        {
            _runPressStart = Time.time;

            // Remember where the press began: a press started at rest, crouched or in walk mode
            // must not toggle when it ends elsewhere.
            _runPressEligible = enabled && !runSuppressed && moveDir.magnitude >= 0.1f;
        }
        bool runTapped =
            !runHeld
            && _lastRunHeld
            && _runPressEligible
            && Time.time - _runPressStart < SprintControl.runTapMaxSeconds.Value
            && !runSuppressed;
        _lastRunHeld = runHeld;

        // Track the hold on every path too, so a hold left at 0 stamina stays blocked until it is
        // released: otherwise the held key would drain each regen tick and pin stamina at 0.
        bool holdRaw = runHeld || IsKeyHeld(SprintControl.holdSprintKey.Value);
        float stamina = __instance.GetStamina();
        _holdExhausted = holdRaw && (stamina <= 0f || _holdExhausted);
        bool holdHeld = holdRaw && !_holdExhausted;

        // IsPressed plus edge detection, like the Run button, since FixedUpdate can run several
        // times per frame. Track the shortcut on every path too, so a key held while the mod is
        // off cannot toggle the threshold right after Enable comes back on.
        bool shortcutPressed = SprintControl.staminaThresholdShortcut.Value.IsPressed();
        bool shortcutDown = shortcutPressed && !_lastShortcut;
        _lastShortcut = shortcutPressed;

        if (!enabled)
        {
            return;
        }

        // The mod owns run while enabled: early returns below still pass false, so a stale
        // PlayerController.m_run cannot cancel a sneak or clear the walk toggle.
        run = false;

        if (shortcutDown)
        {
            SprintControl.staminaThresholdEnabled.Value = !SprintControl
                .staminaThresholdEnabled
                .Value;

            // Give back the sprint the threshold turned off, so disabling it takes effect immediately.
            if (!SprintControl.staminaThresholdEnabled.Value && _thresholdOff)
            {
                _thresholdOff = false;
                _sprint = true;
            }

            // ShowMessage translates game tokens such as $hud_on and $hud_off to the game language.
            string message = SprintControl.staminaThresholdEnabled.Value
                ? SprintControl.staminaThresholdMessageOn.Value
                : SprintControl.staminaThresholdMessageOff.Value;
            if (!string.IsNullOrEmpty(message))
            {
                MessageHud.instance?.ShowMessage(MessageHud.MessageType.TopLeft, message);
            }
        }

        // A short Run tap toggles sprint. Holding Run, HoldSprintKey or gamepad Run only sprints
        // while held. Apply the tap before the rest return so a release while stopping still counts.
        if (runTapped)
        {
            _sprint = !_sprint;
            _sprintActive = _sprint;
            _thresholdOff = false;
        }

        if (moveDir.magnitude < 0.1f)
        {
            if (SprintControl.resetSprintAtRest.Value && _sprintActive)
            {
                // The rest reset also ends a threshold stop: the next move sprints again at or
                // above the stamina threshold without waiting for the resume threshold.
                _sprint = true;
                _thresholdOff = false;
            }
            return;
        }

        // Sneak and the walk toggle keep their vanilla behaviour instead of being overridden.
        // Crouch leaves the toggle flags untouched, so standing up restores the previous state.
        if (runSuppressed)
        {
            return;
        }

        // The walk key blocks sprint without touching the toggle, so releasing it restores the previous state.
        bool walkHeld = IsKeyHeld(SprintControl.holdWalkKey.Value);

        // Resume only what the threshold turned off, so a manual walk toggle stays respected.
        if (
            _thresholdOff
            && StaminaReachedResumeThreshold(__instance)
            && !StaminaBelowThreshold(__instance)
        )
        {
            _sprint = true;
            _thresholdOff = false;
        }

        // Holding Run or HoldSprintKey sprints even below the stamina threshold until stamina
        // reaches 0 and the hold is exhausted: the character tries, and the game decides from the
        // stamina left. The threshold only stops the toggle, so releasing the key below the
        // threshold leaves the player walking. Holding leaves _sprint untouched.
        run = _sprint || holdHeld;

        // Clearing the toggle stops sprint from resuming by itself. _thresholdOff remembers only a
        // stop caused by the threshold, so AutoResumeSprint never overrides a manual walk toggle.
        if (!holdHeld && StaminaBelowThreshold(__instance))
        {
            run = false;
            if (_sprint)
            {
                _sprint = false;
                _thresholdOff = true;
            }
        }
        else if (stamina <= 0f)
        {
            // Stop the toggle at 0 stamina too: keeping run true would keep the drain alive and
            // reset the regen timer every frame, pinning stamina at 0.
            run = false;
            _sprint = false;
        }

        // The walk key wins over the toggle and the hold key, but leaves _sprint untouched.
        if (walkHeld)
        {
            run = false;
        }

        // The guard sits outside the call so the string is not built while the option is off.
        if (SprintControl.debugLog.Value)
        {
            SprintControl.Log.LogInfo(
                _sprintActive
                    + " "
                    + runHeld
                    + " "
                    + runTapped
                    + " "
                    + holdHeld
                    + " "
                    + walkHeld
                    + " "
                    + _sprint
                    + " "
                    + _thresholdOff
                    + " "
                    + SprintControl.staminaThresholdEnabled.Value
            );
        }
    }
}
