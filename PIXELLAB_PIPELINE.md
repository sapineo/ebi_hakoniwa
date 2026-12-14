# PIXELLAB_PIPELINE.md — PixelLab 連携・素材生成工程

## 1. 接続設定・料金制約（確認済み）
- エンドポイント: `https://api.pixellab.ai/mcp`（Antigravity `mcp_config.json` にて `Authorization: Bearer ...` で接続、既存 `stitch` 等を維持）
- 契約プラン: **`trial`**（クレジットカード未登録・追加課金 `$0.00`）
- 同時実行上限: **`concurrent_jobs: 1`**（順次実行＋`wait_for_jobs` で確実に1件ずつ処理）
- 無料利用枠残高実績:
  - 開始時（Phase 0終了時点）: `40 / 40`
  - Phase 1終了時（`ebifly` 64×64・4方向・歩行/待機）: 消費 `10` → 残 `30 / 40`
  - **Phase 1.5–2終了時（地形5 + 建物/自然物8 + 作業モーション12 = 追加 `25` 消費）**: 累計 **`35 / 40`**、**予備残枠 `5 / 40` を厳格保持**

## 2. 生成原本・補正後・ゲーム採用素材の3層分離管理
1. **`ArtSource/PixelLabRaw/`**: PixelLab からダウンロードした無加工原本PNGおよび `phase1_generation_log.json` / `phase2_generation_log.json`（Phase 1 マニフェストスナップショットを `ArtSource/Backups/phase1_snapshot/` へ保全）。
2. **`ArtSource/Processed/`**: ローカル補正済み素材
   - `Tools/asset_pipeline/fix_ne_idle_noise.py`: `NE` 待機フレーム2・3の暗点ノイズ2pxを周辺黄金色メジアンで補間（再生成0消費）。
   - `Tools/asset_pipeline/process_terrain_and_roads.py`: `64×64 thin tile` から隙間ゼロ（`abs(x-31.5)/32 + abs(y-15.5)/16 <= 1.02`）の上面 `64×32` ダイヤ抽出、および `tile_forest` + 16パターン連結道路 `tile_road_mask_00..15` の自動生成。
   - `Tools/asset_pipeline/process_buildings_and_props.py`: 孤立ノイズ除去、接地中心ピボット計算、自然物枯渇/再生差分とプログラム小道具/建築段階/エフェクトPNG出力。
3. **`Assets/Resources/Sprites/PixelLab/` & `Props/`**: Unity ビルドに直接取り込まれる採用スプライトシート群（`Assets/Resources/Data/asset_manifest.json` で論理ID管理）。

## 3. 自動化スクリプト一覧（`Tools/asset_pipeline/`）
- [manifest_manager.py](Tools/asset_pipeline/manifest_manager.py): `params_hash` キャッシュ管理、両マニフェスト同期
- [pixel_processor.py](Tools/asset_pipeline/pixel_processor.py): 足元7px基準点揃え・フレーム間ズレ補正・RGBA検証
- [import_pixellab.py](Tools/asset_pipeline/import_pixellab.py): アニメーションシート化＆マニフェスト登録
- [process_phase1_pixellab.py](Tools/asset_pipeline/process_phase1_pixellab.py): Phase 1 歩行・待機一括取り込み
- [fix_ne_idle_noise.py](Tools/asset_pipeline/fix_ne_idle_noise.py): Phase 1 `NE` 待機ノイズ局所修復（0消費）
- [process_terrain_and_roads.py](Tools/asset_pipeline/process_terrain_and_roads.py): 地形抽出＋16パターン自動道路接続合成
- [process_buildings_and_props.py](Tools/asset_pipeline/process_buildings_and_props.py): PixelLab建物/自然物整列＋プロシージャル資材/工程/エフェクト生成
- [process_phase2_motions.py](Tools/asset_pipeline/process_phase2_motions.py): Phase 2 `gather`/`carry`/`build` 全4方向取り込み（末尾重複ピン留めフレーム除外 `[:frame_count]`）＋GIF/コンタクト出力
- [build_phase2_gifs.py](Tools/asset_pipeline/build_phase2_gifs.py): 実画面誕生ループ・生活デモGIF生成

## 4. オフライン継続性と今後の拡張方針
- 取得済み素材はすべてローカルにキャッシュ・配置済みのため、PixelLab MCP への通信なしでも Unity の編集・テスト・Windows/Android ビルド・オフライン実行が完結します。
- 残 `5` generations の消費、または他4種（`sakuraebi` 等）の原型画像初送信や有料プラン移行は、ユーザー承認後に実施します。
