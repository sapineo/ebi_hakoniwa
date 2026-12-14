# ARCHITECTURE.md — システム設計書

## 1. 全体方針
- **シミュレーションと描画の完全分離**: `Assets/Scripts/Simulation/`（`EbiHakoniwa.Simulation.asmdef`）は `UnityEngine.UI` や `MonoBehaviour` に依存せず、純粋な固定タイムステップ（`0.1秒`）でロジックを実行する。これにより以下を実現する:
  1. 画面外のえびも生活・生産シミュレーションが停止しない。
  2. Unity EditMode（NUnit）で高速かつ決定論的に自動検証・ベンチマークできる。
  3. Android/Windows 間でゲームルールを100%共通化できる。
- **データ駆動設計**: 資源・建物・えび種別・生産レシピ・アセットマニフェストはすべて `Assets/Resources/Data/*.json` に外出しされ、コード改変なしで調整・追加できる。
- **オフライン・モバイル対応**: `StreamingAssets` 直接ファイル読み取りではなく `Resources.Load<TextAsset>` を使用し、Android APK 圧縮環境でも確実にデータを読み込む。

## 2. レイヤー構成

### A. `EbiHakoniwa.Simulation` (`Assets/Scripts/Simulation/`)
| クラス | 責務 |
|---|---|
| `CoreTypes.cs` | 列挙型（`TerrainType`, `IsoDirection` 4/8方向, `ShrimpMotion`, `BuildingState`, `JobType`）、JSON DTO、`GameConfigDatabase` |
| `IsoMath.cs` | 64×32（2:1）アイソメトリック座標変換、決定的ソート順算出（`(gx+gy)*100 + offset`）、4/8方向ベクトル判定 |
| `WorldMap.cs` | 64×64論理グリッド（地形・占有建物ID・資源残量・再生）、シード値ベースのマップ生成、`WaterwayNetwork` 保持・初期水路配置、資源ノード索引キャッシュ |
| `WaterwayNetwork.cs` | 3層（`Underground/Surface/Elevated`）水路セル状態、毎フレーム実通過人数カウンタ、地上歩行ヒートマップ、渋滞速度倍率算出 |
| `Pathfinder.cs` | Binary Heap A*、水路/渋滞コスト考慮の加重経路探索、3層エントリポイント `FindPath3D`、LRUキャッシュ |
| `UpgradeTreeSystem.cs` | 種族別共有強化ツリー管理・資材消費・同種族全体へのステータス倍率キャッシュ |
| `AutomationSystem.cs` | 専門職えび（指揮官・交通・まま）の自律判断ループと `AutomationPolicy`（プレイヤー禁止トグル）遵守 |
| `ReservationSystem.cs` | 資源ノード・建物作業枠・倉庫在庫の排他予約管理。`ReleaseAllForShrimp` によるリーク防止 |
| `BuildingInstance.cs` | 建物の状態・搬入済み資材・建築進捗・原料/出力バッファ・ローカル保管 |
| `ShrimpAgent.cs` | 個体データ（ID, 種類, 座標, 向き, モーション, 住居, 担当, 空腹/疲労/`Stamina`/`Dissatisfaction`/`IsImmobilized`, `CurrentLayer`, `RoleActionCooldown`, 経路） |
| `FactorySystem.cs` | えび生産工場の予約キュー・アトミック資材検証/消費・進捗更新・新規えび出現 |
| `SimulationEngine.cs` | 全体統括、Stage 1クリア判定、不死・行動不能＆冷却回復サイクル、オフライン経過シミュレーション `ApplyOfflineProgress` |
| `SaveManager.cs` | バージョン付きJSON（`SaveDataV1` / スキーマ `v2`：水路・強化・方針・個人ステータス・保存UTC時刻）、`.tmp` → `.bak` アトミック保存 |

### B. `EbiHakoniwa.Presentation` (`Assets/Scripts/Presentation/`)
| クラス | 責務 |
|---|---|
| `SpriteCatalog.cs` | `asset_manifest.json` による論理ID解決・スプライトシート分割キャッシュ・原型画像ロード |
| `IsoMapRenderer.cs` | カメラ範囲フラスタムカリング、16パターン自動接続地上水路＆渋滞ハイライト/`fx_jam`、行動不能エモート `fx_immobilized`、建物半透明化、`SpriteRenderer` プール |
| `CameraController.cs` | PC/スマホ操作分離、建築プレビュー操作、地上水路クリック敷設・撤去モード（`EnterWaterwayMode`） |
| `HakoniwaUIManager.cs` | SafeArea対応 uGUI、日本語動的フォント、Stage目標/満足度表示、水路敷設バー、強化ツリーモーダル、自動管理モーダル、クリア通知、タスクバー用ミニHUD |
| `TaskbarOverlayController.cs` | `#if UNITY_STANDALONE_WIN && !UNITY_EDITOR` によるWin32枠なし最前面・タスクバー上端ドック切替制御 |
| `DevToolsPanel.cs` | `#if UNITY_EDITOR || DEVELOPMENT_BUILD` 限定のキャラクター/素材ビューアー＆シミュレーションデバッガー |
| `GameBootstrap.cs` | 起動・`ApplyOfflineProgress` 自動復帰・Stage 1撮影CLI（`-captureStage1Dir`）・自動セーブ |

### C. `Tools/asset_pipeline/`
- `manifest_manager.py`, `pixel_processor.py`, `import_pixellab.py`, `generate_placeholders.py`, **`generate_stage1_placeholders.py`**

## 3. 将来拡張ポイント
- **交通・物流**: `ShrimpAgent` の移動速度・運搬容量・経路探索を分離しているため、荷車・トロッコ・道路タイル段階強化を追加可能。
- **8方向スプライト**: `IsoDirection` に8方向列挙子、`IsoMath.VectorToIsoDirection8` を実装済み。`SpriteCatalog.GetShrimpFrame` に8方向シートを登録すれば即座に反映される。
- **地形高低差**: `TileData.Elevation` を保持済み。
