# KNOWN_ISSUES.md — 既知の問題・改善事項（Stage 1 監査修正反映版）

最終更新: 2026-12-15

## 解消済み項目（Phase 1 → Stage 1 監査修正）
1. ~~`NE` Idle フレーム2〜3の微小ドットノイズ~~ → **解決済み**: `Tools/asset_pipeline/fix_ne_idle_noise.py` にて補間修復。
2. ~~`1280×720` TopBar 右端見切れ / 縮尺アンバランス~~ → **解決済み**: `HakoniwaUIManager` 可変レイアウト化、`ShrimpVisualScale = 0.75f` 採用。
3. ~~自動発展の途中停止（指揮官＋まま同時導入時の資源枯渇・完全放置30%低下・1,024個過剰蓄積）~~ → **解決済み**:
   - `AutomationSystem`（指揮官の供給チェーン優先建築・`lumbermill`/`house`優先ボトルネック許可・分散配置、交通えびの需要連動水路敷設、ままえびの最短キュー工場選択・安全予備維持）
   - `SimulationEngine`（人口連動生産キャップ `GetResourceProductionCap`・不足比優先処理・住宅完成時即入居 `AssignHomelessShrimp`・枯渇時野草採食 `wild_forage` フォールバック）
   - `FactorySystem`（手動/自動統一の住居上限チェック・食料予備保護・複数工場並列稼働）
   - 無チート1時間放置テスト（完全放置 / 指揮官のみ / 指揮官+まま / まま+指揮官）全件合格で確認済み。
4. ~~バックグラウンド停止・オフライン進行10分上限~~ → **解決済み**:
   - `ProjectSettings.asset` および `GameBootstrap` で `Application.runInBackground = true` を有効化。
   - `ApplyOfflineProgress` を可変ステップ（`0.5s / 2s / 4s`）で **最大24時間 (`86400s`)** まで拡張し、一時停止（`SimSpeed == 0`）を尊重＋復帰時サマリー通知を実装。
5. ~~セーブデータ破損/未対応バージョン時の上書き消失危険・ロード時不具合~~ → **解決済み**:
   - `SaveManager` v3 で `SaveLoadStatus`・壊れたファイル退避 `QuarantineCorruptFile`・自動保存抑制ガード (`_autoSaveSuppressed`)・60秒定期オートセーブを導入。
   - 未来バージョン (`v99`) 検出時は有効な `.bak` (`v3`) へのサイレントフォールバックを禁止し、元ファイルを一切上書きせず即保護停止するよう修正。
   - 水路0マス時の復活バグ、一時停止 (`SimSpeed == 0`) 解除バグ、移動/作業中えびの `Idle` リセット、`Day`/`TimeOfDay` 境界ズレ、クリア維持条件の部分減衰バグ、タスクバー常駐前の現在位置更新漏れ＆24FPS省電力化をすべて修正・単体テスト化。
6. ~~クリア条件テストのチート補充依存~~ → **解決済み**: `Stage1_ClearCondition_FullPlaythrough_NoCheats` へ置換し、資源補充・即建築・自動強化ゼロの状態で `commander_ebi` + `mama_ebi` 生産のみによるクリア達成を確認済み。
7. ~~満足度の形骸化（野草無限代替で100%張り付き）・オフライン24時間停滞・工場UI集中・専門職生産順の誘導不足~~ → **解決済み**:
   - `ComputeComfortCeiling` により野草依存時は約64%上限に収束し、ころも粉＋食事/休憩/娯楽施設で85%〜100%へ上昇するよう改善。
   - `WorldMap.TickResourceRegeneration` の複数ステップ対応・人口連動施設増設・`Pathfinder` 到達不能キャッシュ・30秒較正＋マクロ進行により、オフライン1h→24hの継続成長を達成。
   - `TrafficShrimp` の製材所稼働前木材使い切り防止 (`reserve = 15`)、工場UIの複数工場自動振分 (`TryEnqueueShrimpAutoFactory`)＆住居満杯時の「家を建てる」誘導ボタン、村の出来事ログ・えび個性(`Personality`)表示を追加。
8. ~~第3〜4次監査指摘事項（破損/空/ID整合セーブ検証・おしゃべり満足度過多・オフライン1h差・接近交流・永久思い出/仲良し・指揮官住宅乱立・不足施設ガイド・性格行動差）~~ → **解決済み**:
   - **優先度S（セーブ論理整合性拡張）**: `SaveManager.TryLoadFile` で `schemaVersion` 検証後に、住民0/建物0・マップ寸法不正・工場(`factory`)または倉庫(`warehouse`)欠落・建物/住民IDの重複や `<= 0`・未登録 `defId`/`speciesId`・`nextBuildingId <= maxBuildingId` / `nextShrimpId <= maxShrimpId` を `FailedCorrupt` として拒否し、正常 `.bak` へ自動フォールバック復旧するよう拡張（未来バージョン `v99` は依然 `.bak` を使わず即保護停止）。
   - **優先度S（おしゃべり満足度バランス再調整）**: `SocialActivityKind`（`PeerChat` / `CaretakerHelp` / `FacilityRecreation`）を分離し、日常のおしゃべり回復を **`-6pt`**（かつ環境快適上限 `minDisForEnv - 4f` 未満には下げない）・励まし `-15pt`・娯楽施設 `-28pt` へ再調整。完全放置1h後半平均満足度 **`66.9%`** / 80%以上割合 **`0.0%`**（農地/娯楽なしでの80%超過を防止）を実測確認。
   - **優先度A（物理接近交流・仲良し友好度・永久思い出分離）**: `ShrimpActivityState.MovingToSocial` により遠方のおしゃべり/励まし相手へ実際に歩み寄ってから向かい合い（`fx_bubble` / 仲良し時 `fx_heart` 表示）、`Friendships` 友好度（`30+` で仲良し）と永久保存 `MilestoneMemories`（出身・誕生・初仕事・初めての仲良し・救助救出・ステージクリア最大16件、日次 `Memories` 最大12件と別枠保存）を追加。
   - **優先度A（オフライン1h通常進行整合性・高速化）**: `EstimateMacroResourceRate` の架空資源加算撤廃に加え、`Pathfinder` LRUキャッシュを `512→2048` へ拡張し、Phase A (`0..3600s`) を **`dt=0.20s` + 探索予算スケーリング** に調整。結果、1h オフラインが **`pop=40 / bldg=36 / 粉216 / 水45 / 晶55` (`5.46s`)** と通常進行（`pop=40 / bldg=37 / 粉208`）水準に収束し、24h オフラインも `pop=40 / bldg=37 / 481日` (`6.81s`) を維持。
   - **優先度A（指揮官住宅乱立抑制・供給施設ガイド・6種性格差）**: `mama_ebi` 不在時は住宅上限を `min(softCap, 人口 + キュー + 2)` に制限、不足5施設/指揮官誘導の常設バナー (`GuidanceBanner`)、6種性格の実速度/耐性/探索/介助反映を実装。

---

## 現時点の既知の問題・次期課題

### 高〜中優先度（ゲーム魅力・長期バランス・UI）
1. **1ヶ月放置相当の長期バランス曲線の実機/長期検証未実施**
   - `stages.json` の `progressionPaceScale` は工場・作業速度・専門職間隔へ反映済みだが、実際の1ヶ月想定バランス値の設計・長時間連続稼働検証は未実施。
2. **魅力・愛着・放置後レポート・同期ロード演出の拡充余地**
   - 接近交流・仲良し・永久思い出・日次思い出・出来事ログ・供給ガイドバナーは実装済み。オフライン復帰時（1h〜24hで約5.5〜6.8秒の同期シミュレーション）の進捗バー/ロード画面表示、および装飾設置・施設移設・景観時間変化・次ステージ導線は未実装。
3. **グラフィック・視認性・世界観UIの磨き込み**
   - えび重なり時のオフセット分散、建物半透明時の視認性調整、草地背景の環境バリエーション、えび世界観に合わせたボタン装飾、略称（`木・粉・水・晶`）からツールチップ／アイコン付き表記への改善、本ドット絵への差し替え（現在 PixelLab 追加生成は一時保留中）。

### 技術・保守・実機検証（Phase 8 / Codex 継続課題）
4. **大規模ファイル分割の余地**
   - `SimulationEngine.cs`（約2,670行）と `HakoniwaUIManager.cs`（約1,590行）が肥大化しているため、AIディスパッチ・セーブ変換・UIモーダル単位の分割を次段階推奨。
5. **Windows 常駐モードの実ウィンドウ対話＆Android 実機テスト未実施**
   - `TaskbarOverlayController` の24FPS切替・終了前位置保存はコード統合・ビルド検証済みだが、実デスクトップ上で複数回ドック移動した際のWin32視覚確認は手動検証待ち。
   - Android 実機/エミュレーター接続端末不在のため実機APK動作・タッチ・30FPS実測は未実施。
6. **リリース設定・Steamworks 連携**
   - Windows / Android ビルドは現在 `BuildOptions.Development`（デバッグ透かし有り）、Steamworks SDK・Steam実績/クラウド対応は未導入。
7. **通常プレイ中の手動道路敷設UI未実装 & `DevToolsPanel` の `OnGUI` 依存**
   - 道路16パターン自動接続 (`IsoAutoTiler`) は実装済みだが手動敷設メニューは未追加。`DevToolsPanel` は `OnGUI` のまま。
