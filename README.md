# Bread & Fred – Co-op Fix (unofficial)

An unofficial [BepInEx](https://github.com/BepInEx/BepInEx) mod that fixes the online co-op bugs in the Steam version of **Bread & Fred**: hosting getting stuck and the join screen not accepting a room code.

> Not affiliated with or endorsed by the developers of Bread & Fred. Use at your own risk.

## Download & install

1. Download **`BreadFredCoopFix-install.zip`** from the [latest release](../../releases/latest).
2. Close the game.
3. In Steam: right-click **Bread & Fred** → **Manage** → **Browse local files**.
4. Extract **everything** from the zip into that folder (next to `Bread&Fred.exe`).
5. Start the game from Steam as usual.

**Both players should install it.** The hosting fixes act on the host's PC and the join fixes on the joining player's PC.

### How to play online

1. One player presses **Host**. A 6-character room code appears and is copied to the clipboard.
2. The other player presses **Join** and types or pastes the code. There's no need to press Enter: the search starts by itself after 6 characters.
3. Once the second player has connected, both can press the join key on the character screen. (The host can't pick a character until someone has connected; the game is designed that way.)

### Uninstall

Delete these from the game folder: the `BepInEx` folder, `winhttp.dll`, `doorstop_config.ini`, `.doorstop_version`, `changelog.txt`.

> Some antivirus programs flag `winhttp.dll`. It's BepInEx's loader (Unity Doorstop), which is how the mod gets into the game: a known false positive.

## What it fixes

| Symptom | Cause in the game code | Fix |
|---|---|---|
| Hosting fails with `Current player is not lobby owner!` | `EOSLobbyManager.CreateLobby` leaves the old lobby and creates the new one without waiting. The "left" callback then runs `CurrentLobby.Clear()`, which wipes the **new** lobby. | Only clear when the lobby that was left is still the current one. |
| `Failed to start NGO in host mode`, and every later attempt also fails until a restart | `NetworkManager.StartHost()` is called while the previous Netcode session is still running, and `EOSLobby.HostingFailed` never shuts it down. | Shut down any old session and wait for it to close before hosting, and shut down after a failed host. |
| After pressing **Join** you can't type the code, Space does nothing, and the Host key turns you into a host | Opening the character-select screen right after Join moves the menu selection, which takes focus away from the code box. The game then waits forever for a code nobody can type. | Give the code box its focus back, block menu keys while typing in it, and ignore the Host key during a join. |
| Pasted codes don't work | The game only proceeds on exactly 6 characters plus Enter, so pasted spaces or line breaks block it with no message. | Strip spaces and invalid characters, convert to uppercase, and search automatically once 6 characters are in. |

Every step is logged with a `[CoopFix]` prefix to
`%USERPROFILE%\AppData\LocalLow\SandCastles\Bread_Fred\Player.log`. Include that file when reporting a problem, **after deleting the line that starts with `SteamToken:`**.

## Building from source

Requirements: the [.NET SDK](https://dotnet.microsoft.com/download) (8 or newer), the game installed, and BepInEx 5 (x64) extracted into the game folder.

```
cd src
dotnet build -c Release
```

Output: `src/bin/Release/BreadFredCoopFix.dll`. Copy it to `<game>/BepInEx/plugins/`.
If the game isn't in the default Steam folder, add `-p:GameDir="D:\path\to\Bread & Fred"`.

The patches use [Harmony](https://github.com/pardeike/Harmony) to change game methods in memory at startup. No game files are modified.

## Credits & licenses

- Mod source: MIT, see [LICENSE](LICENSE).
- The release zip bundles **BepInEx 5.4.23.2** (LGPL-2.1, https://github.com/BepInEx/BepInEx), which includes HarmonyX, MonoMod and Mono.Cecil (MIT).
- Bread & Fred and its code belong to its developers. This repository contains none of the game's code or files.
