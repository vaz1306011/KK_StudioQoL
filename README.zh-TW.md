# KK_StudioQoL

[English](README.md)

Koikatsu 的 CharaStudio 便利功能合集：卡片清單的隨機選卡、場景時長、最愛 / 歷史 / 最常使用資料夾，以及選取女角、解除頭髮吸附、去除馬賽克等快捷鍵。

## 從 KK_RandomCardPicker 升級

本插件原名 KK_RandomCardPicker。升級時請刪除 `BepInEx/plugins` 裡舊的 `KK_RandomCardPicker.dll`（兩個同時存在時新版不會載入，log 會顯示原因）。第一次啟動時會自動把舊的設定檔（`BepInEx/config/vaz1306011.KK_RandomCardPicker.cfg`）和 `BepInEx/cache/KK_RandomCardPicker.*.tsv` 快取改成新名稱，設定、場景時長、使用次數與副本對照都會保留。

## 隨機選卡

在 [BrowserFolders](https://github.com/ManlyMarco/Illusion_BrowserFolders) 的資料夾視窗加一顆 **Random** 按鈕，從目前選取的資料夾隨機挑一張卡：

- **角色卡**：隨機選中一張，可繼續按 Random 換卡，滿意後自己按 Load / Change 套用。
- **場景卡**：隨機選中一張並跳出 Load / Import / Delete 面板，不喜歡可繼續按 Random。
- **右鍵 Random**：回到上一次 Random 抽到的卡（角色卡與場景卡各自記錄，最多 100 筆）。

Random 是資料夾視窗按鈕區的第一個按鈕，下面的 **Expand all** / **Collapse all** 可一次展開或收起整個資料夾樹（BrowserFolders 會讓通往目前資料夾的路徑保持展開，所以 Collapse all 後這條路徑仍是開的）。

## 場景時長

- 讀取 Timeline 插件存在場景卡裡的動畫長度(不需載入場景)。
- 載入面板的預覽圖，以及清單裡每張縮圖的右下角，都顯示該場景的時長，沒有 Timeline 的顯示 `No timeline`。
- F1 設定 `Scene > Random minimum duration (seconds)`：Random 只挑時長不小於此值的場景，0 為不限。
- F1 設定 `Scene > List minimum duration (seconds)`：載入清單只列出時長不小於此值的場景，0 為不限，重新整理清單後生效（重開清單或按 Refresh thumbnails）。
- Random 按鈕上顯示「符合條件張數/範圍內總張數」，背景掃描中會帶 `...`。
- 掃描結果存在 `BepInEx/cache/KK_StudioQoL.durations.tsv`，第一次掃描整個資料夾需要一些時間，之後只會讀新增或修改過的卡。

## 場景換頁

- 滑鼠停在場景載入清單的縮圖區上時，可以用滾輪換頁：往下是下一頁，往上是上一頁。
- 在最後一頁繼續往下滾，會切換到資料夾樹的下一個資料夾，從第一頁開始；在第一頁繼續往上滾，會回到上一個資料夾的最後一頁。連續快速滾動時，一次滾了幾格就換幾頁。順序與資料夾樹全部展開時相同，沒有場景的資料夾會跳過。滾到整棵樹的頭或尾就停住；目前在 Favorite / History / Most Used 時不會切換資料夾。
- 用滾輪切到的資料夾如果原本收合在資料夾樹裡，會自動展開；繼續用滾輪切到別的資料夾時，這些為了它而展開的節點會再收回；自己點別的資料夾則保持展開。
- 換頁後，左側頁碼清單會自動捲動，讓目前的頁碼保持在畫面上。
- Load / Import / Delete 面板開著的時候，滾輪不會換頁。

## 最愛

- 資料夾樹最上方（與 scene / female / male 同層）多一個 **Favorite** 節點，點進去就是最愛清單，Random 也能在裡面抽。
- 卡片預覽圖右上角的星星：點一下把目前選中的卡片複製到 `UserData/Favorite/<scene|female|male>`（原檔不動），再點一次取消；實心星星表示已在最愛。
- 在 Favorite 資料夾裡點星星會刪除那份副本，星星變灰但卡片留在清單，再點一次可還原，下次重新載入清單才會消失。

## 歷史

- 資料夾樹的 **History** 節點在 Favorite 下方，列出最近使用的場景或角色卡。
- 場景按 Load / Import、角色按 Load / Change 時，會把該卡複製到 `UserData/History/<scene|female|male>` 並把修改時間設為現在，清單依日期排序時最新的在最上面（原檔不動）。重複使用同一張只會移到最前面。
- F1 設定 `History > Maximum cards per type`：每種類型最多保留幾張，超過就刪最舊的，預設 50，0 為不限。
- 角色清單進入 History 時會自動改成依時間排序（最新在上），場景清單本來就是。
- 在 History 裡也可以點星星加入最愛，Random 也能在裡面抽。
- 新紀錄要重新整理清單（重開清單或按 Refresh thumbnails）才會出現。
- 選著 Favorite、History 或 Most Used 時存場景，會存到預設的 `UserData/studio/scene`，不會存進這些資料夾（裡面的卡取消星星或超過上限會被刪掉）。

## 最常使用

- 資料夾樹的 **Most Used** 節點在 History 下方，依使用次數由多到少列出卡片，次數相同的最近用過的在前。
- 使用次數的算法與 History 相同（Load / Import / Change 各算一次），以檔名為單位，存在 `BepInEx/cache/KK_StudioQoL.usage.tsv`。不同資料夾裡同檔名的卡會合併計算。
- 卡片複製到 `UserData/MostUsed/<scene|female|male>`，用修改時間表示名次，清單依日期排序時次數多的在最上面，角色清單進入時會自動切成依時間排序。
- F1 設定 `History > Maximum most used cards per type`：每種類型最多保留幾張，預設 50，0 為不限。

## 與原檔同步

- Favorite / History / Most Used 裡的卡片是副本，但會記住原檔位置：原檔被修改（例如在 Maker 覆蓋存檔）後，下次開啟清單或從這些資料夾載入時會自動用原檔更新副本，副本的修改時間（排序用）不變。
- 在 History / Most Used 裡點星星加入最愛，或從 Favorite 載入卡片寫入歷史時，記錄的都是原本那張卡。
- 原檔被刪除或移動時保留現有副本。對照表存在 `BepInEx/cache/KK_StudioQoL.links.tsv`，此功能加入前就存在的副本沒有對照，不會同步。
- 在 Favorite / History / Most Used 選取卡片時，遊戲那排按鈕會多一個 **Original** 按鈕（場景面板在 Import 和 Cancel 之間，角色清單在 Load / Change 及其他外掛加在下面的按鈕之下），按鈕會稍微縮窄讓出位置：把資料夾樹切到原檔所在資料夾並在那裡選取它。沒有對照或原檔已不在的副本按鈕會變灰。
- F1 設定 `Buttons`：可隱藏場景面板的 Load / Import / Cancel / Delete 或 Original 按鈕，Delete 固定靠右，剩下的按鈕靠左排列。

## 場景載入面板

- 點 Load / Import / Delete 面板外面或按 Esc 就會關閉面板，等同按 Cancel。點面板後面的其他縮圖則直接改選那張。沒開面板時按 Esc 則直接關閉選場景卡畫面。

## 選取女角

- 快捷鍵（預設 `Ctrl+Shift+F`）選取目前場景中的女性角色，同名的角色會一起選取。
- 從 workspace 最上面的女角開始選。場景裡有多個不同名字的女角時，再按一次快捷鍵往下切到下一個名字，按完最後一個會回到最上面。
- F1 設定 `Character > Select female characters` 可更改快捷鍵。
- 選取後 workspace 會自動展開角色所在的上層物件，並捲動到該角色。
- 被選到的角色會短暫變成綠色，馬上就能看出選到誰（掛在角色身上的 Studio 物件不會變色）。

## 中文／日文輸入法下的快捷鍵

- 中文／日文輸入法會把 Shift 拿去切換中英模式，以前帶 Shift 的快捷鍵要先切英文才有用。現在沒有點進文字框時會關掉 Studio 的輸入法，點進文字框就恢復，取名字照樣能打中文／日文。
- F1 設定 `General > Turn off IME outside text fields` 可關閉此功能。

## 替換角色沿用原解碼

- 替換角色後，如果新角色的 Uncensor Selector 解碼（Body / Penis / Balls）跟場景中原本那個角色的不一樣，工作區左側會跳出提示，按 **Use original** 把解碼換成原本的。
- 按下後到載入下一個場景或重置場景前，再替換角色都自動換成原本的解碼。按 **Ignore** 則不處理。每個場景只跳一次，不論按哪個。
- 沒有顯示男性器的女角只比對 Body。比對的是實際使用的解碼，角色卡沒有指定時由 Uncensor Selector 的預設或隨機結果決定。
- 需要 Uncensor Selector。F1 設定 `Character > Prompt to keep uncensor after changing character` 可關閉提示。

## 隱藏白球

- 場景用到沒安裝的模組物件時，該物件會顯示成白球。載入有白球的場景後，工作區左側會跳出提示，按 **Hide** 把白球隱藏。
- 只隱藏白球本身，掛在它底下的物件照常顯示。不會存進場景，重新載入就會再出現。
- F1 設定 `Scene > Prompt to hide white balls` 可關閉提示。

## 提示視窗

- 本插件的提示（沿用原解碼、屏蔽頭髮碰撞體、白球）預設在工作區左側，同時出現時往下排。
- 按住提示拖曳可移動位置，下次會從同一個地方出現。F1 設定 `Prompts > Position` 按重設可回到預設位置。

## 解除頭髮吸附

- 有些場景卡的 j694 Dynamic Bone Collider 會讓頭髮黏住不動。快捷鍵（預設 `Ctrl+J`）是屏蔽開關，預設關閉：按一下把 j694（或名稱為 DynamicBoneCollider 的場景物件）從所有角色的頭髮骨骼上屏蔽，再按一下取消屏蔽、把碰撞體放回去。
- 開啟期間替換或新增角色都會自動保持屏蔽。載入下一個場景或重置場景後回到關閉。
- 關閉時在有這種碰撞體的場景替換角色，工作區左側會跳出提示，按 **Block** 開啟屏蔽，按 **Ignore** 關掉提示。每個場景只跳一次：不論按哪個，或在該場景手動按過快捷鍵切換過，之後替換角色都不再跳，載入下一個場景或重置場景後重新計算。F1 設定 `Hair > Prompt after changing character` 可關閉提示。
- 包含用配件做成的頭髮，衣服、胸部、長條物體等其他骨骼不會被動到。
- 只改動 DynamicBone 的碰撞清單，不會刪除物件。
- F1 設定 `Hair > Free hair from colliders` 可更改快捷鍵，`Hair > Collider name keywords` 可更改要屏蔽的碰撞體名稱關鍵字（逗號分隔，不分大小寫），預設 `j694,DynamicBoneCollider`。只會處理場景物件上的碰撞體，角色自己的碰撞體不會動。

## 工作區全部展開／收合

- 工作區物件清單上方有 **Expand all** 按鈕，按下後一次展開整個物件樹，按鈕變成 **Collapse all**，再按一次全部收合。點旁邊的箭頭效果相同。

## 去除馬賽克

- 快捷鍵（預設 `Ctrl+Shift+Z`）隱藏場景道具的馬賽克：使用 `Custom/Pixelate` shader，或名稱開頭為 `CensorEffectMat` / `blur_` 的材質。
- 只隱藏馬賽克本身，道具不會被隱藏；子物件帶有馬賽克、或自帶馬賽克網格的道具不會整個消失。
- 不會存進場景，重載場景後馬賽克會恢復。
- 同時會移除場景的邊框圖，F1 設定 `Mosaic > Remove frame` 可關閉；`Mosaic > Remove mosaic` 可更改快捷鍵。
- 同時隱藏工作區名稱含有 `watermark`（不分大小寫）的資料夾和道具，連同底下所有東西；`Mosaic > Hidden object names` 可更改名稱（逗號分隔）。
- 不會在畫面上跳通知，結果只寫進 BepInEx log。

## 介面縮放

- BrowserFolders、ConfigurationManager（F1）等以 IMGUI 繪製的插件視窗是以螢幕像素計算大小，解析度越高看起來越小，遊戲本身的介面則不會。現在它們的文字會依螢幕高度放大，本插件的提示視窗也一起，全部用同一個比例；依文字排版的列與按鈕跟著變大，設定視窗也會同比例加寬。
- `General > UI scale (%)` 調整這個比例，100 為 1080p 時的大小。
- 插件自己寫死的尺寸（部分寬度、核取方塊、捲軸）不會縮放。

## 需求

- Koikatsu + BepInEx 5
- BrowserFolders（`marco.FolderBrowser`，已測試 4.0.1 的方法簽名）

## 編譯

預設從遊戲目錄引用 DLL，把 `src/GameDir.props.example` 複製成 `src/GameDir.props` 並改成自己的遊戲路徑（不進版控）。也可以設定環境變數 `KK_GAME_DIR`，或用 `-p:GameDir=` 指定：

```
dotnet build src -c Release -p:GameDir="D:\Koikatsu"
```

沒有指定遊戲目錄時改用 `lib` 裡的參考 DLL（用 [Refasmer](https://github.com/JetBrains/Refasmer) 從遊戲 DLL 產生，只有型別與成員簽章、不含程式碼）。來源是未修改過的遊戲（原版 CharaStudio 的 `Assembly-CSharp.dll`，日期 2019-05-09），確保插件是對原版 API 編譯；重新產生時也請用未修改過的遊戲：

```
refasmer --omit-non-api-members=true -O lib <遊戲>/CharaStudio_Data/Managed/{Assembly-CSharp,Assembly-CSharp-firstpass,UnityEngine,UnityEngine.UI}.dll <遊戲>/BepInEx/core/{BepInEx,0Harmony}.dll
```

輸出 `src/bin/Release/net35/KK_StudioQoL.dll`，放進遊戲的 `BepInEx/plugins`。

## 發布

`src/StudioQoLPlugin.cs` 的 `Version` 改好後推送同版本的 tag（例如 `v1.2.0`），GitHub Actions 會自動建置並發 release。annotated tag 的訊息會當作 release 說明，輕量 tag 則列出與上一個 tag 之間的 commit。git 預設會把 tag 訊息裡 `#` 開頭的行刪掉，要保留 Markdown 標題請加 `--cleanup=verbatim`：

```
git tag -a --cleanup=verbatim -F notes.md v1.2.0
git push origin v1.2.0
```
