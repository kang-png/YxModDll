using System;
using System.Reflection;

namespace YxModDll.Extensions
{
    // Stable extension contract v1. Keep this surface backward-compatible:
    // future host capabilities should be added as new optional members or a new api version.
    [Obfuscation(Exclude = true, ApplyToMembers = true)]
    public interface IYxExtension
    {
        void Initialize(YxExtensionContext context);
        void Shutdown();
    }

    [Obfuscation(Exclude = true, ApplyToMembers = true)]
    public sealed class YxExtensionContext
    {
        public int ApiVersion { get; private set; }
        public string ExtensionId { get; private set; }
        public string ExtensionVersion { get; private set; }
        public string GameRoot { get; private set; }
        // Versioned directory containing the loaded extension files (read-only for the extension).
        public string ExtensionDirectory { get; private set; }
        // Persistent directory for extension settings/cache; shared by all installed versions of this extension.
        public string ExtensionDataDirectory { get; private set; }
        public string HostVersion { get; private set; }
        public Action<string> InfoCallback;
        public Action<string> WarnCallback;
        public Action<string> ErrorCallback;

        public YxExtensionContext(int apiVersion, string extensionId, string extensionVersion, string gameRoot,
            string extensionDirectory, string extensionDataDirectory, string hostVersion,
            Action<string> info, Action<string> warn, Action<string> error)
        {
            ApiVersion = apiVersion;
            ExtensionId = extensionId;
            ExtensionVersion = extensionVersion;
            GameRoot = gameRoot;
            ExtensionDirectory = extensionDirectory;
            ExtensionDataDirectory = extensionDataDirectory;
            HostVersion = hostVersion;
            InfoCallback = info;
            WarnCallback = warn;
            ErrorCallback = error;
        }

        public void Info(string message) { if (InfoCallback != null) InfoCallback(message); }
        public void Warn(string message) { if (WarnCallback != null) WarnCallback(message); }
        public void Error(string message) { if (ErrorCallback != null) ErrorCallback(message); }
    }
}