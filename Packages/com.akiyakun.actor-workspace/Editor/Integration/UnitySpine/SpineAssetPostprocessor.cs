#nullable enable
using System.IO;
using System.Collections.Generic;
using Cysharp.Threading.Tasks;
using UnityEngine;
using UnityEditor;
using Spine;
using Spine.Unity;
using Spine.Unity.Editor;
using System.Linq;
using System.Text.RegularExpressions;
using System;
using ActorWorkspace.UnitySpine;
using afl;
using afl.Editor;

namespace ActorWorkspace.Editor.UnitySpine
{
    // インポート処理の設定はScriptableObjectから取得しています(UnitySpineSettings.csを参照)
    //
    // * SpineExtraDataファイルが存在しているかで新規インポートか更新かを判定しています
    //
    public class SpineAssetPostprocessor : AssetPostprocessor
    {
        [MenuItem("CONTEXT/SkeletonDataAsset/AW再インポート", false, 0)]
        static void MenuReImport(MenuCommand menuCommand)
        {
            var targetList = new List<AssetInfo>()
            {
                new AssetInfo(AssetDatabase.GetAssetPath(menuCommand.context), false)
            };
            OnDelayCall(targetList);
            Debug.Log("[SpineAssetPostprocessor] AW再インポート完了");
        }

        [MenuItem("CONTEXT/SkeletonDataAsset/AW更新インポート", false, 1)]
        static void MenuUpdateImport(MenuCommand menuCommand)
        {
            var targetList = new List<AssetInfo>()
            {
                new AssetInfo(AssetDatabase.GetAssetPath(menuCommand.context), true)
            };
            OnDelayCall(targetList);
            Debug.Log("[SpineAssetPostprocessor] AW更新インポート完了");
        }

        public static void ReImport(List<string> paths, bool isUpdate = true)
        {
            var targetList = new List<AssetInfo>();
            foreach (var path in paths)
            {
                targetList.Add(new AssetInfo(path, isUpdate));
            };
            OnDelayCall(targetList);
            Debug.Log("[SpineAssetPostprocessor] 再インポート完了");
        }

        // SpineExtraDataの有無で更新/新規を判定する
        // (.jsonインポート時・一括再インポート時・メニュー表示で共通のルール)
        public static bool IsUpdateImport(string skeletonDataAssetPath)
        {
            return SpineUtilityEditor.IsSpineExtraDataExists(skeletonDataAssetPath);
        }

        // 更新/新規をパスごとに自動判定し、1バッチで再インポートする
        public static void ReImportAuto(IEnumerable<string> paths)
        {
            var targetList = new List<AssetInfo>();
            foreach (var path in paths)
            {
                targetList.Add(new AssetInfo(path, IsUpdateImport(path)));
            }
            if (targetList.Count == 0) return;

            OnDelayCall(targetList);
            Debug.Log($"[SpineAssetPostprocessor] 再インポートを開始: {targetList.Count} 件");
        }

        [Serializable]
        class AssetInfo
        {
            public string Path;
            public bool IsUpdate;

            public AssetInfo(string path, bool isUpdate)
            {
                Path = path;
                IsUpdate = isUpdate;
            }
        }

        // 処理待ちリストの保存用(JsonUtilityはListを直接シリアライズできないため)
        [Serializable]
        class PendingList
        {
            public List<AssetInfo> Items = new();
        }

        // 処理待ちリストの保存先(プロジェクトフォルダからの相対パス)
        // ドメインリロードだけでなくエディタの終了も跨げるよう、SessionStateではなくLibraryに置く
        // (処理の途中でエディタが終わると、SpineExtraDataがエラー状態のまま残るため)
        const string PendingListFilePath = "Library/ActorWorkspace.SpineAssetPostprocessor.PendingList.json";

        // List<AssetInfo>? targetList;
        // static List<string>? extraJsonList;
        static int reImportGard;
        // reImportGard を OnPlayModeStateChanged で下ろした回数(下ろす前に始めた処理を見分ける)
        static int processingGeneration;

        // 取り込みの処理中か(処理待ちが残っているか、処理している途中)
        // 一括書き出し(SpineBulkExporter)が、取り込みが終わるのを待つのに使う
        public static bool IsProcessing => reImportGard != 0 || File.Exists(PendingListFilePath);


        static void OnPostprocessAllAssets(string[] importedAssets, string[] deletedAssets, string[] movedAssets, string[] movedFromAssetPaths)
        {
            // if (reImportGard) return;
            // reImportGard++;

            List<AssetInfo> targetList = new();

            try
            {
                // targetList = new();
                // extraJsonList = new();

                foreach (string path in importedAssets)
                {
                    // インポートターゲットディレクトリか？
                    if (UnitySpineSettings.Instance.CheckTargetDirectory(path) == false) continue;

                    // MEMO: データ更新時はSkeletonDataAssetの更新が検知されないので.jsonファイルを監視する必要がある
                    if (path.EndsWith(".json") == true
                        && AssetUtility.CheckForValidSkeletonData(path) == true)
                    {
                        // Debug.Log($"[SpineAssetPostprocessor] Imported Spine JSON: {path}");

                        // SkeletonDataAssetが更新されたことにするためこちらのパスをAddする
                        string skeletonDataPath = SpineUtilityEditor.GetSkeletonDataPath(path);
                        targetList.Add(new AssetInfo(skeletonDataPath, IsUpdateImport(skeletonDataPath)));
                        Debug.Log($"[SpineAssetPostprocessor] Imported Spine SkeletonDataAsset(.json): {skeletonDataPath}");
                        continue;
                    }

                    // Spine が AnimationClip を作り直して .controller を保存したときは、イベントが Spine 標準の形に戻っている
                    // (.json が変わっていないときも起きるため、.controller を見て直す。FixSpineFormatAnimationEvents を参照)
                    if (path.EndsWith(".controller") == true
                        && ContainsNonAWAnimationEvents(path) == true)
                    {
                        FixSpineFormatAnimationEvents(path, targetList);
                        continue;
                    }

                    // 新規インポートかチェック
                    if (path.EndsWith(".asset") == true
                        && AssetDatabase.GetMainAssetTypeAtPath(path) == typeof(SkeletonDataAsset)
                        // SpineExtraDataファイルが存在する場合は新規とみなさない
                        && SpineUtilityEditor.IsSpineExtraDataExists(path) == false)
                    {
                        targetList.Add(new AssetInfo(path, false));
                        Debug.Log($"[SpineAssetPostprocessor] Imported Spine SkeletonDataAsset(.asset): {path}");
                        continue;
                    }

                    /* エクスポートしたときSpineの.jsonに日付時間を付与するようにしたので必要なくなった
                    // extra_data.jsonのみ更新された場合の検知
                    if (path.EndsWith(SpineUtilityEditor.ExtraDataJsonFileName) == true)
                    {
                        // FIXME: 同フォルダ内のSkeletonDataAssetを探す必要がある
                        // 検知用に一旦そのままパスを入れる
                        extraJsonList.Add(path);

                        // SkeletonDataAssetが更新されたことにするためこちらのパスをAddする
                        // string skeletonDataPath = SpineUtilityEditor.GetSkeletonDataPath(path);
                        // targetList.Add(new AssetInfo(skeletonDataPath, SpineUtilityEditor.IsSpineExtraDataExists(skeletonDataPath)));
                        // Debug.Log($"[SpineAssetPostprocessor] Imported Spine ExtraData JSON: {skeletonDataPath}");
                        continue;
                    }
                    */
                }// foreach

                /*
                // extra_data.jsonのみ更新された場合の検知
                if (targetList.Count == 0 && extraJsonList.Count > 0)
                {
                    foreach (var extraJsonPath in extraJsonList)
                    {
                        Debug.LogError($"[SpineAssetPostprocessor] extra_data.jsonのみ変更した場合、更新インポートされないので.spineファイルに何かしら変更を加えて更新が検知されるようにしてもう一度インポートを行なってください。 Path: {extraJsonPath}");
                    }
                }
                */
            }
            finally
            {
                if (targetList.Count > 0)
                {
                    OnDelayCall(targetList);
                }
            }

        }

        // AnimationEvent を受け取るメソッドの名前(AW の形。Spine のイベント名は stringParameter に入れる)
        const string AnimationEventFunctionName = "OnSpineEvent";

        // AW の形でない AnimationEvent(functionName が OnSpineEvent でないもの)
        // Spine 標準の形は functionName にイベント名、data(stringParameter)に "SpineEvent" か String の値が入る
        static readonly Regex NonAWAnimationEventRegex = new(
            $@"^\s+functionName: (?!{AnimationEventFunctionName}\s*$)", RegexOptions.Multiline);

        // .controller に AW の形でない AnimationEvent があるか(ファイルの文字列で調べる。.controller の取り込みのたびに呼ぶので、アセットを読まずに絞る)
        static bool ContainsNonAWAnimationEvents(string controllerPath)
        {
            if (File.Exists(controllerPath) == false) return false;
            return NonAWAnimationEventRegex.IsMatch(File.ReadAllText(controllerPath));
        }

        // コントローラーに、Spine 標準の形の AnimationEvent(functionName が Spine のイベント名のもの)があるか
        // 手で足したイベントなど、Spine のイベントでないものだけなら false
        static bool HasSpineFormatAnimationEvents(RuntimeAnimatorController controller, SkeletonData skeletonData)
        {
            // Spine は設定(mecanimEventIncludeFolderName)により、フォルダ名の "/" を除いた名前か、フォルダ名を除いた名前を functionName にする
            var spineEventNames = new HashSet<string>();
            foreach (var eventData in skeletonData.Events)
            {
                spineEventNames.Add(eventData.Name.Replace("/", ""));
                spineEventNames.Add(eventData.Name.Substring(eventData.Name.LastIndexOf('/') + 1));
            }

            foreach (var clip in AssetDatabase.LoadAllAssetsAtPath(AssetDatabase.GetAssetPath(controller)).OfType<AnimationClip>())
            {
                foreach (var animationEvent in AnimationUtility.GetAnimationEvents(clip))
                {
                    if (animationEvent.functionName != AnimationEventFunctionName
                        && spineEventNames.Contains(animationEvent.functionName))
                    {
                        return true;
                    }
                }
            }
            return false;
        }

        // Spine 標準の形に戻った .controller のイベントを、すぐに AW の形に直す
        //
        // MEMO: Spine は SkeletonData を読み直すとき、ハッシュ(EditorPrefs に保存)が前回と違えば AnimationClip を作り直し、
        //       イベントを Spine 標準の形で保存する(AssetUtility.ReloadSkeletonData → SkeletonBaker.UpdateMecanimClips)。
        //       .json が変わったときだけでなく、atlas・画像だけを取り込み直したときも読み直す。
        //       EditorPrefs はマシン内のプロジェクト(worktree)で共有されるため、別の worktree で違う版の .json を取り込むとハッシュが食い違う。
        //       ほかに、新規のアクターでコントローラーを作るとき(SkeletonMecanim の作成)や、SkeletonDataAsset のインスペクターのボタンでも作り直す。
        //       .json を見るだけではこれらを拾えないので、作り直した .controller が保存されたときに直す。
        // MEMO: 取り込みの処理待ち(ProcessPendingAssetsAsync)はスクリプトのコンパイル・ドメインリロードの後まで待つので、
        //       そちらだけで直すと、その間 Spine 標準の形のファイルが残る。ここではその場で直す(Spine のイベントの検証はしない)
        static void FixSpineFormatAnimationEvents(string controllerPath, List<AssetInfo> targetList)
        {
            // Spine の SkeletonDataAsset のコントローラーでなければ何もしない
            string? skeletonDataPath = FindSkeletonDataPathByController(controllerPath);
            if (skeletonDataPath == null) return;

            var skeletonDataAsset = AssetDatabase.LoadAssetAtPath<SkeletonDataAsset>(skeletonDataPath);
            var controller = skeletonDataAsset != null ? skeletonDataAsset.controller : null;
            var skeletonData = controller != null && AssetDatabase.GetAssetPath(controller) == controllerPath
                ? skeletonDataAsset!.GetSkeletonData(true)
                : null;

            // その場で直せなければ(エディタの起動直後などで AssetDatabase から読めないとき)、取り込みの処理待ちに積んで後で直す
            if (controller == null || skeletonData == null)
            {
                if (targetList.Exists(t => t.Path == skeletonDataPath) == false
                    && LoadPendingList().Exists(t => t.Path == skeletonDataPath) == false)
                {
                    targetList.Add(new AssetInfo(skeletonDataPath, IsUpdateImport(skeletonDataPath)));
                    Debug.Log($"[SpineAssetPostprocessor] AW の形でない AnimationEvent があるので、取り込みの処理で直します: {skeletonDataPath}");
                }
                return;
            }

            // 手で足したイベントなど、Spine のイベントでないものしか無ければ何もしない
            // MEMO: Spine 標準の形が 1 つでもあれば、.json の取り込みと同じく、手で足したイベントも含めて作り直す
            if (HasSpineFormatAnimationEvents(controller, skeletonData) == false) return;

            // MEMO: 書き換えたクリップが無ければ保存しない(保存すると .controller の取り込みが走り、ここが繰り返されるため)
            // MEMO: .json の取り込みでも、Spine がクリップを作り直すので、ふつうに通る
            if (ConvertAnimationEvents(skeletonDataAsset!, null, out int changedClipCount) == true && changedClipCount > 0)
            {
                AssetDatabase.SaveAssetIfDirty(controller);
                Debug.Log($"[SpineAssetPostprocessor] Spine が作り直した AnimationEvent を AW の形にしました({changedClipCount} クリップ): {controllerPath}", controller);
            }
        }

        // 同じフォルダから、このコントローラーを使っている SkeletonDataAsset のパスを探す(無ければ null)
        // AssetDatabase から読めないときでも探せるよう、.asset ファイルの文字列で調べる
        // (SkeletonDataAsset の controller・skeletonJSON フィールド。Spine の取り込みは SkeletonDataAsset を .json と同じフォルダに作る)
        static string? FindSkeletonDataPathByController(string controllerPath)
        {
            string guid = AssetDatabase.AssetPathToGUID(controllerPath);
            string? dir = Path.GetDirectoryName(controllerPath);
            if (string.IsNullOrEmpty(guid) || string.IsNullOrEmpty(dir)) return null;

            var controllerRegex = new Regex($@"^\s*controller: \{{fileID: \d+, guid: {guid},", RegexOptions.Multiline);
            foreach (string file in Directory.GetFiles(dir, "*.asset"))
            {
                string text = File.ReadAllText(file);
                if (text.Contains("skeletonJSON:") && controllerRegex.IsMatch(text))
                {
                    return file.Replace('\\', '/');
                }
            }
            return null;
        }

        static void OnDelayCall(List<AssetInfo> targetList)
        {
            AddPendingList(targetList);

            // Play Mode中・突入中は始めず、Edit Modeに戻ってから OnPlayModeStateChanged で始める
            if (EditorApplication.isPlayingOrWillChangePlaymode) return;

            ProcessPendingAssetsAsync().Forget();
        }

        // ドメインリロードやエディタの終了で中断したインポートキューを再開する
        // (初回起動時の一括インポートや処理中の再コンパイルでドメインリロードが起きると、
        //  実行中のUniTaskが消滅して残りのアセットが未変換のまま残るため)
        [InitializeOnLoadMethod]
        static void ResumePendingAssets()
        {
            // 保存先はプロセス間で共有されるため、インポートワーカーやCI(どちらもバッチモード)では再開しない
            if (Application.isBatchMode) return;

            if (LoadPendingList().Count == 0) return;

            // UniTaskのエディタループ初期化より先に呼ばれる可能性があるためdelayCallで遅らせる
            EditorApplication.delayCall += () =>
            {
                // Play Mode中・突入中は再開せず、Edit Modeに戻ってから OnPlayModeStateChanged で再開する
                // (Play Mode終了時はドメインリロードが起きないため、ここで待たないと次のリロードまで再開されない)
                if (EditorApplication.isPlayingOrWillChangePlaymode) return;

                ResumePendingAssetsCore();
            };
        }

        // Edit Mode に戻ったら、処理待ちの取り込みを始める(Play 中に積まれた分と、Play の切り替えで中断された分)
        // MEMO: UniTask は Play の切り替え(EnteredEditMode・ExitingEditMode)で、待っている処理を捨てる(PlayerLoopHelper)。
        //       Play に入るときはドメインリロードで作り直されるが、Play を止めたときはリロードが無いので、
        //       処理中フラグ(reImportGard)が立ったまま残り、次のドメインリロードまで取り込みが進まなくなる
        [InitializeOnLoadMethod]
        static void RegisterPlayModeStateChanged()
        {
            // 保存先はプロセス間で共有されるため、バッチモードでは再開しない(ResumePendingAssets と同じ)
            if (Application.isBatchMode) return;

            EditorApplication.playModeStateChanged -= OnPlayModeStateChanged;
            EditorApplication.playModeStateChanged += OnPlayModeStateChanged;
        }

        static void OnPlayModeStateChanged(PlayModeStateChange state)
        {
            if (state != PlayModeStateChange.EnteredEditMode) return;

            // ここで処理中なら、その処理は UniTask に捨てられる
            // MEMO: フラグを下ろすのは delayCall の中(UniTask が捨て終わった後)にする。ここで下ろすと、UniTask のハンドラーが
            //       捨てる前に 1 回だけ動かす処理(PlayerLoopRunner.Run)で、待っていた別の処理がフラグを立ててから捨てられることがある
            bool wasProcessing = reImportGard != 0;
            int generation = processingGeneration;

            // UniTask が待っている処理を捨てた後に始めるよう、delayCall で遅らせる
            EditorApplication.delayCall += () =>
            {
                // 下ろすのは、切り替えのときに処理中で、そのあと誰も下ろしていないときだけ
                // (フラグが立っている間は新しい処理は始まらないので、残っているフラグは捨てられた処理のもの)
                if (wasProcessing && reImportGard != 0 && generation == processingGeneration)
                {
                    Debug.LogWarning("[SpineAssetPostprocessor] Play の切り替えで中断された Spine の取り込みを、やり直します");
                    reImportGard = 0;
                    ++processingGeneration;
                    EditorUtility.ClearProgressBar();
                }

                ResumePendingAssetsCore();
            };
        }

        static void ResumePendingAssetsCore()
        {
            var pendingList = LoadPendingList();

            // 前回の起動から持ち越した分は、ブランチの切り替えなどでアセットが消えていることがある
            pendingList.RemoveAll(t => File.Exists(t.Path) == false);
            SavePendingList(pendingList);
            if (pendingList.Count == 0) return;

            Debug.Log($"[SpineAssetPostprocessor] 中断されたSpineインポートを再開: {pendingList.Count} 件");
            ProcessPendingAssetsAsync().Forget();
        }

        static List<AssetInfo> LoadPendingList()
        {
            if (File.Exists(PendingListFilePath) == false) return new List<AssetInfo>();

            try
            {
                var pendingList = JsonUtility.FromJson<PendingList>(File.ReadAllText(PendingListFilePath));
                return pendingList?.Items ?? new List<AssetInfo>();
            }
            catch (Exception e)
            {
                // 壊れた保存データで例外が出続けないよう、読めなければ破棄する
                Debug.LogError($"[SpineAssetPostprocessor] 処理待ちリストの読み込みに失敗したため破棄します: {e.Message}");
                File.Delete(PendingListFilePath);
                return new List<AssetInfo>();
            }
        }

        static void SavePendingList(List<AssetInfo> list)
        {
            if (list.Count == 0)
            {
                File.Delete(PendingListFilePath);
                return;
            }
            File.WriteAllText(PendingListFilePath, JsonUtility.ToJson(new PendingList() { Items = list }));
        }

        // 処理待ちリストへ追加して保存
        static void AddPendingList(List<AssetInfo> targetList)
        {
            var pendingList = LoadPendingList();
            pendingList.AddRange(targetList);
            SavePendingList(pendingList);
        }

        static async UniTask ProcessPendingAssetsAsync()
        {
            // EditorUtility.DisplayProgressBar("Spine", "Importing files...", 0f);

            await EUtility.WaitForEditor();

            // コンパイル・インポート中はアセットのロードに失敗することがあるため待機
            while (EditorApplication.isCompiling || EditorApplication.isUpdating)
            {
                await UniTask.Yield();
            }

            // 前のForget処理が完了するまでビジーループで待機
            while (reImportGard != 0)
            {
                await UniTask.Yield();
            }
            reImportGard++;
            int generation = processingGeneration;


            try
            {
                int processedCount = 0;
                var attemptCounts = new Dictionary<string, int>();
                while (true)
                {
                    // 実行中に追加された分も含めて、毎回保存先から取り直す
                    var pendingList = LoadPendingList();
                    if (pendingList.Count == 0) break;

                    // Play に入る・Play 中は、残りを Edit Mode に戻ってから続ける(OnPlayModeStateChanged)
                    if (EditorApplication.isPlayingOrWillChangePlaymode) break;

                    var assetInfo = pendingList[0];

                    // 処理中の再インポートで同じアセットが積み直され続けた場合の安全弁
                    int attempts = attemptCounts.TryGetValue(assetInfo.Path, out var count) ? count + 1 : 1;
                    attemptCounts[assetInfo.Path] = attempts;
                    if (attempts > 3)
                    {
                        Debug.LogError($"[SpineAssetPostprocessor] 同じアセットが繰り返し積まれるため処理を打ち切ります: {assetInfo.Path}");
                        pendingList.RemoveAll(t => t.Path == assetInfo.Path);
                        SavePendingList(pendingList);
                        continue;
                    }

                    float progress = (float)processedCount / (processedCount + pendingList.Count);
                    EditorUtility.DisplayProgressBar("Spine", $"Importing files...\n{assetInfo.Path}", progress);

                    // 1件の失敗でバッチの残りを取りこぼさないよう、アセット単位で例外を握って次へ進む
                    // (Spine側のクリップ再生成だけが走り、イベントがSpine標準形式のまま残るのを防ぐ)
                    try
                    {
                        await Process(assetInfo);
                    }
                    catch (Exception e)
                    {
                        // エラーフラグは Process() 側で管理する(コア処理が完了していれば解除済み)
                        var context = AssetDatabase.LoadAssetAtPath<UnityEngine.Object>(assetInfo.Path);
                        Debug.LogError($"[SpineAssetPostprocessor] Import failed: {assetInfo.Path}", context);
                        Debug.LogException(e, context);
                    }

                    // 処理済み(失敗含む)の1件を除去して保存
                    // (途中でドメインリロードやエディタの終了が起きた場合は、残りが ResumePendingAssets() から再開される)
                    pendingList = LoadPendingList();
                    int index = pendingList.FindIndex(t => t.Path == assetInfo.Path);
                    if (index >= 0) pendingList.RemoveAt(index);
                    SavePendingList(pendingList);

                    processedCount++;
                }
            }
            finally
            {
                AssetDatabase.SaveAssets();

                // Play の切り替えでやり直したあと(OnPlayModeStateChanged)に、捨てられたはずの処理が戻ってきても、フラグを下げすぎない
                if (generation == processingGeneration) reImportGard--;

                // 必ずプログレスバーをクリア
                EditorUtility.ClearProgressBar();

                Debug.Log("[SpineAssetPostprocessor] Spineのインポート処理が終了しました");
            }
        }

        static bool ErrorCheck(AssetInfo assetInfo)
        {
            var skeletonDataAsset = AssetDatabase.LoadAssetAtPath<SkeletonDataAsset>(assetInfo.Path);
            if (skeletonDataAsset == null) return false;

            var ret = skeletonDataAsset.GetSkeletonData(false);
            if (ret == null)
            {
                // Debug.LogError($"[SpineAssetPostprocessor] Failed to get SkeletonData for path: {assetInfo.Path}");
                return false;
            }

            return true;
        }

        static async UniTask Process(AssetInfo assetInfo)
        {
            // 追加情報用ScriptableObjectの作成・取得と内容クリア
            SpineExtraDataScriptableObject spineExtraData = CreateSpineExtraDataAsset(assetInfo.Path, out bool isCreated);

            // コア処理(クリップ再生成・イベント変換・Folder収集)が終わるまではエラー扱いにしておく
            // 途中で例外が出た場合はこの状態のまま保存され、実行時に SetupForExtraData が検知する
            spineExtraData.IsImportError = true;
            EditorUtility.SetDirty(spineExtraData);

            // エラーや警告が出ていないかチェック
            if (ErrorCheck(assetInfo) == false)
            {
                AssetDatabase.SaveAssets();
                Debug.LogError($"[SpineAssetPostprocessor] Import error. {assetInfo.Path}");
                return;
            }

            // Spineデータに変更があった場合にAnimationClipを再生成する(確実にするため)
            SpineUtilityEditor.GenerateMecanimAnimationClip(assetInfo.Path);
            await EUtility.WaitForEditor();

            // Debug.Log($"[SpineAssetPostprocessor] Processing Spine Asset: {path}");
            var skeletonDataAsset = AssetDatabase.LoadAssetAtPath<SkeletonDataAsset>(assetInfo.Path);
            if (skeletonDataAsset == null) return;

            // AnimationController が存在する場合
            // MEMO: 通常のインポートだけではcontrollerは自動生成されない
            if (skeletonDataAsset.controller != null)
            {
                SpineUtilityEditor.PreSetupAnimatorController(skeletonDataAsset);
            }

            ProcessFolders(skeletonDataAsset, spineExtraData);
            ValidateFolderBoxes(skeletonDataAsset, assetInfo.Path);

            // extra_data.json の当たり判定の追加情報(HurtBox の部位・攻撃の対応表)
            // FIXME: 使っていないのでコメントアウトした(SpineHitAreaImporter)。AttackData の形が決まったら戻す
            // SpineHitAreaImporter.Import(assetInfo.Path, spineExtraData);

            // SpineイベントのInt/Float/Stringすべてをインポート
            // MEMO: コントローラーがまだ無いとき(新規)は何もしない。コールバックの後でもう一度呼ぶ
            bool hasController = skeletonDataAsset.controller != null;
            ImportAllSpineEventParameters(skeletonDataAsset, spineExtraData);

            // ここまで成功すればゲームから使える状態なのでエラーを解除する
            // プロジェクト側コールバックの失敗はログに出すだけで、エラーフラグには反映しない
            // (例: Enemy 専用の処理が Enemy 以外のアセットで失敗しても、そのアセットが実行時に使えなくなるのを防ぐ)
            spineExtraData.IsImportError = false;
            EditorUtility.SetDirty(spineExtraData);

            // コールバックの前に保存しておく
            // MEMO: ここまでの内容(ProcessFolders のアタッチメントなど)はメモリ上だけにある。コールバックの中でプレハブなどを保存すると、
            //       Unity が SpineExtraData を取り込み直してディスクの内容(新規なら CreateAsset した直後の空の状態)に戻すことがあり、
            //       コールバックの後のイベントの変換(ImportAllSpineEventParameters)が BoneFollower の例外で止まって、
            //       .controller のイベントが Spine 標準の形のまま残っていた(同じフォルダ名で新規の取り込みを繰り返すと 1 回おきに起きた)
            AssetDatabase.SaveAssetIfDirty(spineExtraData);

            // コールバック
            try
            {
                if (UnitySpineSettings.Instance.ImportCallback != null)
                {
                    // 更新時
                    if (assetInfo.IsUpdate == true)
                    {
                        await UnitySpineSettings.Instance.ImportCallback.OnUpdateImported(assetInfo.Path, skeletonDataAsset, spineExtraData);
                    }
                    // 新規作成時
                    else
                    {
                        await UnitySpineSettings.Instance.ImportCallback.OnNewImported(assetInfo.Path, skeletonDataAsset, spineExtraData);
                    }

                    // コールバック中のawaitで保留中のインポートが走ると、SetDirty済みの状態が先に書き出されて
                    // dirtyフラグが消え、コールバックによる変更(DefaultApplyRootMotion等)が保存されないことがあるため、
                    // コールバック後に改めてSetDirtyする
                    EditorUtility.SetDirty(spineExtraData);
                }
            }
            finally
            {
                // コールバックの中でコントローラーが作られた(新規のアクターで SkeletonMecanim を作ると、Spine がコントローラーを作る)ときは、
                // イベントが Spine 標準の形なので、ここで AW の形にする
                // (コールバックが途中で例外を出しても、コントローラーができていれば直す。イベントの検証で例外が出たら、エラーのまま保存されるようにする)
                if (hasController == false && skeletonDataAsset.controller != null)
                {
                    spineExtraData.IsImportError = true;
                    EditorUtility.SetDirty(spineExtraData);
                    ImportAllSpineEventParameters(skeletonDataAsset, spineExtraData);
                    spineExtraData.IsImportError = false;
                    EditorUtility.SetDirty(spineExtraData);
                }
            }

            AssetDatabase.SaveAssets();

            await EUtility.WaitForEditor();
        }

        // 追加情報用ScriptableObjectの作成・取得と内容クリア
        // isCreated: 新規作成された場合true
        static SpineExtraDataScriptableObject CreateSpineExtraDataAsset(string skeletonDataAssetPath, out bool isCreated)
        {
            string extraDataPath = SpineUtilityEditor.GetSpineExtraDataPath(skeletonDataAssetPath);
            SpineExtraDataScriptableObject ret = null!;

            if (File.Exists(extraDataPath) == true)
            {
                ret = AssetDatabase.LoadAssetAtPath<SpineExtraDataScriptableObject>(extraDataPath);
                isCreated = false;
            }
            else
            {
                ret = ScriptableObject.CreateInstance<SpineExtraDataScriptableObject>();
                AssetDatabase.CreateAsset(ret, extraDataPath);
                // AssetDatabase.SaveAssets();
                isCreated = true;
            }

            if (ret == null) throw new System.Exception($"Failed to create or load SpineExtraData at path: {extraDataPath}");
            ret.Clear();
            Debug.Log($"[SpineAssetPostprocessor] Created/Loaded SpineExtraData: {extraDataPath}");

            return ret;
        }

        /// <summary>
        /// SpineイベントのInt/Float/Stringすべてのパラメータを
        /// AnimationClipのAnimationEventに反映する
        /// </summary>
        private static void ImportAllSpineEventParameters(SkeletonDataAsset sda, SpineExtraDataScriptableObject spineExtraData)
        {
            ConvertAnimationEvents(sda, spineExtraData, out _);
        }

        /// <summary>
        /// AnimationClip の AnimationEvent を、Spine のイベントから AW の形で作り直す
        /// spineExtraData が null のときは、イベントの検証(BoneFollower・PointFollower の有無)をしない
        /// </summary>
        /// <param name="changedClipCount">イベントを書き換えた AnimationClip の数(書き換えたクリップとコントローラーは SetDirty 済み)</param>
        /// <returns>作り直せたら true(コントローラーか SkeletonData が無ければ false)</returns>
        private static bool ConvertAnimationEvents(SkeletonDataAsset sda, SpineExtraDataScriptableObject? spineExtraData, out int changedClipCount)
        {
            changedClipCount = 0;
            if (sda == null || sda.controller == null) return false;

            var animatorController = sda.controller as UnityEditor.Animations.AnimatorController;
            if (animatorController == null) return false;

            // SkeletonDataからSpineアニメーションとイベントデータを取得
            var skeletonData = sda.GetSkeletonData(true);
            if (skeletonData == null) return false;

            // controllerAsset配下の全AnimationClipを取得
            var asset = AssetDatabase.LoadAllAssetsAtPath(AssetDatabase.GetAssetPath(animatorController));
            AnimationClip[] clips = System.Array.FindAll(asset, obj => obj is AnimationClip).Cast<AnimationClip>().ToArray();

            foreach (var clip in clips)
            {
                // Spineアニメーションを名前で検索
                var spineAnim = skeletonData.Animations.Items.FirstOrDefault(a => a.Name == clip.name);
                if (spineAnim == null) continue;

                // 既存のイベントを取得
                // var existingEvents = AnimationUtility.GetAnimationEvents(clip);
                var newEvents = new List<AnimationEvent>();

                // SpineアニメーションのタイムラインからEventTimelineを探索
                foreach (var timeline in spineAnim.Timelines)
                {
                    if (timeline is EventTimeline eventTimeline)
                    {
                        // EventTimelineから全イベントを取得
                        for (int i = 0; i < eventTimeline.Events.Length; i++)
                        {
                            Spine.Event spineEvent = eventTimeline.Events[i];
                            float time = eventTimeline.Frames[i];

                            // 新しいAnimationEventを作成
                            var animEvent = new AnimationEvent
                            {
                                time = time,

                                // MonoBehaviour に同名のメソッドを実装してイベントを受け取る仕様のため、
                                // 共通の受信メソッド名を使い stringParameter にイベント名を入れています
                                functionName = AnimationEventFunctionName,

                                // Spineイベントの全パラメータを設定
                                intParameter = spineEvent.Int,
                                floatParameter = spineEvent.Float,
                                // stringParameter = $"{spineEvent.Data.Name}[{spineEvent.String}]",

                                // 受診先なくてもよいに設定
                                messageOptions = SendMessageOptions.DontRequireReceiver
                            };

                            if (string.IsNullOrEmpty(spineEvent.Data.AudioPath) == false)
                            {
                                // AudioPathが設定されている場合は優先的に設定
                                // animEvent.stringParameter = spineEvent.Data.AudioPath;
                                animEvent.stringParameter = AWCoreAnimationEvents.Audio.ToString();

                                var filename = Path.GetFileNameWithoutExtension(spineEvent.Data.AudioPath);
                                try
                                {
                                    animEvent.intParameter = int.Parse(filename.AsSpan(0, 4));
                                }
                                catch (Exception)
                                {
                                    D.LogError($"[SpineEventImporter] Failed from AudioPath: {spineEvent.Data.AudioPath}");
                                }

                                // MEMO: ボリュームとバランスのパラメータにまだ非対応
                            }
                            // Stringパラメータが空の場合は追加情報なしと判断
                            else if (string.IsNullOrEmpty(spineEvent.String))
                            {
                                // "イベント名"
                                // MEMO: タイムラインでキーを打っていないイベントは除かれるようです

                                // SpineEvent名をAnimationEventのStringパラメータにする
                                string eventName = spineEvent.Data.Name;
                                // その場で直すとき(spineExtraData が null)は、同じ取り込みで何度も出るので出さない
                                if (spineExtraData != null) Debug.Log($"SpineEvent Name: {eventName}");

                                // 特殊記号の処理(spineExtraData が無ければ検証しない)
                                if (spineExtraData != null && eventName.IndexOf('+') >= 0)
                                {
                                    // spineExtraData.AddAttachment(
                                    //     UnitySpineSettings.Instance.EffectBoneFollower, SpineNodeType.Bone, eventName, alertAlreadyExist: false);
                                    if (spineExtraData.GetAttachment(UnitySpineSettings.Instance.EffectBoneFollower, eventName) == null)
                                    {
                                        throw new Exception($"SpineExtraData does not contain attachment for BoneFollower: {eventName}");
                                    }
                                }
                                else if (spineExtraData != null && eventName.IndexOf('*') >= 0)
                                {
                                    // spineExtraData.AddAttachment(
                                    //     UnitySpineSettings.Instance.EffectPointFollower, SpineNodeType.Bone, eventName, alertAlreadyExist: false);
                                    if (spineExtraData.GetAttachment(UnitySpineSettings.Instance.EffectPointFollower, eventName) == null)
                                    {
                                        throw new Exception($"SpineExtraData does not contain attachment for PointFollower: {eventName}");
                                    }
                                }

                                animEvent.stringParameter = eventName;
                            }
                            // Stringパラメータがある場合
                            else
                            {
                                // "イベント名[文字列パラメータ]"
                                animEvent.stringParameter = $"{spineEvent.Data.Name}[{spineEvent.String}]";
                            }

                            newEvents.Add(animEvent);
                        }
                    }
                }

                // イベントを更新（イベントが0件になった場合もクリアするため、今のイベントと違えば0件でも呼ぶ）
                // 変わっていなければ書き換えない(保存し直すと .controller の取り込みが走り、FixSpineFormatAnimationEvents が繰り返されるため)
                var newEventArray = newEvents.ToArray();
                if (EqualsAnimationEvents(AnimationUtility.GetAnimationEvents(clip), newEventArray)) continue;

                AnimationUtility.SetAnimationEvents(clip, newEventArray);
                EditorUtility.SetDirty(clip);
                ++changedClipCount;
                // Debug.Log($"[SpineEventImporter] Updated {newEvents.Count} events for {clip.name}");
            }

            // AnimationClipはcontrollerファイルのサブアセットのため、
            // clipだけでなく親のanimatorControllerもSetDirtyしないと.controllerファイルが保存されない
            if (changedClipCount > 0)
            {
                EditorUtility.SetDirty(animatorController);
            }

            // AssetDatabase.SaveAssets();
            return true;
        }

        // 並び順によらず同じイベントか
        // MEMO: 保存したイベントは時間の順に並び直されるので、同じ時間のイベントは作った順と違うことがある
        static bool EqualsAnimationEvents(AnimationEvent[] lhs, AnimationEvent[] rhs)
        {
            if (lhs.Length != rhs.Length) return false;

            static AnimationEvent[] Sort(AnimationEvent[] events) => events
                .OrderBy(e => e.time)
                .ThenBy(e => e.functionName, StringComparer.Ordinal)
                .ThenBy(e => e.stringParameter, StringComparer.Ordinal)
                .ThenBy(e => e.intParameter)
                .ThenBy(e => e.floatParameter)
                .ToArray();
            var a = Sort(lhs);
            var b = Sort(rhs);

            for (int i = 0; i < a.Length; i++)
            {
                if (a[i].time != b[i].time
                    || a[i].functionName != b[i].functionName
                    || a[i].stringParameter != b[i].stringParameter
                    || a[i].intParameter != b[i].intParameter
                    || a[i].floatParameter != b[i].floatParameter
                    || a[i].objectReferenceParameter != b[i].objectReferenceParameter
                    || a[i].messageOptions != b[i].messageOptions)
                {
                    return false;
                }
            }
            return true;
        }

        private static void ProcessFolders(SkeletonDataAsset sda, SpineExtraDataScriptableObject spineExtraData)
        {
            var skeletonData = sda.GetSkeletonData(true);
            if (skeletonData == null) return;

            foreach (var folderSetting in UnitySpineSettings.Instance.FolderSettings)
            {
                // ボーンを使用しないといけないのは BoundingBoxFollower 以外のタイプ
                // if (folderSetting.FollowerType != UnitySpineSettings.FollowerType.BoundingBoxFollower)
                {
                    var boneDataList = SpineUtilityEditor.GetBonesUnderBone(skeletonData, folderSetting.FolderName, depth: 1);
                    foreach (var boneData in boneDataList)
                    {
                        spineExtraData.AddAttachment(folderSetting.FolderName, SpineNodeType.Bone, boneData.Name);
                    }
                }

                // スロットを使用できるのは BoundingBoxFollower タイプのみ
                // if (folderSetting.FollowerType == UnitySpineSettings.FollowerType.BoundingBoxFollower)
                {
                    var slotDataList = SpineUtilityEditor.GetSlotsUnderBone(skeletonData, folderSetting.FolderName, depth: 1);
                    foreach (var slotData in slotDataList)
                    {
                        spineExtraData.AddAttachment(folderSetting.FolderName, SpineNodeType.Slot, slotData.Name);
                    }
                }

            }// foreach folderSetting
        }

        // 判定の箱の目印の画像を、ボーンの真ん中からずらしてよい量(Unity の単位。SkeletonData のスケール 0.01 で 0.5 ピクセル)
        const float FolderBoxOffsetTolerance = 0.005f;

        // 3D の判定の箱(BoundingBox3DFollower)の目印の画像が、ボーンの真ん中にあるか確かめる。ずれていればエラーログを出す
        // MEMO: 3D の判定の箱は、左右反転してもワールドのスケールを正に保つ(AWKeepPositiveScale)。
        //       画像をボーンから左右にずらしたり回したりすると、反転したときに判定がずれる(左右逆にならない)。上下のずれは問題ない
        // MEMO: ゲームでは使えるので、IsImportError にはしない
        // See also: Documentation~/Spine/Folder機能.md の BoundingBox3DFollower
        public static int ValidateFolderBoxes(SkeletonDataAsset sda, string path)
        {
            var skeletonData = sda.GetSkeletonData(true);
            if (skeletonData == null) return 0;

            var context = AssetDatabase.LoadAssetAtPath<UnityEngine.Object>(path);
            int errorCount = 0;
            foreach (var folderSetting in UnitySpineSettings.Instance.FolderSettings)
            {
                if (folderSetting.FollowerType != UnitySpineSettings.FollowerType.BoundingBox3DFollower
                    && folderSetting.FollowerType != UnitySpineSettings.FollowerType.BoundingBox3DFollowerIsTrigger)
                {
                    continue;
                }

                foreach (var boneData in SpineUtilityEditor.GetBonesUnderBone(skeletonData, folderSetting.FolderName, depth: 1))
                {
                    // MEMO: 箱はボーンと同じ名前のスロットの画像(BoneSlotFollower)
                    var slotData = skeletonData.FindSlot(boneData.Name);
                    if (slotData == null) continue;

                    foreach (var skin in skeletonData.Skins)
                    {
                        foreach (var entry in skin.Attachments)
                        {
                            if (entry.SlotIndex != slotData.Index || entry.Attachment is RegionAttachment region == false) continue;
                            if (Mathf.Abs(region.X) <= FolderBoxOffsetTolerance && Mathf.Abs(region.Rotation) <= FolderBoxOffsetTolerance) continue;

                            ++errorCount;
                            Debug.LogError($"[SpineAssetPostprocessor] 判定の箱の画像がボーンの真ん中にありません(左右反転すると判定がずれます)。"
                                + $"画像は動かさず・回さず、ボーンのほうを動かしてください: folder={folderSetting.FolderName} slot={slotData.Name} "
                                + $"skin={skin.Name} attachment={entry.Name} x={region.X} rotation={region.Rotation} path={path}", context);
                        }
                    }
                }
            }
            return errorCount;
        }
    }
}
#nullable restore