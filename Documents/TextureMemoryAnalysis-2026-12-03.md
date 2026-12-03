# 材質の参照テクスチャ列挙・メモリ概算の調査（2026-12-03）

対象実装：v0.15.3。本書は実装案の調査であり、製品コード・バージョン・配布ZIPは変更していない。調査用プログラムと結果は `artifacts/texture-memory-analysis/` に保存した。

## 結論

モデルに割り当てられた材質から参照テクスチャを列挙し、解像度・Unityのインポート設定に基づくメモリ概算を提示することは可能。ただし、パッケージだけで実行時のVRAM実測値を確定することはできない。

「保存画像のファイル容量」「RGBA32等への展開を仮定した容量」「対象プラットフォームのGPU形式を仮定した容量」「Read/WriteによるCPU側の追加コピー」を区別する必要がある。未知の項目を0として合算せず、判明分と未解決件数を併記する。

## 現行実装で使える部分・不足する部分

- [MaterialResolver](../src/KuniWhatsThisAsset.App/MaterialResolver.cs)は、モデルの材質をパッケージ内の.matへ対応付ける。Prefabの材質差分は[PrefabPreviewBuilder](../src/KuniWhatsThisAsset.App/PrefabPreview.cs)が最終的な割り当てをMaterialMetadataへまとめるため、基本の参照解決は再利用できる。
- [ModelMaterials](../src/KuniWhatsThisAsset.App/ModelMaterials.cs)は現在、主画像 `_MainTex` / `_BaseMap` / `_BaseColorMap` と透過用 `_AlphaMask` を描画用に選ぶ。これは全テクスチャ一覧ではなく、ノーマル・金属・粗さ・発光等を含む調査には不足する。
- 新しい列挙処理では `.mat` の `m_SavedProperties.m_TexEnvs` 全体を読み、プロパティ名・GUID・fileID・参照する材質を保存する。既知のプロパティは用途名を添え、不明なShaderの項目も元のプロパティ名で残す。
- 画像と.metaは[PackageReader](../src/KuniWhatsThisAsset.Core/PackageReader.cs)のバッチ取得とセッション共有を利用できる。プレビュー描画のために画像を増やす必要はない。
- [ImagePreviewDecoder](../src/KuniWhatsThisAsset.App/ImagePreviewDecoder.cs)は表示用に画素をBGRA32へ復号する。解像度調査だけに使うと不要な処理とメモリを消費する。安全なヘッダー読み取りを別に用意し、描画用の縮小後寸法と元画像/インポート後の寸法を混同しない方がよい。

## 実データでの確認

既存のユーザー提供データ `E:/VRChat/WorldAssets/Others/HexHomeKit1.1.unitypackage` 内の `Assets/HexHomeKit/Prefabs/中央部屋.prefab` を使用。元ファイルは読み取りのみで、UnityやShader/Scriptは実行していない。

このPrefabでは直接Rendererに割り当てられた材質をたどれるため、全FBXの再解析や描画を行わずに調査できた。入れ子/バリアントを持つ全Prefabで同じ直接参照方式が使えるという意味ではない。

| 調査項目 | 結果 |
| --- | ---: |
| 材質 | 6件 |
| 空欄を除くテクスチャ参照 | 16件（今回、重複なし） |
| パッケージ内に存在する画像 | 15件 |
| 参照先がパッケージ内にないもの | 1件 |
| 空欄のテクスチャスロット | 42件 |
| 画像寸法 | 2048×2048が10件、2048×1024が3件、1024×1024が2件 |

主画像以外に `_BumpMap`、`_SpecGlossMap`、`_ParallaxMap` の参照を抽出できた。未解決は `Concrete034_2K_Color.mat` の `_ParallaxMap`、GUID `24306ef98c9b76842aa0e0c2b7844011`。保存された参照の存在を確認したもので、Shaderが実際にこのスロットを使用中かは未判定。

判明した15画像の重複を除いた合計は以下。すべて同じ形式を仮定した比較であり、実際のUnity VRAMの範囲を保証する数値ではない。

| 集計条件 | 判明分の合計 |
| --- | ---: |
| PNG/JPEGファイル容量 | 約134.19 MiB |
| RGBA32、元解像度、MipMapなし | 192.00 MiB |
| RGBA32、全MipMapあり | 約256.00 MiB |
| 全画像をBC1、全MipMapありと仮定 | 約32.00 MiB |
| 全画像をBC7、全MipMapありと仮定 | 約64.00 MiB |

15画像すべての.metaで `enableMipMap: 1` と `isReadable: 0` を確認した。DefaultTexturePlatformの最大寸法は2048、形式はAutomaticであり、有効なプラットフォーム上書きは見つからなかった。元画像も最大2048のため、今回の仮定では追加縮小を行っていない。設定欠落・旧形式は項目ごとに扱う必要があり、この結果をすべてのUnityバージョンへ一般化しない。

以上から、ファイル容量だけからVRAMを推定するのは不適切であり、形式とMipMapを明示した概算が必要と確認できた。

## 計算とUnity設定

通常の2Dテクスチャなら、非圧縮の基本レベルは `幅 × 高さ × 1画素のバイト数` で計算できる。RGBA32仮定では4 bytes/pixel。RGB24・単一チャンネル・HDR等は異なる。

MipMapありでは各段の寸法を半分（最小1）にし、全段を合計する。一般的な2D画像では約4/3倍だが、最終段やブロック丸めも含めて実装では加算する。[UnityのMipMap資料](https://docs.unity.com/en-us/engine/6000.5/manual/materials-and-shaders/textures/textures-getting-started/texture-mipmaps-introduction)

ブロック圧縮は段ごとに `ceil(幅 / ブロック幅) × ceil(高さ / ブロック高) × ブロック容量` を計算する。BC1/DXT1は4×4画素に8 bytes、BC3/DXT5・BC7は4×4画素に16 bytes。ASTCはブロック寸法によって容量が変わるため、単純な画素数比例だけで小さい段を計算しない。[UnityのGPU形式資料](https://docs.unity.com/en-us/engine/6000.0/manual/materials-and-shaders/textures/textures-getting-started/texture-compression-formats/texture-choose-format-by-platform)

例：4096×4096の画像1枚。

| 条件 | MipMapなし | 全MipMapあり |
| --- | ---: | ---: |
| RGBA32 | 64 MiB | 約85.33 MiB |
| BC1/DXT1 | 8 MiB | 約10.67 MiB |
| BC3/DXT5・BC7 | 16 MiB | 約21.33 MiB |

TextureImporterの `maxTextureSize`、NPOT補正、対象の `platformSettings`、`overridden`、形式、Texture Type/Shape、MipMap、Read/Writeを考慮する。プラットフォーム欄が存在するだけでは上書きを有効と扱わない。[Unityのプラットフォーム設定API](https://docs.unity.com/en-us/engine/6000.0/script-reference/unityeditor/textureimporterplatformsettings)

Read/Writeが有効な場合はCPUアクセス用のコピーが必要になる。これはGPU VRAMがそのまま2倍になるという意味ではなく、CPU側の追加分を分けて示す。[UnityのTexture Data解説](https://unity.com/blog/engine-platform/accessing-texture-data-efficiently)

形式Automatic、対象Unityバージョン/プラットフォーム不明、インポート処理による変更等では、形式を断定せず「RGBA32仮定」「PC圧縮想定」等の条件を表示する。MipMap Streamingや品質設定によって、実際に常駐するMip段も変わる。[UnityのStreaming予算API](https://docs.unity.com/en-us/engine/6000.3/script-reference/unityengine/qualitysettings/streamingmipmapsmemorybudget)

## 重複・未解決・特殊テクスチャ

- 複数の材質/スロットで同じTextureオブジェクトを参照する場合は、モデル合計で一度だけ数え、材質別の内訳には共有である旨を表示する。色違いの別GUIDを同一ファイル名だけで統合しない。
- 基本キーはGUID/fileID。通常の画像Texture2DではGUIDを使って実体を識別できるが、サブアセット、Sprite、.asset内の配列等をGUIDだけで一律統合しない。
- 参照先なし、未対応のPSD/EXR/TGA等、寸法未取得、形式不明は一覧に残して「未算出」とし、合計は「判明分」とする。ファイル名から存在しない画像の解像度を推定しない。
- Cube/配列/3Dテクスチャは面数・スライス・深度と各Mip段が必要。通常の2D計算へそのまま含めない。Unity内蔵リソースやRenderTexture等も別区分とする。
- 保存されたTexEnvsには未使用スロットが残ることがある。Shaderキーワード/パスや実行時のMaterial差替え、Script生成テクスチャまでパッケージの静的参照だけでは確定できない。表示は「材質の保存参照に基づく概算」とする。
- 本機能の画像調査と、KWTA自身のプレビューに使用するメモリは別物。プレビューでは縮小、色乗算後の画像、CPU/GPUコピー等があり、本式だけでアプリ全体のメモリを測れない。

## 実装する場合の構成案

1. 最終的にモデルへ割り当てた材質集合から、全TexEnvsの参照と使用元を収集する。Prefabの材質上書きと非表示Rendererの扱いを既存解析に合わせる。単体FBX/OBJは外部画像・MTL・埋め込み画像の参照を別経路で集める。
2. 参照画像とTextureImporterを容量制限付きでバッチ取得し、ヘッダーから寸法を調べる。画素の全面復号や3Dレンダリングは概算の必須条件にしない。大きな画像は寸法が判明しても描画側の上限を緩和しない。
3. 原寸・推定インポート寸法・形式・MipMap・GPU概算・CPU追加分・未算出理由を保持し、共有を除いて集計する。対象PC/Android等の条件は明示する。
4. 既存のモデル詳細ダイアログに「テクスチャ」欄/タブを追加する。行は画像名、用途/元プロパティ、解像度、推定形式、容量、共有元の材質、未解決理由。モデルプレビュー右側を常設一覧で埋めない。
5. 左下のモデル情報は「テクスチャ15枚・推定XX MiB（判明分、条件付き）」程度に抑え、既存の〼で表示切替する。未知の項目を大量のエラーとして重ねない。
6. 必要なら解析結果を写真キャッシュへ追加保存し、写真表示でも詳細を確認できるようにする。旧キャッシュの未記録項目は「未解析」とし、欠落を0容量として表示しない。読み込む記録自体の件数/文字列長/数値も検証する。

この実装は互換性を維持する新機能に相当し、既定の版管理規則ではマイナー更新（現行v0.15.3からならv0.16.0）が適切。今回は調査だけなので版は変更しない。

## 調査の範囲

確認済み：上記1 Prefabの保存参照、15画像のPNG/JPEG寸法、TextureImporter設定、固定条件での容量計算。計算は4096×4096のRGBA32/BC1/BC7全Mip段の既知値とも照合した。

未確認：全Prefab・全画像形式・全Unity世代での網羅、対象Unity Editorでのインポート結果、実機のGPU常駐量、Shaderが実際に使うスロット。アプリ本体の列挙/メモリ表示機能は未実装。

## v0.16.0 実装結果（2026-12-03）

上記検討後、「モデル容量目安」としてテクスチャ概算・メッシュ基本量・依存ファイル実容量を別項目で実装した。詳細ダイアログの容量タブに画像/用途/元寸法/条件/未算出理由と依存ファイル一覧を表示し、〼による表示切替と写真キャッシュ保存へ対応した。旧キャッシュは未解析として読み込む。

現在の対象はプレビューで採用したメッシュと最終材質。パッケージ材質の全TexEnvsを解析し、画像ヘッダーはPNG/JPEG/BMP/GIF/TGA/PSDを扱う。PC/Standaloneの対応形式を用い、Automatic/未対応形式はRGBA32仮定を明示する。EXR/TIFFやCube/配列/3D・特殊サブアセット等は未算出。単体モデルは既存取得範囲の主画像/埋め込み画像/MTL/metaの判明分であり、すべての材質スロットを収集するものではない。

同じ中央部屋で16参照/15画像判明・1件未算出、RGBA32/全MipMap仮定268,435,444 bytes（約256 MiB）、メッシュ基本量82,948 bytes（約81.00 KiB）、依存ファイル46メンバー合計142,959,442 bytes（約136.34 MiB）を確認した。これらを合算しない。画面と計測JSONはartifacts/capacity-real/に保存。

Core91件とUI全回帰が成功。ブロック端数/全Mip段、上書き設定、共有画像/メッシュ、欠損参照、meta実サイズ、旧/不正キャッシュ、取得失敗時の未算出表示、詳細画面と〼を検証した。Unityでのインポート容量やGPU/VRC実測と一致したという検証ではない。
