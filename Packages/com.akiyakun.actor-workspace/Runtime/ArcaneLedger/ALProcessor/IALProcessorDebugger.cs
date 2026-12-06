#nullable enable

namespace ActorWorkspace.ArcaneLedger
{
    // Processor のデバッグ用の口(デバッグページ・頭上の表示などが、Processor の中の値や、当たったときの計算の途中の値を知るためのもの)
    // ゲーム側のデバッグ用のコード(開発ビルドだけにあるアセンブリなど)が作って、Processor に渡す(DefaultALProcessor.SetDebugger)
    // ゲームごとの値(ひるみ・スタンなど)を知らせたいときは、このインターフェースを広げて、DefaultALProcessor を継承した側から呼ぶ
    // MEMO: ゲーム本体(Processor)からはデバッグ用のアセンブリを参照できないので、インターフェースだけをこちらに置く
    public interface IALProcessorDebugger
    {
        // Processor に渡されたとき
        public void OnAttached(IALProcessor processor);
        // Processor から外されたとき(別のものを渡したとき・Processor を破棄したとき)
        public void OnDetached();
    }
}
#nullable restore
