# DEVELOPMENT_PROGRESS.md — 開発進捗記録

更新日時: 2026-12-10

| フェーズ | 状態 | 実施済み内容 | 未実施・保留事項 |
|---|---|---|---|
| **Phase 0**: 環境確認・設計 | **完了** | Unity 6.3 LTS (`6000.3.28f1`)・Android SDK・Python 3.10・既存 `EbiEscape` 原型5種調査、`.gitignore`・データ駆動設計・ドキュメント作成 | Pixelorama 未導入（Python Pillow で代替） |
| **Phase 1**: PixelLab技術検証 | **完了** | `ebifly` 64×64 ドット絵化、4方向回転、歩行(8f)・待機(4f) 生成・取り込み（消費 `10` generations） | — |
| **Phase 1.5–2**: 箱庭グラフィック統一・作業モーション・自律生活統合 | **完了（予備枠5残）** | ・Phase 1 成果保全＋`NE` Idle 暗点ノイズ2pxをローカル補間修復（0消費）<br>・PixelLab 地形5種（`grass/dirt/road/water/rock`）＋隙間ゼロ `64×32` 抽出＋`IsoAutoTiler` 16パターン道路自動接続（消費 `5`）<br>・PixelLab 建物6種＋自然物2種＋状態差分/小道具18種実装（消費 `8`）<br>・`ebifly` 作業モーション3種×4方向（`gather`/`carry`/`build`、消費 `12`）取得・統合<br>・縮尺比較（`1.00/0.85/0.75/0.68`＋`1×1/2×2/3×3`）実施 → **`0.75f` 採用決定**<br>・5段階建築進行、生産工場特殊演出（光球/気泡/進捗/SW入口誕生）、資源枯渇・再生、方向別運びアイテム重ね描画、感情FX（Zzz/空腹/汗/キラ/♡）実装<br>・TopBar見切れ解消＋5種スマホ比率対応＋Windows/Android APK再ビルド | 残枠 `5/40` は次回フェーズ向け予備として意図的に温存 |
| **Phase 3–7**: 自律・資源・生活・工場・統合 | **無チート 3→10体成長サイクル検証合格** | 資源過剰偏重バグを AI 優先順位調整で解消し、無チートで 3体→10体（4日目・641.2秒・8資源全循環・全個体健全）を自動テストで達成 | `DevToolsPanel` の uGUI 化（現在は OnGUI） |
| **Phase 8**: 性能・スマホ検証 | **Windows実描画検証完了 / Android実機未実施** | ・Windows GPU実描画性能（3〜500体・UI/AI/アニメ全有効）を実測し全人口で 225 FPS 以上を確認<br>・スマホ比率5種（`16:9`, `18:9`, `19.5:9`, `20:9`, 縦 `9:19.5`）レイアウトを目視確認<br>・Android APK (`43.98 MB`) 再ビルド成功 | Android実機/エミュレーターでの起動・タッチ・FPS実測（`emulator-5562 offline`・Nox ADBポート接続拒否のため） |
| **Phase 9**: 素材追加・拡張性 | **データ基盤＋基本種完結** | 論理ID分離マニフェスト（`304`エントリ・既存PixelLab 55件保全）によりコード無修正で差し替え可能なパイプラインを確立 | 他種えび・建物のPixelLab本番展開（ドット絵制作は現在一時保留） |
| **Stage 1**: ころも水郷の村・Steam/放置/水路/強化ツリー実装 | **実装・単体/ビルド/画面検証完了** | ・住民不死＋`Immobilized`＆回復、固定文化＋Stage 1クリア判定<br>・3層データ対応 `WaterwayNetwork`（地上水路16パターン・渋滞・迂回）<br>・専門職3種（`commander_ebi`/`traffic_ebi`/`mama_ebi`）＋ON/OFF手動介入切替<br>・種族別共有強化ツリー（20ノード、`upgrade_trees.json`）<br>・Windowsタスクバー常駐モード (`TaskbarOverlayController` + `TaskbarMiniHud`)<br>・Save v2＋オフライン進行＆Codex向け `CODEX_HANDOFF.md` 整備 | Steamworks SDK連携、地下/高架水路UI解放、1ヶ月相当長期モード用パラメータ調整、PixelLab本素材への後日差し替え |
