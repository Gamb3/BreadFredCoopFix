// Bread & Fred - Co-op Fix (BepInEx 5 plugin)
//
// Fixes found by decompiling Assembly-CSharp.dll (EOSLobby, EOSLobbyManager):
//  1. EOSLobbyManager.CreateLobby leaves the old lobby and creates the new one without
//     waiting. When the "left" callback arrives it calls CurrentLobby.Clear(), which wipes
//     the NEW lobby (owner/id). Result: "Current player is not lobby owner!".
//  2. Hosting calls NetworkManager.StartHost() while an old NGO session may still be running,
//     so it returns false ("Failed to start NGO in host mode").
//  3. EOSLobby.HostingFailed never shuts NGO down, so every later host attempt fails too.
//  4. Joining waits silently forever unless the code box contains exactly 6 characters and
//     the edit is "ended" (Enter / deselect). Pasted codes with spaces/newlines, or entering
//     the code with a controller, stall the join with no log and no error.
//  5. Opening the character-select screen right after Join steals focus from the code box,
//     so the code can't be typed, Space does nothing, and the Host key turns the joiner
//     into a host. The box is re-focused, and menu keys are blocked while typing in it.
//
// Every step is logged with the prefix [CoopFix] to Player.log and BepInEx\LogOutput.log.

using System;
using System.Collections;
using System.Reflection;
using System.Text;
using BepInEx;
using Epic.OnlineServices;
using Epic.OnlineServices.Lobby;
using HarmonyLib;
using PlayEveryWare.EpicOnlineServices.Samples;
using TMPro;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.EventSystems;

namespace BreadFredCoopFix
{
    [BepInPlugin("local.breadfred.coopfix", "Bread & Fred Co-op Fix", "1.1.0")]
    public class CoopFixPlugin : BaseUnityPlugin
    {
        private void Awake()
        {
            new Harmony("local.breadfred.coopfix").PatchAll(typeof(CoopFixPlugin).Assembly);
            Debug.Log("[CoopFix] Loaded, patches applied.");
        }
    }

    internal static class Fields
    {
        public static readonly AccessTools.FieldRef<EOSLobbyManager, Lobby> CurrentLobby =
            AccessTools.FieldRefAccess<EOSLobbyManager, Lobby>("CurrentLobby");

        public static readonly AccessTools.FieldRef<EOSLobby, bool> WaitingForCode =
            AccessTools.FieldRefAccess<EOSLobby, bool>("_waitingForCode");

        public static readonly AccessTools.FieldRef<EOSLobby, TMP_InputField> LobbyIdInput =
            AccessTools.FieldRefAccess<EOSLobby, TMP_InputField>("_lobbyIdInputField");
    }

    // ---------------------------------------------------------------- Fix 1: lobby race
    [HarmonyPatch(typeof(EOSLobbyManager), "OnLeaveLobbyCompleted")]
    internal static class LeaveLobbyRacePatch
    {
        private static bool Prefix(EOSLobbyManager __instance, ref LeaveLobbyCallbackInfo data)
        {
            if (data.ResultCode != Result.Success)
                return true;

            Lobby current = Fields.CurrentLobby(__instance);
            string leftId = data.LobbyId;
            if (current == null || string.IsNullOrEmpty(leftId))
                return true;

            bool currentIsAnotherLobby = string.IsNullOrEmpty(current.Id)
                ? current._BeingCreated            // new lobby still being created
                : current.Id != leftId;            // new lobby already has its own id

            if (!currentIsAnotherLobby)
                return true;                       // we really left the current lobby: original clears it

            Debug.Log($"[CoopFix] Left old lobby {leftId}; NOT clearing the new lobby '{current.Id}'.");
            (data.ClientData as EOSLobbyManager.OnLobbyCallback)?.Invoke(Result.Success);
            return false;
        }
    }

    // ---------------------------------------------------------------- Fix 2: stale NGO session
    [HarmonyPatch(typeof(EOSLobby), "CreateLobbyCompleted")]
    internal static class CreateLobbyCompletedPatch
    {
        private static bool _bypass;
        private const float ShutdownTimeoutSeconds = 5f;

        private static bool Prefix(EOSLobby __instance, Result result, MethodBase __originalMethod)
        {
            if (_bypass || result != Result.Success)
                return true;

            NetworkManager nm = NetworkManager.Singleton;
            if (nm == null || (!nm.IsListening && !nm.ShutdownInProgress))
                return true;

            Debug.Log("[CoopFix] Old network session still running; shutting it down before hosting.");
            __instance.StartCoroutine(ShutdownThenHost(__instance, result, __originalMethod));
            return false;
        }

        private static IEnumerator ShutdownThenHost(EOSLobby lobby, Result result, MethodBase original)
        {
            NetworkManager nm = NetworkManager.Singleton;
            if (nm.IsListening && !nm.ShutdownInProgress)
                nm.Shutdown();

            float waited = 0f;
            while (nm != null && (nm.IsListening || nm.ShutdownInProgress) && waited < ShutdownTimeoutSeconds)
            {
                yield return null;
                waited += Time.unscaledDeltaTime;
            }
            Debug.Log($"[CoopFix] Old session closed after {waited:0.00}s (listening={nm?.IsListening}); starting host.");

            _bypass = true;
            try
            {
                original.Invoke(lobby, new object[] { result });
            }
            catch (Exception e)
            {
                Debug.LogException(e);
            }
            finally
            {
                _bypass = false;
            }
        }
    }

    // ---------------------------------------------------------------- Fix 3: cleanup after failure
    [HarmonyPatch(typeof(EOSLobby), "HostingFailed")]
    internal static class HostingFailedPatch
    {
        private static void Prefix()
        {
            NetworkManager nm = NetworkManager.Singleton;
            if (nm != null && nm.IsListening && !nm.ShutdownInProgress)
            {
                Debug.Log("[CoopFix] Hosting failed; shutting down the network session so the next attempt can work.");
                nm.Shutdown();
            }
        }
    }

    // ---------------------------------------------------------------- Fix 4: room code entry
    internal static class RoomCode
    {
        public const int Length = 6;

        public static string Normalize(string raw)
        {
            if (string.IsNullOrEmpty(raw))
                return string.Empty;
            var sb = new StringBuilder(Length);
            foreach (char c in raw.ToUpperInvariant())
            {
                if ((c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9'))
                {
                    sb.Append(c);
                    if (sb.Length == Length)
                        break;
                }
            }
            return sb.ToString();
        }
    }

    [HarmonyPatch(typeof(EOSLobby), "Start")]
    internal static class LobbyStartPatch
    {
        private static void Postfix(EOSLobby __instance)
        {
            TMP_InputField input = Fields.LobbyIdInput(__instance);
            if (input == null)
            {
                Debug.LogWarning("[CoopFix] Room code input field not found; code-entry fix disabled.");
                return;
            }

            // Let pasted text with extra spaces/newlines in, then clean it up ourselves.
            input.characterLimit = 0;
            input.onValueChanged.AddListener(value => OnCodeChanged(__instance, input, value));
        }

        private static void OnCodeChanged(EOSLobby lobby, TMP_InputField input, string value)
        {
            string code = RoomCode.Normalize(value);
            if (code != value)
            {
                input.SetTextWithoutNotify(code);
                input.caretPosition = code.Length;
            }

            if (code.Length == RoomCode.Length && Fields.WaitingForCode(lobby))
            {
                Debug.Log($"[CoopFix] Room code entered: {code}; searching automatically.");
                Fields.WaitingForCode(lobby) = false;
            }
        }
    }

    [HarmonyPatch(typeof(EOSLobby), "OnInputFieldEndEdit")]
    internal static class EndEditPatch
    {
        private static void Prefix(TMP_InputField input)
        {
            if (input == null)
                return;
            string code = RoomCode.Normalize(input.text);
            if (code != input.text)
                input.SetTextWithoutNotify(code);
            if (code.Length != RoomCode.Length)
                Debug.Log($"[CoopFix] Room code '{code}' has {code.Length} characters; it needs {RoomCode.Length}.");
        }
    }

    // ---------------------------------------------------------------- Fix 5: join input focus
    // After Join, MultiplayerPopupController.LogInSuccess switches to the CharacterSelect
    // screen, whose UIController.Enter() selects its default button. That steals focus from
    // the room-code box (onEndEdit fires with ""), so typing goes nowhere, Submit/Space is
    // ignored because IsConnecting is true, and the Host key can start a host instead.
    internal static class JoinState
    {
        public static bool WaitingForCode(out EOSLobby lobby, out TMP_InputField input)
        {
            lobby = EOSLobby.Instance;
            input = null;
            if (lobby == null || !lobby.IsConnecting || !Fields.WaitingForCode(lobby))
                return false;
            input = Fields.LobbyIdInput(lobby);
            return input != null && input.gameObject.activeInHierarchy;
        }

        public static bool EscapePressed()
        {
            try { return Input.GetKeyDown(KeyCode.Escape); }
            catch (InvalidOperationException) { return false; }
        }
    }

    [HarmonyPatch(typeof(UIManager), "Update")]
    internal static class KeepCodeBoxFocusedPatch
    {
        private static bool _loggedRefocus;

        private static void Postfix()
        {
            if (!JoinState.WaitingForCode(out _, out TMP_InputField input) || !input.interactable)
            {
                _loggedRefocus = false;
                return;
            }
            if (input.isFocused)
                return;

            if (!_loggedRefocus)
            {
                Debug.Log("[CoopFix] Room code box lost focus (menu took it); giving it back.");
                _loggedRefocus = true;
            }
            input.onFocusSelectAll = false;   // don't select-all and overwrite what was typed
            EventSystem es = EventSystem.current;
            if (es != null && es.currentSelectedGameObject != input.gameObject)
                es.SetSelectedGameObject(input.gameObject);
            input.ActivateInputField();
        }
    }

    [HarmonyPatch(typeof(UIManager), "ManageInput")]
    internal static class BlockMenuKeysWhileTypingPatch
    {
        // While the code box is focused, keys typed into it must not also fire menu actions
        // (host, submit, page...). Escape is still let through so the join can be cancelled.
        private static bool Prefix()
        {
            if (!JoinState.WaitingForCode(out _, out TMP_InputField input) || !input.isFocused)
                return true;
            return JoinState.EscapePressed();
        }
    }

    [HarmonyPatch(typeof(UIControllers.CharacterSelectionController), "ManageHostInput")]
    internal static class NoHostWhileJoiningPatch
    {
        private static bool Prefix()
        {
            EOSLobby lobby = EOSLobby.Instance;
            if (lobby != null && lobby.IsConnecting)
            {
                Debug.Log("[CoopFix] Ignored the Host key because a join is in progress.");
                return false;
            }
            return true;
        }
    }

    // ---------------------------------------------------------------- Extra logging
    [HarmonyPatch(typeof(EOSLobby), nameof(EOSLobby.StartClient))]
    internal static class StartClientLogPatch
    {
        private static void Postfix() =>
            Debug.Log("[CoopFix] Join pressed; waiting for a 6-character room code.");
    }

    [HarmonyPatch(typeof(EOSLobby), nameof(EOSLobby.StartHost))]
    internal static class StartHostLogPatch
    {
        private static void Postfix(bool __result) =>
            Debug.Log($"[CoopFix] Host pressed (started={__result}).");
    }
}
