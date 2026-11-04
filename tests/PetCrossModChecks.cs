using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Steamworks;
using UnityEngine;

// Runs both production implementations against disposable saves and a loopback cloud.
// Optional live checks only GET public resources; they never upload a cloud save.
public sealed partial class PetRuntimeProbe
{
    object StaticField(Type type, string name) { var f=type.GetField(Member(type,"f",name),All); return f != null ? f.GetValue(null) : Call(type,"get_"+name); }
    object Property(object target, string name) => Invoke(target, "get_" + name);
    byte[] HumanText(Assembly human, params string[] values) => values.SelectMany(value =>
        (byte[])Call(human.GetType("Public.P2PChannel", true), "EncodeParam", value)).ToArray();

    void VerifyAllPetStates(Assembly human)
    {
        const ulong owner = 76561198000000002UL;
        Type manager = human.GetType("Public.RemotePetManager", true), remote = T("RemotePetManager");
        Type humanCatalog = human.GetType("Public.PetCatalog", true);
        object[] definitions = ((Array)StaticField(T("PetCatalog"), "All")).Cast<object>().ToArray();
        Check(definitions.Length == 7 && ((Array)StaticField(humanCatalog, "All")).Length == 7, "both actual DLL catalogs contain the same seven pets");
        Type peerType = Doorstop.Entrypoint.Product.GetType("HffMod.Interop.ModPeer", true);
        object peer = Activator.CreateInstance(peerType, All, null, new object[] { owner }, null);
        Set(peer, "Negotiated", true); Set(peer, "Caps", Enum.ToObject(peerType.GetField("Caps", All).FieldType, 1));
        IDictionary yPets = (IDictionary)StaticField(remote, "pets"), hPets = (IDictionary)StaticField(manager, "pets");
        IDictionary sprites = (IDictionary)StaticField(manager, "sprites");
        string root = (string)Call(T("PetPaths"), "get_BepInExRoot");
        foreach (object definition in definitions)
        {
            string id = (string)Property(definition, "PetId");
            object hDefinition = Call(humanCatalog, "Find", id);
            Check(hDefinition != null, "upstream catalog recognizes " + id);
            object[] skins = ((Array)Property(definition, "Skins")).Cast<object>().ToArray();
            object[] hSkins = ((Array)Property(hDefinition, "Skins")).Cast<object>().ToArray();
            Check(skins.Select(s => (string)Get(s, "action")).SequenceEqual(hSkins.Select(s => (string)Get(s, "action"))), "both catalogs use identical appearances for " + id);
            foreach (object skin in skins)
            {
                string action = (string)Get(skin, "action"), name = "联机 宠物";
                byte[] yArgs = PetArgs(id, action, name), hArgs = HumanText(human, id, action, name);
                Check(yArgs.SequenceEqual(hArgs), "production encoders match for " + id + "/" + action);
                Call(manager, "OnP2PPetState", new CSteamID(owner), owner.ToString(), yArgs, 0);
                Call(T("PetChannel"), "Receive", peer, (byte)2, hArgs);
                Check(hPets.Contains(owner.ToString()) && yPets.Contains(owner)
                    && (string)Get(hPets[owner.ToString()], "petId") == id && (string)Get(yPets[owner], "petId") == id
                    && (string)Get(hPets[owner.ToString()], "action") == action && (string)Get(yPets[owner], "action") == action
                    && (string)Get(hPets[owner.ToString()], "name") == name && (string)Get(yPets[owner], "name") == name,
                    "both receivers apply the same owner, appearance and Unicode name for " + id + "/" + action);
                string file = Directory.GetFiles(Path.Combine(root, "pets", id), action + "_*.png")
                    .Single(f => Path.GetFileNameWithoutExtension(f).Substring(action.Length + 1).All(char.IsDigit));
                int frames = int.Parse(Path.GetFileNameWithoutExtension(file).Substring(action.Length + 1));
                object sprite = Activator.CreateInstance(manager.GetNestedType("PetSprite", All), true); Set(sprite, "frames", frames);
                sprites[id + "\u0001" + action] = sprite;
                string[] common = { "呆住", "哭泣", "喜欢", "生气", "疑惑", "睡觉" };
                int stage = (int)Get(skin, "emoteStage");
                string[] special = (string[])Invoke(Property(definition, "Expression"), "EmotesFor", stage);
                foreach (string emote in common.Concat(special).Distinct())
                {
                    int expected = Array.IndexOf(common, emote);
                    expected = expected >= 0 ? expected + 2 : Array.IndexOf(special, emote) + 8;
                    if (expected >= frames) continue;
                    Call(manager, "OnP2PEmote", new CSteamID(owner), owner.ToString(), EmoteArgs(emote, 20), 0);
                    byte[] hEmote = HumanText(human, emote).Concat(new byte[] { 20, 0 }).ToArray();
                    Call(T("PetChannel"), "Receive", peer, (byte)1, hEmote);
                    Check((int)Get(hPets[owner.ToString()], "emoteFrame") == expected && (int)Get(yPets[owner], "emoteFrame") == expected
                        && Mathf.Abs((float)Get(hPets[owner.ToString()], "emoteTimer") - 2f) < .01f,
                        "both emote decoders select frame " + expected + " for " + id + "/" + action + "/" + emote);
                }
            }
        }
        Call(manager, "OnP2PPetState", new CSteamID(owner), owner.ToString(), PetArgs("", "off", ""), 0);
        Call(T("PetChannel"), "Receive", peer, (byte)2, HumanText(human, "", "off", ""));
        Check(!hPets.Contains(owner.ToString()) && !yPets.Contains(owner), "both production off states clear all tested appearances");
    }

    IEnumerator VerifyCrossModCloud(Assembly human, PetCloudServer http)
    {
        Type hCloud = human.GetType("Public.PetCloudSync", true), hPaths = human.GetType("Public.PathConfig", true);
        Type hSaves = human.GetType("Public.PetSaveManager", true), hEconomy = human.GetType("Public.PetEconomy", true);
        Type hCatalog = human.GetType("Public.PetCatalog", true), yCloud = T("PetCloudSync"), yEconomy = T("PetEconomy");
        string hWalletPath = (string)Call(hPaths, "get_PetPlayerFile"), hConfigPath = (string)Call(hPaths, "get_ConfigFile");
        Directory.CreateDirectory(Path.GetDirectoryName(hWalletPath));
        File.Copy((string)Call(T("PetPaths"), "get_PetPlayerFile"), hWalletPath, true);
        const string config = "# isolated HumanMod configuration fixture\n";
        File.WriteAllText(hConfigPath, config);
        Call(hEconomy, "Reload"); Call(hEconomy, "get_Coins");
        object hWallet = StaticField(hEconomy, "data");
        Set(hWallet, "coins", 65432); Set(hWallet, "snacks", 9); Set(hWallet, "bondSnacksL", 3); Set(hWallet, "incubators", 2);
        foreach (object definition in (Array)StaticField(hCatalog, "All"))
        {
            string id = (string)Property(definition, "PetId");
            if (!((IList)Get(hWallet, "ownedPets")).Contains(id)) ((IList)Get(hWallet, "ownedPets")).Add(id);
            object save = Activator.CreateInstance(human.GetType("Public.PetSaveData", true));
            Set(save, "stage", 2); Set(save, "mood", 41.25f); Set(save, "bondExp", 1234f); Set(save, "debugBoost", 234f); Set(save, "name", "跨端存档");
            object skin = ((Array)Property(definition, "Skins")).Cast<object>().Last();
            Set(save, "skin", (string)Get(skin, "action"));
            ((int[])Get(save, "lifeCounts"))[0] = 17; ((int[])Get(save, "stageCounts"))[0] = 3;
            Check((bool)Call(hSaves, "Save", definition, save), "upstream writes an actual encrypted save for " + id);
        }
        Check((bool)Call(hEconomy, "Save"), "upstream writes its actual wallet and consumable format");
        http.Payload = (string)Call(hCloud, "BuildPayload");
        var authorFiles = (List<KeyValuePair<string, byte[]>>)Call(yCloud, "ParsePayload", http.Payload);
        Check(authorFiles != null && authorFiles.Count == 9, "Yx parses an actual upstream backup containing seven pets, wallet and configuration");
        IEnumerator restore = (IEnumerator)Call(yCloud, "DownloadCoroutine"); while (restore.MoveNext()) yield return restore.Current;
        Check((int)Call(yEconomy, "get_Coins") == 65432 && (int)Call(yEconomy, "get_SnackCount") == 9
            && (int)Call(yEconomy, "get_BondSnackLCount") == 3 && (int)Call(yEconomy, "get_IncubatorCount") == 2,
            "Yx restores the upstream wallet and all consumable counts through the real cloud coroutine");
        foreach (object definition in (Array)StaticField(T("PetCatalog"), "All"))
        {
            object save = Call(T("PetSaveManager"), "Load", definition);
            Check((int)Get(save, "stage") == 2 && (string)Get(save, "name") == "跨端存档"
                && Mathf.Abs((float)Get(save, "mood") - 41.25f) < .01f && (float)Get(save, "bondExp") == 1234f
                && ((int[])Get(save, "lifeCounts"))[0] == 17 && ((int[])Get(save, "stageCounts"))[0] == 3,
                "Yx restores upstream growth, name, mood, bond and statistics for " + (string)Property(definition, "PetId"));
        }
        object yWallet = StaticField(yEconomy, "data"); Set(yWallet, "coins", 23456); Set(yWallet, "snacks", 4);
        Call(yEconomy, "Save");
        IEnumerator upload = (IEnumerator)Call(yCloud, "UploadCoroutine"); while (upload.MoveNext()) yield return upload.Current;
        var yFiles = (List<KeyValuePair<string, byte[]>>)Call(hCloud, "ParsePayload", http.Payload);
        Check(yFiles != null && yFiles.Count == 9, "upstream parses a real Yx upload while its configuration section is preserved");
        foreach (var file in yFiles)
        {
            string path = (string)Call(hCloud, "LocalPathFor", file.Key);
            Check(path != null, "upstream maps the Yx backup key " + file.Key);
            Directory.CreateDirectory(Path.GetDirectoryName(path)); File.WriteAllBytes(path, file.Value);
        }
        Call(hEconomy, "Reload");
        Check((int)Call(hEconomy, "get_Coins") == 23456 && (int)Call(hEconomy, "get_SnackCount") == 4,
            "upstream reloads the wallet updated by Yx without losing the encrypted format");
        foreach (object definition in (Array)StaticField(hCatalog, "All"))
        {
            object save = Call(hSaves, "Load", definition);
            Check((int)Get(save, "stage") == 2 && (string)Get(save, "name") == "跨端存档" && (float)Get(save, "bondExp") == 1234f,
                "upstream reloads the Yx round-trip save for " + (string)Property(definition, "PetId"));
        }
        Check(File.ReadAllText(hConfigPath) == config, "round-trip cloud backup preserves the upstream configuration bytes");
        Check(Call(hCloud, "ParsePayload", "# HumanMod PetBackup v1\n[file] cat.dat\nnot-base64!\n") == null,
            "both actual cloud parsers reject invalid base64 before restoring files");
    }

    IEnumerator VerifyLiveAuthorResources()
    {
        string root = (string)Call(T("PetPaths"), "get_BepInExRoot");
        string path = Path.Combine(root, "pets", "cat", "mature_8.png");
        byte[] expected = File.ReadAllBytes(path); File.Delete(path);
        IEnumerator refill = (IEnumerator)Call(T("PetResources"), "DownloadMissing");
        while (refill.MoveNext()) yield return refill.Current;
        Check(File.Exists(path) && expected.SequenceEqual(File.ReadAllBytes(path)), "production Yx UnityWebRequest downloads a missing cat sprite from the actual author service");
        Assembly human = Assembly.LoadFrom(Path.Combine(Path.GetDirectoryName(Doorstop.Entrypoint.Product.Location), "HumanPeer.dll"));
        Type downloader = human.GetType("Public.ResourceDownloader", true);
        List<string> files = null;
        string api = (string)StaticField(T("PetAuthorService"), "ApiBase"), raw = (string)StaticField(T("PetAuthorService"), "RawBase");
        IEnumerator listing = (IEnumerator)Call(downloader, "ListRepoFileNames", "pets/cat", new Action<List<string>>(value => files = value), api);
        while (listing.MoveNext()) yield return listing.Current;
        Check(files != null && files.Contains("baby_8.png") && files.Contains("mature_8.png"), "upstream UnityWebRequest parses the actual live pet directory");
        string humanFile = Path.Combine(root, "human-live-cat.png");
        IEnumerator download = (IEnumerator)Call(downloader, "DownloadFile", raw + "pets/cat/mature_8.png", humanFile);
        while (download.MoveNext()) yield return download.Current;
        Check(File.Exists(humanFile) && expected.SequenceEqual(File.ReadAllBytes(humanFile)), "upstream UnityWebRequest downloads the same actual PNG bytes");
        Type humanResources=human.GetType("Public.PetResources",true), humanManifest=human.GetType("Public.PetManifest",true);
        IEnumerator humanRefresh=(IEnumerator)Call(humanResources,"DownloadMissing"); while(humanRefresh.MoveNext()) yield return humanRefresh.Current;
        object humanSnapshot=Call(humanManifest,"get_Current");
        Log("Human live manifest: source="+Get(humanSnapshot,"Source")+"; status="+Call(humanManifest,"get_Status"));
        Check((string)Get(humanSnapshot,"Source")=="远端清单" && ((Array)Get(humanSnapshot,"Pets")).Length==7,"actual HumanMod reads the published shared manifest through its production UnityWebRequest");
        Check(File.Exists((string)Call(humanManifest,"get_CacheFile")) && !(bool)Call(humanResources,"get_Busy"),"actual HumanMod caches published Gitee JSON and completes refresh");
    }
}
