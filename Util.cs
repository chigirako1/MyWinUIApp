using System.Runtime.CompilerServices;
using Microsoft.VisualBasic.FileIO;

namespace MyWinUIApp
{
    public class FileUtil
    {
        public static bool DeleteFile(string path)
        {
           
            FileSystem.DeleteFile(
                path,
                UIOption.OnlyErrorDialogs,       // 確認ダイアログを出さない（エラーのみ表示）
                RecycleOption.SendToRecycleBin   // ゴミ箱に移動
            );     
            return true;   
        }
    }

    public class Log
    {
        
        public static void trc(string s,
            [CallerMemberName] string memberName = "",
            [CallerFilePath] string filePath = "",
            [CallerLineNumber] int lineNumber = -1)
        {
            //Console.WriteLine(s);
            //System.Diagnostics.Debug.WriteLine($"[TRC] {memberName}:{s}");
            var msg = ($"[TRC] {memberName}:{s}");
            Console.Error.WriteLine(msg);
            System.Diagnostics.Debug.WriteLine(msg);
        }
    }
}