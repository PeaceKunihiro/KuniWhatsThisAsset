# 技術選定・依存関係

## 現行実装（v0.16.0、2026-12-03照合）

本節は現行コードに基づく。後続の版別節・初版記録は当時の実装と判断の履歴であり、古いTAR拒否・2倍ずつの上限変更・ブラウザのみのダウンロードを現行動作として扱わない。

| 範囲 | 現行実装・確認元 |
| --- | --- |
| アーカイブ | [UnityPackageArchive.cs](../src/KuniWhatsThisAsset.Core/UnityPackageArchive.cs)のストリーム検証と拡張ヘッダー処理をPackageReader/PackageRepackagerで共用。System.Formats.Tarは合成テストの生成・独立読み戻し等に使用し、製品の読み込み本体には使用しない |
| 表示・入力 | [MainWindow.xaml](../src/KuniWhatsThisAsset.App/MainWindow.xaml)、MainWindow.xaml.cs、AddressNavigation.cs、LocalModelPreview.cs。1ファイルの選択/ドロップ/引数、読み取り専用アドレス、履歴、ブックマーク。文字列検索・警告の絞り込みは現行UIにない |
| モデル・参照 | [ModelWorker.cs](../src/KuniWhatsThisAsset.App/ModelWorker.cs)、ModelImporter.cs、LocalModelDocument.cs、MaterialResolver.cs、PrefabPreview.cs。パッケージ材質のGUID解決と、単体モデルの明示的なMTL/画像参照を分ける |
| Scale・寸法 | [ModelMeasurements.cs](../src/KuniWhatsThisAsset.Core/ModelMeasurements.cs)、ModelMeasurementReader.cs、ModelMeasurementWindow.cs。表示用正規化前の静止外形、単位/meta換算と条件表示 |
| 保存・上限 | [UserPreferences.cs](../src/KuniWhatsThisAsset.Core/UserPreferences.cs)、RenderCache.cs。preferences.json、RenderCache、update-check.jsonは別用途。setting.jsonは実装されていない |
| 更新・配布 | [AboutWindow.xaml.cs](../src/KuniWhatsThisAsset.App/AboutWindow.xaml.cs)、SelfUpdater.cs、UpdateChecker/Downloader/Distribution/Installerとtools/Publish-Stable.ps1。日次/手動確認、アプリ内取得・検証・自己更新 |

パッケージ閲覧は入力をディスクへ展開しないが、キャッシュ・設定・更新作業・リパッケージの一時出力はそれぞれの保存先へ書き込む。入力中のスクリプト/DLL/EXEは実行せず、モデル解析では本体同梱のAssimpを別プロセスからロードする。更新通信とパッケージ内容の外部送信禁止は別の仕様である。

### 固定上限と継続承認の区別

| 対象 | 現行の上限・動作 |
| --- | --- |
| パッケージ読み込み | ScanLimitsの容量・展開量・メンバー・項目/アセット件数・解析時間・パス情報総量は、GUIで継続承認した今回だけIgnoreReadLimitsで解除。設定の「無制限」は圧縮ファイル容量だけを変更する |
| 構造検証 | 内部パス32700文字/要素255文字、pathname UTF-8 128 KiB、拡張ヘッダー1 MiB/合計64 MiB、PAXレコード4096件/ヘッダー・保持属性4096件/ローカルまたはグローバルを維持。継続承認で解除しない |
| モデルworker | 入力256 MiB、MTL32件/個別4 MiB/合計32 MiB、標準出力192 MiB/標準エラー64 KiB。60秒タイムアウト、PrivateMemorySize64が2 GiB超かを約100 msごとに監視。OSのメモリ割り当て制限/サンドボックスではない |
| パッケージ関連取得 | PackageReader.ReadAssetSetは1回512件。通常のReadAssetMetaBytesは2 MiB。ModelMaterialsは材質/Shader各ファイル2 MiB・種類ごとの合計16 MiB、画像各64 MiB・合計256 MiBで取得。Captureの容量超過はInvalidDataExceptionで、モデル表示全体の失敗へ伝播する場合がある。IgnoreReadLimitsでもCaptureの上限は解除しない |
| 形状 | 200万頂点/200万三角形/10000描画メッシュ。ノード100000/深さ128を検証。高負荷確認は100000三角形以上または依存材質10以上で、これらの固定上限を解除する操作ではない |
| 単体モデル | 明示参照をモデルの実フォルダー内に限定。同名.meta4 MiB、外部画像64 MiB/個別・合計128 MiB。新規画像取得時にtextureFiles.Count > 128を検査し、既読画像の再利用は可能。OBJ/MTL/ASCII FBXをテキストルールでも検査。未知/競合/未対応画像は基本色へ戻す |
| 埋め込み画像 | 使用中の画像のみ128件/合計32 MiB。非圧縮BGRAは各辺8192以内、画素数とバイト長の一致を検証。圧縮画像は対応デコーダーの画像上限も適用 |
| キャッシュ | 正面/右側面/上面の透過PNGは各1024×1024。PNG1枚8 MiB、計測JSON8 MiBの固定上限。読書き・LRU整理はプロファイル別Mutex、最新キーはpackage/localともv0.14.0-1。無制限設定でも個別ファイル上限は維持 |

GUIのアドレス履歴は最大10ファイル、ブックマークは最大1000実フォルダー。パッケージ内の選択履歴の戻る/進むは別のメモリ内履歴で、ファイル読み込みでリセットする。単体モデルは初期ファイル取得後に履歴へ記録するため、その後の解析失敗も履歴へ残る。警告行からのアセット選択はPackageReportがある場合のみ行う。

CLIはJSON解析結果と終了コード0/1/2を提供する単一unitypackage用の別プロジェクト。GUI配布ZIPはCLIを含まない。モデルworker/updaterの引数は内部用であり、利用者向けCLIの操作には含めない。発行スクリプトは新規artifacts出力先を必須とし、README・ライセンス・配布manifest・ZIP/SHA256を生成する。文書だけを更新した場合は、アプリ版や既存Stable成果物を書き換えない。

### 経路別の例外動作・診断（v0.14.1で説明を補正）

ModelMaterials.LoadDetailedは画像の取得と復号を別段階で行う。ReadAssetSetによる取得失敗は、後段の画像別try/catchには入らず、ShowModelCoreAsyncのPREVIEW_MODEL_FAILEDへ伝播する。単色フォールバックを行うのは、画像別の復号・画素予算チェック等で捕捉できた失敗であり、あらゆる画像関連エラーでモデル表示を続行する仕様ではない。

パッケージ内Unity材質は、ModelMaterialsで画像のアルファ・材質設定・マスクを処理し、カットオフ未満を0、それ以外を255へ近似する。単体モデルのLocalModelDocument.Materialsは画像のBGRAを保持してImageBrush/DiffuseMaterialへ渡し、Unity材質のカットアウトや透過マスク処理は行わない。

注記の処理段階と上限は、ModelMaterials結果16件、PrefabPreviewBuilder生成32件、ShowModelCoreAsyncの結合100件、単体モデルのMaterials結果/LocalNotes各100件。重複除去・文字数制限もあり、Takeによる省略を別通知しない経路がある。packageFindings全体への件数上限や、警告欄の表示可能行数の上限を意味しない。

UpdateCheckerは有効な配列応答から現在版より新しい有効ZIP候補を探し、見つからなければUpToDateを返す。有効候補0件も同じ結果であり、AboutWindowの手動確認では「現在のバージョンは最新です」と表示する。SHA256/manifest/内容の検証はUpdateDownloader/UpdateDistributionで取得時に行う。

通常の文書更新は版・既存ZIPを維持するが、配布文書を同期して再配布する場合は新しいパッチ版として発行する。v0.14.1はこの文書補正配布に該当し、アプリ機能はv0.14.0と同じ。既存v0.14.0 ZIPは上書きせず、最新テンプレートから新しいZIP・配布manifest・SHA256を生成する。

## v0.8.0 モデル表示（導入時の記録）

SharpAssimp 6.0.12（版とlockファイルを固定）でFBX/OBJを解析し、標準WPF Viewport3Dで描画する。専用Shaderの実行は行わず、Unityマテリアルの主画像・色・透過マスクと簡易照明でアニメ調の見た目へ近似する。現行の依存と再配布条件はTHIRD-PARTY-NOTICES.mdを参照。

モデル解析は同じEXEの隠しworkerモードを別プロセスで起動し、匿名パイプでデータを受け渡す。カスタムIOはパッケージから渡されたメモリ内モデル/MTLだけを提供し、パッケージ内DLLはロードしない。同梱Assimpは絶対パスで指定する。日本語モデル名/MTL参照は内部ASCII別名へ変換する。プロセス分離はOSサンドボックスではなく、60秒・約2 GiBの監視と終了で障害の影響を抑える。

100,000三角形以上または依存材質10以上なら、解析後・WPFメッシュ生成前に確認する。パッケージ側の容量上限解除はこの確認やプレビュー独自上限を変更しない。UVと階層変換・法線を受け取り、材質/画像はGUID参照でバッチ読み込みする。テクスチャは最長辺2,048、総32 Mi画素、対応画像入力は4K正方形を含む16,777,216画素へ調整。従来の画像入力上限1,600万画素の記述はこの値で置き換える。

Fuzzy ver.2.00とLuchika ver.1.00で実データ検証済み。実データ検証はUIテストの--real-modelsで明示実行し、ユーザーデータをソースや配布物へ含めない。以下の初版記録は当時の判断として保持する。

## 初回実装の範囲（履歴）

Windows向けの内容物一覧と静的な危険要素検出を実装する。モデル描画ライブラリの採用・プレビューは次段階とする。

## 採用技術（初版当時）

| 用途 | 採用 | 判断 |
| --- | --- | --- |
| UI | .NET 10 / WPF | Windowsネイティブのメニュー、ツリー、一覧、ファイル選択を標準機能で構成できる |
| 圧縮解除 | System.IO.Compression.GZipStream | 標準機能でストリームとして処理できる |
| TAR解析 | System.Formats.Tar.TarReader | 独自TAR展開実装を避け、標準パーサーを使用できる |
| 危険要素検出 | シグネチャ・正規表現による静的ルール | 初版で実行や外部送信を伴わず検出理由を示せる。ウイルス対策エンジンの代替ではない |
| テスト | .NETコンソール検証プログラム | 外部パッケージなしで不正入力と正常系を再現できる |

SharpCompress等の汎用アーカイブライブラリも候補となるが、初版のGZip/TAR処理は標準APIで足りるため追加しない。シグネチャとルールは本ツールに必要な警告のみを実装し、汎用のマルウェアエンジンを独自開発しない。

標準パーサーが拡張レコードを処理する前に、固定512バイトの物理ヘッダー検査でメンバー容量・項目数・種類・チェックサムを確認する。Unityの短いGUID/メンバー名に不要なPAX/GNU拡張レコードは拒否し、拡張メタデータによる先行メモリ確保を避ける。パスとGUID構造はパーサーから受け取った値に対して別途検証する。

## 安全な読み込み（初版当時）

- 入力は読み取り専用で開き、ディスクへの展開や一時ファイル作成を行わない。
- TARヘッダー、GZip CRCと展開サイズ、TAR終端を検証する。
- 圧縮・展開サイズ、各メンバー、項目数、アセット数、処理時間を制限する。
- 絶対パス、`..`、Windows予約名、制御文字、重複パス、リンクを拒否する。
- `asset`と`asset.meta`、プレビュー・標準外メンバーのシグネチャ、および対応テキスト形式を検査する。
- スクリプト、DLL、モデル等を実行・ロードしない。通信・外部アップロードを行わない。
- 不正入力は解析未完了として扱い、途中までの結果を解析完了として表示しない。

上限と解析対象はREADMEを参照。検出なしは安全性を保証しない。符号化・難読化や未対応の呼び出し表現、未対応形式、入れ子のアーカイブは検出範囲外となる。UTF-8として解釈できないテキストは警告する。

## ライセンス・再配布

初版に追加の外部NuGetライブラリはない。.NETのソースコードのライセンスと、Windows向けランタイム製品の配布条件は区別する。

- [.NET公式ライセンス情報](https://github.com/dotnet/core/blob/main/license-information.md)
- [.NET RuntimeのMITライセンス](https://github.com/dotnet/runtime/blob/main/LICENSE.TXT)
- [Windows向け.NET Libraryライセンス](https://github.com/dotnet/runtime/blob/main/src/installer/pkg/LICENSE-MSFT.TXT)
- [WPFのライセンス](https://github.com/dotnet/wpf/blob/main/LICENSE.TXT)

自己完結型ではMicrosoft.NETCore.AppとMicrosoft.WindowsDesktop.Appのランタイムを同梱する。発行成果物には取得したランタイムパックのライセンス・第三者通知を同梱する。本プロジェクト自体のライセンスは未定であり、公開配布前に確定する。

## 参照した公式API資料

- [ZIP/TARアーカイブの安全な処理](https://learn.microsoft.com/en-us/dotnet/standard/io/zip-tar-best-practices)
- [TarReader](https://learn.microsoft.com/en-us/dotnet/api/system.formats.tar.tarreader?view=net-10.0)
- [GZipStream](https://learn.microsoft.com/en-us/dotnet/api/system.io.compression.gzipstream?view=net-10.0)

## 検証（初版時点の記録）

Releaseビルドと、合成UnityPackageを使った正常系・検出ルール・不正パス・リンク・重複・サイズ上限・件数上限・破損・途中切断・キャンセル・拡張レコードの拒否を確認する。

Releaseビルドは警告0・エラー0、自動検証37件が成功。CLIの終了コード0/1/2を確認した。

Windows GUIでは初期画面、警告を含むパッケージの読み込み、一覧、選択詳細、テキストプレビュー、検索、警告から対象への移動を確認した。最終発行版で破損GZipを開き、読み込み拒否・解析未完了表示・警告後の操作継続も確認した。ファイル選択ダイアログ内の自動入力は操作ツールの制約で完了できず、パッケージを起動引数で指定して読み込み後の画面を確認した。ドロップ操作、OS別の互換性、実際のUnityエクスポートファイルの広範な検証は未実施。

## v0.3.0の変更

GUIは読み込み容量・件数・解析時間の上限で確認し、承認した上限だけを今回2倍にして先頭から再解析する。既定のScanLimitsレコードは変更せず、次の読み込みに持ち越さない。否認時は中止する。CLIの対話は行わない。テキストのサンプル予算は変更しない。不正構造・破損の検証は上限変更後も維持する。

アイコンの元画像はIMGs/KWTA_icon.png。EXE用の複数解像度ICOを同じ画像から作成し、追加ライブラリなしでWPFのResourceとApplicationIconを使う。ブラウン・クリームを基調に、紫を選択色に使用する。

## v0.4.0の変更

GUIで継続を承認した読み込みにはIgnoreReadLimitsを適用し、容量・件数・解析時間の上限をすべて無効化する。次回の読み込みや既定のScanLimitsは変更しない。解析サンプルの予算、構造・CRC検証、キャンセルは維持する。

警告欄はGridSplitterで高さを変えられるGrid行へ配置。同じWPFビューを独立ウィンドウへ移動し、復帰時に元のContentControlへ再格納する。WPFテストで高さの変更、繰り返し分離・復帰、共有ビューの更新、正常時の非表示を確認した。マウスによる実ドラッグの確認は別途行う。

## v0.5.0 技術検証・採用

追加OSSは不要。Shift-JISには.NET標準のCodePagesEncodingProvider（CP932）、画像にはWPF標準の明示的なPNG/JPEG/BMP/GIF/TIFF/ICOデコーダーを使用する。Windowsランタイムの既存ライセンス条件で扱い、追加NuGetパッケージは導入しない。

- [公式 CodePagesEncodingProvider](https://learn.microsoft.com/en-us/dotnet/api/system.text.codepagesencodingprovider)
- [公式 WPF Imaging Overview](https://learn.microsoft.com/en-us/dotnet/framework/wpf/graphics-multimedia/imaging-overview)
- [公式 BitmapDecoder](https://learn.microsoft.com/en-us/dotnet/api/system.windows.media.imaging.bitmapdecoder)

画像は選択時にアーカイブを再走査・検証するため、大きいパッケージでは表示まで時間がかかる。現在の読み込み承認設定を引き継ぐ。画像入力自体は64 MiBまで、復号前の寸法確認後、各辺16,384かつ合計1,600万画素以内の先頭フレームをBGRA32へコピーしてストリームから独立した画像にする。選択変更時は読み込みをキャンセルし、遅れて終了した結果を表示しない。TGA/DDS/PSD/SVGは未対応。デコーダー自体の処理中断は行えず、キャンセルは復号の前後で確認する。

WPF検証で形式別の復号と破損拒否、パッケージを作成して画像を選択・表示しテキストへ切り替える経路を確認。解析テストではCP932日本語とコード検出、BOM・サンプル末尾、完全なアセット取得と容量制限・破損検証を確認した。

## v0.6.0 ライセンス表示

Help→ライセンスで、src/KuniWhatsThisAsset.App/Licenses/の原文をEmbeddedResourceから読み取って表示する。同じソース文書をContentとして出力・発行先のlicenses/へコピーし、表示内容と配布物の不一致を防ぐ。今回収録した文書は.NET 10.0.15のRuntime・WindowsDesktopランタイムパック由来のライセンス・第三者通知、および取得済みWindows .NET SDKの.NET Libraryライセンス。依存やランタイムの更新時には対象バージョンの文書を再確認する。

## v0.7.0 更新確認

追加パッケージなしでHttpClient・System.Text.Json・ファイル排他を使用する。更新確認は指定GitHubに対するユーザー起点の通信で、パッケージ解析の外部送信禁止と区別する。状態保存はLocalApplicationData配下、レスポンス制限は1 MiB/1,000項目、タイムアウト5秒、自動再試行・リダイレクト追跡なし。ダウンロード先は固定したリポジトリのraw URLと完全一致する候補に限定する。詳細と検証範囲はUpdateCheckPlan.md。

## v0.9.0 Prefab・レンダリングキャッシュ・読み込み設定

PrefabAnalysisはUnity YAMLの既知フィールドだけを読み、PrefabPreviewBuilderがパッケージ内参照を解決する。外部スクリプト・DLLは実行しない。直接Rendererは有効状態・祖先非表示・Mesh名/旧fileID表・材質スロットを使用する。FBXインスタンスは元モデルの初期形状のみを用い、差分の未反映を表示する。入れ子参照は深さ8、訪問32、元モデル16まで。循環参照は拒否する。Unity組み込みMeshやファイル不足は説明して省略する。

ModelViewport.CaptureViewsは背景や操作UIを含まない独立Viewport3DとOrthographicCameraで1,024pxの正面/右側面/上面PNGを生成する。RenderCacheは固定長ハッシュ名の平坦なファイル群のみを管理し、再帰削除を行わない。パッケージ全体SHA256・選択GUID・描画改訂番号をキーにし、PNGハッシュと完了マニフェストを検証する。読書き・LRU削除はユーザープロファイル別の名前付きMutexで排他制御する。最終参照時刻はマニフェストmtimeとし、PNG三枚とJSONの総サイズで容量を管理する。

UserPreferences/PreferenceStoreで上限・履歴10件・フォルダーブックマークをJSON保存する。既存の更新確認日ファイルとは別ファイルとする。初期容量はpackage/cacheとも500 MiB。パッケージ容量の無制限設定はMaxPackageBytesのみ変更し、継続確認での今回全上限解除とは区別する。Settingの保存中に読み込みが終了しても新しい履歴を保持する。

★ボタンの単一クリックはOSのダブルクリック時間を待って追加し、二重クリック時は追加タイマーを停止して削除する。ブックマークは物理ディレクトリを指し、開く操作ではそのフォルダーを初期位置にしたパッケージ選択ダイアログを表示する。

Fuzzy/Luchika実Prefabで三方向の透過写真を目視確認。通常テストは独立したartifacts内プロファイルと自作モデルを使用し、ユーザー設定・キャッシュを汚さない。

参考：[Unity YAML Prefab serialization](https://docs.unity.com/en-us/engine/6000.0/manual/working-with-scenes/text-scene-format/yaml-prefab-serialization)、[Unity YAML scene example](https://docs.unity.com/en-us/engine/6000.0/manual/working-with-scenes/text-scene-format/yamlscene-example)

## v0.9.1 材質解決の共通化

MaterialResolverをFBX/OBJの直接表示とPrefabPreviewBuilderで共有する。明示GUIDを優先し、命名設定0/1/2、検索設定Local/RecursiveUp/Everywhereを扱う。Everywhereもパッケージ内に限定する。既存のモデル配下に一意の材質がある構成への補完を維持する。近いMaterialsから順に探索し、同順位の複数候補は自動選択しない。

名前から解決しない場合は、パッケージ内Prefabの直接Rendererを読み、同じ元モデルのMesh ID/ノード名・スロットから材質GUIDを補完する。推定では全Prefabを確認し、異なるGUIDがあれば未解決とする。件数上限32・各16 MiB・合計64 MiBを超える場合や、未対応Prefabが混じる場合は推定を省略する。元ファイルの書き換えや外部画像パスの読み込みは行わない。

ModelMaterials.LoadDetailedで未解決・画像デコード失敗の説明を返し、ModelPreviewがプレビューとキャッシュの注記へ反映する。RenderCacheの改訂番号はv0.9.1-1とし、旧版の単色写真を再利用しない。

通常UIテストに親探索・Local制限・近傍優先・GUID優先・命名・Prefab補完・競合拒否を追加。--texture-modelsでユーザー提供のAkyo/ネコメイドの6経路を、本番の解決処理のみで検証できる。

参考：[Unityの列挙値定義](https://github.com/Unity-Technologies/UnityCsReference/blob/master/Modules/AssetPipelineEditor/Public/ModelImporting/ModelImporter.bindings.cs)、[親方向のMaterials探索](https://docs.unity3d.com/ja/6000.0/ScriptReference/ModelImporterMaterialSearch.RecursiveUp.html)

## v0.9.2 診断表示の統合

PreviewDiagnosticsがモデルとキャッシュのNotesをFindingへ変換する。表示上の一般的な制限はInfo、参照不成立はWarningとして扱う。元材質の具体的な理由がある場合は、旧キャッシュに含まれるGUID付きの汎用二次エラーを除く。

MainWindowはpackageFindingsとpreviewFindingsを分けて保持し、警告欄へ結合する。選択変更ではpreviewFindingsのみ消去する。非同期の画像/モデル処理はキャンセル状態を確認してから診断を反映し、古い選択の結果を残さない。警告更新では展開中の状態を維持し、別ウィンドウも同じItemsSourceを共有する。

ModelViewportはNotesを描画せず、統計・操作案内のみを表示する。写真にはもともと注記が含まれないためRenderCacheの描画改訂番号は維持する。キャッシュ再表示でもNotesを警告欄へ復元する。モデル/画像の例外は短い案内と警告欄の詳細へ分け、キャッシュ保存失敗も同欄へ送る。

80件の注記、パッケージ警告保持、重複抑制、情報のみの非表示、分離ウィンドウ、表示失敗をWPFテストで検証。--fuwatto-analysisでRドライブ上の指定パッケージを使い、実際の大量注記とライブ/キャッシュ表示を検証できる。通常テストに実アセットは不要。

## v0.10.0 Prefab参照拡張

PrefabPreviewBuilderは選択アセットからPrefabInstanceと直接Rendererの参照を列挙し、依存層ごとにReadAssetSetで一括読み込む。依存Prefab32種類・合計64 MiB、深さ8・訪問64を上限にする。関係するFBX/OBJのみを最大16件・一括512 MiBで取得し、metaは一括32 MiBまでとする。循環・未知形式・参照欠落を明示する。

ModelImporterは各メッシュの元NodePath・MeshName・Skinnedをworker JSONに含める。UnityModelIdsはSystem.IO.HashingのXXH64（seed 0）でUnityのType識別子を生成する。Prefabの直接Mesh IDを優先し、名前による補完は一つのNodePathに限る。二義的な割り当ては省略する。PrefabAnalysisはオブジェクトID、インスタンスID、対象/属性/値/参照の差分を保持し、日本語名のJSON互換エスケープを復号する。

材質・Renderer有効状態・GameObject有効状態を内部Partへ適用する。子の結果に対する上位Variantの指定を優先し、入れ子のXOR IDとstrippedの明示IDを親の名前空間へ公開する。最終の可視Partで材質GUIDを確定するため、上書き前の未解決材質を誤警告しない。無関係な全Prefabを使った材質推測をPrefab選択時には行わない。裸のFBX/OBJの従来の逆引き上限は維持する。

未知IDの差分は対象GUID/ID単位で警告へまとめる。配置・Bone姿勢・BlendShape・追加/削除Component・ParticleSystemは静止近似の範囲外。RenderCacheの改訂番号はv0.10.0-1へ更新する。

通常UIテストでUnicode名、Unity既知ID、入れ子Variant、材質上書き、非表示、未知ID、Material/Mat競合を検証。--fuwatto-bindingsで通常/黒Variantの全材質参照を確認し、--fuwatto-analysisでライブ/キャッシュ表示と残存警告1件・通常情報1件を確認。指定された実データを使うオプション検証は配布物に含めない。

## v0.10.1 静止バインド姿勢の配置修正

バイナリFBXのスキン付きメッシュは一意なBindPoseの全体行列を静止配置に使用する。FbxBindPoseはModel ID/名前とPoseNode Matrixだけを読む。矛盾姿勢・重複名・特異行列は採用せず、通常メッシュ・ASCII・姿勢なし・Geometric補助ノード経路は従来変換を維持する。解析失敗は警告を添えてフォールバックする。法線と面の向きも配置と同じ変換へ合わせる。

SharlenのHairでは親子の初期回転の累積が-180°になる一方、記録された全体BindPoseはBodyと同じ-90°だった。元FBXの静止姿勢を使うことでFBX直接・4種Prefabの髪位置を修正する。BoneアニメーションやPrefab配置差分の完全対応ではない。RenderCacheはv0.10.1-1へ更新。

BindPoseChecksは7400/7500、圧縮/非圧縮、行列方向、重複名・矛盾姿勢・不正オフセットを検証。--sharlen-modelsでユーザー提供パッケージの5経路と正面/側面を確認し、--sharlen-probeでネイティブ階層・行列を診断できる。詳細：SharlenMeshPosition-2026-11-16.md。

## v0.11.0 単一EXE・自己更新

Windows x64の自己完結型発行ではPublishSingleFile / IncludeNativeLibrariesForSelfExtract / EnableCompressionInSingleFileを有効化する。.NET/WPFと管理依存DLL、Assimp DLLをEXEへ内蔵する。NativeDependenciesはAppContext.BaseDirectoryとランタイムのNATIVE_DLL_SEARCH_DIRECTORIESからLibs/assimp.dllを探す。通常ビルドではLibs/へコピーする。Assembly.Locationには依存せず、ModelWorkerは発行EXE自身を起動する。ライセンス原文は本体とLibs/licensesの双方に保持する。

Aboutの自動確認は日次予約を維持し、明示操作はCheckDetailedAsync(manual:true)で予約結果に関わらず問い合わせる。手動結果はAvailable/UpToDate/Unavailableを表示する。画面を閉じるとダウンロードを中止し、非同期の古い結果を反映しない。自己更新はsingle-file配布版のみで有効。

UpdateDownloaderはGitHubの固定raw URLから同版ZIPとSHA256を取得する。別ホスト・リダイレクト・不正な版/チェックサムを受け入れない。10分・512 MiB上限、ZIPは1024項目以内、配布ファイルは512個・個別512 MiB・合計1 GiBまで。Libs/distribution.json（Schema=1、Version、FilesのPath/Length/Sha256）を必須とする。既知の本体/説明書とLibsのDLL/ライセンスだけを許可し、設定JSON・予約名・パス逸脱・リンク・重複を拒否する。

更新用フォルダーをユーザー別Updates/<GUID>に作り、全ファイルを検証してから、現在の単一EXEをupdater.exeへコピーして--apply-update plan.jsonを起動する。helperは対象と親PID/開始時刻/実行パスを検証し、READYを返す。本体はREADY後にのみ終了する。helperは親の終了を最大60秒待ち、排他ロック、バックアップ、ファイル単位の一時コピーと置換、再検証を行って再起動する。終了時には解析をキャンセルし、短いファイルロック解放遅延にも再試行する。

更新対象は配布一覧に限定する。既存の管理外ファイルとの衝突は中止し、古い配布ファイルは旧ハッシュに一致するものだけ整理する。設定/履歴/ブックマーク/写真キャッシュの保存先は変更しない。途中失敗は変更した順の逆で復元し、復元失敗も作業場所とともに明示する。成功して新しい画面が起動した後、Updates直下のGUIDフォルダーかつリンクを含まない作業だけを削除する。失敗時のバックアップは保持する。電源断等のプロセス外障害に対する完全なトランザクションは保証しない。

tools/Publish-Stable.ps1（PowerShell 7）がクリーンなartifacts発行先、README、個別ハッシュの配布一覧、StableのZIPとSHA256を作る。公開時には同版ZIPと.sha256の両方をGitHub Stableへ置く。配布一覧はZIP内のLibsに含まれる。旧版の大量DLLを残さないため、0.11.0への初回切替は新しいフォルダーへ展開する。

Coreの追加8検証で手動制限、HTTP/ハッシュ失敗、キャンセル、不正ZIP、設定維持、ロールバック、管理外ファイル衝突を確認。WPFでは手動/進捗/失敗復帰/閉じるキャンセルを確認。--published-updateは0.10.1発行版とStableの0.11.0 ZIPを使い、実helperが旧workerの終了を待って更新し、新しいWPFウィンドウを起動して設定/キャッシュを保つことを隔離フォルダー内で検証する。

参考：[.NET single-file公式資料](https://learn.microsoft.com/en-us/dotnet/core/deploying/single-file/overview)、[GitHub Contents API](https://docs.github.com/en/rest/repos/contents#get-repository-content)

## v0.12.0 スタンドアロンのリパッケージ

PackageRepackagerは全アセットのpathnameをAssets/<指定フォルダー>/以下へ移動する。元GUID、asset、asset.meta、preview、その他のメンバーの内容を保持する。Assets自身のフォルダー項目があれば再使用し、なければ新しいフォルダーGUIDとmetaを追加する。特殊ルートフォルダーは確認して元の配置を保持する。固定文字列で記述されたパスは書き換えない。

Analyze時の圧縮ファイルSHA256を保存し、保存開始・終了時に照合する。FileShare.Readで入力を保持し、同一ディレクトリ内の一時ファイルへストリーム出力する。出力を再解析し、GUID/配置先と全通常メンバーのSHA256を照合してから、上書き不可で最終名へ移す。失敗・キャンセル時は一時ファイルを削除する。

UnityPackageArchiveを読み込み・リパッケージで共有する。USTAR、GNU LongLink、PAX local/global path/sizeと空属性による解除を処理し、拡張レコードを物理件数・展開量に算入する。PAX sizeを中間の制御ヘッダーへ適用しない。拡張情報は1件1 MiB、総量64 MiB、属性4096個まで。CRC、ヘッダーチェックサム、二重終端、UTF-8、パス、重複を検証し、リンク・疎ファイルは拒否する。pathnameは128 KiB/32700文字、各要素255文字。パス情報総量64 MiBは読み込み継続承認で解除可能。拡張情報の固定メモリ上限は解除しない。

出力はPackageTarWriterでUSTARを基本に、長いメンバー名にGNU LongLinkを付ける。OS上の長いファイルパスにも対応する。Unity標準Import検知・通知、AssetDatabase.Refresh/StartAssetEditing等のUnity依存機能は追加しない。

Core全74件、WPFの入力検証・保存、GNU/PAXの.NET TarReaderによる独立読み戻しを検証。Fuzzyは134→135アセット、Luchikaは167→168アセットとなり、全ペイロードとmetaのハッシュ一致を確認した。Unity Editorでの実Importは未検証。実データと生成パッケージはignored artifacts内だけに保持し、配布には含めない。

形式参考：[GNU tar format](https://www.gnu.org/software/tar/manual/html_node/Standard.html)、[POSIX pax](https://pubs.opengroup.org/onlinepubs/9799919799/utilities/pax.html)。本機能は独自実装で、JUIコードの取り込みや新しい外部依存はない。

## v0.13.0 FBX・OBJ直接読み込み

LoadPackage入口で拡張子を分岐し、LocalModelDocumentが選択ファイルと明示参照のMTL/画像をスナップショットとして取得する。VirtualModelIOへの渡し方と既存の別プロセス解析を共用し、解析プロセスにローカルファイル探索を許可しない。OBJのmtllibはASCIIの仮想名へ対応付け、日本語・空白・Shift-JISを扱う。MTLのmap_KdはMTL自身の相対ディレクトリで解決する。親参照はモデル格納ルートを越えない場合だけ許可し、絶対パス・URL・reparse point参照を拒否する。

ModelPreviewDataに既定値付きのEmbeddedTexturesを追加した。Assimpが取得した使用中の埋め込み画像のみを最大32 MiB/128件で転送する。圧縮データとraw BGRAの寸法・長さを検証する。既存のパッケージ表示は引き続きUnityの材質解決を使用する。新しい依存パッケージとUnity連携は追加していない。

外部画像の読み込み・静的検査まで行って内容キーを計算し、キャッシュに一致すれば写真を表示する。未登録なら既存の10万三角形/材質10の確認後にだけ画像を復号しWPFメッシュを作る。キーは別名前空間kwta-local-v0.13.0-1、モデルの絶対位置と全取得ファイルのSHA256、参照診断に基づく。欠落参照の出現や消失も再読み込みに反映する。ライブ描画を再開するときは再取得する。写真容量/LRUは既存設定を共用する。

単体モデルのツリーはモデル本体と取得済み参照ファイルを表示する。参照選択時には画像・テキストを表示できる。再読み込み・履歴・ブックマークはファイル入口を共用し、従来のRecentPackages保存形式を維持する。リパッケージはPackageReportがあるときだけ有効。

LocalModelChecksではOBJ＋Unicode/空白/Shift-JIS MTL、MTL相対画像、外部参照拒否、テクスチャ変更・欠落によるキー更新、FBX binaryの内蔵PNG、ASCIIの外部PNG、raw BGRA・不正寸法、UIの共通入口/キャッシュ/重いモデルの描画辞退/破損時の表示を検証する。--local-modelsで単独実行できる。--local-real-modelsはユーザー提供Fuzzy/Luchikaからモデルだけをignored artifactsへ取り出し、製品の直接読み込み経路で描画する（Fuzzy32,548/Luchika121,966三角形）。有償素材・生成モデルは配布に含めない。

## v0.13.1 プレビュー情報の表示切り替え

ModelViewport左下に「〼」のToggleButtonを追加。初期状態は表示、UncheckedでinfoをCollapsedにする。モデルを消す/設定する/キャッシュ表示へ切り替える処理はトグルを初期化しないため、同一ウィンドウ内で状態を維持する。設定形式は変更しない。ボタンは非表示にならず、ツールチップとアクセシブル名を現在の操作に合わせる。情報はボタンの上に置き、情報自体のHitTestを無効にしてカメラ操作を妨げない。キャッシュ画像の余白も情報の高さと表示状態へ合わせる。CaptureViewsはモデルシーンだけを撮影するため情報やボタンはキャッシュへ入らない。

既存UIテスト内でToggleの操作、ボタンの維持、モデル/キャッシュ切り替えでの保持、再表示を検証し、表示/非表示の画像をartifactsへ保存して目視確認。既存UI全体も成功。

## v0.14.0 Scale・寸法の表示

PreviewMeshに既定nullのMeshMeasurementを追加し、workerからローカル/合成Scale・換算後のメートル座標Bounds・元ファイル単位・換算条件を受け取る。FBXのUnitScaleFactor（cm/ファイル単位）と生成ルートの等方倍率を確認し、単位/100/ルート倍率でプレビュー座標からメートルへ換算する。画像向けのSetModel正規化やカメラ倍率は計測へ含めない。元の頂点座標・描画変換は変更しない。スキン付きモデルでは既存のバインド姿勢を適用済みの座標を計測する。

行列をScale/Rotation/Translationへ分解し、再構成の誤差を検査する。シアーなどで再構成できないScaleはnull、OBJの元Scaleもnullとし、表示は不明。負倍率の分解は元の軸への符号割り当てを保証しない。メッシュ群のメートルBoundsをunionして全幅X/全高Y/全長Zを求める。

ModelMeasurements.ApplyImportSettingsはModelImporterブロック内のglobalScale/useFileUnits（旧useFileScale）だけを静的に読む。単位変換OFFでは既定のファイル単位換算を除き、globalScaleを乗じる。無効な設定値は既定値と条件表示へ置換する。単体モデルでは同名.metaを格納ルート内で取得・静的検査し、既存Filesハッシュへ含める。Prefabは可視メッシュ群の計測を引き継ぎ、未対応の配置・Scale差分等をMeasurementNoteへ記録する。

通常画面に全体寸法とScale概要を表示し、詳細はModelMeasurementWindowへまとめる。メッシュ別表と共通換算条件を表示する。詳細ボタンは〼で情報と一緒に隠す。キャッシュは既定nullのMeasurementを追加し、manifest上限8 MiB、件数10000等を検証する。旧manifestも読めるが、新しいpackage/localキーはv0.14.0-1として旧写真から計測値を捏造しない。設定データの形式は変更しない。

Core78件、FBXメートル/センチメートル・非等方Scale・meta倍率/単位ON/OFF・OBJ仮定・シアー・キャッシュ保存/破損拒否を検証。WPFでは通常/キャッシュ概要・詳細表を確認する。Fuzzy/Luchika実データの全高は静止外形として約1.210/1.391 mだった。Unity Editorで実Importした寸法との完全一致は未検証。外部依存やUnity連携は追加しない。

参考：[Unity Model Import Settings](https://docs.unity.com/en-us/engine/6000.0/manual/assets-and-media/asset-types/models/importing/fbximporter-model)、[Assimp FBXConverter](https://github.com/assimp/assimp/blob/master/code/AssetLib/FBX/FBXConverter.cpp)（単位情報と生成ルートへの倍率反映）。

## v0.15.0 更新確認日時・小型ダイアログ・描画承認と負荷表示

IUpdateAttemptStoreへ既定実装付きのReadLastAttempt/RecordAttemptを追加し、既存実装との互換性を保つ。FileUpdateAttemptStore.Stateに任意のLastCheckAttemptUtcを追加した。日次予約のLastAttemptDate/AttemptedAtUtcは従来の役割を維持し、通信試行前にLastCheckAttemptUtcを更新する。日次で省略した確認は更新せず、同日の手動確認・通信失敗・試行後の中止も記録する。試行前にキャンセル済みなら更新しない。古い形式はAttemptedAtUtcを表示初期値とする。遅れた古い時刻で新しい記録を上書きしない。保存できなくても当該checkerのメモリ上の時刻を表示でき、破損した日次記録を日時保存だけで修復して日次ガードを解除しない。

AboutWindowはボタン直下に端末現地時刻のyyyy/MM/dd HH:mm:ssを表示し、試行開始と完了時に更新する。440px幅、SizeToContent=Height、104pxアイコン、作業領域の90%を上限とするスクロールで、通常・更新あり・長いエラーのいずれも収める。

RenderApprovalStoreはプロファイル直下のrender-approvals.jsonへSchema=1の承認履歴を保持する。キーは写真キャッシュの内容キー、統計、負荷しきい値、承認基準改訂kwta-load-policy-v0.15.0-1をSHA256へまとめる。モデル/参照内容の変化や基準変更で承認を再使用しない。写真キャッシュと独立し、最新の成功承認1000件・ファイル1 MiB以内を検証する。名前付きMutexで読書きを排他し、一時ファイルから置換する。記録が壊れている/読めない場合は未承認として確認し、次の成功承認で保存を試みる。保存失敗は描画を保って警告する。旧版の写真だけから承認を自動生成しない。

ShowModelCoreAsync/LoadLocalModelAsyncは統計を取得後に記録を照合し、未承認の高負荷モデルだけ確認する。拒否・キャンセル・表示失敗では保存せず、ModelView.SetModelが成功してから記録する。写真の保存失敗は既に作成できたライブシーンの承認を取り消さない。パッケージはキー計算から表示処理終了までFileShare.Readで保持し、処理中の入力差し替えによるキー/内容の混在を防ぐ。

ModelRenderPolicyへ共有しきい値と専用コードPREVIEW_POLYGON_LOAD/PREVIEW_MATERIAL_LOADを追加。SetModelPreviewNotesが一般注記とは別に生成するため、注記の件数制限で描画負荷の診断が消えない。WarningsPanelは従来どおり受動表示し、DataGridRow/CellのCode一致トリガーで淡い黄色＋暗い文字にする。選択中・別ウィンドウでも維持する。ModelViewportはRunのBackgroundを使い、該当するポリゴン数/材質数だけを強調する。計測行の追加でRun書式を消さず、ライブ/キャッシュ/〼切り替えでも維持する。

Core83件、UsabilityChecksで通常/更新あり/長文エラーのサイズ、日時の再表示、単体/パッケージの拒否→承認→再描画、キャッシュ、新Window、依存/同名metaの変更、キャンセル/失敗、黄色ログ/数値と分離先を検証する。--usabilityで明示実行でき、通常UIテストにも含める。既存の解析・描画上限や画像/計測/更新処理も維持する。

## v0.15.1 Korryスイッチへの統合

AboutWindowのCheckUpdateButtonを180px角の専用ControlTemplateへ変更。元アイコンの上に上下2段のOutlinedText（上段vX.Y.Z、下段yyMMdd/未確認------）を重ねる。OutlinedTextはDPI対応FormattedTextのGeometryを白塗り・黒枠で描く。長い版文字列はViewboxのDownOnlyで収める。画像と祖先に暗化用のOpacity/Effect/マスクを付けない。

押下は面の平行移動、フォーカス・確認中は枠色、進行状態は外の操作名で示す。通常のButtonを使い、Enter/SpaceとAutomation Invokeを維持。アクセシブル名には操作・版・秒までの最終試行日時を含める。同じ日時をツールチップにも表示する。既存CheckNow_Clickとbusyガードを再利用し、日時の保存形式・日次制御は変えない。v0.15.0節の独立104pxアイコンとボタン直下日時は本節の統合表示へ置き換えた。

KorrySwitchChecksで元画像/祖先の不透明度・Effect・マスク、未知/既知日付、フォーカス枠、Automation経由クリック、確認中枠/操作名、重複実行防止、全文ツールチップと小型表示を検証する。新しい外部依存は追加しない。

## v0.15.2 画像を遮らない文字帯・終了操作

AboutWindowのテンプレートとContentのGridに26px/残余/22pxの行を使い、画像を中央行、版と日付を上下へ配置する。180×228pxのスイッチ、元画像のUniform表示、一本の枠を使用。文字はTextBlockへ戻し、不要になったOutlinedTextを削除した。長い版文字列のDownOnly縮小は維持する。

内容内のアプリ名・閉じるボタンを削除。OnPreviewKeyDownでEscapeを処理してCloseし、従来のOnClosedによる通信キャンセルへ合流する。タイトルバーの［×］も同じ終了処理を使う。KorrySwitchChecksは文字と画像の領域が重ならないこと・Escで閉じること、および既存の日付/非暗化/重複抑制を確認する。v0.15.1節の画像への文字重ねと180px角は本節の仕様へ置き換えた。

## v0.15.3 読み込みセッションとCRC高速化

PackageSessionはFileShare.Readの入力ハンドル、遅延計算SHA256、128 MiB/512メンバーのLRUを所有する。元データを固定したままRenderCache.KeyForDigestで既存キーを生成する。入力を名前・サイズ・日時だけで同一判定しない。再読み込み/別入力/終了でDisposeする。入力が開かれている間は外部の書換・差替えを拒否する。

PackageReader.ReadAssetAndMetaSetは本体/metadataに別々の容量予算を持つ。ReadCapturesはセッションの読取Semaphoreで直列化し、ヒット分にも個別/合計上限を適用、残りだけを一回の完全なアーカイブ検証で取得する。末尾まで成功した結果だけをLRUへ登録する。外部へ渡すbyte配列は複製し、呼出側の書換が共有内容へ伝播しない。ScanLimitsが異なる場合はLRUを破棄する。キャンセルや破損で部分データをコミットしない。

PrefabPreviewBuilderと単体パッケージモデルは本体/meta取得を集約し、ModelMaterialsと画像プレビューも同じSessionのReaderを使う。最初の依存取得時の検証を保持し、ヒット時はロックで固定された同一入力の検査済み内容を使う。3D解析結果自体や復号後の画像を永続化する変更ではない。CRCはCheckedStreamの自前ループからSystem.IO.Hashing.Crc32へ移し、既存App依存の10.0.0をCoreでも宣言する。

PackageSessionChecksで書換/差替え拒否・Dispose後の変更と新ハッシュ・既存キー互換・配列分離・LRU容量・キャッシュ時の個別/総量制限・設定変更・キャンセル・並列取得・壊れた末尾の非コミットを検証する。UIの合成データ書換テストはセッションを閉じてから変更する。

## v0.16.0 容量目安

CoreのModelCapacityはTexture/File行、メッシュ基本量、未解決数、算出条件を保持する。全Mip段は非圧縮画素またはブロック単位で加算。ヘッダーは寸法16384以内を検証し、画素を割り当てない。JSONからの再読込では件数・長さ・非負の容量・重複キーを検証する。ModelPreviewData/CachedRenderへ任意Capacityを追加し、旧キャッシュはnullとして未解析表示する。

ModelCapacityReader.Packageは既存MaterialResolverとPrefabの最終材質割当を利用し、全TexEnvsをGUID/fileIDで集約。画像とmetaを最大4ファイルずつ既存PackageReaderで取得し、合計256 MiBまでを解析する。欠落/不明形状/取得失敗の行を残す。基礎依存としてPrefabPreviewBuilderが返す解決済みPrefab/FBX GUID集合を使う。ファイル一覧は2048件までの判明分、画像512参照、メタデータの取得上限は維持する。

ModelImporterは入力パスのSHA256とAssimp mesh indexからSourceMeshKeyを付ける。容量集計だけに使用し、異なるノード/Prefabで共有された元メッシュの配列量を重複除外する。未計上属性を明示し、Unityの正確な頂点バッファとは称さない。

モデルを表示してから容量をTask.Runで追加解析し、ModelViewport.SetCapacityでカメラや描画を作り直さず概要を更新する。キャンセルと選択切替に従う。単体モデルは安全な既存ReadFileで画像metaを最大16 MiBまで追加取得し、依存内容のキーにも含める。画像metaの取得失敗で主画像を無効にしない。

ModelMeasurementWindowを寸法/容量のタブへ整理し、ModelCapacityPanelに3項目と画像/依存ファイル/未計上条件の内訳を表示。小さい値はB/KiBで表示して、正の容量が0.00 MiBと見えることを避ける。Texture容量はPC/Standalone想定、Automatic/未対応の形式はRGBA32仮定と表示する。Unityプロジェクト増加量・VRC容量・実測VRAMとの区別を常に示す。
