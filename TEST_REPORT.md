# TEST_REPORT.md — 動作検証結果（1ヶ月100体生態系・マイルストーン3）

実施日: 2026-12-17
対象バージョン: Unity `6000.3.28f1` (Unity 6.3 LTS)

> **誠実性ルールに基づく区分**: 実測・目視で確認した項目と、未実施の項目（Android実機テスト・Steamworks連携・本番ドット絵差し替え等）を明確に分離しています。

## VillageTuning（2026-12-17）

- Unity EditMode は通常124件合格、失敗0、コンパイル警告0、74.96秒。連続と反復ロードで39体・39棟・粉52が一致。100体で0.251ms/tick。旧日付の移行、退避の破損・保存内容の変更、日英の常駐表示、混雑の保存と経路キャッシュの折り返しも検査した。結果は Logs/VillageTuning/editmode.xml。
- 長期試験は本番設定・シード1001で2件合格。month27.xml は満30日で100体、満足度98.7%、水質92.1%、知恵10件、行動不能0。coast27.xml は遠征6回・改築3棟で満9日に100体、満足度99.0%、水質92.8%、知恵10件、行動不能0。満30日の表示は「31日目」。ログは growth.txt。
- 試遊版で同じマスの3体（1体は高架）の描画オブジェクトを画面座標に変換し、4方向から計12回の選択が一致。taps に海岸の0・45・90度を記録。日英で縦720×1280の18画面を検査。常駐は540×180と960×220で昼夜、英語追跡、100体・木材4桁・一時停止を検査。英語のミニバーと見出しの末尾まで表示し、日本語の混入がないことを確認。
- Win32の自動試験はDPI 144（150%）のモニターで通常1280×720と最大化から960×220、3840×260、540×180を順に往復。初回はDX12の横幅変更と通常復帰でエラーを再現。ウィンドウ表示中にUnityとWin32で重複してサイズ変更する処理を修正後、各サイズでクライアント領域とUnityの画面寸法が一致。最前面・最大化・座標の復元を probe29 と max29 に記録。
- 保存先を隔離した検証用Windowsプレイヤーで設定のボタンを実行。1番の村を4体で退避し、3体から復元。別枠からの復元も含めて「1世代前・1日目・4体・保存日時」の確認文と復元後の人口を確認した（slot.log）。
- 旧版の満30日セーブで90回の準備後、0.1秒×100回のシミュレーションを一時検証プロジェクトで計測した。Unity ProfilerRecorder のメインスレッドの GC.Alloc サンプル数は9,517→151。加工所の供給先探索で建物ごとに生成していたクロージャが9,010→0、経路保存が300→0。更新後は在庫予約50、倉庫への運搬23、加工品回収15。計測区間にイベントログ追加は発生しなかった。混雑キーの変更は37→7回、キャッシュ命中は2→3回、探索は150→157回で、探索回数の削減は確認できない。allocations.txt は件数を示す。
- Windows試遊版の100体・85棟・地上水路287マスをRTX 4070 SUPER、DX12、1600×900、音声有効、上限なし、常駐復帰後に各10秒測定した。旧セーブで reference と beforeMatch、新セーブで current、repeat31、control31 の計5回ともGC回数の増分は0。Mono使用量の正の差分合計は計測した4回ともシミュレーション4,096バイト、描画同期0バイト。前回の旧セーブ計測は311,296～315,392バイト。これはヒープ使用量の変動で、確保総バイト数とは異なる。
- 新セーブ3回は平均318.55～323.48 FPS、p99は6.876～7.554ms、最大は17.071～21.271ms。トレースありの current / repeat31 は各1フレームが16.67ms超。最長フレームのシミュレーションは両方0.000ms、描画同期0.639 / 2.049ms、次フレームまでの待ちを含む残りは16.429 / 15.749ms。UnityのCPUピークではPresent待ちが14.322 / 12.569ms。旧セーブ reference は最大22.402ms、CPUピーク時のPresent待ちは19.253ms。表示待ちより先の原因は未特定。トレースなしの control31 では最大21.271msの内訳は取得していない。常駐切替を省いて非表示のまま起動した予備試験は画面を取得できず集計外。
- Builds/VillageTuning にWindows試遊版・配布版とAndroid開発APKを出力し、全ファイルのコピー前後のハッシュを照合した。配布版のDLLに撮影処理は含まれない。手動での連続試遊、全画面との往復、別DPIのモニター間移動、Android実機、長時間のフレーム安定性は未確認。

## VillageRefine（2026-12-16）

- Logs/VillageRefine/editmode.xml は通常119件合格、失敗0件、52.40秒。対象外の長期2件は month24.xml と coast24.xml で別途合格。連続・反復ロードは両方39体、37棟、粉90で全資源が一致。100体のシミュレーションは0.208ms/tick。退避3世代、別枠の保持、無効データの復元拒否、経過日数、密集時の描画位置、自動管理の診断キーを検査した。
- シード1001の本番進行で30日後に100体、85棟、水路287マス、満足度98.6%、水質92.5%、知恵10/12、行動不能0。month-village.json の地上水路に2×2の水面は0か所。介入ありの9日後は100体、満足度98.9%、水質92.8%、知恵10/12、帰還6回、行動不能0。ログは growth.txt。配置変更の初回は温室が未発見で知恵9件、農地に温水を届ける配置を加えて再検証した。
- Windows試遊版の720×1280で日本語・英語各9画面の矩形検査に合格。portrait の日英遠征画面で固定フッターと航路行、設定の復元ボタン、英語の自動管理画面で待機表示を目視確認。復元ボタンは撮影用に1枠目に表示。dock と tiny には常駐の昼夜比較を記録した。
- 音声有効、フレーム制限なし、常駐復帰後の100体村を各10秒計測。final.csv と repeat.csv は212.60 / 212.87 FPS、p99は6.167 / 5.952ms、最大20.717 / 19.551ms。GC.CollectionCount(0)の増分は両方0回。シミュレーション区間のMono使用量の正の差分合計は311296 / 315392バイトで、描画区間は両方0。最大フレーム時間と長時間稼働時の割り当てには改善余地がある。
- slot.log は製品名・保存先を分けたWindows検証プレイヤーで、設定UIのボタンイベントを実行した結果。1番の村を4体にしてやり直し、3体に戻った後で退避から4体に復元した。2番の村に切り替えて1番を空け、復元後に1番へ戻って4体を確認した。
- Builds/VillageRefine の Windows 試遊版・配布版と Android 開発APKをビルドし、コピー前後のハッシュ一致を確認。Windows配布版は撮影コードを含まない。手動操作、実スピーカー、異解像度モニター、高DPI、Android実機、Steamworks連携、全イベントの英訳は未検証。本番素材の追加生成は保留中。

## VillagePolish（2026-12-16）

- Logs/VillagePolish の editmode.xml で通常114件合格、失敗0件、65.45秒。コンパイル警告0件。通常テストの連続実行と60秒ごとに20回再開した場合は全資源が一致し、双方39体、37棟、粉90。水路変更で再現した搬出元の予約残り、復帰時の作業枠の再取得順による差、混雑の変化を含まない経路キャッシュを修正。
- シード1001の本番進行は month21.xml で30日目100体、86棟、地上水路290マス、2×2の水面0か所、満足度98.7%、水質88.7%、行動不能0。前版の同条件は水路583マス、水質94.1%。coast21.xml は改築介入で9日目100体、満足度99.0%、水質84.7%、帰還6回、行動不能0。いずれも合格。
- 試遊版の実描画で30日村を呼び出し、常駐から戻ったあと上限なしで各10秒を計測。RTX 4070 SUPER。音楽の再生状態と音量を確認し、効果音・搬入音も有効。final.csv はキャプチャ1606×917、234.09 FPS、p99 7.573ms、最大23.544ms。repeat.csv と third.csv は1600×900、236.71 / 233.13 FPS、p99 6.428 / 7.200ms、最大9.027 / 9.003ms。GC.CollectionCount(0)の増分は全3回ゼロ。最初の2回はシミュレーション区間のMono使用量の正の差分合計が各348160バイト。長時間のゼロ保証はない。
- portrait/rectangles.txt は720×1280、日英各9画面が合格。強化・ケア・自動管理・遠征は撮影時に表示中のパネルの日本語混在も検査した。全状態や過去ログの全文翻訳は未検証。
- slot.log は製品名と保存先を分離した検証専用Windowsプレイヤーで設定ボタンのイベントを呼び出した結果。1番を4体にして2番・3番を開始、2番の二重確認と枠開放、1番への復帰と4体の復元、1番のやり直し後に3体を確認。実セーブは不使用。
- Builds/VillagePolish の Windows Playtest・Release と Android 開発APKを生成しファイルハッシュを照合。撮影コードはReleaseから除外。実スピーカーの音質、異なる解像度の画面をまたぐ全画面切替、125% DPIの手動操作は未検証。ADBの接続端末は0台。

## Step 1 追加検証と Step 2 初版（2026-12-16）

- Logs/Step1Followup/editmode.xml で通常110件合格、失敗0件、61.40秒。100体の計算は0.211ms/tick。シード1001の660秒から20 Tickの移動と列車を比較。20回再開と連続実行は共に40体、42棟、粉104。全在庫が一致。
- 長期テストはシミュレーション変更後に個別実行。month18.xml は174.31秒、30日目に100体、満足98.6％、水質94.1％。coast18.xml は64.08秒、9日目に100体、帰還6回。双方とも行動不能0。介入試験の初回は海塩3個から出航して帰還3回で備蓄上限に達し、6回の条件を満たさず失敗。改築後に再出航する手順を加え、総経過時間を維持して再実行した。
- Windows 実ウィンドウで常駐中終了と再起動を自動検査。DPI 144。通常1184×664、最大化3840×2054（zoom=True）。いずれも startup と settled のクライアント寸法とウィンドウ位置が一致した。Awake より前の瞬間的な表示は目視未確認。
- Windows 試遊版の縦720×1280で通常、3行ガイドと追跡解除、工場、強化、建築、インスペクター、設定を日英各7画面検査。portrait/rectangles.txt で14件合格。設定は背景に重ねるためパネルの画面内配置を検査。英語設定の画像を目視確認。
- 月末セーブの100体・84棟・地上水路583マスを RTX 4070 SUPER、1600×900、上限なし、常駐から復帰後に各10秒計測。final.csv は209.55 FPS、平均4.772ms、p99 7.922ms、最大19.327ms。repeat.csv は200.54 FPS、平均4.986ms、p99 9.440ms、最大20.243ms。両回ともGCは1回でゼロ未達。撮影時は音声再生なし。final.png で運搬時の白い四角が解消したことを確認。
- Builds/Step1Followup 配下に Windows Playtest・Release と Android 開発 APK を作成。ファイルハッシュ照合済み。撮影機能は Playtest に含まれ Release には含まれない。実スピーカーでの音質・音量、実プレイでのスロット切替、Android実機、手動ウィンドウ操作は未検証。

## 製品化準備 Step 1（2026-12-16）

- Unity EditMode 通常105件合格、失敗0件、64.66秒。長期Explicit 2件は未実施。Logs/Step1/editmode.xml。自然成長100体、満足98.1%、行動不能0、100体の計算0.236ms/tick。再開差は連続40体・粉104、反復ロード41体・粉43で未解消。
- Windows Playtest、Windows Release、Android 開発 APK のビルド成功。Presentation.dll の CaptureHarness は試遊版に存在し、配布用では除外を確認。ログと画像は Logs/Step1、ビルドは Builds/Step1。
- Windows 実ウィンドウの自動操作で3台（96/144/144 DPI）とボーダーレス全画面を検証。screen1、screen2、screen3、fullscreen、quitDock の各 window.txt で3サイズとも最前面・作業領域右下・外寸とクライアント寸法の一致を検証。150%から100%への移動で下限を割った通常窓は復帰後にクライアント960×540に補正。最大化・全画面復帰を確認。
- 540×180で終了し、再起動後の最初の計測は960×540、その後1184×664へ復元（restart/window.txt）。初回描画以前の一瞬のサイズ変化は未確認。
- RTX 4070 SUPER、Windows、常駐往復後の1600×900、等速、ベンチマーク用に生成した100体が平均100体表示。360フレームの実時間で平均60.00 FPS、16.666ms/frame（live100.csv、live100.png）。60 FPS制限下での短時間測定。GPU単体の処理時間、自然成長した大規模村の長時間測定ではない。
- Tools/check_portrait.ps1 で日英720×1280の撮影と描画チェックに成功（portraitVerified）。物理マウス・キーボードによる手動試遊、125% DPI、Android実機は未実施。

## 住民の移動と仕事（2026-12-16）

EditMode 通常102件合格、失敗0件、長期Explicit 2件は未実施（Logs/Work/editmode.xml）。位置補間と瞬間移動、8方向の荷物位置、ケア上限と復帰を追加検証。Windows 試遊版・Android APK ビルド成功（Builds/Work）。
Windows 960×540 で再現用データを描画。Logs/Work/WorkFinal の carry0〜6 で1ステップを6分割し、原木の茶色部分の右端が順に529、532、535、539、542、546、549pxと動くことを確認。ケア予告と担当画面も目視確認。実時間の描画FPS、手動操作、Android実機は未確認。

## 在庫表示と方位付き回転（2026-12-16）

Unity EditMode 通常99件合格、失敗0件、長期Explicit 2件は未実施（Logs/Compass/editmode.xml）。四方向からの左右回転で投影の逆変換と方位を確認。
Windows 試遊版と Android APK のビルド成功（Builds/Compass）。Windows の再現用データで 1920×1009 と 960×540 の在庫、旧案内文の収まり、45度の中間描画を確認（Logs/Compass/Compass、CompassSmall）。実際のキー操作による滑らかさ、Android 実機は未確認。

## 入門・資材回復・言語切替（2026-12-16）

- EditMode 通常97件合格、失敗0件、90.18秒。新規に入門の解放順と再読込、旧村の復旧、予約在庫と停止中の加工所の保護を検証。長期2件を別実行して両方合格。標準30日で100体・満足度98.6%・水質94.1%・行動不能0。遠征・改築ありは9日で100体。長期試験は入門を省いた経済テスト。
- 既存セーブをメモリに読み込み、0.1秒刻みで6分間検証。木材・粉・水・結晶は変更前が2/0/3/0のまま、変更後は36/24/30/8。原木・原水・原石は130/154/158から114/140/150へ。元ファイルへの書込なし。結果は `Logs/Onboarding/growth.txt`。
- Windows試遊版・Android開発APKのビルド成功。Windowsオフスクリーン画像で1920×1009と960×540の入門バナー、英語プレビューの主要画面を確認。画像は `Logs/Onboarding/Start` と `StartSmall`。終了時の可視ウィンドウ変化、Android実機、全メニューの文字収まり、Steamクライアントでの言語連動は未検証。翻訳は部分対応。

## 種族別強化と工場レイアウト（2026-12-16）

- 通常 EditMode 94件合格、失敗0件、68.07秒。探検えびの帰還240秒と特産品2個、運搬えびの帰還300秒と水36個・特産品3個、指揮官本人の建築速度を追加検証。条件は北の近所航路、雪解けなし、両分岐取得時。実行結果は `Logs/RoleUpgrades/editmode.xml`。
- Windows試遊版とAndroid開発APKをビルド。Windowsの960×540と1280×720のオフスクリーン画像で工場が上下のバーに重ならないことを確認。画像は `Logs/RoleUpgrades/RolesSmall` と `Roles`。
- 今回は長期2件の再実行、就寝中の追跡と食事中の荷物の目視、実デスクトップの手動操作、Android実機は未実施。

## 試遊フィードバック（2026-12-16）

- 通常 EditMode は91件合格、失敗0件、65.31秒。長期2件は別実行で両方合格。新規テストは回転の逆変換と接続方向、勤務交代と自宅睡眠、全種族の分岐、密閉マスと運搬中の食事復帰。短期検証用100体で 0.233 ms/tick。
- シード1001の通常進行を0.1秒ずつ6分計測。新規3体で木材24→84（改修前は24→24）。冒頭に指揮官えびとままえびを予約した場合は24→49（改修前は24→0）。在庫の増加は資材によって異なる。自動管理ありで6分時点の粉76、水12、結晶1。
- 標準長期テストは1時間11体、3日24体、7日39体、14日60体、21日79体、30日100体。最終満足度98.7%、水質92.4%、行動不能0。遠征・改築ありは9日100体、帰還7回。記録は `Logs/PlayFeedback/growth.txt` と各XML。
- Windows 試遊版とAndroid開発APKのビルド成功。Windowsプレイヤーのオフスクリーン画像を1280×720と960×540で確認。追跡を設定した後の建築開始で自動解除を検査。出力は `Builds/PlayFeedback`、画像は `Logs/PlayFeedback/Feedback` と `Small`。
- 実デスクトップのマウス・キーボード操作、Android実機は未確認。回転は地図の投影方向を変更し、建物の絵柄には既存の正面素材を使用。

## 常駐レイアウトとモニター選択（2026-12-15）

- 通常EditMode 87件合格、失敗0件、63.68秒。モニターの作業領域を模した座標検証3件を追加。長期2件は除外。
- 非表示のWindows検証ビルドで960×540から常駐3サイズを巡回して復帰。100体の村で歩行モーションを指定し、各サイズで14回取得した名札の最小間隔は1920×260で約10、540×180で20（Canvas座標）。資材カードから詳細を開閉した。記録は `Logs/DockPolish/`。
- Windows試遊版・Android APKは `Builds/DockPolish/` に保存。物理的な複数モニター、最大化・フルスクリーン往復、最前面維持、高DPI、Android実機は未検証。

## 通常画面と常駐画面の刷新（2026-12-15）

- Unity EditMode はウィンドウサイズの7ケースを含め通常84件合格、失敗0件、64.45秒。長期2件は今回実行していない。
- Windows試遊版とAndroid開発APKのビルド成功。成果物は `Builds/VillageUI/`。コピー後にファイルのハッシュを照合した。
- Windowsの非表示検証用ビルドで、600×130の指定が960×540に補正され、常駐960×220 → 全幅1920×260 → 小型540×180 → 通常960×540と切り替わることを確認。切替操作はコードから呼び出し、100体時の注目表示も撮影した。
- 試遊版を `-captureMilestone3Dir <出力先> -captureOffscreen` で起動し、通常画面と常駐2サイズを直接描画して確認。記録は `Logs/VillageUI/`。実デスクトップでの手動操作・前面維持・複数画面、Android実機は未検証。

## マイルストーン3 独立レビュー指摘修正の検証（2026-12-15）

- **Unity EditMode 自動テスト**: 通常 **77件合格 / 失敗 0 / コンパイル警告 0**（`Explicit` 長期2件は除外、所要 `59.85秒`、Simulation/Tests 最終編集時点で実行）。
- **追加・強化テスト**: 滞在のみで小道化せず8歩で道になる検証 (`VillageDrama_DesirePathFormsFromTrafficAndAllowsBuilding`)、左・右・中央順のえび列車全体検出と睡眠中除外 (`VillageDrama_ShrimpTrainIsOrderIndependentAndIgnoresSleeping`)、本番7日実時間周期の四季遷移 (`VillageDrama_StandardGrowthSeasonCyclesWeeklyOverMonth`)。
- **性能・安定性指標**: `[NATURAL100]` `100/100体 / 満足度98.1% / 水質92.1% / 行動不能0`、`[SUSTAIN100]` `100体 / 満足度98.2% / 水質92.1% / 行動不能0`、`[OFFLINE_PROF]` `1h 2.31s (80体) / 24h 4.48s (80体)`、`[POP100_PERF]` `0.230 ms/tick`、`[RELOAD_PARITY]` 連続 `40体・建物42` / 再開 `41体・建物41`。
- **開発ビルド**: Windows x64 (`Succeeded, errors: 0`) および Android ARM64 APK (`Succeeded, errors: 0`、`Builds/Android/EbiHakoniwa.apk` `43,996,263 bytes`、Presentation最終調整後に両方再ビルド成功)。
- **実画面キャプチャ目視確認 (`Logs/Milestone3Verify/`)**:
  - `taskbar_540x148.png`: 横幅540px環境で `ConstantPixelSize` (`scaleFactor=1.0`) による12px文字の明瞭な表示と、上部ハイライト・下部4ボタン（`注目`/`1x/4x`/`自動`/`通常`）の非重複を確認（注: キャプチャ時は枠あり起動のため高さは720px、実プレイ時の枠なし `540×148` Win32 ドックは `TaskbarOverlayController` 経由）。
  - `season_spring.png` / `season_autumn.png` / `season_winter.png`: RGB平均 `[160.7, 170.0, 97.0]` (春・1日) / `[160.7, 138.1, 64.2]` (秋・15日) / `[120.0, 148.7, 103.6]` (冬・22日) と TopBar 表示・地形/樹木の明確な色味変化を確認。
- **未実施項目**: 実デスクトップ上の Win32 枠なし `540×148` ドック実操作、長期 `Explicit` 2件の本修正後再実行、Android 実機動作試験。

## マイルストーン3の検証（2026-12-15）

- **Unity EditMode 自動テスト**: 通常 **75件合格 / 失敗 0 / コンパイル警告 0**（`Explicit` 長期2件は除外、所要 `59.82秒`）。
- **新規テスト5件**: 自然な小道化と建築許可 (`VillageDrama_DesirePathFormsFromTrafficAndAllowsBuilding`)、親友の空きベッド引っ越し・セーブ復元 (`VillageDrama_CloseFriendMigratesToPartnersHouse`)、えび列車検出と速度向上 (`VillageDrama_ShrimpTrainDetectsCanalBuddyAndBoostsSpeed`)、季節変化・漂流瓶イベント・注目えび・セーブ復元 (`VillageDrama_SeasonsCozyEventsAndSpotlightPersist`)、到達不能ゴールの早期終了 (`Pathfinder_UnreachableGoalExitsEarly`)。
- **性能・安定性指標**: `[NATURAL100]` `100/100体 / 満足度98.4% / 水質93.9% / 行動不能0`、`[SUSTAIN100]` `100体 / 満足度98.2% / 水質93.9% / 行動不能0`、`[OFFLINE_PROF]` `1h 2.22s (80体) / 24h 4.10s (80体)`、`[POP100_PERF]` `0.238 ms/tick`。
- **開発ビルド**: Windows x64 (`Succeeded, errors: 0`、管理DLL再ビルド確認) および Android ARM64 APK (`Succeeded, errors: 0`、`Builds/Android/EbiHakoniwa.apk` `43,996,263 bytes`)。
- **未実施項目**: マイルストーン3 実画面目視・常駐モード実デスクトップ表示確認、長期 `Explicit` 2件の再実行、Android 実機動作試験。

## 特別招致と水路経路の検証（2026-12-15）

- Unity EditMode 通常70件合格、失敗0件、63.23秒。長期2件は今回の対象外。新規9件で招致の消費と失敗時の復元、保存、生活施設条件、高架と地下の経路、水門の向き変更、不在時間の表示を検証。
- 100体の負荷試験は0.205 ms/tick。維持試験は満足度98.2%、水質93.7%、行動不能0体。
- Windows と Android APK のビルドはともに成功。成果物は `Builds/Milestone2Followup/`。検証用Windows版で招致前後とクリア前の水門案内を撮影。XMLと画像は `Logs/Milestone2Followup/`。撮影後に工場を開いたままのボタン切替を追加し、通常テストと両ビルドを再実行。切替の実画面確認とAndroid実機試験は未実施。

## マイルストーン2の検証（2026-12-15）

Unity EditMode の通常実行で61件合格、失敗0件。明示実行専用の長期2件もそれぞれ単独で合格。所要時間は通常68.56秒、30日進行242.26秒、遠征と改築を使った10日進行86.57秒。XMLと日別の記録はローカルの `Logs/Milestone2/` に保存した。

### 本番の成長設定

シード1001で指揮官えびとままえびを最初に生産予約し、1時間後と以降の日境界で不在補正した。1回の補正上限は24時間。日数は等速の経過時間を表す。実際に30日間連続でプレイヤーを起動した試験は未実施。

| 経過 | 自動管理 | 遠征・改築を利用 |
|---|---:|---:|
| 1日 | 14 | 23 |
| 3日 | 24 | 45 |
| 7日 | 39 | 84 |
| 9日 | 46 | 100 |
| 10日 | 49 | 100 |
| 14日 | 60 | 計測終了 |
| 21日 | 79 | 計測終了 |
| 30日 | 100 | 計測終了 |

- 自動管理では1時間で11体。4日までに花壇3つが完成し、30日で満足度98.6%、水質92.7%、行動不能0体。
- 介入条件では1時間後に北の港と水路を建設し、2時間後に探検えびを短距離の自動再出発に設定。3時間後に家・食堂から3棟を改築した。帰還18回で自動再出発が終了。10日で満足度99.2%、水質92.4%、行動不能0体。
- 従来ペースの回帰試験では通常1時間・不在1時間とも90体。100体の平均は0.234 ms/tick。連続進行41体・粉90とセーブ再開42体・粉79の差は残る。

### ビルドと表示

Windows x64 と Android ARM64 の開発ビルドはエラー0件。ビルド元のスクリプトとJSON、出力ファイルのコピーをハッシュ照合した。成果物は `Builds/Milestone2/` に格納。Windows 検証用コピーでかわら版、改築ボタン、定員増加、水路ツールバーをオフスクリーンで確認した。画面検証では改築用海塩を付与した。長期テストでは実際に遠征で得た海塩を使用。表示調整後に検証用コピーで再撮影し、長屋の定員9体と高架の層表示を確認。撮影時のみクリア状態を設定して高架・水門を配置した。Android実機、異なるシードと復帰間隔は未検証。

## 前回の検証（マイルストーン1）

Unity EditMode 全57件合格。Scripts、Tests、Resources/Data、Packages、ProjectSettings を複製した検証用プロジェクトで実行した。最終実行は57.26秒。別の作業コピーで Windows x64 と Android ARM64 の開発ビルドがともに成功し、各エラー0件。Android実機と30日間の進行調整は未検証。

Windowsの画面確認では検証用コピーでボタン操作を自動化し、1280×720のオフスクリーン描画で確認した。工場と遠征港の停止表示と再開ボタンが枠内に収まり、工場停止時は稼働0基、再開後は1基と表示された。施設詳細が生産指示を覆う問題も修正した。撮影用コードを除いた状態で両プラットフォームを再ビルドした。

| 条件 | 実測 |
|---|---|
| オフラインの建設精算 | 木材3個を運搬中、3個を予約中の状態から最初のマクロ処理で完成。搬入・消費ともに6個、残予約なし |
| 複数資材の建設 | 最後の木材と石材を同時に予約し、未搬入時の工事進捗はゼロ |
| 工場・遠征港 | 工場停止時に注文と進捗を保持し、新規注文を拒否。再開後に生産完了。停止中の港は出航拒否。稼働工場数は1→0→1 |
| 遠征港を水路の前後に建設 | 両順序で開通。切断直後は出航不可、再接続直後は出航し帰還 |
| シード1001で司令官とママを生産 | 通常1時間とオフライン1時間で各90体。別途、通常進行を30分で88体、2時間で90体と計測 |
| 65分後に建設を10件指示し、水路を資材消費で延長 | 図鑑の強制解放なしで100体、満足度98.3%、水質94.2%、行動不能0体 |
| その後、通常10分とオフライン24時間 | 100体、満足度98.2%、水質94.2%、行動不能0体 |
| 100体の負荷試験（600回） | 平均0.213 ms/tick。描画を含まない |
| オフライン処理の実行時間 | 1時間分2.20秒、24時間分4.22秒（最初の30分を0.1秒刻みで計算） |

セーブ再開比較では連続進行42体・粉131に対し再開後43体・粉89。既存テストの許容範囲内でも完全一致はしていない。

## 1. 前回までの実測合格項目

旧100体テストでは図鑑4件を直接解放し、水路を無償で配置していた。通常操作での到達判定には上記の再検証結果を使用する。

### A. アセットパイプライン検証（PixelLab 新規生成は保留中・既存 55 件完全保全）
- **PixelLab 生成枠**: 前回実績（`35 / 40` 使用、残り `5 / 40`）から追加消費なし（`$0.00`）。
- Stage 1 仮素材パイプライン実行:
  - `python Tools/asset_pipeline/generate_stage1_placeholders.py` — 終了コード `0`
  - 地上水路16パターン、専門職えび3種、状態エモート、装飾3種に加え、**生態系施設8種**（`bathhouse`, `cold_bath`, `water_purifier`, `waste_station`, `compost_works`, `clinic`, `waterwheel`, `expedition_port`）と**遠征えび2種4方向シート**（`explorer_ebi`, `carrier_ebi`）を追加生成。
- マニフェスト総数: **`371` エントリ**（`is_pixellab_generated: true` の既存 PixelLab 資産 **`55` 件**を改変せず保全）。

### B. EditMode NUnit 自動テスト (`Logs/editmode_results.xml`)
- 実行コマンド: `Unity.exe -batchmode -nographics -projectPath c:\Users\PLAYER10\Projects\Ebi_hakoniwa -runTests -testPlatform EditMode`
- 結果: **50 / 50 全件合格（失敗 0 / スキップ 0 / 所要時間 52.154s）**
  - 既存 40 件すべて合格（回帰なし）:
    - `[OFFLINE_PROF]`: `1h steps=9126 t=2.56s pop=59 bldg=65 粉141 水216 晶86` → `24h steps=10782 t=7.82s pop=90 bldg=80 day=481`
    - `[RELOAD_PARITY]`: `continuous pop=26 / bldg=29 / 粉49` vs `reloaded pop=29 / bldg=31 / 粉96`
    - `[PURE_IDLE_SAT]`: 後半平均 `66.9%`・ピーク `77.6%`・80%超過 **`0.0%`**
    - `[PERF_BENCH]`: Pop=100 `0.329 ms/tick`、Pop=500 `2.677 ms/tick`
  - **マイルストーン1＆監査対応 新規テスト 10 件すべて合格**:
    28. `Population100_StressAndPerformance_RunsSmoothlyWithoutDeadlocks` — **Passed** (`[POP100_PERF] ticks=600 totalMs=179.8 msPerTick=0.300ms avgSat=61.9% imm=0`)
    29. `WaterFlow_TemperatureQualityMist_GreenhouseAndWaterwheelPower` — **Passed**（お風呂加温 `>=65`・水風呂冷却 `<=35`・湯けむり霧検知・温室水耕(`GreenhouseFarmIds`)・水車動力(`PoweredBuildingIds`)・浄水維持 `>=80`）
    30. `FacilityChains_SaunaTotonou_WasteCompostCycle_AndCanalLoopDiscovery` — **Passed**（2-core中空環状水路検出・食堂生ごみ→堆肥→農地の物理運搬循環・温冷交互「ととのう」バフ＆Save v3 永続化）
    31. `MapEdgeExpedition_DispatchLetterReturn_AndWarmWaterNorthThaw` — **Passed**（遠征港からの未接続拒否＆連続接続許可・北端温水融雪 `edge_north_thaw`・遠征派遣・途中手紙・セーブ復帰＆安全帰還）
    32. `DefaultMap_CoastalExpedition_NoTerrainCheats_RequiresContinuousPortConnection` — **Passed**（初期64×64無改変マップでの外周海岸接続開通・未接続拒否・希望資源優先・自動再出発・履歴記録）
    33. `HighPop_AutoPurifier_PreventsPop42WaterDeadlock` — **Passed**（指揮官の水質連動＋水路隣接 `water_purifier` 自動建設により人口42体停滞を突破し水質 `>=55%`・人口 `>=45` 到達）
    34. `SaveLoad_PreservesWaterQualityAndTemp_PreventsReloadCheese` — **Passed**（低水質15%・温水80・霧状態の Save v3 往復保持・リロード回復不正防止）
    35. `NaturalPlay_GrowsFromStarterTo100Shrimp_HealthyEcosystem` — **Passed** (`[NATURAL100] pop=100/100 bldgs=90 codex=12 qual=93.4% sat=98.4% imm=0`)
    36. `MamaReadiness_GatesHighPopGrowthOnWaterQualityAndWaste` — **Passed**（高人口帯42体以上で高ごみ濃度 `>75%` 時に自動増産を待機し改善後に再開）
    37. `EcosystemSoftPopCap_ExpandsUpTo100WithDiscoveriesAndRanks` — **Passed**（クリア後ランク＋「えびの知恵ぶくろ」発見による自動人口上限 `40→60→100` 拡張）
  - 既存 9 件（Phase 1.5–2、`ColonyFullGrowth_3To10_NoCheats` 含む）＋ Stage 1 基礎4件すべて合格
  - **監査対応・無チート化＆第2〜5次監査回帰テスト 27 件**:
    1. `Stage1_ClearCondition_FullPlaythrough_NoCheats` — **Passed**（資源補充・即建築・自動強化ゼロ、工場の `commander_ebi` + `mama_ebi` 指示のみで自律クリア達成）
    2. `IdleSimulation_OneHour_StarterPatterns_NoStallNoHoarding` — **Passed**（1時間実時間相当で 完全放置=健康かつ満足度55〜76%帯維持 / 指揮官のみ=`koromo_flour<200`蓄積抑制 / 指揮官+まま＆まま+指揮官=両方クリア達成）
    3. `OfflineProgress_ScalesUpTo24Hours_AndRespectsPause` — **Passed**（10分・1時間・8時間・24時間比例進行・30秒収束予約で時刻一致・一時停止 `0x` 無進行）
    4. `OfflineProgress_1hVs24h_ContinuesGrowingAndMatchesNormal` — **Passed**（`dt=0.20s` Phase A + パス探索予算/LRU2048 により 1h `pop=40 / bldg=37 / 粉185 / 水10 / 晶52 / 5.04s` → 24h `pop=40 / bldg=39 / 481日 / 6.81s`）
    5. `SaveLoad_ZeroWaterways_PauseState_AndActiveWorkState_Preserved` — **Passed**（水路全撤去維持・`0x`一時停止維持・運搬移動状態復元）
    6. `SaveManager_CorruptAndNewerVersion_ReturnsFailureAndQuarantines` — **Passed**（破損JSON/`schemaVersion=99` 拒否＋原本無傷退避）
    7. `SaveManager_UnsupportedPrimaryWithValidBackup_DoesNotFallbackOrOverwrite` — **Passed**（正常v3`.bak`共存時もv99メイン読込失敗時は即停止しサイレントダウングレード/上書き防止）
    8. `Satisfaction_ReflectsFoodAndAmenities_WildForageCapsAround65` — **Passed**（野草生活は55〜72%上限に抑制、ころも粉＋食事/休憩/娯楽で85%+到達）
    9. `SpecialistOrder_TrafficPlusMama_AutoRecoversAndClears` — **Passed**（製材前木材保護により詰まず、ガイド提示後の手動産業設置からStage 1クリア回復）
    10. `StageClear_RequiresContinuousHold_AndDayTimeSynced` — **Passed**（クリア条件割れ時即リセット＋`Day`/`TimeOfDay` 完全同期）
    11. `Factory_UnifiedHousingCap_FoodReserve_AndMultiFactoryParallel` — **Passed**（手動生産の住宅制限・食料予備保護・2工場同時並列生産）
    12. `Factory_AutoFactoryRouting_DistributesAcrossParallelFactories` — **Passed**（手動UI `TryEnqueueShrimpAutoFactory` による複数工場キュー自動分散）
    13. `TrafficShrimp_BuildsWaterwaysOnlyOnDemand` — **Passed**（無需要時0マス拡張・歩行負荷検知時ピンポイント敷設）
    14. `SaveManager_EmptyWorldV3_RejectedAsCorrupt_AndFallsBackToBackup` — **Passed**（住民/建物0件や工場欠落のv3セーブを `FailedCorrupt` 拒否し有効 `.bak` から自動復旧）
    15. `OfflineProgress_PureIdleWithoutLumbermill_DoesNotGeneratePhantomLumber` — **Passed**（完全放置1h/24hで製材所・施設未建設時の架空資源増加ゼロを確認）
    16. `CommanderOnly_DoesNotOverbuildEmptyHouses` — **Passed**（指揮官のみ1時間放置で人口4体・住宅定員9以下を確認）
    17. `Personalities_AffectBehavior_AndGenerateMemoriesAndSocializing` — **Passed**（6種性格の作業/水路/介助差・思い出記録・Save v3 永続化）
    18. `GuidanceHint_NamesMissingSupplyBuildings_WhenTrafficPlusMamaStalls` — **Passed**（不足5施設名と指揮官えび誘導表示、解消後の自動消去）
    19. `PeerChat_DoesNotInflatePureIdleSatisfactionToClearThreshold` — **Passed**（完全放置1h後半平均満足度 `66.9%`・ピーク `75.3%`・80%以上割合 **`0.0%`**）
    20. `SaveManager_RejectsMissingWarehouse_DuplicateIds_UnknownSpecies_AndStaleNextIds` — **Passed**（倉庫欠落・住民ID重複・未登録種族・`nextShrimpId`/`nextBuildingId` 不整合をすべて `FailedCorrupt` 拒否＋ `.bak` 復旧）
    21. `Socializing_ApproachesPhysically_BeforeChattingAndCaretakerHelp` — **Passed**（遠方の会話/介助対象へ `MovingToSocial` で物理接近してから `Recreating` 開始＆友好度加算）
    22. `MilestoneMemories_PersistSeparatelyFromDailyLog_AndTrackFriendships` — **Passed**（日次思い出25件後も `origin`/`first_friend` 永久思い出を維持し、仲良し友好度と共に Save v3 往復復元）
    23. `SaveLoad_Repeated60sReloads_PreservesGrowthTrajectoryAndSocialTimers` — **Passed**（60秒ごと連続ロード20回でも停滞なし `cont pop=26/bldg=28 vs reloaded pop=29/bldg=30`、会話中 `SocialTargetShrimpId`/`SocialCooldown`/`CurrentSocialKind`/`RoleActionCooldown` 完全復元）
    24. `MilestoneMemories_KeyPersistedAcrossReload_AndRescuesNeverBlockCoreMilestones` — **Passed**（`first_help` 等キー分離保存・救出12件発生後もコア永久思い出保持）
    25. `OfflineProgress_ChunkedStepping_MatchesSynchronousAndReportsProgress` — **Passed**（`BeginOfflineProgress`+`StepOfflineProgress(600)` で進捗 `0→1`・同期と完全一致）
    26. `Buildings_Relocate_DemolishProtection_AndDecorationsComfortBonus` — **Passed**（装飾3種移設・旧マス解放・撤去時返還・最後の工場/倉庫撤去拒否）
    27. `PostClearMilestones_ExpandSoftPopCap_AndPersistFavoritesAndWeather` — **Passed**（`rank_canal_town`/`rank_harmony_village` 解放による上限 `40→60`・`IsFavorite` 永続化・昼夜天候）

### C. Windows x64 ビルド & Android APK 再ビルド
- Windows (`BuildAndTestRunner.BuildWindows` / `Logs/UnityWinBuild.log`): **Succeeded, errors: 0** — [Builds/Windows/EbiHakoniwa.exe](Builds/Windows/EbiHakoniwa.exe)
- Android (`BuildAndTestRunner.BuildAndroidApk` / `Logs/UnityAndroidBuild.log`): **Succeeded, errors: 0** — [Builds/Android/EbiHakoniwa.apk](Builds/Android/EbiHakoniwa.apk) (`43,996,263` bytes)

### D. Windows GPU 実画面 & Stage 1 UI 目視検証（第2次監査改修直後に撮影）
`Builds/Windows/EbiHakoniwa.exe -captureStage1Dir ArtSource/Previews/stage1 -screen-width 1280 -screen-height 720 -screen-fullscreen 0` により実描画撮影し、`read_file` で全4枚を目視確認済み（※第3〜5次監査および今回のマイルストーン1で追加した新施設8種・湯けむり/水路着色・知恵ぶくろUI・遠征UI・`LoadingOverlay` 等の新規スクリーンショット再撮影は未実施）:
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
