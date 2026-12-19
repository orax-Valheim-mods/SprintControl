using HarmonyLib;

namespace SprintControl;

[HarmonyPatch(typeof(Player), nameof(Player.SetLocalPlayer))]
internal static class PlayerSetLocalPlayerPatch
{
    private static void Postfix()
    {
        PlayerSetControlsPatch.ResetState();
    }
}
