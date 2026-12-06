using GorillaLocomotion;
using HarmonyLib;
using UnityEngine;

namespace ShibaGTGenesisReborn.Patches
{
    [HarmonyPatch(typeof(GhostReactorShiftManager), "TeleportLocalPlayerIfOutOfBounds")]
    public class GhostReactorOutOfBoundsPatch
    {
        private static bool Prefix() => false;
    }
}
