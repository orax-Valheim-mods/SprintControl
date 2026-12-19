using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using HarmonyLib;
using UnityEngine;

namespace SprintControl
{
    [BepInPlugin(PluginGUID, PluginName, PluginVersion)]
    //[NetworkCompatibility(CompatibilityLevel.EveryoneMustHaveMod, VersionStrictness.Minor)]
    internal class SprintControl : BaseUnityPlugin
    {
        public const string PluginGUID = "orax.SprintControl";
        public const string PluginName = "SprintControl";
        public const string PluginVersion = "0.1.0";

        internal static ManualLogSource Log;
        private Harmony _harmony;

        public static ConfigEntry<bool> enable;
        public static ConfigEntry<bool> resetSprintAtRest;
        public static ConfigEntry<float> runTapMaxSeconds;
        public static ConfigEntry<string> staminaThresholdMode;
        public static ConfigEntry<float> staminaThresholdPercent;
        public static ConfigEntry<float> staminaThresholdValue;
        public static ConfigEntry<bool> staminaThresholdEnabled;
        public static ConfigEntry<KeyboardShortcut> staminaThresholdShortcut;
        public static ConfigEntry<string> staminaThresholdMessageOn;
        public static ConfigEntry<string> staminaThresholdMessageOff;
        public static ConfigEntry<KeyboardShortcut> holdSprintKey;
        public static ConfigEntry<KeyboardShortcut> holdWalkKey;
        public static ConfigEntry<bool> autoResume;
        public static ConfigEntry<string> resumeStaminaThresholdMode;
        public static ConfigEntry<float> resumeStaminaThresholdPercent;
        public static ConfigEntry<float> resumeStaminaThresholdValue;
        public static ConfigEntry<bool> staminaBarColor;
        public static ConfigEntry<bool> debugLog;

        private void Awake()
        {
            Log = base.Logger;
            Log.LogInfo("SprintControl has landed");

            enable = Config.Bind(
                "General",
                "Enable",
                true,
                "Enable or disable the mod entirely. Applies immediately."
            );

            resetSprintAtRest = Config.Bind(
                "General",
                "ResetSprintAtRest",
                true,
                "Turn the sprint toggle back on when the player stops moving, so the next move starts sprinting. Also ends a low-stamina stop: the next move sprints again at or above the stamina threshold without waiting for the resume threshold. Never overrides a manual walk toggle. Applies immediately."
            );

            runTapMaxSeconds = Config.Bind(
                "General",
                "RunTapMaxSeconds",
                0.25f,
                "Longest press on the Run button or gamepad Run button, in seconds, that counts as a tap and toggles sprint. A longer press only sprints while held. Set to 0 to disable Run tap toggling. Default 0.25. Applies immediately."
            );

            staminaThresholdMode = Config.Bind(
                "Stamina threshold",
                "StaminaThresholdMode",
                "Percent",
                new ConfigDescription(
                    "Unit used by the stamina threshold and the stamina bar colour. \"Percent\": StaminaThresholdPercent, a percentage of maximum stamina. \"Value\": StaminaThresholdValue, raw stamina points.",
                    new AcceptableValueList<string>("Percent", "Value")
                )
            );

            staminaThresholdPercent = Config.Bind(
                "Stamina threshold",
                "StaminaThresholdPercent",
                20f,
                new ConfigDescription(
                    "Turn the sprint toggle off while stamina is below this percentage of maximum stamina. Used when StaminaThresholdMode is \"Percent\". Holding HoldSprintKey still sprints while stamina lasts. Set to 0 to disable.",
                    new AcceptableValueRange<float>(0f, 100f)
                )
            );

            staminaThresholdValue = Config.Bind(
                "Stamina threshold",
                "StaminaThresholdValue",
                20f,
                "Turn the sprint toggle off while stamina is below this many stamina points. Used when StaminaThresholdMode is \"Value\". Capped to maximum stamina. Holding HoldSprintKey still sprints while stamina lasts. Set to 0 to disable."
            );

            staminaThresholdEnabled = Config.Bind(
                "Stamina threshold",
                "EnableStaminaThreshold",
                true,
                "Turn the sprint toggle off when stamina drops below the stamina threshold. Holding HoldSprintKey still sprints while stamina lasts. Applies immediately. StaminaThresholdShortcut toggles this option and the change is saved."
            );

            staminaThresholdShortcut = Config.Bind(
                "Stamina threshold",
                "StaminaThresholdShortcut",
                new KeyboardShortcut(KeyCode.LeftShift, KeyCode.LeftAlt),
                "Press to enable or disable EnableStaminaThreshold. Does not change the stamina threshold values."
            );

            staminaThresholdMessageOn = Config.Bind(
                "Stamina threshold",
                "StaminaThresholdMessageOn",
                "Stamina threshold: $hud_on",
                "Message shown when StaminaThresholdShortcut turns EnableStaminaThreshold on. Game localization tokens such as $hud_on and $hud_off follow the game language. Set to an empty string to show no message."
            );

            staminaThresholdMessageOff = Config.Bind(
                "Stamina threshold",
                "StaminaThresholdMessageOff",
                "Stamina threshold: $hud_off",
                "Message shown when StaminaThresholdShortcut turns EnableStaminaThreshold off. Game localization tokens such as $hud_on and $hud_off follow the game language. Set to an empty string to show no message."
            );

            holdSprintKey = Config.Bind(
                "General",
                "HoldSprintKey",
                new KeyboardShortcut(KeyCode.LeftShift),
                "Hold this key to sprint even below the stamina threshold. Holding never toggles sprint; releasing it restores the previous toggle state. A short tap on the Run button toggles sprint; holding the Run button, the gamepad Run button or this key only sprints while held; at 0 stamina, release and hold again to sprint. HoldWalkKey overrides it while held. Default LeftShift."
            );

            holdWalkKey = Config.Bind(
                "General",
                "HoldWalkKey",
                new KeyboardShortcut(KeyCode.LeftAlt),
                "Hold this key to stop sprinting, even while the sprint toggle or HoldSprintKey is active. Holding it does not toggle sprint; releasing it restores the previous state. Default LeftAlt."
            );

            autoResume = Config.Bind(
                "Auto resume",
                "AutoResumeSprint",
                true,
                "Turn sprint back on automatically once stamina recovers to the resume threshold after the stamina threshold turned it off. Stopping and moving again resets sprint earlier when ResetSprintAtRest is on. A manual walk toggle is never overridden."
            );

            resumeStaminaThresholdMode = Config.Bind(
                "Auto resume",
                "ResumeStaminaThresholdMode",
                "Percent",
                new ConfigDescription(
                    "Unit used by the stamina resume threshold. \"Percent\": ResumeStaminaThresholdPercent, a percentage of maximum stamina. \"Value\": ResumeStaminaThresholdValue, raw stamina points.",
                    new AcceptableValueList<string>("Percent", "Value")
                )
            );

            resumeStaminaThresholdPercent = Config.Bind(
                "Auto resume",
                "ResumeStaminaThresholdPercent",
                100f,
                new ConfigDescription(
                    "Stamina percentage at which sprint resumes automatically. Used when ResumeStaminaThresholdMode is \"Percent\". Set it at or above the stamina threshold to avoid rapid on/off switching. ResetSprintAtRest turns sprint back on earlier when the player stops and moves again.",
                    new AcceptableValueRange<float>(0f, 100f)
                )
            );

            resumeStaminaThresholdValue = Config.Bind(
                "Auto resume",
                "ResumeStaminaThresholdValue",
                100f,
                "Stamina points at which sprint resumes automatically. Used when ResumeStaminaThresholdMode is \"Value\". Capped to maximum stamina. Set it at or above the stamina threshold to avoid rapid on/off switching. ResetSprintAtRest turns sprint back on earlier when the player stops and moves again."
            );

            staminaBarColor = Config.Bind(
                "Stamina bar",
                "StaminaBarColor",
                true,
                "Colour the stamina bar by the stamina left: green when full, yellow above the stamina threshold, red below it. The bar uses the unit set by StaminaThresholdMode. Applies immediately."
            );

            debugLog = Config.Bind(
                "General",
                "DebugLog",
                false,
                "Log the sprint state to the BepInEx log on every update. Off by default, since it allocates and writes to disk continuously while enabled."
            );

            _harmony = new Harmony(PluginGUID);
            _harmony.PatchAll();
        }

        // Read the player stamina and a threshold option in the same unit, so every caller uses
        // the same clamping and the same percent/value choice. Mode selects between the percent
        // and value options, and the threshold is clamped to 0..scale.
        internal readonly struct StaminaReading
        {
            internal readonly float Stamina;
            internal readonly float Threshold;
            internal readonly float Scale;

            internal StaminaReading(
                Player player,
                ConfigEntry<string> mode,
                ConfigEntry<float> percent,
                ConfigEntry<float> value
            )
            {
                bool rawValue = mode.Value == "Value";
                Scale = rawValue ? player.GetMaxStamina() : 100f;
                Stamina = rawValue ? player.GetStamina() : player.GetStaminaPercentage() * 100f;
                float configured = rawValue ? value.Value : percent.Value;
                Threshold = Mathf.Clamp(configured, 0f, Scale);
            }
        }

        private void OnDestroy()
        {
            _harmony?.UnpatchSelf();
        }
    }
}
