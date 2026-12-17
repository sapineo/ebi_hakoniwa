# CODEX_HANDOFF.md — Codex 並行開発ハンドオフガイド

最終更新: 2026-12-17
対象リポジトリ: `c:\Users\PLAYER10\Projects\Ebi_hakoniwa` (`master` ブランチ)  
Unity バージョン: **Unity 6.3 LTS (`6000.3.28f1`)**

---

## VillageTuning（2026-12-17）

- 村の表示日は全モードで `DisplayDays = ElapsedDays(VillageSeconds) + 1`。内部の Day は180秒の昼夜周期に使う。Save v3 に hasVillageDates を追加。旧形式の履歴は先頭の周期番号を480周期で1日として読み替え、保存日の範囲内に収める。秒単位の時刻が記録されていないため旧履歴の日付は推定値。
- 常駐の表示文は DockMessages と i18n の dock.* / event.* / season.* で組み立てる。Save v3 の activeEventKind、eventResidentId、eventFriendId で復帰時も訳文を再構築する。種類が不明な旧イベントは日本語だけ旧見出しを利用し、英語は他の近況を表示する。
- 新しい退避名は `<save>.<UTC ticks 19桁>-<GUID 32桁>.archive` と同名の .bak。従来の GUID 形式だけ更新日時順。InspectArchive と RestoreLatest は新しい世代から本体・予備の順に検証し、ゲームが対応する版より新しいセーブを検出したら停止する。復元には検証用エンジンと確認済みの Header を渡す。プレビューは LastLoadedSavedAtIso を変更しない。
- WaterwayNetwork は経路コストと CongestionKey を同じ1秒間隔の記録から生成。Save v3 へ routeSampleRemaining と waterways[].routeOverflow を追加した。移動・表示用の人数は毎 Tick 更新。Pathfinder は最大2,048経路かつ32,768歩までを循環バッファで保持する。
- Windows試遊版の `-captureOffscreen -captureMilestone3Dir <出力先>` に `-checkSelection` を足すと同じマスの3体を4方向からタップし、海岸を0・45・90度で撮影する。`-dockCycle` では日英の昼夜と英語の追跡中を検査する。幅540で起動した時は常駐の幅切替を使う。100体・木材4桁・一時停止の英語表示も検査する。
- Windowsで通常ウィンドウと常駐を往復する際は SetWindowPos によるサイズ変更を Unity が検知する。全画面との切替だけ Screen.SetResolution を併用する。試遊版の -probeDock で client と screen の値が各段階で一致することを確認する。
- 成熟村計測の `-runPerfSuite <出力先.csv> -matureVillage <セーブ.json> -afterDock -audioBench -sampleHeap -traceFrames` はカメラ操作を止めて10秒測定する。ログの [Worst] は最長フレームの内訳、[Native] は遅れて届く FrameTimingManager のCPUピークで、同じフレームとは限らない。フレーム計測は試遊版ビルド中だけ有効にする。

## VillageRefine（2026-12-16）

- 本番の上部バーと保存枠は村の経過日数を表示。当時の SimulationEngine.DisplayDays は VillageSeconds の満日数を使い、旧セーブのヘッダーは totalSimSeconds で補う。Day は昼夜や天候処理用に維持。セーブ形式は v3 のまま。
- VillageSlots.RestoreLatest に新しい検証用エンジンを渡す。データの読込と検証は既存枠の退避より先に行う。現在の村を復元した場合は自動保存を抑えてシーンを読み直す。当時の退避ファイルの世代順は退避時の更新日時順。
- AutomationStatus は表示用のキー、数値2つと対象ID。AutomationPanel が日英の auto.* と種族・施設・資材名で文を組み立てる。LastCommanderNote などのログ値はキー。読み込み時に経路の混雑判定を変えないよう Pathfinder は経路のバッファだけを再利用する。
- 縦画面は Tools/check_portrait.ps1 で上部速度切替、出航フッターと航路行の高さも検査。常駐の昼夜比較は Windows 試遊版に -captureOffscreen -dockCycle -captureMilestone3Dir 出力先 を渡す。撮影用の3体に睡眠・空腹・交流を設定。配布版は撮影コードなし。
- 月間試験は人口・満足度に加え経過30日、水質90%以上と知恵10件以上、介入試験は終了時の水質90%以上も検査する。

## 設定と成熟村の追加対応（2026-12-16）

- Save v3 の追加項目は population、hasSlotSnapshot、shrimp[].reservedBuildingSlot。旧データの人口は初回に住民リストから読み、予約は従来の再構築処理を通す。VillageSlots.Inspect は新形式を小さなヘッダー型に読み込む。ファイル全体の文字列は読み込むため設定画面を開く時と切替時だけ利用する。
- VillageSlots.Archive は対象の本体と .bak を同じ保存先の GUID 付き .archive と .archive.bak に退避する。設定で直前の退避を復元できる。退避成功時にスロットごとに最新3世代を残し、正規の名前に一致した旧世代だけを削除する。ステージAIは自動水路のみ32＋施設数×3マスまで。Pathfinder の経路キーは通行コストが上がる混雑を考慮する。
- 自動管理は AutomationPanel、住民表示の英訳は ResidentText。Tools/check_portrait.ps1 は日本語と英語の各9画面を検査する。4つの英語パネルについて表示中の日本語残存も確認する。
- 音源差し替えは Assets/Resources/Audio 配下に Day、Night、Stream、Wind、Rain の各 AudioClip を置く。未登録分は起動時に合成する。Windows試遊版の成熟村測定に -audioBench を加えると音声を有効にし音量設定は読み書きしない。-sampleHeap は Unity Profiler の Mono ヒープ使用量の正の差分を記録する。これは個々の割り当てバイト数ではない。
- 最新試遊版は Builds/VillageRefine/Playtest/EbiHakoniwa.exe。通常のビルド出力先は従来どおり。仮の歯車アイコンは generate_stage1_placeholders.py 経由で追加。

## Step 1 追加検証と Step 2 初版（2026-12-16）

- Save v3 の hasTickSnapshot が true の場合は動作、直前の通過マス、列車参加、アニメーション時刻、竣工時刻、手作業時刻と満足度を復元する。従来のセーブは既存の推定処理を通す。スロット1は従来パスを維持する。2・3は SaveManager.SlotPath を使用し、バックアップのみの枠も使用済みとみなす。
- stages.json または経済処理を変えた場合は通常テストと Explicit の Village_StandardMonth、Village_ManagedCoast の両方を再実行する。前者が出力する Logs/month-village.json は実測用の村。後者は改築後に必要に応じて再出航する介入シナリオ。
- Windows 試遊版は Builds/Step1Followup/Playtest/EbiHakoniwa.exe。Tools/check_portrait.ps1 の -Player に渡し、日英各7画面を検査する。成熟村の計測は試遊版に -screen-fullscreen 0 -screen-width 1600 -screen-height 900 -runPerfSuite <CSV絶対パス> -matureVillage <村JSON絶対パス> -afterDock を指定。常駐からの復帰後に上限を解除し90ステップ準備後10秒を測る。
- 新しい固定文言は Resources/Data/i18n_ja.json と i18n_en.json の entries に同じ key で追加し、CreateText / CreateButton に @key を渡す。動的表示は VillageStrings.Changed の更新経路に加える。設定は VillageSettings、音量・通知音は VillageAudio が管理する。
- 運搬アイコン4点は generate_stage1_placeholders.generate_cargo で生成した仮素材。既存の PixelLab 生成55点は変更なし。

## 製品化準備 Step 1（2026-12-16）

- Windows 試遊版は BuildAndTestRunner.BuildWindowsPlaytest（EBI_CAPTURE 定義）、配布用の動作確認は BuildWindowsRelease（撮影コード除外）。CaptureHarness.cs はエディター・開発ビルド・EBI_CAPTURE のみ。出力先は Builds/Playtest と Builds/Release。開発版 APK は従来の BuildAndroidApk。
- 試遊版の縦画面検証は Tools/check_portrait.ps1 -Player Builds/Step1/Playtest/EbiHakoniwa.exe。720×1280 の日英画像を保存し、画像寸法と HUD の描画を確認する。配置間隔は EditMode でも検証。
- Windows 試遊版の -captureMilestone3Dir 出力先 -probeDock は実ウィンドウを操作する。-probeAt X Y でモニター指定、-probeMaximized で最大化。-probeQuit で常駐のまま終了し、次に -probeDock -checkRestore で再起動後の状態を記録する。テスト用の復元設定は通常プレイと別キー。モニター座標は物理ピクセル。
- -runPerfSuite 出力先.csv -live100 -afterDock で常駐往復後の100体を360フレーム計測。実時間と画面キャプチャを併せて確認する。撮影用に生成した村は保存しない。
- 経済倍率は stages.json に集約。standard_30day のときだけステージ選択時に定義を複製して適用する。UI とシミュレーションは同じ carryCapacity を参照する。既存セーブ形式は維持。
- 起動時の集計とスリープ復帰処理は GameBootstrap.RunOfflineRoutine に集約。実行中の重複集計と終了時・フォーカス喪失時の途中保存を防ぐ。

## 住民の移動・運搬・操作（2026-12-16）

GameBootstrap は最終 Tick の直前に座標を記録し、IsoMapRenderer.DisplayGrid を描画・追跡・選択に使用。判定や保存は従来の GridPos。常駐時は記録を省く。口元の基準は通常画面と DockVillage で MouthOffset を共有する。
ケアの予告と適用は SimulationEngine.CareChanges、担当選択はえび一覧と詳細の OpenJobs で共通化。既存セーブ形式の変更なし。Windows 試遊版に -captureOffscreen -captureMilestone3Dir 出力先 -captureWork を指定すると運搬の補間7枚と担当画面を記録する。

## 在庫表示と方位付き回転（2026-12-16）

ガイドの版表示は Compass 01。VillageGuide は案内文の描画高に合わせて枠を調整する。資材の上下段は HakoniwaUIManager に集約し、VillageHud は作業状況と方位を表示する。
CameraController が回転角を更新し、VillageProjection が画面座標と逆変換、方位を共有する。IsoMapRenderer は地形・水路をまとめて回し、建物・住民は直立させる。遠征の北はグリッドの -Y。

## 入門と既存村の資材回復（2026-12-16）

- 通常起動で新規ワールド生成直後に `BeginIntroduction()` を呼び、保存データがある場合は直後の復元で保存済み進度に置換する。Save v3 の `missionStep` は 0=従来村、1=在庫確認、2=農地完成待ち、3=初回生産待ち、4=達成。列挙順を変更しない。短期・長期経済ベンチマークは従来どおり自由操作。入門を通す試験は `Introduction_GatesThenRestoresBuildingAndProduction`。
- `VillageStart.cs` の倉庫加工は標準ペースの村で稼働し、手持ちの予約済み原料を除外する。専用施設が完成すると停止。意図的に施設を停止しても倉庫加工は再開しない。マクロ区間で倉庫の少量加工をサンプルから無制限に外挿しない。
- `VillageGuide.cs` が案内と操作を担当。建築と生産は Simulation 側でも制限。既存村は再ロックせず、欠けている木材加工所・農地の配置へ直接誘導する。
- `VillageLanguage.cs` は日本語と英語プレビューの切替。選択は PlayerPrefs の `Village.Language` に保存し、撮影モードは設定を変更しない。英語は部分対応。全画面の翻訳、Steam言語連携、フォント収録範囲と各言語実機確認が済むまで多言語完全対応と表記しない。
- `TaskbarOverlayController` は終了時に自プロセスのウィンドウを非表示にし、終了処理からのリサイズを抑止。常駐解除時は従来どおり復元。撮影は `-captureMilestone3Dir <出力先> -captureOffscreen`。今回の成果物は `Builds/Onboarding` と `Logs/Onboarding`。

## 種族別分岐の調整（2026-12-16）

- `upgrade_trees.json` の任意項目は本人の建築速度 `buildSpeedBonusPct`、遠征時間短縮率 `expeditionTimeReductionPct`、積載倍率の加算 `expeditionLoadBonus`、特産品追加数 `specialtyBonus`。省略時は0。既存の習得IDから効果を再集計するためセーブ移行不要。旧IDの末尾と効果名は一致しない場合がある。
- 遠征時間は出発時に決定し、積載と特産品は帰還時に評価。村内の運搬強化とは独立。建築速度は個体の作業に適用し、オフラインのマクロ推計では個人差を扱わない。
- 経済調整時は `buildings.json` と `factory_recipes.json` を基礎値とし、通常進行での最終値は `VillageWork.cs の WorkEconomy`（SimulationEngine の partial 定義）を通した `sim.Config` で照合する。試遊版は `Builds/RoleUpgrades` に出力。

## 試遊フィードバック対応（2026-12-16）

- 通常プレイは `VillageWork.cs` でステージ用の建築・工場定義を複製し、費用・収量と勤務帯を適用。調整後の値は必ず `sim.Config` から取得する。セーブ形式は v3 のまま。既存の建築途中の施設は新しい必要数で判定。既存村には木材加工所を追加しない。
- `VillageProjection` が座標の正逆変換、4方向の接続マスク、向き、描画順を担当。Q/E はカメラ中心のマスを維持。F または配置開始で追跡解除。回転と透視は表示のみ。
- `VillageHud` は搬入完了イベントを間引いて表示。`UpgradeMap` は種族ごとに第1段階1件、第2段階2件、第3段階は上段の先に最大1件を配置。既存ノードIDは維持。
- Windows 試遊版の `-captureMilestone3Dir <出力先> -captureOffscreen` は通常・強化・工場・建築・追跡・解除後の回転透視・常駐を撮影。検証記録は `Logs/PlayFeedback`。成果物は `Builds/PlayFeedback`。

## 1. プロジェクト方針・現在の到達点
- **販売目標**: Steam 向け販売（デスクワークしながらWindowsタスクバー常駐で眺めて遊べる＋開いてガッツリ管理もできる箱庭ゲーム）。長期バランスとしては「1ヶ月ほど放置で到達し、手動介入・強化・水路最適化で大きく短縮可能」な成長曲線を `stages.json` の `growthProfile` で選択する。
- **グラフィック方針**: ドット絵の本番生成（PixelLab MCP）は**一旦保留**。まずゲームシステム（Stage 1「ころも水郷の村」）を仮素材＋既存 PixelLab 素材で完全動作させ、後から `Tools/asset_pipeline/` 経由で論理アセットID単位で差し替える。
- **長期生態系ロードマップ**: [ECOSYSTEM_ROADMAP.md](ECOSYSTEM_ROADMAP.md) に全12優先度の「1ヶ月で100体のえびが快適に暮らす独自生態系」設計を定義済み。マイルストーン1＋SSS/SS/S監査対応（通常マップ海岸遠征＆連続BFS、水質連動浄水建設による人口42体停滞解消、Save v3水質・水温保持、物理ごみ→堆肥→農地運搬、遠征司令モーダル＆人口上限内訳UI、無改変からの100体自然成長到達）を実装・テスト済み。
- **完了しているコアシステム**:
  - ステージ定義と固定文化テーマ（通常プレイは定住枠と生活施設で人口を制御。既存の短時間テストはランク・知恵ぶくろ方式を維持、`GetPopulationCapBreakdownText()` 内訳表示）
  - 住民の不死＋体力0 / 不満MAX による `Immobilized`（`clinic` で回復速度2倍）
  - 水路システム（3層データ構造 `Underground / Surface / Elevated`＋クリア後の高架・地下貨物・水門＋沿岸アプローチ＆外周水路接続＋渋滞・水流向き (`FlowDirX`/`FlowDirY`)・水温/水質拡散・湯けむり霧・2-core中空環状水路）
  - 生態系＆施設連鎖（`WaterFlowSystem` / `EcosystemDiscoverySystem`: 温冷交代浴「ととのう」、水車動力+40%、温室水耕+35%、食堂生ごみ→えび物理回収→`compost_works` 加工→`farm` たい肥運搬+35%、回転ころも寿司、水上えびの島）
  - 海岸遠征（`ExpeditionSystem` + `ExpeditionModal`: 遠征港→海岸連続BFS、探検えび/運搬えび、8方角地域特産・希望資源指定・自動再出発・履歴20件・北端温水による雪解け航路開通）
  - 専門職えび（`commander_ebi` 指揮官えび / `traffic_ebi` 交通えび / `mama_ebi` ままえび）の早期生産レシピと自動行動、および各機能のプレイヤーON/OFF禁止トグル（`AutomationPolicy`）
  - 種族別・同種族全体共有の 3段階強化ツリー（`UpgradeTreeSystem` + `upgrade_trees.json`）
  - Windows タスクバー常駐コンパクトモード（`TaskbarOverlayController` + `TaskbarMiniHud`、常駐時24FPS省電力・開始直前のウィンドウ位置記録）
  - Windows通常時は960×540以上。常駐は「幅」で960×220 → 作業領域全幅×260 → 540×180。幅変更後に枠と表示領域を確認し、「通常」またはEscで復帰。 `WindowSize_RespectsModeAndWorkArea` と `DockBounds_AnchorToSelectedMonitor` がサイズと位置を検証する。Windowsプレイヤーでのみ幅変更を表示。常駐はウィンドウのあるモニターの作業領域右下に配置し、復帰時に元の表示モードと最大化状態を戻す。
  - `DockVillage` は遠征中を除く住民を名札付きで表示する。名札は各枠の中央に固定。表示位置は観察用で、シミュレーションの座標を変更しない。住民をクリックすると追跡、ホイールで表示対象の送り。常駐中は通常マップの描画・カメラ操作を休止する。
  - `VillageSkin` は共通のパネルとボタン枠を描画する。見出しとボタンは `Assets/Resources/Fonts/DotGothic16-Regular.ttf`（SIL OFL 1.1、同梱のOFL.txtを保持）、長文は既存の日本語フォントを使う。
  - バックグラウンド動作 (`Application.runInBackground = true`) ＋ 最大24時間適応オフライン進行・一時停止尊重・セーブ保護 (`SaveManager` v3 退避退護＋60秒自動保存)

---

## 2. ディレクトリ構成とコード境界

| パス | 役割 | 編集ルール |
|---|---|---|
| `Assets/Scripts/Simulation/` | 純C#シミュレーション（`EbiHakoniwa.Simulation.asmdef`） | **`MonoBehaviour` / `UnityEngine.UI` / `SpriteRenderer` 禁止** |
| `Assets/Scripts/Presentation/` | 描画・入力・UI・Win32常駐制御 | `SimulationEngine` の公開API・イベントのみ参照 |
| `Assets/Tests/EditMode/` | NUnit 自動テスト (`SimulationTests.cs` 通常87件＋長期2件) | ロジック変更時はテストを追加し全件合格を維持。100体負荷と成長条件は [TEST_REPORT.md](TEST_REPORT.md) を参照 |
| `Assets/Resources/Data/` | 外部JSONデータ（Android APK対応のため `Resources.Load` 使用） | 数値をC#にハードコードせずJSONへ外出し |
| `Assets/Resources/Sprites/` | 実行時スプライト（PixelLab生成物＋仮素材） | 論理IDは `asset_manifest.json` 経由で管理 |
| `Tools/asset_pipeline/` | Python Pillow 素材生成・PixelLab取込パイプライン | 新規仮素材は `generate_stage1_placeholders.py` 等で生成 |

---

## 3. 主要JSONスキーマ (`Assets/Resources/Data/`)

1. **`stages.json` (`StageDefList`)**
   - `id`, `name`, `cultureTheme`, `description`, `mapWidth`, `mapHeight`, `mapSeed`
   - `progressionPaceScale`（`1.0` = Stage 1試作検証テンポ、長期放置向け調整用）
   - `clearTargetPopulation` (`20`), `clearTargetSatisfaction` (`80.0`), `clearHoldSeconds` (`8.0`)
   - `offWaterwaySpeedFactor` (`0.40`), `waterwayBaseSpeedFactor` (`1.65`), `waterwayCongestionCapacity` (`2`), `waterwayCostLumber` (`1`)
2. **`species.json` (`SpeciesDefList`)**
   - `role` (`"Worker"` / `"Commander"` / `"Traffic"` / `"Mama"`) および `canExpedition` (`bool`) フィールド
   - 登録済み 10種: `ebifly`, `commander_ebi`, `traffic_ebi`, `mama_ebi`, `sakuraebi`, `black_tiger`, `kurumaebi`, `ise_ebi`, `explorer_ebi`, `carrier_ebi`
3. **`factory_recipes.json` (`RecipeDefList`) & `buildings.json` (`BuildingDefList`)**
   - `explorer_ebi` / `carrier_ebi` の生産レシピと生態系施設8種（`bathhouse`, `cold_bath`, `water_purifier`, `waste_station`, `compost_works`, `clinic`, `waterwheel`, `expedition_port`）を追加
4. **`upgrade_trees.json` (`UpgradeTreeDefList`) & Save v3 拡張**
   - 強化ノード20件。Save v3 (`SaveManager.cs`) に `SavedWaterwayTile` (`flowX/flowY/waterQuality/waterTemp/hasMist/isLoop/flowSpeed`)、`SavedBuildingData` (`organicWasteBuffer/compostReadyBuffer/compostBoostTimer`)、`SavedShrimpData` (`hygiene/totonouBuffTimer/visitedHotBathRecently`)、`SaveDataV1` (`colonyWaste/waterFlowAccum/ecosystemEvalAccum/compostDeliveriesCount/discoveredCodex/activeExpeditions/expeditionHistory/completedExpeditionsCount/nextExpeditionId`) を加算互換追加済み
5. **`asset_manifest.json`**
   - 合計 **`371` エントリ**（うち既存 PixelLab 生成物 **`55` 件**は `is_pixellab_generated: true` を厳密保全、Stage 1・生態系追加仮素材は `local_provisional_placeholder`）。

---

## 4. 開発・検証・ビルドコマンド (Windows PowerShell 5.1)

> **注意**: Windows PowerShell 5.1 では `&&` / `||` は使わず `;` を使用すること。Unity CLI は `Start-Process -Wait -PassThru` で終了コードを待つ。

### EditMode 自動テスト（通常87件＋長期2件）

通常プレイでは `GameBootstrap` から `useStagePace: true` を渡す。`stages.json` の `standard_30day` は `VillageProgress.cs` の成長曲線を使う。短時間の回帰テストと撮影は従来ペースで、設定名は `fast_verify`。通常実行で長期2件は明示実行専用として除外される。

- マイルストーン3（`VillageDrama.cs`）: 季節（`CurrentSeason`: 本番 `StandardGrowth` は `VillageSeconds` の7日周期、検証モードは `Day` の7日周期）、実歩数ベース（8歩）＆移動中のみ熱量加算の小道化（`RecordOffRoadFootstep` / `TryFormDesirePathNow`、`TerrainType.Road` も建設可能）、親友の空きベッド引っ越し（`TryMigrateCloseFriendNow`）、2パス・順序非依存＆歩行/運搬限定の「えび列車」（`UpdateShrimpTrains`・移動速度1.12倍・キラキラ演出）、ほのぼの村イベント（漂流瓶・大潮の恵み・演奏会・巨大えび遠望）、常駐専用 `ConstantPixelSize` スケーリング（540px幅基準・12px表示）・ライブハイライト＆「注目」追跡切替（`GetTaskbarHighlightLine` / `PickNextSpotlightShrimpId`）、出力回収予約・低熱量・歩数・ドラマタイマーのリロード整合復元、および `Pathfinder.FindPath` の到達不能ゴール事前早期終了を実装。Save v3 に任意項目 `naturalPathsFormedCount`、`friendMovesCount`、`driftBottlesFoundCount`、`shrimpTrainsFormedCount`、`activeEventHeadline`、`activeEventTimer`、`dramaEventCooldown`、`dramaAccum`、`friendMoveAccum`、`trainNoticeCooldown` と `SavedHeatTile.footsteps` を追加済み。
- 手動の特別招致は `SimulationEngine.TryInvite` で定住進捗と生産予約をまとめて処理する。自動管理からは呼ばない。費用・生活施設・保存復元は `Village_InviteIsAtomicAndHonorsServices` で検証する。
- 水路の変更は `WaterwayNetwork` のメソッドを通す。水門の順流を変えると `RoutingVersion` が更新され、次の探索で経路キャッシュが破棄される。

長期検証は下のコマンドの `-runTests` の後に `-testFilter Village_StandardMonth` または `-testFilter Village_ManagedCoast` を加えて別々に実行する。各テストの上限は600秒。1回の不在補正は引き続き24時間まで。

Save v3 に任意項目 `renovated`、`hasGate`、`villageSeconds`、`settlementSeconds`、`villageNews`、`villageGarden` を追加した。旧データの時間は既存人口と予約数を考慮して復元する。海塩と薬草は既存倉庫に保存し、`VillageLife.cs` で改築を処理する。

Windowsの試遊版は `EbiHakoniwa.Editor.BuildAndTestRunner.BuildWindowsPlaytest` で `Builds/Playtest/` に生成する。開発用の透かしと「開発」ボタンは含めず、実行ファイルとフォントのライセンスを同じフォルダーに置く。既存の `BuildWindows` は開発版として残す。

試遊版の画面検証は `-captureMilestone3Dir <出力先> -captureOffscreen -screen-width 1280 -screen-height 720 -screen-fullscreen 0` で通常表示と常駐2サイズを撮影する。非表示起動でもカメラとUIを直接描画し、この組み合わせは通常ペースを使う。OS側の枠と最前面の動作は別途確認する。

成長テストの出力先は `Logs/growth_3_to_10_log.txt`。追跡中のプレビューは更新しない。

再評価時は次の条件を確認する。

- `OfflineMacro_SettlesReservedAndCarriedMaterialsOnce` で最初の30分（0.1秒刻み）と30秒のサンプル直後に、受取前の予約と運搬中の荷物を用意する。最初のマクロ処理で建物が完成し、消費量が建設費と一致することを確認する。
- `Construction_ReservesStoneWhileLastLumberIsInTransit` で最後の木材と石材の同時予約を確認する。
- `Factory_PausePreservesQueueAndRejectsNewOrders` で工場停止時の注文保持、受付停止、再開後の生産と稼働数の変化（1→0→1）を確認する。工場画面と自動生産は `CountActiveBuildingsByDef` で同じ稼働数を参照する。

- `CoastalPort_OpensInEitherConstructionOrder` で港と水路の両方の建設順、切断直後の出航拒否、再接続直後の出航と帰還を検証する。施設の稼働切替には `SetBuildingEnabled` を使い、水路の接続情報を更新する。
- `Pathfinder_SkipsSealedEntranceUntilMapChanges` と `Mama_SelectsAffordableRecipeAfterReservingMeals` で入口の到達性と食料確保後の生産選択を検証する。
- `OfflineProgress_1hVs24h_ContinuesGrowingAndMatchesNormal` で通常進行の0.1秒刻み36,000回とオフライン1時間の人口を比較する。
- `NaturalPlay_GrowsFromStarterTo100Shrimp_HealthyEcosystem` はシード1001で司令官とママを生産し、65分後に施設と水路をプレイヤー操作相当で追加する。図鑑を直接解放せず、100体到達後の通常10分とオフライン24時間も検証する。

```powershell
$p = Start-Process -FilePath "C:\Program Files\Unity20200101\6000.3.28f1\Editor\Unity.exe" -ArgumentList "-batchmode -nographics -projectPath c:\Users\PLAYER10\Projects\Ebi_hakoniwa -runTests -testPlatform EditMode -testResults c:\Users\PLAYER10\Projects\Ebi_hakoniwa\Logs\editmode_results.xml -logFile c:\Users\PLAYER10\Projects\Ebi_hakoniwa\Logs\UnityEditModeTest.log" -Wait -PassThru
$p.ExitCode
```

### Windows x64 ビルド & Stage 1 スクリーンショット撮影
```powershell
$p = Start-Process -FilePath "C:\Program Files\Unity20200101\6000.3.28f1\Editor\Unity.exe" -ArgumentList "-batchmode -nographics -quit -projectPath c:\Users\PLAYER10\Projects\Ebi_hakoniwa -executeMethod EbiHakoniwa.Editor.BuildAndTestRunner.BuildWindows -logFile c:\Users\PLAYER10\Projects\Ebi_hakoniwa\Logs\UnityBuildWindows.log" -Wait -PassThru
$p.ExitCode

Start-Process -FilePath "c:\Users\PLAYER10\Projects\Ebi_hakoniwa\Builds\Windows\EbiHakoniwa.exe" -ArgumentList "-captureStage1Dir c:\Users\PLAYER10\Projects\Ebi_hakoniwa\ArtSource\Previews\stage1 -screen-width 1280 -screen-height 720 -screen-fullscreen 0" -Wait -PassThru
```

### Android APK ビルド
```powershell
$p = Start-Process -FilePath "C:\Program Files\Unity20200101\6000.3.28f1\Editor\Unity.exe" -ArgumentList "-batchmode -nographics -quit -projectPath c:\Users\PLAYER10\Projects\Ebi_hakoniwa -executeMethod EbiHakoniwa.Editor.BuildAndTestRunner.BuildAndroidApk -logFile c:\Users\PLAYER10\Projects\Ebi_hakoniwa\Logs\UnityBuildAndroid.log" -Wait -PassThru
$p.ExitCode
```

### Stage 1 仮素材パイプライン再生成
```powershell
python Tools\asset_pipeline\generate_stage1_placeholders.py
```

---

## 5. Codex との並行開発ルール・次期拡張ポイント
1. **作業分担しやすい境界**:
   - **Simulation 側**: 専用スロープ、別マップでの成長曲線、復帰間隔の違いによる影響を検証する。
   - **Presentation / Steam 側**: Steamworks SDK（実績・Steamクラウドセーブ検討）、タスクバー常駐時の省GPUモード、3層水路の半透明スライス表示、本ドット絵差し替え。
2. **絶対に壊さない不変条件**:
   - `Simulation/` に Unity 描画/UI 依存を入れない。
   - `Assets/Resources/Sprites/` の既存 `pixellab_*` ファイルと `asset_manifest.json` の `is_pixellab_generated: true` (55件) を上書き・削除しない。
   - `C:\Users\PLAYER10\Projects\EbiEscape` は引き続き **完全 Read-Only**。
   - APIキー・トークンを Git 管理対象に絶対に含めない。
   - コミット前には必ず `EditMode` 全テストの合格を確認すること。
