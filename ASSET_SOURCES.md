# ASSET_SOURCES.md — 原型素材および生成素材の出典管理

## 1. 既存原型素材のコピー元記録（Read-Only原本より複製）
すべての原本ファイルは `C:\Users\PLAYER10\Projects\EbiEscape` 内に読み取り専用として無変更で保持し、採用した6ファイルのみを `ArtSource/Prototypes/` へコピーしています。  
**Phase 1.5–2 では追加の外部送信は基本種 `ebifly` 4方向素材のみとし、他4種（`sakuraebi`, `black_tiger`, `kurumaebi`, `ise_ebi`）は未送信です。**

| 論理種別ID | コピー元（絶対パス） | プロジェクト内コピー先 | 解像度 | SHA-256 | 外観特徴（実画像確認済み） |
|---|---|---|---|---|---|
| `ebifly` | `C:\Users\PLAYER10\Projects\EbiEscape\public\assets\characters\ebifly.webp` | `ArtSource/Prototypes/ebifly.webp` | 512×512 RGBA | `61e867d6a48a7f3ff1c00aee6829cbc29ce16902e07e6f1066d168302911c181` | 薄紫の髪・おだんご、白花＋紫リボン、黄金ころも、赤いV字しっぽ |
| `ebifly` (高解像) | `C:\Users\PLAYER10\Projects\EbiEscape\branding\source\hero-ebifly-hires.png` | `ArtSource/Prototypes/ebifly_hires.png` | 1128×1128 RGBA | `97579973041cc698e8d0999214dd15f75f2cbf4eb45b98886a911838702df907` | 同上・高精細版（PixelLab参照原本） |
| `sakuraebi` | `C:\Users\PLAYER10\Projects\EbiEscape\public\assets\characters\sakuraebi.webp` | `ArtSource/Prototypes/sakuraebi.webp` | 512×512 RGBA | `5c6e2bfcea2808a6eab4b7462ed7e017dfa91a0d15ea4d5a8a2e735635352054` | 桜ピンク髪・ピンク粒入りころも（Phase 1.5–2 未送信） |
| `black_tiger` | `C:\Users\PLAYER10\Projects\EbiEscape\public\assets\characters\black_tiger.webp` | `ArtSource/Prototypes/black_tiger.webp` | 512×512 RGBA | `26b62b1dc1a3b2e3cb1a4a6d2a74b9d4a5d63324eed6659e8d7035b560aeaf66` | 焦茶〜黒・虎縞（Phase 1.5–2 未送信） |
| `kurumaebi` | `C:\Users\PLAYER10\Projects\EbiEscape\public\assets\characters\kurumaebi.webp` | `ArtSource/Prototypes/kurumaebi.webp` | 512×512 RGBA | `e97bd3611e46e7fa3b8e3f59de02389ff97a84ac83a18345c7ef747db26917c9` | 薄橙×朱茶の縞模様（Phase 1.5–2 未送信） |
| `ise_ebi` | `C:\Users\PLAYER10\Projects\EbiEscape\public\assets\characters\ise_ebi.webp` | `ArtSource/Prototypes/ise_ebi.webp` | 512×512 RGBA | `f3bdb4397d85e92c009f2f3e10544e0fafe7eb986e86c102f26ad14e008c7908` | 深紅×橙グラデ（Phase 1.5–2 未送信） |

## 2. ランタイム素材マニフェスト内訳（計 202 エントリ）
詳細は [Assets/Resources/Data/asset_manifest.json](Assets/Resources/Data/asset_manifest.json)、[ArtSource/PixelLabRaw/ebifly/phase1_generation_log.json](ArtSource/PixelLabRaw/ebifly/phase1_generation_log.json) および [ArtSource/PixelLabRaw/phase2_generation_log.json](ArtSource/PixelLabRaw/phase2_generation_log.json) を参照。

| カテゴリ | 件数 | 生成元 (`generator_tool`) | 採用状態 (`adoption_status`) | `is_pixellab_generated` |
|---|---|---|---|---|
| **基本種 `ebifly` 5モーション×4方向 (`idle/walk/gather/carry/build`)** | **20** | **`pixellab_mcp`** | **`adopted`** | **`true`** |
| **PixelLab地形5種 (`grass/dirt/road/water/rock`)** | **5** | **`pixellab_mcp`** | **`adopted`** | **`true`** |
| **PixelLab建物6種 (`factory/house/warehouse/lumbermill/farm/mill`)** | **6** | **`pixellab_mcp`** | **`adopted`** | **`true`** |
| **PixelLab自然物2種 (`nat_tree/nat_rock`)** | **2** | **`pixellab_mcp`** | **`adopted`** | **`true`** |
| **PixelLab派生タイル・状態差分** (`tile_forest`, `tile_road_mask_00..15`, `nat_*_depleted/sprout/regen`, `nat_bush`) | **22** | **`pixellab_mcp_derived`** | **`adopted`** | **`true`** |
| プログラム生成小物・工程・感情FX (`res_*` 8種, `stage_*` 4種, `fx_*` 6種) | 18 | `local_procedural_prop` | `procedural_prop` | **`false`** |
| 未移行の仮素材（`ebifly` eat/sleep 8 + 他4種えび 112 + 残り建物/施設/泉 9） | 129 | `local_provisional_placeholder` | `provisional_placeholder` | **`false`** |

> 注: `ebifly` の `Eat`/`Sleep` 行動時は、`SpriteCatalog` により仮素材へ戻さず PixelLab 生成済み `idle` スプライト＋`fx_sparkle` / `fx_zzz` エフェクトを表示しています。

## 3. PixelLab 生成ジョブ総括表（累計 35 / 40 generations 使用、残 5、課金 \$0.00）

### Phase 1（10 generations）
- `image_to_pixelart`: `1009547a-f373-4fbc-b5c7-4c2d8aa36f97` (1)
- `rotate_image`: `24db7a46-bd23-4065-b1b1-a3b4999bc4cc` (1)
- `walk` 4方向 (`seed=1101..1104`): `3868b139-c208-4d3c-a6d9-39714b60a1f1`, `8318f3cb-b832-47cc-8e0a-76c9acc7495e`, `3ed32969-c7cd-47c4-b7dc-3a2b62428132`, `995ca157-b9d7-4caa-a3a3-7da21b711ea7` (4)
- `idle` 4方向 (`seed=1201..1204`): `6c9e8b5e-966b-4abc-8385-725472078c72`, `9b7b482f-287e-4054-914c-527dba648d1c`, `559d0569-b0db-42d7-8275-f7b7da8af047`, `79ef8d44-b765-47b8-800f-5084014cd98c` (4、うち `NE` frame 1〜2 の暗点2pxをローカル補正)

### Phase 1.5–2：地形タイル（5 generations・`create_isometric_tile` `size=64`）
- `tile_grass` (`seed=2001`): `02302a93-a0f6-4f7a-be35-8d80defe2597`
- `tile_dirt` (`seed=2002`): `d8d4578e-9942-40fa-9eaa-74a84fc92436`
- `tile_road` (`seed=2003`): `051d561d-c2bb-48b8-91c3-ee01a320ce32`
- `tile_water` (`seed=2004`): `e473c805-455f-437a-afd9-b5d8ca4379cb`
- `tile_rock` (`seed=2005`): `fd5b0f08-e1da-4755-a93b-4e229bb58273`

### Phase 1.5–2：建物・自然物（8 generations・`create_image_pixflux`）
- `bldg_factory` (`128×128`, `seed=3001`): `5b1b6ee7-3284-43b0-9397-3d1ad0d236e3`
- `bldg_house` (`96×96`, `seed=3002`): `5f773187-6b14-4555-a9c1-75b132e01c50`
- `bldg_warehouse` (`128×128`, `seed=3003`): `b07285c7-c32b-44b2-8342-85e1a8cb7635`
- `bldg_lumbermill` (`112×96`, `seed=3004`): `d344f59f-dae0-4140-b507-b8d903220d8b`
- `bldg_farm` (`128×96`, `seed=3005`): `4b4cc7dc-2ea1-4328-b382-6f78ce3b55a5`
- `bldg_mill` (`96×96`, `seed=3006`): `23b14642-4704-43b8-bf93-054a69ff56d3`
- `nat_tree` (`64×64`, `seed=3007`): `6dbfe08e-1e76-4296-9c83-1fb0dfc5f9e6`
- `nat_rock` (`64×64`, `seed=3008`): `96afb700-fd82-4f30-b6ab-9c86bc2d7385`

### Phase 1.5–2：基本種 `ebifly` 作業モーション（12 generations・`animate_image_pixminimax`）
- `gather` (`4f`, `seed=4101..4104`): `a8c2cf54-8683-4dfb-be8f-d19ef5a2ecf8` (`SW`), `98545266-6d63-44ba-a083-1fdbbc0a4235` (`SE`), `84d1e17d-64f0-406d-9e76-ee4283a2fa20` (`NW`), `e7284783-3f7e-45cc-aea5-ca5fdcad433c` (`NE`)
- `carry` (`8f`, `seed=4201..4204`): `d826f88a-3be8-4d9a-af5c-b5cacae6f243` (`SW`), `03313754-6193-4fb3-a924-9f430c53d9a6` (`SE`), `3cfb5335-f606-42ae-977a-1ad8a8640106` (`NW`), `97ba7e67-4ed6-49e2-adf9-9b2205cbb140` (`NE`)
- `build` (`4f`, `seed=4301..4304`): `03b611af-dbb3-49f8-9fbc-277026dcd75b` (`SW`), `dab8053e-bdb2-4af4-a8ec-4c737b5e39b8` (`SE`), `8114260b-7b79-47c0-b6ca-f467655b05f1` (`NW`), `fb22741a-45e2-4bb1-b1a3-b27fccd018a2` (`NE`)
