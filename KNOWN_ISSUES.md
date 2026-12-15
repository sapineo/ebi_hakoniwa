# KNOWN_ISSUES.md — 既知の問題・改善事項（1ヶ月100体生態系 マイルストーン1反映版）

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
8. ~~第3〜5次監査指摘事項（セーブ・ロード状態復元精度/会話情報消失・思い出キー/上限・起動時同期フリーズ・移設/撤去/装飾・追跡/お気に入り・昼夜天候・クリア後目標）~~ → **解決済み**:
   - **優先度S（セーブ・ロード状態復元精度＆会話情報保持）**: `SaveDataV1` / `SavedShrimpData` に `aiStartCursor`・`rngState`・`offRoadHeat`・`regenTimer`・`claimedColonyMilestones`・`pathPacked`+`pathIndex`・`idleWaitTimer`・`stuckTimer`・`roleActionCooldown`・`socialCooldown`・`currentSocialKind`・`socialTargetShrimpId`・`isFavorite`・`reservedStockAmount` を追加。2パス復元で `Wandering`/`Idle`/施設作業/在庫予約/`MovingToSocial`/`Recreating` を忠実復元し、60秒ごとの連続保存・再読込20分間でも進行停滞なし（連続 `pop=26/bldg=28` に対し再読込 `pop=29/bldg=30`）を確認。
   - **優先度S（セーブ論理整合性拡張＆おしゃべり満足度制限）**: `SaveManager.TryLoadFile` で `warehouse`/`factory` 欠落・ID重複/不正・未登録種族/建物・`nextId` 不整合を `FailedCorrupt` 拒否＋`.bak` 自動復旧。日常会話回復 `-6pt` 制限で完全放置1h後半平均 `66.9%` / 80%超過 `0.0%` を維持。
   - **優先度A（思い出の識別キー保存＆コア記録の無制限永久保存）**: `SavedMilestoneEntry`（`key`+`text`）で識別キーを文章と分離して永続化。出身・誕生・初仕事・初めての仲良し・初応援・クリア・理想郷などのコア記録は無制限永久保存とし、反復しやすい救出記録 (`rescue_*`/`rescued_*`) は直近8件上限で自動整理するよう改善。
   - **優先度A（起動時オフライン復帰の分割実行＆進捗ロード画面）**: `BeginOfflineProgress` / `StepOfflineProgress(600)` によるフレーム分割実行と `HakoniwaUIManager` の進捗バー (`LoadingOverlay`) を追加（60秒以上のオフライン復帰時に滑らかに進捗表示）。
   - **優先度A（施設移設・撤去・装飾3種＆追跡・お気に入り・昼夜天候・クリア後目標）**:
     - `TryRelocateBuilding` / `TryDemolishBuilding`（最後の工場/倉庫は保護、50%/100%資材返還）と装飾3種（`ころも灯籠`/`水辺の花壇`/`えび記念像`、満足度最大 `+6%`）を追加。
     - えび追跡カメラ (`FollowShrimpId`)・お気に入り (`IsFavorite`)・昼夜/天候（`朝/昼/夕/夜`＋`晴れ/そよ風/小雨/星空` の環境色変化）・クリア後3段階マイルストーン（`賑わいの水郷` / `仲良しコロニー` / `えびの理想郷`、自動人口上限 `40→50→60` 拡張）を実装。

9. ~~**1ヶ月100体生態系基盤（マイルストーン1: 優先度#1〜#3・施設連鎖#4・遠征#5・発見図鑑#9）および SSS/SS/S 監査指摘事項**~~ → **前回の実装記録（旧テスト50件）**:
   - [ECOSYSTEM_ROADMAP.md](ECOSYSTEM_ROADMAP.md) にて全12優先度の長期設計を整理。
   - **通常マップからの海岸遠征＆連続接続判定**: `WorldMap` の8方角沿岸草地開口＋歩行可能岸/水路に隣接する外周水タイルへの地上水路敷設 (`CanPlaceWaterway`) と、`WaterFlowSystem` の「稼働中の遠征港→マップ端海岸」連続BFS (`ConnectedEdges`) を実装し、無改変マップでの海岸遠征開通と未接続拒否を確認。
   - **人口42体停滞（浄水建設矛盾）の解消**: `AutomationSystem` で実測水質連動（`<65%` 緊急優先／`<75%` 予防）＋水路隣接配置優先（`-22` スコアボーナス）を導入し、図鑑4件の直接解放を含む旧条件での100体到達 (`[NATURAL100]`: 人口 `100/100` / 水質 `93.4%` / 満足度 `98.4%` / 行動不能 `0` 体) を自動テストで確認。
   - **Save v3 水質・水温・状態完全永続化**: `SavedWaterwayTile` (`waterQuality`/`waterTemp`/`hasMist`/`isLoop`/`flowSpeed`)、`SavedBuildingData` (`organicWasteBuffer`/`compostReadyBuffer`/`compostBoostTimer`)、`waterFlowAccum`/`ecosystemEvalAccum`/`compostDeliveriesCount`/`expeditionHistory` を保存・復元し、`RestoreDerivedState` で水質リセット不正を防止。
   - **物理ごみ→堆肥→農地運搬循環＆遠征司令UI＆上限内訳表示**: `dining` 生ごみ生成→えび物理回収→`compost_works` 加工→`farm` 肥料付与の連続循環、`ExpeditionModal`（えび/8方角地域特産/時間/希望資源/自動再出発/履歴）、工場/ヘルプ/TopBarの人口上限解放内訳表示を実装。
   - **100体負荷・オフライン時間**: `[POP100_PERF]` `0.300ms/tick`、`[OFFLINE_PROF]` 1h `2.56s` → 24h `7.82s` (`< 10s`)。

---

## 現時点の既知の問題・次期課題

**成長速度の調整が必要**　シード1001では自動進行30分で88体、1時間で90体に達する。建設と水路の追加で図鑑を直接解放せず100体を維持できたが、1か月の遊び方と進行速度は未調整。最新の57件の結果とセーブ再開時の差は [TEST_REPORT.md](TEST_REPORT.md) を参照。

### 高〜中優先度（マイルストーン2〜3・長期バランス・UI）
1. **1ヶ月放置相当の長期バランス実走と上位システム（マイルストーン2〜3）未実装**
   - `stages.json` の `progressionPaceScale` および `MamaReadiness`（人口42体以上で水質/衛生/満足度/行動不能確認）は導入済み・100体自然成長シミュレーションテストは合格済みだが、実際の1ヶ月長期放置曲線チューニングおよびマイルストーン2〜3項目（上位施設・特殊立地条件、地下・高架水路解放＆移動補助施設、遠征先固有資源・特殊施設、えびの自然道/村改造・引っ越し、えび列車・逆流イベント・巨大えび・環境楽器）は [ECOSYSTEM_ROADMAP.md](ECOSYSTEM_ROADMAP.md) に沿った次段階実装対象。
   - また、100体実描画状態での GPU FPS 実測は未実施（Phase 8 で3〜500体通常描画ベンチ、および EditMode `[POP100_PERF]` `0.300ms/tick` のみ実測済み）。
2. **魅力・愛着・常駐モード専用観察演出の拡充余地**
   - 装飾3種・施設移設/撤去・追跡カメラ・お気に入り・昼夜天候・クリア後マイルストーンは実装済み。常駐モード専用の観察演出（ハイライト表示・通知ダイジェスト等）や季節演出・次ステージ遷移は次段階。
3. **グラフィック・視認性・世界観UIの磨き込み**
   - えび重なり時のオフセット分散、建物半透明時の視認性調整、草地背景の環境バリエーション、えび世界観に合わせたボタン装飾、略称（`木・粉・水・晶`）からツールチップ／アイコン付き表記への改善、本ドット絵への差し替え（現在 PixelLab 追加生成は一時保留中）。

### 技術・保守・実機検証（Phase 8 / Codex 継続課題）
4. **大規模ファイル分割の余地**
   - `SimulationEngine.cs`（約3,300行）と `HakoniwaUIManager.cs`（約1,720行）が肥大化しているため、AIディスパッチ・セーブ変換・UIモーダル単位の分割を次段階推奨。
5. **Windows 常駐モードの実ウィンドウ対話＆Android 実機テスト未実施**
   - `TaskbarOverlayController` の24FPS切替・終了前位置保存はコード統合・ビルド検証済みだが、実デスクトップ上で複数回ドック移動した際のWin32視覚確認は手動検証待ち。
   - Android 実機/エミュレーター接続端末不在のため実機APK動作・タッチ・30FPS実測は未実施。
6. **リリース設定・Steamworks 連携**
   - Windows / Android ビルドは現在 `BuildOptions.Development`（デバッグ透かし有り）、Steamworks SDK・Steam実績/クラウド対応は未導入。
7. **通常プレイ中の手動道路敷設UI未実装 & `DevToolsPanel` の `OnGUI` 依存**
   - 道路16パターン自動接続 (`IsoAutoTiler`) は実装済みだが手動敷設メニューは未追加。`DevToolsPanel` は `OnGUI` のまま。
