# PvPEAK Contour Tool

This is a separate, local BepInEx 5 plugin for recording the lobby arena. It does not start a game mode or synchronize contours with other players.

Build the solution in Release and copy `artifacts/bin/PvPEAK.ContourTool/release/PvPEAK.ContourTool.dll` to the game's `BepInEx/plugins` directory. Remove the DLL when finished. The tool does not require the PvPEAK plugin to be installed.

In the lobby, stand on the surface to be recorded, close menus, and use:

- **F6**: add a point to the spawn perimeter (cyan).
- **F7**: add a point to the summit perimeter (yellow).
- **F8 twice within four seconds**: erase both contours, including their saved file contents.
- **F5**: hide or show the tool and its lines. Other keys only work while it is visible.

Walk around each perimeter in order; at least three points are needed for a closed outline. Markers and straight lines show the recorded points; the closing segment appears after the third point. Keep the contour free of crossings. Record summit points while standing on the flat summit surface. The tool records the surface hit directly below the character, so inspect the markers for unexpected objects or edges.

Every point is saved automatically in `BepInEx/config/PvPEAK.contours.json` with the active scene name and world-space XYZ coordinates. The file is reloaded after restarting the game, and editing is blocked in a different scene. Save this file for use in the later game-mode implementation. If loading fails, inspect the BepInEx log and back up the file before resetting it. Lines and controls are local to the person running the tool.

The future summit height tolerance and standing/climbing rules are not applied by this recording tool.
