using System;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

// Isolated HTTP transport for the real UnityWebRequest cloud/resource coroutines.
// No request bodies, tokens, or actual account data are written to test reports.
sealed class PetCloudServer : IDisposable
{
    readonly TcpListener listener;
    readonly Thread worker;
    readonly byte[] png;
    bool stopped;
    internal readonly string Base;
    internal string Payload, LastCloudPath;
    internal string Manifest;
    internal int Posts, Puts, ResourceDownloads;
    internal string LastListPath;
    internal Exception Error;
    internal PetCloudServer(byte[] image)
    {
        png = image;
        listener = new TcpListener(IPAddress.Loopback, 0); listener.Start();
        Base = "http://127.0.0.1:" + ((IPEndPoint)listener.LocalEndpoint).Port + "/";
        worker = new Thread(Serve) { IsBackground = true }; worker.Start();
    }
    void Serve()
    {
        try
        {
            while (!stopped)
            using (TcpClient client = listener.AcceptTcpClient())
            using (NetworkStream stream = client.GetStream())
            using (var reader = new StreamReader(stream, Encoding.UTF8, false, 4096, true))
            {
                string[] first = reader.ReadLine().Split(' ');
                string method = first[0], path = Uri.UnescapeDataString(first[1].Split('?')[0]);
                if (path.StartsWith("/api/pets/")) LastListPath = path;
                string line; int length = 0;
                while (!string.IsNullOrEmpty(line = reader.ReadLine()))
                    if (line.StartsWith("Content-Length:", StringComparison.OrdinalIgnoreCase)) length = int.Parse(line.Substring(15).Trim());
                char[] content = new char[length]; int read = 0;
                while (read < length) { int n = reader.Read(content, read, length - read); if (n == 0) break; read += n; }
                byte[] response; int code = 200; string kind = "application/json";
                if (path.StartsWith("/api/configs/"))
                {
                    LastCloudPath = path;
                    if (method == "POST" || method == "PUT")
                    {
                        string body = new string(content);
                        string encoded = Regex.Match(body, "\"content\"\\s*:\\s*\"([^\"]+)\"").Groups[1].Value;
                        Payload = Encoding.UTF8.GetString(Convert.FromBase64String(encoded));
                        if (method == "POST") Posts++; else Puts++;
                    }
                    if (Payload == null) { code = 404; response = Encoding.UTF8.GetBytes("{}"); }
                    else
                    {
                        // JSON whitespace and escaped base64 newlines exercise decoding.
                        string b64 = Convert.ToBase64String(Encoding.UTF8.GetBytes(Payload));
                        if (b64.Length > 64) b64 = b64.Insert(64, "\\n");
                        response = Encoding.UTF8.GetBytes("{\"sha\" : \"fixture-sha\", \"content\" : \"" + b64 + "\"}");
                    }
                }
                else if (path == "/api/pets/manifest.json")
                    response = Encoding.UTF8.GetBytes(Manifest == null ? "[]" : "{\"sha\":\"fixture-manifest\",\"content\":\"" + Convert.ToBase64String(Encoding.UTF8.GetBytes(Manifest)) + "\"}");
                else if (path == "/api/pets/_shared")
                    response = Encoding.UTF8.GetBytes("[{\"name\":\"\\u672a\\u6765_1.png\",\"type\":\"file\"},{\"name\":\"bad_1.png\",\"type\":\"file\"},{\"name\":\"stage1_8.png\",\"type\":\"file\"},{\"name\":\"../outside.png\",\"type\":\"file\"}]");
                else if (path.StartsWith("/api/pets/")) response = Encoding.UTF8.GetBytes("[]");
                else if (path.StartsWith("/raw/pets/"))
                {
                    ResourceDownloads++;
                    response = path.EndsWith("bad_1.png") ? Encoding.UTF8.GetBytes("<html>not a png</html>") : png;
                    kind = "image/png";
                }
                else { code = 404; response = Encoding.UTF8.GetBytes("{}"); }
                byte[] header = Encoding.ASCII.GetBytes("HTTP/1.1 " + code + (code == 200 ? " OK" : " Not Found") + "\r\nContent-Type: " + kind + "; charset=utf-8\r\nContent-Length: " + response.Length + "\r\nConnection: close\r\n\r\n");
                stream.Write(header, 0, header.Length); stream.Write(response, 0, response.Length);
            }
        }
        catch (Exception error) { if (!stopped) Error = error; }
    }
    public void Dispose() { stopped = true; listener.Stop(); worker.Join(2000); }
}
