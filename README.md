# KK_StudioQoL

[繁體中文](README.zh-TW.md)

A collection of quality-of-life features for Koikatsu CharaStudio: random card picking in the card lists, scene durations, Favorite / History / Most Used folders, and hotkeys for selecting female characters, freeing hair from colliders and removing mosaic.

## Upgrading from KK_RandomCardPicker

This plugin used to be called KK_RandomCardPicker. When upgrading, delete the old `KK_RandomCardPicker.dll` from `BepInEx/plugins` (if both are present the new version will not load, and the log says why). On first launch the old config file (`BepInEx/config/vaz1306011.KK_RandomCardPicker.cfg`) and the `BepInEx/cache/KK_RandomCardPicker.*.tsv` caches are renamed automatically, so your settings, scene durations, usage counts and copy links are kept.

## Random card

Adds a **Random** button to the [BrowserFolders](https://github.com/ManlyMarco/Illusion_BrowserFolders) folder window that picks a random card from the selected folder:

- **Character cards**: selects a random card. Keep pressing Random to pick another one, then press Load / Change yourself when you like it.
- **Scene cards**: selects a random card and opens the Load / Import / Delete panel. Keep pressing Random if you don't like it.
- **Right-click Random**: goes back to the card the previous Random press picked (character and scene cards are tracked separately, up to 100 entries).

Random is the first button in the folder window. Below it, **Expand all** / **Collapse all** open or close the whole folder tree at once (BrowserFolders keeps the path to the selected folder open, so Collapse all leaves that path expanded).

## Scene durations

- Reads the animation length that the Timeline plugin stores in scene cards (without loading the scene).
- The preview image in the load panel and the bottom-right corner of every thumbnail in the list show the scene's duration. Scenes without Timeline show `No timeline`.
- F1 setting `Scene > Random minimum duration (seconds)`: Random only picks scenes at least this long. 0 means no limit.
- F1 setting `Scene > List minimum duration (seconds)`: the load list only shows scenes at least this long. 0 means no limit. Takes effect after the list is refreshed (reopen the list or press Refresh thumbnails).
- The Random button shows "matching cards / total cards in scope", with `...` while a background scan is running.
- Scan results are stored in `BepInEx/cache/KK_StudioQoL.durations.tsv`. The first scan of a whole folder takes a while; after that only new or modified cards are read.

## Scene pages

- With the mouse over the thumbnails in the scene load list, the mouse wheel changes the page: down for the next page, up for the previous one.
- Scrolling down on the last page moves on to the next folder in the folder tree, starting at its first page; scrolling up on the first page goes back to the last page of the previous folder. A fast spin moves as many pages as notches scrolled. Folders are taken in the order of the fully expanded tree, and folders without scenes are skipped. It stops at the start and end of the tree, and does not switch folders while Favorite / History / Most Used is selected.
- When the wheel moves to a folder that was collapsed in the folder tree, the tree opens to it; the nodes opened for it are collapsed again when the wheel moves on to another folder, and stay open if you select another folder yourself.
- After changing the page, the page number list on the left scrolls so the current page stays in view.
- The wheel does nothing while the Load / Import / Delete panel is open.

## Favorite

- A **Favorite** node is added at the top of the folder tree (on the same level as scene / female / male). Clicking it opens your favorites list, and Random works inside it too.
- Star in the top-right corner of the card preview: click it to copy the selected card to `UserData/Favorite/<scene|female|male>` (the original file is untouched), click again to remove it. A filled star means the card is already a favorite.
- Clicking the star inside the Favorite folder deletes that copy. The star turns grey but the card stays in the list; click again to restore it. It disappears the next time the list is reloaded.

## History

- The **History** node below Favorite in the folder tree lists recently used scene and character cards.
- When you press Load / Import on a scene or Load / Change on a character, the card is copied to `UserData/History/<scene|female|male>` with its modified time set to now, so the newest one is at the top when the list is sorted by date (the original file is untouched). Using the same card again only moves it to the top.
- F1 setting `History > Maximum cards per type`: how many cards to keep per type. The oldest ones are deleted beyond that. Default 50, 0 means no limit.
- The character list switches to sorting by date (newest first) when you enter History; the scene list already does.
- You can also star cards in History to add them to favorites, and Random works inside it too.
- New entries appear after the list is refreshed (reopen the list or press Refresh thumbnails).
- Saving a scene while Favorite, History or Most Used is selected saves it to the default `UserData/studio/scene` instead, since cards in these folders are deleted when unstarred or past the limit.

## Most Used

- The **Most Used** node below History in the folder tree lists cards by how often they were used, most used first. Ties are ordered by most recently used.
- Usage is counted the same way as History (each Load / Import / Change counts once), per file name, and stored in `BepInEx/cache/KK_StudioQoL.usage.tsv`. Cards with the same file name in different folders are counted together.
- Cards are copied to `UserData/MostUsed/<scene|female|male>` and their modified time is used for the ranking, so the most used ones are at the top when the list is sorted by date. The character list switches to sorting by date automatically when you enter it.
- F1 setting `History > Maximum most used cards per type`: how many cards to keep per type. Default 50, 0 means no limit.

## Sync with original files

- Cards in Favorite / History / Most Used are copies, but they remember where the original file is: when the original is modified (for example overwritten from the Maker), the copy is updated from it the next time the list is opened or the card is loaded from these folders. The copy's modified time (used for sorting) is kept.
- Starring a card in History / Most Used, or loading a card from Favorite and recording it in History, always records the original card.
- If the original file is deleted or moved, the existing copy is kept. The links are stored in `BepInEx/cache/KK_StudioQoL.links.tsv`. Copies made before this feature existed have no link and are not synced.
- When a card in Favorite / History / Most Used is selected, an **Original** button appears in the row of the game's buttons (scene panel: between Import and Cancel; character list: below Load / Change and the buttons other plugins add under them), and the buttons are narrowed a little to make room: it switches the folder tree to the folder of the card's original and selects it there. It is greyed out for copies without a link or whose original is gone.
- F1 settings under `Buttons`: hide the scene panel's Load / Import / Cancel / Delete buttons or the Original button. Delete stays at the right edge and the remaining buttons line up from the left.

## Scene load panel

- Clicking outside the Load / Import / Delete panel or pressing Esc closes it, same as Cancel. Clicking another thumbnail behind the panel selects that card instead. With no panel open, Esc closes the scene load window itself.

## Select female characters

- A hotkey (default `Ctrl+Shift+F`) selects the female characters in the current scene. Characters with the same name are selected together.
- Selection starts with the topmost female character in the workspace. If the scene has female characters with different names, press the hotkey again to move to the next name further down. After the last one it goes back to the top.
- Change the hotkey with the F1 setting `Character > Select female characters`.
- After selecting, the workspace expands the characters' parent objects and scrolls to the character.
- The selected characters are briefly tinted green, so you can see right away who was picked (Studio objects attached to them are not tinted).

## Hotkeys with a Chinese / Japanese input method

- A Chinese / Japanese input method takes Shift for switching its own mode, so hotkeys with Shift used to do nothing until you switched to English. The input method is now turned off for the studio while no text field has focus, and turned back on when you click into one, so names can still be typed in Chinese / Japanese.
- Turn this off with the F1 setting `General > Turn off IME outside text fields`.

## Keep the original uncensor

- When a replaced character comes with another Uncensor Selector choice (body / penis / balls) than the character originally in its place in the scene, a prompt shows left of the workspace. **Use original** gives it the original's choice.
- After that, replaced characters get the original choice without asking until another scene is loaded or the scene is reset. **Ignore** leaves them as they are. The prompt is shown only once per scene, whichever you press.
- For a female character whose penis isn't shown only the body is compared. The choice actually in use is compared: for a card without one, that is Uncensor Selector's default or random pick.
- Needs Uncensor Selector. Turn the prompt off with the F1 setting `Character > Prompt to keep uncensor after changing character`.

## Hide white balls

- A scene item whose mod isn't installed shows up as a white ball. After loading a scene with such items, a prompt shows left of the workspace; **Hide** hides the balls.
- Only the balls are hidden, items attached under them stay. Nothing is saved into the scene: loading it again shows them.
- Turn the prompt off with the F1 setting `Scene > Prompt to hide white balls`.

## Prompts

- The prompts (original uncensor, hair collider block, white balls) appear left of the workspace by default, stacked downwards when both are open.
- Drag a prompt to move it, next time it appears in the same place. Reset the F1 setting `Prompts > Position` to go back to the default place.

## Free hair from colliders

- The j694 Dynamic Bone Collider in some scene cards makes hair stick in place. A hotkey (default `Ctrl+J`) switches a block on and off, off by default: while on, j694 (or scene objects named DynamicBoneCollider) doesn't affect the hair bones of any character; pressing it again puts the colliders back.
- While on, characters that are changed or added stay blocked. Loading another scene or resetting the scene switches it off.
- While off, changing a character in a scene with such a collider shows a prompt left of the workspace. **Block** switches the block on, **Ignore** closes it. It is shown only once per scene: whichever you press, or once you have used the hotkey in the scene, later changes don't show it until another scene is loaded or the scene is reset. Turn the prompt off with the F1 setting `Hair > Prompt after changing character`.
- Hair made from accessories is included. Other bones such as clothes, breasts and long objects are not touched.
- Only the DynamicBone collider lists are changed, no object is deleted.
- Change the hotkey with the F1 setting `Hair > Free hair from colliders`, and the collider name keywords to block with `Hair > Collider name keywords` (comma separated, case insensitive, default `j694,DynamicBoneCollider`). Only colliders on scene objects are affected; the characters' own colliders are left alone.

## Workspace expand / collapse

- An **Expand all** button above the workspace's object list opens every node of the tree at once; it then turns into **Collapse all**, which closes them all. Clicking the arrow next to it does the same.

## Remove mosaic

- A hotkey (default `Ctrl+Shift+Z`) hides the mosaic of the scene items: materials using the `Custom/Pixelate` shader, or named `CensorEffectMat*` / `blur_*`.
- Only the mosaic is hidden, the items themselves stay visible. An item whose child item carries the mosaic, or that comes with its own mosaic mesh, is not hidden as a whole.
- Nothing is saved to the scene, reloading the scene brings the mosaic back.
- Also removes the scene's frame image, turn this off with the F1 setting `Mosaic > Remove frame`. Change the hotkey with `Mosaic > Remove mosaic`.
- Also hides the folders and items whose workspace name contains `watermark` (case insensitive), together with everything under them. Change the names with `Mosaic > Hidden object names` (comma separated).
- No on-screen message is shown, the result is only written to the BepInEx log.

## UI scale

- The windows of BrowserFolders, ConfigurationManager (F1) and other plugins drawn with IMGUI are sized in screen pixels, so they look smaller the higher the resolution while the game's own UI keeps its size. Their text is now scaled with the screen height, together with this plugin's prompts, all by the same ratio; rows and buttons laid out from the text grow with it, and the settings window is widened to match.
- `General > UI scale (%)` sets that ratio: 100 is the size at 1080p.
- Sizes a plugin fixes itself (some widths, check boxes, scroll bars) are not scaled.

## Requirements

- Koikatsu + BepInEx 5
- BrowserFolders (`marco.FolderBrowser`, method signatures tested with 4.0.1)

## Building

By default the DLLs are referenced from the game folder. Copy `src/GameDir.props.example` to `src/GameDir.props` and set your own game path (it is not tracked by git). You can also set the `KK_GAME_DIR` environment variable, or pass `-p:GameDir=`:

```
dotnet build src -c Release -p:GameDir="D:\Koikatsu"
```

Without a game folder, the reference DLLs in `lib` are used instead (generated from the game DLLs with [Refasmer](https://github.com/JetBrains/Refasmer); they contain only type and member signatures, no code). They come from an unmodified game install (the stock CharaStudio `Assembly-CSharp.dll` dated 2019-05-09), so the plugin is built against the vanilla API; regenerate them from an unmodified install too:

```
refasmer --omit-non-api-members=true -O lib <game>/CharaStudio_Data/Managed/{Assembly-CSharp,Assembly-CSharp-firstpass,UnityEngine,UnityEngine.UI}.dll <game>/BepInEx/core/{BepInEx,0Harmony}.dll
```

The output is `src/bin/Release/net35/KK_StudioQoL.dll`. Put it in the game's `BepInEx/plugins`.

## Releasing

After updating `Version` in `src/StudioQoLPlugin.cs`, push a tag with the same version (for example `v1.2.0`) and GitHub Actions builds the plugin and publishes a release. The message of an annotated tag becomes the release notes; for a lightweight tag the commits since the previous tag are listed. Git strips lines starting with `#` from tag messages by default, so keep Markdown headings with `--cleanup=verbatim`:

```
git tag -a --cleanup=verbatim -F notes.md v1.2.0
git push origin v1.2.0
```
