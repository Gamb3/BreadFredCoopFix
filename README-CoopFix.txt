Bread & Fred - Co-op Fix (unofficial mod)
=========================================

INSTALL
1. Close the game.
2. In Steam: right-click Bread & Fred > Manage > Browse local files.
3. Extract everything in this zip into that folder (next to Bread&Fred.exe).
4. Start the game normally from Steam.

WHAT IT FIXES
- Hosting getting stuck ("Failed to start NGO in host mode" / "not lobby owner").
- Join: the room code box no longer loses focus when the character screen opens, so
  the code can actually be typed; menu keys (incl. Host) are ignored while typing.
- Room code entry: spaces/line breaks from a pasted code are removed, the code is made
  uppercase, and the search starts automatically once 6 characters are entered
  (no Enter needed - works with a controller too).

IF IT STILL FAILS
Send this file (delete the line starting with "SteamToken:" first):
  %USERPROFILE%\AppData\LocalLow\SandCastles\Bread_Fred\Player.log
Lines starting with [CoopFix] show what happened.

UNINSTALL
Delete from the game folder: BepInEx (folder), winhttp.dll, doorstop_config.ini,
.doorstop_version, changelog.txt
