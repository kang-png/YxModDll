using System.IO;
using System.Threading;
internal static class BridgeGameFixture
{
    public static void Main()
    {
        File.WriteAllText("game-started.flag", "ready");
        while (!File.Exists("game-quit.flag")) Thread.Sleep(50);
    }
}
