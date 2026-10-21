// Real Unity test transport. All requests stay on loopback; production source
// roots are replaced only in the temporary smoke-test process.
using System;
using System.Collections;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Reflection;
using System.Text;
using System.Threading;
using UnityEngine;
using TMPro;

internal static class RuntimeDownloadProbe
{
    private const BindingFlags All = BindingFlags.Static | BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
    private static TcpListener listener;
    private static readonly ManualResetEvent ready = new ManualResetEvent(false);
    private static Type runtime;
    private static object descriptor;
    private static byte[] payload;
    private static int requests;
    internal static bool Active;
    internal static void Setup(string game, string output, Assembly product)
    {
        Active = File.Exists(Path.Combine(output, "runtime-download-test.flag"));
        if (!Active) return;
        runtime = product.GetType("YxModDll.Mod.RuntimeComponents", true);
        descriptor = runtime.GetMethod("EmojiFile", All).Invoke(null, null);
        string relative = (string)descriptor.GetType().GetField("Path").GetValue(descriptor);
        string path = Path.GetFullPath(Path.Combine(game, relative));
        if (!path.StartsWith(Path.GetFullPath(game) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)) throw new Exception("Probe cache escaped game root");
        payload = File.ReadAllBytes(path);
        File.Move(path, path + ".smoke-backup");
        listener = new TcpListener(IPAddress.Loopback, 0); listener.Start();
        string root = "http://127.0.0.1:" + ((IPEndPoint)listener.LocalEndpoint).Port;
        runtime.GetField("Sources", All).SetValue(null, new[] { root + "/corrupt", root + "/missing", root + "/good" });
        new Thread(Serve) { IsBackground = true }.Start();
    }
    private static void Serve()
    {
        try
        {
            while (true)
            using (var client = listener.AcceptTcpClient())
            using (var stream = client.GetStream())
            {
                var reader = new StreamReader(stream, Encoding.ASCII);
                string first = reader.ReadLine(), line;
                while (!String.IsNullOrEmpty(line = reader.ReadLine())) { }
                Interlocked.Increment(ref requests);
                bool missing = first.Contains("/missing/");
                byte[] bytes = missing ? new byte[0] : (byte[])payload.Clone();
                if (first.Contains("/corrupt/")) bytes[0] ^= 1;
                if (first.Contains("/good/")) ready.WaitOne(45000);
                byte[] header = Encoding.ASCII.GetBytes("HTTP/1.1 " + (missing ? "404 Not Found" : "200 OK") + "\r\nContent-Length: " + bytes.Length + "\r\nConnection: close\r\n\r\n");
                stream.Write(header, 0, header.Length); stream.Write(bytes, 0, bytes.Length);
            }
        }
        catch (Exception error) { Debug.Log("[RuntimeProbe] " + error.Message); }
    }
    internal static IEnumerator Verify(Action<bool, string> check)
    {
        Type atlas = Doorstop.Entrypoint.Product.GetType("YxModDll.Mod.Emoji.EmojiAtlas", true);
        var texture = (Texture2D)atlas.GetMethod("Get", All).Invoke(null, new object[] { 0 });
        check(texture.width == 2 && texture.height == 2, "missing cache has a transparent placeholder without blocking the game");
        object transfer = runtime.GetMethod("Request", All).Invoke(null, new[] { descriptor });
        check(System.Object.ReferenceEquals(transfer, runtime.GetMethod("Request", All).Invoke(null, new[] { descriptor })), "repeated resource requests share one transfer");
        var root = new GameObject("PendingEmojiCanvas", typeof(RectTransform), typeof(Canvas));
        root.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
        var go = new GameObject("PendingEmojiTMP", typeof(RectTransform), typeof(CanvasRenderer));
        go.transform.SetParent(root.transform, false);
        ((RectTransform)go.transform).sizeDelta = new Vector2(500, 60);
        ((RectTransform)go.transform).anchoredPosition = new Vector2(-5000, -5000);
        var tmp = go.AddComponent<TextMeshProUGUI>();
        foreach (var text in Resources.FindObjectsOfTypeAll<TextMeshProUGUI>())
            if (text != tmp && text.font != null) { tmp.font = text.font; break; }
        tmp.text = "下载中😀中文"; tmp.ForceMeshUpdate();
        string raw = tmp.text;
        check(tmp.font != null && tmp.textInfo.characterCount > 0, "pending TMP text has its native canvas and font");
        ready.Set();
        float deadline = Time.realtimeSinceStartup + 45;
        while (!(bool)transfer.GetType().GetField("Done", All).GetValue(transfer) && Time.realtimeSinceStartup < deadline) yield return null;
        yield return null; yield return null;
        check((bool)transfer.GetType().GetField("Done", All).GetValue(transfer) && (bool)transfer.GetType().GetField("Success", All).GetValue(transfer), "game coroutine downloads and verifies resources without invoking an updater");
        check(requests == 3, "corrupt first source and HTTP 404 fall back to the third mirror");
        check(System.Object.ReferenceEquals(texture, atlas.GetMethod("Get", All).Invoke(null, new object[] { 0 })) && texture.width == 2048,
            "download reloads the existing shared texture in place");
        tmp.ForceMeshUpdate(); bool sprite = false;
        for (int i = 0; i < tmp.textInfo.characterCount; i++)
            if (tmp.textInfo.characterInfo[i].elementType == TMP_TextElementType.Sprite) sprite = true;
        check(tmp.text == raw && sprite, "pending TMP text retains Unicode and renders emoji after download");
        check((bool)descriptor.GetType().GetMethod("Installed").Invoke(descriptor, new object[] { runtime.GetProperty("Root", All).GetValue(null, null) }), "downloaded cache passes length and SHA-256 validation");
        runtime.GetMethod("Request", All).Invoke(null, new[] { descriptor });
        yield return null;
        check(requests == 3, "valid cache and repeated demand cause no additional download");
        UnityEngine.Object.Destroy(root); listener.Stop();
    }
}
