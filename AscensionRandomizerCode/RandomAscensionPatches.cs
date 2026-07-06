using System;
using System.Collections.Generic;
using System.Reflection;
using Godot;
using HarmonyLib;
using MegaCrit.Sts2.Core.Multiplayer.Game.Lobby;
using MegaCrit.Sts2.Core.Nodes.Screens.CharacterSelect;

namespace AscensionRandomizer.AscensionRandomizerCode;

internal static class RandomAscensionState
{
    public const int RandomOptionBaseAscension = 10;
    public const int RandomOptionUiLevel = RandomOptionBaseAscension + 1;

    private static readonly object Sync = new();
    private static readonly HashSet<StartRunLobby> EnabledLobbies = new();
    private static readonly Dictionary<StartRunLobby, int> PendingRolledAscension = new();

    public static bool IsUiOptionEnabled(StartRunLobby lobby)
    {
        return lobby.MaxAscension == RandomOptionBaseAscension;
    }

    public static void SetEnabled(StartRunLobby lobby, bool enabled)
    {
        lock (Sync)
        {
            if (enabled)
            {
                EnabledLobbies.Add(lobby);
            }
            else
            {
                EnabledLobbies.Remove(lobby);
                PendingRolledAscension.Remove(lobby);
            }
        }
    }

    public static bool IsEnabled(StartRunLobby lobby)
    {
        lock (Sync)
        {
            return EnabledLobbies.Contains(lobby);
        }
    }

    public static void Clear(StartRunLobby lobby)
    {
        lock (Sync)
        {
            EnabledLobbies.Remove(lobby);
            PendingRolledAscension.Remove(lobby);
        }
    }

    public static void SetRolledValue(StartRunLobby lobby, int ascension)
    {
        lock (Sync)
        {
            PendingRolledAscension[lobby] = ascension;
        }
    }

    public static bool TryTakeRolledValue(StartRunLobby lobby, out int ascension)
    {
        lock (Sync)
        {
            if (!PendingRolledAscension.TryGetValue(lobby, out ascension))
            {
                return false;
            }

            PendingRolledAscension.Remove(lobby);
            return true;
        }
    }
}

[HarmonyPatch]
internal static class NAscensionPanelSetAscensionLevelPatch
{
    private static Type? TargetType()
    {
        return AccessTools.TypeByName("MegaCrit.Sts2.Core.Nodes.Screens.CharacterSelect.NAscensionPanel");
    }

    private static MethodBase? TargetMethod()
    {
        Type? type = TargetType();
        return type == null ? null : AccessTools.Method(type, "SetAscensionLevel", new[] { typeof(int) });
    }

    [HarmonyPostfix]
    private static void Postfix(object __instance, int __0)
    {
        if (__0 != RandomAscensionState.RandomOptionUiLevel)
        {
            return;
        }

        RandomAscensionUi.ApplyRandomCopy(__instance);
    }
}

[HarmonyPatch]
internal static class NAscensionPanelSetMaxAscensionPatch
{
    private static Type? TargetType()
    {
        return AccessTools.TypeByName("MegaCrit.Sts2.Core.Nodes.Screens.CharacterSelect.NAscensionPanel");
    }

    private static MethodBase? TargetMethod()
    {
        Type? type = TargetType();
        return type == null ? null : AccessTools.Method(type, "SetMaxAscension", new[] { typeof(int) });
    }

    [HarmonyPostfix]
    private static void Postfix(object __instance, int __0)
    {
        if (__0 != RandomAscensionState.RandomOptionUiLevel)
        {
            return;
        }

        RandomAscensionUi.ApplyRandomCopy(__instance);
    }
}

internal static class RandomAscensionUi
{
    private const string RandomTitle = "Random";
    private const string RandomDescription = "Embark on a random Ascension level";

    public static void ApplyRandomCopy(object panelInstance)
    {
        if (panelInstance is not Node panel)
        {
            return;
        }

        if (!IsRandomLevelSelected(panelInstance))
        {
            return;
        }

        foreach (Node node in TraverseNodes(panel))
        {
            string? currentText = GetNodeText(node);
            if (string.IsNullOrEmpty(currentText))
            {
                continue;
            }

            string lowerName = node.Name.ToString().ToLowerInvariant();
            if (lowerName.Contains("title"))
            {
                SetNodeText(node, RandomTitle);
            }
            else if (lowerName.Contains("description") || lowerName.Contains("desc"))
            {
                SetNodeText(node, RandomDescription);
            }
            else if (currentText.Trim() == RandomAscensionState.RandomOptionUiLevel.ToString())
            {
                SetNodeText(node, "??");
            }
        }
    }

    private static bool IsRandomLevelSelected(object panelInstance)
    {
        object? ascensionValue = Traverse.Create(panelInstance).Property("Ascension").GetValue();
        return ascensionValue is int ascension && ascension == RandomAscensionState.RandomOptionUiLevel;
    }

    private static IEnumerable<Node> TraverseNodes(Node root)
    {
        Queue<Node> queue = new();
        queue.Enqueue(root);
        while (queue.Count > 0)
        {
            Node current = queue.Dequeue();
            yield return current;
            foreach (Node child in current.GetChildren())
            {
                queue.Enqueue(child);
            }
        }
    }

    private static string? GetNodeText(Node node)
    {
        PropertyInfo? textProperty = node.GetType().GetProperty("Text", BindingFlags.Instance | BindingFlags.Public);
        if (textProperty?.PropertyType == typeof(string) && textProperty.GetMethod != null)
        {
            return textProperty.GetValue(node) as string;
        }

        return null;
    }

    private static void SetNodeText(Node node, string value)
    {
        MethodInfo? autoSizeMethod = node.GetType().GetMethod("SetTextAutoSize", BindingFlags.Instance | BindingFlags.Public, null, new[] { typeof(string) }, null);
        if (autoSizeMethod != null)
        {
            autoSizeMethod.Invoke(node, new object[] { value });
            return;
        }

        PropertyInfo? textProperty = node.GetType().GetProperty("Text", BindingFlags.Instance | BindingFlags.Public);
        if (textProperty?.PropertyType == typeof(string) && textProperty.SetMethod != null)
        {
            textProperty.SetValue(node, value);
        }
    }
}

[HarmonyPatch(typeof(NCharacterSelectScreen), "MaxAscensionChanged")]
internal static class NCharacterSelectScreenMaxAscensionChangedPatch
{
    [HarmonyPostfix]
    private static void Postfix(NCharacterSelectScreen __instance)
    {
        StartRunLobby lobby = __instance.Lobby;
        if (lobby == null)
        {
            return;
        }

        if (!RandomAscensionState.IsUiOptionEnabled(lobby))
        {
            RandomAscensionState.SetEnabled(lobby, false);
            return;
        }

        object? panel = Traverse.Create(__instance).Field("_ascensionPanel").GetValue();
        Traverse.Create(panel).Method("SetMaxAscension", RandomAscensionState.RandomOptionUiLevel).GetValue();
        RandomAscensionUi.ApplyRandomCopy(panel!);
    }
}

[HarmonyPatch(typeof(NCharacterSelectScreen), "OnSubmenuOpened")]
internal static class NCharacterSelectScreenOnSubmenuOpenedPatch
{
    [HarmonyPostfix]
    private static void Postfix(NCharacterSelectScreen __instance)
    {
        StartRunLobby lobby = __instance.Lobby;
        if (lobby != null)
        {
            RandomAscensionState.SetEnabled(lobby, false);
        }
    }
}

[HarmonyPatch(typeof(NCharacterSelectScreen), "AscensionChanged")]
internal static class NCharacterSelectScreenAscensionChangedPatch
{
    [HarmonyPostfix]
    private static void Postfix(NCharacterSelectScreen __instance)
    {
        StartRunLobby lobby = __instance.Lobby;
        if (lobby == null || !RandomAscensionState.IsEnabled(lobby))
        {
            return;
        }

        object? panel = Traverse.Create(__instance).Field("_ascensionPanel").GetValue();
        Traverse.Create(panel).Method("SetAscensionLevel", RandomAscensionState.RandomOptionUiLevel).GetValue();
        RandomAscensionUi.ApplyRandomCopy(panel!);
    }
}

[HarmonyPatch(typeof(StartRunLobby), "SyncAscensionChange")]
internal static class StartRunLobbySyncAscensionChangePatch
{
    [HarmonyPrefix]
    private static void Prefix(StartRunLobby __instance, ref int __0)
    {
        if (!RandomAscensionState.IsUiOptionEnabled(__instance))
        {
            RandomAscensionState.SetEnabled(__instance, false);
            return;
        }

        if (__0 == RandomAscensionState.RandomOptionUiLevel)
        {
            RandomAscensionState.SetEnabled(__instance, true);
            __0 = RandomAscensionState.RandomOptionBaseAscension;
            return;
        }

        RandomAscensionState.SetEnabled(__instance, false);
    }
}

[HarmonyPatch(typeof(StartRunLobby), "BeginRunLocally")]
internal static class StartRunLobbyBeginRunLocallyPatch
{
    [HarmonyPrefix]
    private static void Prefix(StartRunLobby __instance, string __0)
    {
        if (!RandomAscensionState.IsEnabled(__instance))
        {
            return;
        }

        int maxAscension = Math.Max(0, __instance.MaxAscension);
        int rolledAscension = RollAscension(__0, maxAscension);

        Traverse.Create(__instance).Property("Ascension").SetValue(rolledAscension);
        RandomAscensionState.SetRolledValue(__instance, rolledAscension);
    }

    [HarmonyPostfix]
    private static void Postfix(StartRunLobby __instance)
    {
        if (RandomAscensionState.TryTakeRolledValue(__instance, out int rolledAscension))
        {
            MainFile.Logger.Info($"Random ascension rolled after run start: A{rolledAscension}");
        }

        RandomAscensionState.SetEnabled(__instance, false);
    }

    private static int RollAscension(string seed, int maxAscensionInclusive)
    {
        int deterministicSeed = HashCode.Combine(seed, "AscensionRandomizer.RollAscension.v1");
        Random random = new(deterministicSeed);
        return random.Next(maxAscensionInclusive + 1);
    }
}
