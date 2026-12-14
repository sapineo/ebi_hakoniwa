# MOBILE_SPEC.md — スマートフォン対応仕様（Phase 1.5–2 検証反映）

## 1. クロスプラットフォーム設計方針
- **ルール共通化**: `SimulationEngine`（`IsoAutoTiler` 含む）は Windows / Android / iOS で完全に同一コード。
- **入力とレイアウトの分離**: `CameraController` がマウス・キーボード（PC）と1本指ドラッグ/2本指ピンチ（スマホ）を抽象化し、`HakoniwaUIManager` が SafeArea・縦横レイアウト・画面比率対応を制御する。

## 2. タッチ操作仕様（誤操作防止設計）
| 操作 | 挙動 | 競合防止 |
|---|---|---|
| 1本指ドラッグ | カメラパン移動 | UI上操作（`IsPointerOverGameObject(fingerId)`）を除外。12px以上移動でパン判定しタップ選択と分離 |
| 2本指ピンチ | カメラ拡大・縮小 | `orthoSize` **`1.6`〜`14.0`** にクランプ。ピンチ開始時はドラッグ状態を自動解除 |
| タップ | えび・建物の選択 | ドラッグ距離が12px未満の指上げ時のみ選択発動 |
| 建築配置 | 2段階確定方式 | 施設選択後、タップで仮配置プレビュー移動 → 下部の「配置確定 / キャンセル」ボタンで確定 |
| Android 戻るキー (`Escape`) | 段階的キャンセル | 建築モード終了 → モーダル閉じ → 選択解除 → ポーズ切替 |

## 3. UI・多アスペクト比および縦画面対応（Phase 1.5–2 改修）
- **Safe Area**: `Screen.safeArea` をフレーム変化検知で `SafeAreaRoot` アンカーへ反映。
- **TopBar 右端見切れ解消**:
  - `childControlWidth = true` ＋ 資源テキストへの `flexibleWidth = 1f` 配分 ＋ コンパクトボタン幅（`38〜74px`）により `1280×720` で全要素が収まる構造へ刷新。
  - アセット種別バッジ（`一部仮素材 (PixelLab適用)`）を TopBar 右下外側の小型ピル（`AssetStatusPill`）へ独立配置し、見切れと情報過多を同時解消。
- **縦画面 (`9:19.5` 等) 自動レイアウト**:
  - `Screen.height > Screen.width` を検知し、`CanvasScaler.referenceResolution` を `(720, 1280)` へ自動切替。
  - TopBar を 2行構成（高さ `96px`：1行目に人口・日付・操作ボタン群、2行目に資材一覧）へ切替、`BottomBar` を画面下幅フィット、`InspectorPanel` を `BottomBar` 上方に自動退避。
- **PCエミュレーション解像度での目視検証結果**:
  - `16:9` (`1280×720`): [ArtSource/Previews/mobile_16_9.png](ArtSource/Previews/mobile_16_9.png) — 見切れなし・中央観察領域十分
  - `18:9` (`1440×720`): [ArtSource/Previews/mobile_18_9.png](ArtSource/Previews/mobile_18_9.png) — 異常なし
  - `19.5:9` (`1560×720`): [ArtSource/Previews/mobile_19_5_9.png](ArtSource/Previews/mobile_19_5_9.png) — 異常なし
  - `20:9` (`1600×720`): [ArtSource/Previews/mobile_20_9.png](ArtSource/Previews/mobile_20_9.png) — 横長端末でも上下バーが箱庭を圧迫せず快適
  - 縦画面 `9:19.5` (`540×1170`): [ArtSource/Previews/mobile_portrait_9_19_5.png](ArtSource/Previews/mobile_portrait_9_19_5.png) — 2行TopBar・下部全幅4ボタンとも重複・見切れゼロ

## 4. Android ビルドおよび実機/エミュレーター接続状況
- Package ID: `com.ebihakoniwa.prototype` / Min SDK: Android 7.1 (API 25) / Target SDK: API 35
- PixelLab全素材・Phase 2改修組み込み済み APK: [Builds/Android/EbiHakoniwa.apk](Builds/Android/EbiHakoniwa.apk)（`43,978,473` bytes、ビルド成功）
- **実機/エミュレーター実測状況**: `adb connect 127.0.0.1:62001` / `62025` とも接続拒否 (`10061`)、`emulator-5562 offline` のため、実機/エミュレーター上のタッチ操作および実機FPS測定は **未実施**。
