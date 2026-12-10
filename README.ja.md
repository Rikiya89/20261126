# TERRAFORGE — 地形データ可視化システム

[English README](README.md) | 日本語

**GEOSPATIAL RESOURCE INTELLIGENCE SYSTEM** — SURVEY. ANALYZE. EXTRACT.

TERRAFORGE は、富士山・山中湖周辺の実際の地理データを使い、Unity で地形を三次元表示・分析するインタラクティブなアプリケーションです。

GIS（地理情報システム）、数学、C#、シェーダーを組み合わせ、数値データからどのように視覚表現を作るのかを学べます。Unity や GIS を初めて扱う方は、まず「起動方法」と「操作方法」から進めてください。

![TERRAFORGE の地形表示](Docs/screenshots/solid_1920x1080.png)

## 1. このプロジェクトで学べること

- 実際の標高データ（DEM）から 3D 地形を生成する仕組み
- 標高・傾斜・斜面方位・等高線の計算と可視化
- 緯度・経度を Unity 内の座標（メートル単位）に変換する方法
- C#、Burst、Jobs、ShaderLab / HLSL を用いたデータ処理と描画
- UI Toolkit による情報表示とユーザー操作
- 実測に由来するデータ、計算結果、仮想データを区別する方法

## 2. 必要な環境

| 項目 | 内容 |
| --- | --- |
| Unity Hub / Unity Editor | **6000.6.7f1**（Unity 6） |
| レンダリング | Universal Render Pipeline（URP 17.6.0） |
| Git / Git LFS | リポジトリと大容量の地形データの取得に使用 |
| Python | 3.10 以上。データの再取得・補助ツールを使う場合に必要 |
| Python ライブラリ | NumPy、Pillow。必要に応じて certifi |
| ffmpeg | 動画書き出しを行う場合のみ必要 |

Unity のバージョンは [ProjectVersion.txt](ProjectSettings/ProjectVersion.txt) を参照してください。Unity のパッケージはプロジェクトを開く際に Package Manager が解決します。

準備先：[Unity Hub](https://unity.com/download) / [Git](https://git-scm.com/) / [Git LFS](https://git-lfs.com/) / [Python](https://www.python.org/downloads/)

## 3. 起動方法

### STEP 1 — プロジェクトの取得

ターミナル（Windows では Git Bash など）で次を実行します。非公開リポジトリの場合は、事前にアクセス権限と GitHub の認証が必要です。

```bash
git lfs install
git clone https://github.com/Rikiya89/20261126.git
cd 20261126
git lfs pull
```

Git LFS は、大容量ファイルの本体を取得する仕組みです。標高データや一部の画像・動画・フォントが正常に取得されない場合は、再度 `git lfs pull` を実行してください。

### STEP 2 — Unity で開く

1. Unity Hub で Unity Editor **6000.6.7f1** をインストールします。
2. Unity Hub の「Projects」から、取得した `20261126` フォルダ（Assets、Packages、ProjectSettings がある階層）を追加します。
3. プロジェクトを開き、初回インポートとコンパイルが完了するまで待ちます。
4. Unity のメニューから **TERRAFORGE → Build Scene** を一度実行します。既存シーンを再生成するため、自分でシーンを編集した後は必要な場合のみ実行してください。
5. Project ウィンドウで `Assets/Terraforge/Scenes/Terraforge.unity` を開きます。
6. 上部の Play ボタンを押します。標高データが読み込まれ、地形解析が実行されます。

初回に開くことがある `SampleScene` ではなく、TERRAFORGE のシーンを使用してください。

### STEP 3 — データが不足している場合（必要な場合のみ）

通常は Git LFS から取得したデータを利用できます。データが不足している場合は、リポジトリのルートで以下を実行します。Python の仮想環境を利用しても構いません。Windows で `python3` が使えない場合は、Python 3 が起動する `python` または `py -3` に読み替えてください。

```bash
python3 -m pip install numpy pillow certifi

# 国土地理院の標高データ
python3 Tools/fetch_gsi_dem.py

# OpenStreetMap の道路・鉄道データ
python3 Tools/fetch_osm.py

# 地質調査総合センターの地質データ
python3 Tools/fetch_gsj_geology.py
```

インターネット接続が必要です。取得したデータは `Assets/StreamingAssets/` に保存されます。OSM や地質データがなくても標高データがあれば起動でき、不足したレイヤーには `NO DATA` が表示されます。標高データを再取得した際は取得時点の違いなどで内容が変わる可能性があるため、元のデータと同一とは限りません。

## 4. 操作方法

| 操作 | 機能 |
| --- | --- |
| マウス左ドラッグ | 地形の周りを回転（オービット） |
| マウス右・中ドラッグ | カメラの平行移動（パン） |
| マウスホイール | カーソル位置に向かってズーム |
| 左クリック | 地点を選択し、セクター解析などを表示 |
| Shift + 左クリック | 断面図の始点 A・終点 B を順番に指定。3 回目で新しい始点を設定 |
| O | 透視投影と平行投影を切り替え |
| R | カメラをリセット |
| F | 選択地点にフォーカス |
| T | 真上から表示（北が上） |
| P | プレゼンテーションモード（UI 非表示・自動回転）。任意のキー、マウスボタン、ホイールで終了 |
| F11 | 全画面表示 |

### 地形の表示モード

| モード | 説明 |
| --- | --- |
| SOLID | 通常の立体地形 |
| WIREFRAME | メッシュ構造の表示 |
| CONTOURS | 等高線（同じ標高を結んだ線） |
| ELEVATION | 標高を色で表現 |
| SLOPE | 地面の傾斜角を色で表現 |
| ASPECT | 斜面が下る方向（方位）を色で表現 |

| 標高（ELEVATION） | 傾斜（SLOPE） |
| --- | --- |
| ![標高](Docs/screenshots/elevation_1920x1080.png) | ![傾斜](Docs/screenshots/slope_1920x1080.png) |
| **斜面方位（ASPECT）** | **等高線（CONTOURS）** |
| ![方位](Docs/screenshots/aspect_1920x1080.png) | ![等高線](Docs/screenshots/contours_1920x1080.png) |

追加レイヤーでは地質、道路などのインフラ、仮想的な適地評価、模擬資源分布を確認できます。適地評価と資源分布は現実の開発計画や資源探査に利用できる実測結果ではありません。

## 5. データと数学の基本

### DEM（Digital Elevation Model / 数値標高モデル）

地表の高さを格子状の数値として記録したデータです。TERRAFORGE では国土地理院の標高タイルを結合・切り出しし、3D メッシュの生成に使用します。

### 傾斜と斜面方位

隣り合う標高値の差から地面の傾きを計算します。東向きの距離を x、北向きの距離を z、高さを h としたとき、傾斜角の基本式は次のとおりです。

```text
p = ∂h/∂x
q = ∂h/∂z
slope = atan(sqrt(p² + q²))
```

実装では Horn 法（3×3 の近傍格子を使う方法）で勾配を求め、傾斜角を度に変換します。斜面方位は下り方向を北から時計回りに測り、傾斜が 1° 未満の場合は FLAT として扱います。

関連コード：[DerivativesJob.cs](Assets/Terraforge/Runtime/Analysis/DerivativesJob.cs)

### 等高線・断面図・セクター解析

- 等高線：同じ標高の地点を結ぶ線。シェーダーによる表示と Marching Squares による線分抽出を使用します。
- 断面図：2 点間の地形の高さをサンプリングし、標高差や傾斜などを確認します。
- セクター解析：地形を約 1 km 単位の区画に分け、標高や傾斜などの統計を求めます。

詳細な計算式・座標変換・判定条件は [PLAN.md の解析仕様（英語）](PLAN.md#3-analysis-specification) を参照してください。

## 6. ソースコードの構成

```text
Assets/
  StreamingAssets/           標高・地質・インフラデータ
  Terraforge/
    Runtime/
      App/                   起動・アプリケーション状態
      Data/                  データ読み込み
      Geo/                   地理座標の変換
      Analysis/              地形の数学的解析
      Terrain/               3D メッシュ生成と LOD
      Rendering/             描画・マテリアル管理
      Interaction/           カメラ・地点選択
      UI/                    UI の制御・断面グラフ
    Shaders/                 地形・線・模擬資源のシェーダー
    UI/                      UXML / USS
    Editor/                  シーン生成・キャプチャ
    Scenes/                  TERRAFORGE のシーン
    Tests/EditMode/           自動テスト
Tools/                       データ取得・検証・動画生成
Docs/                        スクリーンショット・検証記録
```

### 最初に読むコード

| ファイル | 学習内容 |
| --- | --- |
| [TerraforgeApp.cs](Assets/Terraforge/Runtime/App/TerraforgeApp.cs) | アプリ全体の起動と処理の流れ |
| [DemLoader.cs](Assets/Terraforge/Runtime/Data/DemLoader.cs) | 標高データの読み込み |
| [WebMercator.cs](Assets/Terraforge/Runtime/Geo/WebMercator.cs) | 地図投影法 |
| [DerivativesJob.cs](Assets/Terraforge/Runtime/Analysis/DerivativesJob.cs) | 傾斜・斜面方位の計算 |
| [TerrainChunkBuilder.cs](Assets/Terraforge/Runtime/Terrain/TerrainChunkBuilder.cs) | 頂点・メッシュ生成 |
| [TerraforgeTerrain.shader](Assets/Terraforge/Shaders/TerraforgeTerrain.shader) | 地形の色分け・描画 |
| [Terraforge.uxml](Assets/Terraforge/UI/Terraforge.uxml) / [Terraforge.uss](Assets/Terraforge/UI/Terraforge.uss) | UI の構造とスタイル |

データ処理の大まかな流れは **DEM 読み込み → 座標・格子間隔の計算 → 地形解析 → メッシュ・テクスチャ → 描画・UI** です。解析は主に読み込み時に実行され、カメラ移動のたびに再計算する設計ではありません。

## 7. 学習課題

まず動作を観察し、次にコードを一つずつ変更して、結果の違いを比較してみましょう。変更前に自分の作業ブランチを作っておくと、元の状態に戻しやすくなります。

| レベル | 課題 |
| --- | --- |
| 初級 | 6 種類の表示モードを切り替え、富士山と山中湖の違いを説明する |
| 初級 | 2 点を指定し、断面図から標高差を読み取る |
| 中級 | シェーダーの色や等高線の間隔に関係するコードを調べ、表示を変更する |
| 中級 | UI の USS を編集して文字サイズや配色を変更する |
| 上級 | Horn 法と単純な中心差分の違いを調べる |
| 上級 | 追加の解析レイヤーを設計し、計算式・単位・出典を明示する |

変更後は Unity の Console でエラーがないか確認し、既存の表示や操作が維持されていることを確認してください。解析式を変更する場合は既知の入力と期待値を使って検証しましょう。配布済みの元データや基準テストを安易に書き換えないでください。

## 8. データの出典と注意事項

| 表示ラベル | 意味 |
| --- | --- |
| DEM | 国土地理院の標高データに由来する値（補間を含む） |
| GSJ | 産総研地質調査総合センターの地質図に由来する値 |
| OSM | OpenStreetMap に由来する地理情報 |
| DERIVED | 標高データから数学的に算出した値 |
| SCENARIO | 仮定した条件に基づく評価。実際の工学的評価ではない |
| SIMULATED | 乱数シードを使った人工的なデータ。実測値ではない |
| NO DATA | データがない状態 |

**出典：** [国土地理院 標高タイル](https://maps.gsi.go.jp/development/ichiran.html)（加工して使用）、[産総研地質調査総合センター 20万分の1日本シームレス地質図 V2](https://gbank.gsj.jp/seamless/)（加工して使用）、[© OpenStreetMap contributors](https://www.openstreetmap.org/copyright)（ODbL 1.0）。

データやフォントの利用条件、加工内容は [ATTRIBUTION.md](ATTRIBUTION.md) に記載されています。外部データの利用条件と、このリポジトリ自体のコードの利用許諾は別です。再配布・公開を行う場合は、各ライセンスおよびプロジェクトの権利者の許諾を確認してください。

このアプリケーションは教育・可視化を目的としたものであり、測量、災害判断、資源探査、工学的評価の代替にはなりません。

## 9. トラブルシューティング

| 症状 | 確認すること |
| --- | --- |
| クローンできない | GitHub アカウントのアクセス権限と認証 |
| 地形が表示されない | Git LFS の取得状況、DEM の有無、Unity Console のエラー |
| TERRAFORGE メニューがない | Unity のバージョン、インポートの完了、コンパイルエラー |
| 画面が空のまま | TERRAFORGE のシーンを開いて Play しているか |
| 地質・道路レイヤーが NO DATA | 対応データファイルの有無。必要に応じて STEP 3 を実行 |
| Python のモジュールエラー | 使用中の Python 環境で NumPy、Pillow をインストールしたか |

### 自動テスト・補助ツール（発展）

Unity Editor の Test Runner から EditMode テストを実行できます。Bash が利用できる環境では次の補助ツールも使用できます。コマンド実行前に Unity Editor を閉じてください。Unity が自動検出されない環境では、Unity 実行ファイルを指す `UNITY_PATH` を設定します。

```bash
bash Tools/check.sh    # コンパイル・EditMode テスト・DEM の SHA-256 検証
bash Tools/capture.sh  # スクリーンショット生成
bash Tools/bench.sh    # ベンチマーク（Standalone Build Support が必要）
bash Tools/reel.sh     # 縦型動画生成（ffmpeg、Pillow が必要）
```

これらは通常の Play に必須ではありません。動画生成やベンチマークの詳細は英語版 README を参照してください。

## 10. 関連資料

- [README.md](README.md) — 英語版のセットアップ・技術概要
- [PLAN.md](PLAN.md) — 設計仕様・数学的定義
- [REPORT.md](REPORT.md) — 開発時の検証結果
- [ATTRIBUTION.md](ATTRIBUTION.md) — データとフォントの出典・利用条件
- [Unity マニュアル（日本語）](https://docs.unity3d.com/ja/current/Manual/index.html) — Unity の基本操作

