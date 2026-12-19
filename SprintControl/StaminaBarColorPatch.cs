using HarmonyLib;
using UnityEngine;

namespace SprintControl;

[HarmonyPatch(typeof(Hud), "UpdateStamina")]
internal static class StaminaBarColorPatch
{
    private static readonly Color LowColor = new Color(0.95f, 0.25f, 0.2f);
    private static readonly Color MidColor = new Color(1f, 0.85f, 0.15f);
    private static readonly Color HighColor = new Color(0.25f, 0.9f, 0.3f);

    private static void Postfix(Hud __instance, Player __0)
    {
        GuiBar slow = __instance.m_staminaBar2Slow;
        GuiBar fast = __instance.m_staminaBar2Fast;
        if (slow == null || fast == null || __0 == null)
        {
            return;
        }

        float max = __0.GetMaxStamina();
        if (!SprintControl.enable.Value || !SprintControl.staminaBarColor.Value || max <= 0f)
        {
            slow.ResetColor();
            fast.ResetColor();
            return;
        }

        // The bar follows the threshold unit, so the red zone always matches the sprint cutoff.
        SprintControl.StaminaReading reading = new SprintControl.StaminaReading(
            __0,
            SprintControl.staminaThresholdMode,
            SprintControl.staminaThresholdPercent,
            SprintControl.staminaThresholdValue
        );

        Color color;
        if (SprintControl.staminaThresholdEnabled.Value && reading.Stamina < reading.Threshold)
        {
            color = LowColor;
        }
        else
        {
            float span = reading.Scale - reading.Threshold;
            float t = span > 0f ? Mathf.Clamp01((reading.Stamina - reading.Threshold) / span) : 0f;
            color = Color.Lerp(MidColor, HighColor, t);
        }

        // Only the fast bar follows a continuous drain: the slow bar keeps its old width
        // while stamina keeps falling, so painting it would cover the bar that shrinks.
        fast.SetColor(color);
    }
}
