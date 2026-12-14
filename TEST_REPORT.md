# TEST_REPORT.md — 動作検証結果（Stage 1・仮素材統合更新版）

実施日: 2026-12-15  
対象バージョン: Unity `6000.3.28f1` (Unity 6.3 LTS)

> **誠実性ルールに基づく区分**: 実測・目視で確認した項目と、未実施の項目（Android実機テスト・Steamworks連携・本番ドット絵差し替え等）を明確に分離しています。

## 1. 実測合格項目

### A. アセットパイプライン検証（PixelLab 新規生成は保留中・既存 55 件完全保全）
- **PixelLab 生成枠**: 前回実績（`35 / 40` 使用、残り `5 / 40`）から追加消費なし（`$0.00`）。
- Stage 1 仮素材パイプライン実行:
  - `python Tools/asset_pipeline/generate_stage1_placeholders.py` — 終了コード `0`
  - 地上水路16パターン（`tile_waterway_mask_00..15`）、専門職えび3種4方向シート（`commander_ebi`, `traffic_ebi`, `mama_ebi`）、状態エモート（`fx_immobilized`, `fx_jam`）を追加生成。
- マニフェスト総数: **`304` エントリ**（`is_pixellab_generated: true` の既存 PixelLab 資産 **`55` 件**を改変せず保全）。

### B. EditMode NUnit 自動テスト (`Logs/editmode_results.xml`)
- 実行コマンド: `Unity.exe -batchmode -nographics -runTests -testPlatform EditMode`
- 結果: **14 / 14 全件合格（失敗 0 / スキップ 0 / 所要時間 0.764s）**
  - 既存 9 件（Phase 1.5–2）すべて合格（`ColonyFullGrowth_3To10_NoCheats` は水路オフ減速下でも `923.2` シミュレーション秒・6日目で人口 10 体達成）
  - **新規 Stage 1 テスト 5 件**:
    1. `Waterway_SpeedAndCongestion_AndThreeLayerDataModel` — **Passed**（3層データモデル、`FindPath3D`、地上限定UIゲート、水路加速・オフ水路低速、渋滞減速＆交通種耐性を検証）
    2. `Resident_Immortality_Immobilization_AndRecovery` — **Passed**（体力0・不満MAXで死亡せず `Immobilized` へ移行し、`CareForShrimp` 等で復帰することを検証）
    3. `SpeciesUpgradeTree_AppliesSharedBonuses_AndPersists` — **Passed**（`ebifly_t1_swim` 解放の資材消費・同種族全体共有適用・他種非影響・Save v2 往復を検証）
    4. `AutomationRoles_FullIdleGrowth_AndDisableToggles` — **Passed**（`AllowAutoBuild/Waterway/Produce` OFF による禁止尊重、および ON 時の指揮官/交通/まま自律動作を検証）
    5. `Stage1_ClearCondition_FullPlaythrough` — **Passed**（工場から専門職3種を生産・自律発展し、人口 `>= 20`・平均満足度 `>= 80%`・行動不能 `0` で `IsStageCleared == true` 達成）

### C. Windows x64 ビルド & Android APK 再ビルド
- Windows (`BuildAndTestRunner.BuildWindows` / `Logs/UnityBuildWindows.log`): **Succeeded, errors: 0** — [Builds/Windows/EbiHakoniwa.exe](Builds/Windows/EbiHakoniwa.exe) (`667,136` bytes ランチャ＋最新PlayerData)
- Android (`BuildAndTestRunner.BuildAndroidApk` / `Logs/UnityBuildAndroid.log`): **Succeeded, errors: 0** — [Builds/Android/EbiHakoniwa.apk](Builds/Android/EbiHakoniwa.apk) (`43,988,249` bytes、`TaskbarOverlayController` Win32 `#if` 分離によるコンパイルエラーゼロを確認)

### D. Windows GPU 実画面 & Stage 1 UI 目視検証
`Builds/Windows/EbiHakoniwa.exe -captureStage1Dir ArtSource/Previews/stage1 -screen-width 1280 -screen-height 720 -screen-fullscreen 0` により実描画撮影し、`read_file` で全4枚を目視確認済み:
- 全景（地上水路・専門職3種・渋滞警告・行動不能表示・TopBar/BottomBar）: [ArtSource/Previews/stage1/stage1_overview.png](ArtSource/Previews/stage1/stage1_overview.png)
- 種族別共有強化ツリーモーダル（解放済み＆次ティア強化ボタン）: [ArtSource/Previews/stage1/stage1_upgrades_modal.png](ArtSource/Previews/stage1/stage1_upgrades_modal.png)
- 自律役割＆手動介入切替モーダル（660×470・4項目クリップなし）: [ArtSource/Previews/stage1/stage1_auto_modal.png](ArtSource/Previews/stage1/stage1_auto_modal.png)
- Windows タスクバー常駐用ミニHUDレイアウト: [ArtSource/Previews/stage1/stage1_taskbar_mode.png](ArtSource/Previews/stage1/stage1_taskbar_mode.png)
  - 注: `-captureStage1Dir` 撮影時はウィンドウサイズ遷移を避け HUD 表示切替 (`applyOsWindowChange: false`) を検証。Win32 P/Invoke の実ウィンドウ枠なし・タスクバー上端位置決め自体は `#if UNITY_STANDALONE_WIN && !UNITY_EDITOR` でビルド組み込み済み。

---

## 2. 未実施項目（今後のフェーズ・ユーザー実機確認対象）
| 項目 | 状態 | 理由・次ステップ |
|---|---|---|
| **Windows 実デスクトップ上での Win32 常駐枠なし移動の手動動作確認** | **未実施** | CLI撮影では `applyOsWindowChange: false` を使用したため、実プレイヤー起動時の「常駐」ボタンクリック動作は手動確認対象 |
| **Android 実機 / エミュレーターでの APK 起動・タッチ操作・30FPS実測** | **未実施** | 接続済みの Android 実機/利用可能エミュレーターが環境に存在しないため |
| **地下/高架水路 UI 解放・1ヶ月放置相当バランス実走** | **未実施** | Stage 1 は地上水路＋テスト向けテンポ (`progressionPaceScale: 1.0`) で構成。長期曲線・多層水路は次段階 |
| **Steamworks SDK 導入・実製品用ドット絵の本番差し替え** | **未実施** | 本段階は仮素材＋ゲームシステム完成優先（PixelLab 追加生成保留中） |
| **MP4 プレイ動画の書き出し** | **未実施** | `ffmpeg` 未導入のため過去フェーズ同様 PNG/GIF で確認 |

---
### 参考: 過去フェーズ（Phase 1.5–2）の実測ログ記録
- Phase 1.5–2 の `scale_comparison_shrimp_and_buildings.png` / `showcase/*` / `mobile_*.png` / GIF 2本（計9/9合格時代）も `ArtSource/Previews/` 配下にそのまま保全されている。
