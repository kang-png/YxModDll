// Authorized author service shared by cloud saves and pet asset listing.
using System;
using UnityEngine;
namespace YxModDll.Mod.Pets
{
    [System.Reflection.Obfuscation(Exclude = true, ApplyToMembers = true)]
    internal static class PetAuthorService
    {
        internal static string ApiBase = "https://gitee.com/api/v5/repos/hr-test/emojis/contents/";
        internal static string RawBase = "https://gitee.com/hr-test/emojis/raw/master/";
        internal static readonly string Token = string.Concat("be73dd61", "92f2151a18d", "76ab43fdbda25");
        internal static string Authenticated(string url) => url + "?ref=master&access_token=" + Token;
        [Serializable, System.Reflection.Obfuscation(Exclude = true, ApplyToMembers = true)]
        internal sealed class FileData { public string sha; public string content; }
        [Serializable, System.Reflection.Obfuscation(Exclude = true, ApplyToMembers = true)]
        internal sealed class Entry { public string name; public string type; }
        internal static FileData ReadFile(string json) => json.TrimStart().StartsWith("{") ? JsonUtility.FromJson<FileData>(json) : null;
        internal static Entry[] ReadDirectory(string json)
        {
            // Follow the author's per-entry parser. Unity 2017 JsonUtility leaves
            // this dynamically loaded wrapper's nested entry array unpopulated.
            string text = json.Trim();
            if (!text.StartsWith("[") || !text.EndsWith("]")) throw new FormatException("Invalid resource listing");
            text = text.Substring(1, text.Length - 2).Trim();
            var files = new System.Collections.Generic.List<Entry>();
            if (text.Length != 0)
                foreach (string block in System.Text.RegularExpressions.Regex.Split(text, @"(?<=\})\s*,\s*(?=\{)"))
                    files.Add(JsonUtility.FromJson<Entry>(block));
            return files.ToArray();
        }
    }
}
