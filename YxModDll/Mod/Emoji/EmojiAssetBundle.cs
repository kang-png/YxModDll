using System;
using System.IO;
using System.Reflection;

namespace YxModDll.Mod.Emoji
{
    [Obfuscation(Exclude = true, Feature = "renaming,hidemethods", ApplyToMembers = true)]
    internal static class EmojiAssetBundle
    {
        private static Assembly bundle;
        private static bool checkedLocal;
        internal static void ResourceReady() { checkedLocal = false; }
        internal static Stream Open(string name)
        {
            if (bundle == null && !checkedLocal)
            {
                checkedLocal = true;
                string relative = Path.Combine(".yxmod-x64", "assets", EmojiAssetVersion.Hash, "YxModAssets-x64.dll");
                string path = Path.Combine(Path.GetDirectoryName(typeof(EmojiAssetBundle).Assembly.Location), relative);
                if (!File.Exists(path)) path = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, relative);
                if (YxMod64.ReleaseManifest.FileMatches(path, EmojiAssetVersion.Size, EmojiAssetVersion.Hash)) bundle = Assembly.LoadFrom(path);
            }
            if (bundle != null) return bundle.GetManifestResourceStream(EmojiUnicode.ResourcePrefix + name);
            RuntimeComponents.Request(RuntimeComponents.EmojiFile());
            return null;
        }
    }
}
