// Adapted with permission from Haoren-x/testdify ef55f41, HumanMod/PetCloudSync.cs.
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using Multiplayer;
using UnityEngine;
using UnityEngine.Networking;

namespace YxModDll.Mod.Pets
{
    // Author-compatible manual backup: wallet + registered pet saves.
    // Preserve unrelated author settings in shared cloud files; restore only pet data.
    [System.Reflection.Obfuscation(Exclude = true, ApplyToMembers = true)]
    public static class PetCloudSync
    {
        /// <summary>打包固定头=版本位（未来格式演进靠它识别，旧包拒绝解析）</summary>
        private const string HEADER = "# HumanMod PetBackup v1";
        // 打包体积上限（实际约 10KB；防恶意超大文件与意外打包循环）
        private const long MAX_BYTES = 512L * 1024L;
        /// <summary>沿用作者云包中的玩家档案名，本地文件由 LocalPathFor 映射。</summary>
        private const string PlayerKey = "玩家档案.dat";


        // 传输进行中（按钮禁用用）；冷却防连点刷 API；BusyLabel 区分当前是哪个操作
        public static bool Busy { get; private set; }
        public static string BusyLabel { get; private set; }
        private static float _lastFinishTime = -999f;
        private const float COOLDOWN = 8f;

        /// <summary>按钮是否可点（非传输中且冷却已过）</summary>
        public static bool CanOperate
        {
            get { return PetPaths.TryBindLocalAccount() && !Busy && Time.realtimeSinceStartup - _lastFinishTime >= COOLDOWN; }
        }

        private static string CloudUrl()
        {
            return PetAuthorService.ApiBase + "configs/" + PetPaths.Account + "_pet.txt";
        }

        /// <summary>上传宠物存档到云端（按钮回调启动协程）</summary>
        public static IEnumerator UploadCoroutine()
        {
            if (Busy) yield break;
            if (!PetPaths.TryBindLocalAccount()) { Fail("等待本地玩家身份就绪后再备份"); yield break; }
            Busy = true;
            BusyLabel = "备份中…";

            // 1. 强制落盘内存脏数据（节流未触发的进度/心情先写盘，上传的才是最新状态）
            try
            {
                PetGrowth.Save();
                PetEconomy.Save();
            }
            catch { }

            // 2. 收集+打包（玩家档案 + 全部分档；未开档的宠自然缺文件跳过）
            string payload = null;
            try { payload = BuildPayload(); }
            catch { payload = null; }
            if (string.IsNullOrEmpty(payload))
            {
                Fail("打包本地存档失败");
                yield break;
            }
            byte[] body = System.Text.Encoding.UTF8.GetBytes(payload);
            if (body.LongLength > MAX_BYTES)
            {
                Fail("存档超过大小上限，无法上传");
                yield break;
            }

            // 3. 查云端是否已有自己的文件：404=创建（POST） 200=取 sha 覆盖更新（PUT）
            string sha = null;
            string previous = null;
            bool serverError = false;
            using (UnityWebRequest req = UnityWebRequest.Get(CloudUrl() + "?ref=master&access_token=" + PetAuthorService.Token))
            {
                req.downloadHandler = new DownloadHandlerBuffer();
                req.timeout = 15;
                yield return req.SendWebRequest();
                if (string.IsNullOrEmpty(req.error) && !req.isNetworkError && req.responseCode == 200)
                {
                    try
                    {
                        var remote = PetAuthorService.ReadFile(req.downloadHandler.text);
                        sha = remote != null ? remote.sha : null;
                        if (sha != null) previous = System.Text.Encoding.UTF8.GetString(Convert.FromBase64String(remote.content));
                    }
                    catch { serverError = true; }
                }
                else if (req.responseCode == 404)
                {
                    sha = null; // 云端没有 → 创建
                }
                else
                {
                    serverError = true;
                }
            }
            if (serverError)
            {
                Fail("连接云端失败，请稍后重试");
                yield break;
            }

            // The same-account author backup may also contain HumanMod settings.
            // Preserve sections YxMod does not own when updating the shared pet backup.
            if (previous != null)
            {
                var preserved = ParsePayload(previous);
                if (preserved == null) { Fail("云端已有备份格式不符，未覆盖"); yield break; }
                var merged = new System.Text.StringBuilder(payload);
                foreach (var file in preserved)
                    if (LocalPathFor(file.Key) == null)
                    { merged.AppendLine("[file] " + file.Key); merged.AppendLine(Convert.ToBase64String(file.Value)); }
                body = System.Text.Encoding.UTF8.GetBytes(merged.ToString());
                if (body.LongLength > MAX_BYTES) { Fail("存档超过大小上限，无法上传"); yield break; }
            }
            // 4. POST/PUT：JSON body = access_token + content(base64) + message（更新另带 sha，创建不能带 sha）
            string b64 = Convert.ToBase64String(body);
            string jsonBody = "{\"access_token\":\"" + PetAuthorService.Token + "\","
                + "\"content\":\"" + b64 + "\","
                + (sha == null ? "" : "\"sha\":\"" + sha + "\",")
                + "\"message\":\"pet save backup\"}";
            bool ok = false;
            string failInfo = null;
            using (UnityWebRequest req = new UnityWebRequest(CloudUrl(), sha == null ? "POST" : "PUT"))
            {
                byte[] bodyRaw = new System.Text.UTF8Encoding(false).GetBytes(jsonBody);
                req.uploadHandler = new UploadHandlerRaw(bodyRaw);
                req.downloadHandler = new DownloadHandlerBuffer();
                req.timeout = 30;
                req.SetRequestHeader("Content-Type", "application/json");
                yield return req.SendWebRequest();
                ok = string.IsNullOrEmpty(req.error) && !req.isHttpError && !req.isNetworkError;
                if (!ok) failInfo = req.error ?? req.downloadHandler.text;
            }
            if (!ok)
            {
                Fail("上传失败：" + (failInfo ?? "未知"));
                yield break;
            }

            Busy = false;
            BusyLabel = null;
            _lastFinishTime = Time.realtimeSinceStartup;
            PetHostUI.Print("宠物存档已备份到作者云端（徽记、成长、皮肤所有权、手感）");
        }

        /// <summary>从云端恢复宠物存档（按钮回调启动协程）</summary>
        public static IEnumerator DownloadCoroutine()
        {
            if (Busy) yield break;
            if (!PetPaths.TryBindLocalAccount()) { Fail("等待本地玩家身份就绪后再恢复"); yield break; }
            Busy = true;
            BusyLabel = "恢复中…";

            // 1. 拉取云端文件（EmojiPanel 同款 base64 提取）
            byte[] bytes = null;
            bool notFound = false;
            using (UnityWebRequest req = UnityWebRequest.Get(CloudUrl() + "?ref=master&access_token=" + PetAuthorService.Token))
            {
                req.downloadHandler = new DownloadHandlerBuffer();
                req.timeout = 15;
                yield return req.SendWebRequest();
                if (req.responseCode == 404)
                {
                    notFound = true;
                }
                else if (string.IsNullOrEmpty(req.error) && !req.isNetworkError)
                {
                    try
                    {
                        var remote = PetAuthorService.ReadFile(req.downloadHandler.text);
                        if (remote == null) notFound = true;
                        else bytes = Convert.FromBase64String(remote.content);
                    }
                    catch { bytes = null; }
                }
            }
            if (notFound)
            {
                Fail("云端没有你的宠物存档，请先在本机备份过一次");
                yield break;
            }
            if (bytes == null || bytes.Length == 0)
            {
                Fail("云端存档解析失败");
                yield break;
            }
            if (bytes.LongLength > MAX_BYTES)
            {
                Fail("云端存档超过大小上限，拒绝写入");
                yield break;
            }

            // 2. 解析打包：全部文件校验通过才落盘（坏包中止时本地档完好）
            List<KeyValuePair<string, byte[]>> files = null;
            try { files = ParsePayload(System.Text.Encoding.UTF8.GetString(bytes)); }
            catch { files = null; }
            if (files == null || files.Count == 0)
            {
                Fail("云端存档格式不符（旧版本备份？）");
                yield break;
            }

            // 3. 逐文件落盘：.bak 备份本地旧档（反悔可找回）+ .tmp 中转防半成品
            try
            {
                Directory.CreateDirectory(PetPaths.PetSaveDir);
                for (int i = 0; i < files.Count; i++)
                {
                    string path = LocalPathFor(files[i].Key);
                    if (path == null) continue;   // 未注册宠名的分档跳过（备份后该宠下架）
                    string tmpPath = path + ".tmp";
                    if (File.Exists(tmpPath)) File.Delete(tmpPath);
                    if (File.Exists(path)) File.Copy(path, path + ".bak", true);
                    File.WriteAllBytes(tmpPath, files[i].Value);
                    if (File.Exists(path)) File.Delete(path);
                    File.Move(tmpPath, path);
                }
            }
            catch
            {
                Fail("写入存档失败");
                yield break;
            }

            // 4. 内存重载（竞态防护，见类头注释）：替换静态实例后，节流器/退出钩子写的是新档；
            try
            {
                PetEconomy.Reload();
                PetGrowth.ReloadCurrent();
            }
            catch { }

            Busy = false;
            BusyLabel = null;
            _lastFinishTime = Time.realtimeSinceStartup;
            PetChannel.Publish();
            PetSystem.instance?.OnPetAssetsDownloaded();
            PetHostUI.Print("宠物存档已从作者云端恢复，原本地档已备份为 .bak");
        }

        /// <summary>
        /// 收集本地存档打包：玩家档案 + 全部已注册宠物分档，逐文件两行段。
        /// 至少含一个文件才返回内容（全缺=null，调用方报错）
        /// </summary>
        private static string BuildPayload()
        {
            var sb = new System.Text.StringBuilder();
            sb.AppendLine(HEADER);
            AppendFile(sb, PetPaths.PetPlayerFile, PlayerKey);
            PetDefinition[] all = PetCatalog.All;
            for (int i = 0; i < all.Length; i++)
            {
                AppendFile(sb, PetSaveManager.SaveFileFor(all[i].PetId), all[i].PetId + ".dat");
            }
            return sb.Length > HEADER.Length + 20 ? sb.ToString() : null;
        }

        /// <summary>追加一个文件段（不存在=未开档，静默跳过）</summary>
        private static void AppendFile(System.Text.StringBuilder sb, string path, string key)
        {
            try
            {
                if (!File.Exists(path)) return;
                byte[] bytes = File.ReadAllBytes(path);
                if (bytes.Length == 0 || bytes.LongLength > MAX_BYTES) return;   // 空/异常大文件跳过
                sb.AppendLine("[file] " + key);
                sb.AppendLine(Convert.ToBase64String(bytes));
            }
            catch { }   // 单文件读失败跳过（不拖垮整包）
        }

        /// <summary>解包：头不符/段残缺/base64 坏/单文件超限 → 整包拒收返回 null</summary>
        private static List<KeyValuePair<string, byte[]>> ParsePayload(string text)
        {
            string[] lines = text.Split(new char[] { '\n', '\r' }, StringSplitOptions.RemoveEmptyEntries);
            if (lines.Length == 0 || lines[0] != HEADER) return null;
            List<KeyValuePair<string, byte[]>> files = new List<KeyValuePair<string, byte[]>>();
            for (int i = 1; i < lines.Length; i++)
            {
                string line = lines[i];
                if (line == null || !line.StartsWith("[file] ", StringComparison.Ordinal)) return null;
                string name = line.Substring(7);
                if (name.Length == 0 || i + 1 >= lines.Length) return null;
                byte[] content;
                try { content = Convert.FromBase64String(lines[i + 1]); }
                catch { return null; }
                if (content.LongLength > MAX_BYTES) return null;
                files.Add(new KeyValuePair<string, byte[]>(name, content));
                i++;   // 跳过内容行
            }
            return files;
        }

        /// <summary>打包键→本地路径（白名单：玩家档案名/已注册 petId——防包内任意路径注入）</summary>
        private static string LocalPathFor(string name)
        {
            if (name == PlayerKey) return PetPaths.PetPlayerFile;
            if (name.EndsWith(".dat", StringComparison.Ordinal))
            {
                string petId = name.Substring(0, name.Length - 4);
                if (petId.Length > 0 && PetCatalog.Find(petId) != null) return PetSaveManager.SaveFileFor(petId);
            }
            return null;
        }

        /// <summary>失败收尾：复位 + 私密提示</summary>
        private static void Fail(string reason)
        {
            Busy = false;
            BusyLabel = null;
            _lastFinishTime = Time.realtimeSinceStartup;
            PetHostUI.Print(PetHostUI.Private(reason));
        }

    }
}
