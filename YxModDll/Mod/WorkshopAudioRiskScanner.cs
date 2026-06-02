using HumanAPI;
using Steamworks;
using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;

namespace YxModDll.Mod
{
    internal static class WorkshopAudioRiskScanner
    {
        private const int AudioClipClassId = 83;
        private const int StreamingLoadType = 2;
        private const ulong LargeNonStreamingClipBytes = 24UL * 1024UL * 1024UL;
        private const ulong LargeNonStreamingTotalBytes = 128UL * 1024UL * 1024UL;
        private const ulong PreloadedNonStreamingClipBytes = 24UL * 1024UL * 1024UL;
        private const string EnabledPrefsKey = "YxMod_HuanTu_AudioRiskScanEnabled";

        private static readonly Dictionary<ulong, ScanResult> Cache = new Dictionary<ulong, ScanResult>();
        private static bool enabledLoaded;
        private static bool enabled;

        public static bool Enabled
        {
            get
            {
                if (!enabledLoaded)
                {
                    enabledLoaded = true;
                    enabled = UnityEngine.PlayerPrefs.GetInt(EnabledPrefsKey, 0) > 0;
                }

                return enabled;
            }
            set
            {
                enabledLoaded = true;
                enabled = value;
                UnityEngine.PlayerPrefs.SetInt(EnabledPrefsKey, value ? 1 : 0);
                UnityEngine.PlayerPrefs.Save();
            }
        }

        public static bool ShouldBlockLevel(WorkshopLevelMetadata level, out string message)
        {
            message = null;
            if (!Enabled)
            {
                return false;
            }

            if (level == null || level.workshopId == 0UL || level.levelType == WorkshopItemSource.BuiltIn)
            {
                return false;
            }

            ScanResult result = Scan(level.workshopId);
            if (!result.Scanned || !result.HasRisk)
            {
                return false;
            }

            message = result.ToMessage(level.title);
            return true;
        }

        public static bool ShouldBlockLevel(ulong workshopId, WorkshopItemSource levelType, out string message)
        {
            message = null;
            if (!Enabled)
            {
                return false;
            }

            if (workshopId == 0UL || levelType == WorkshopItemSource.BuiltIn)
            {
                return false;
            }

            ScanResult result = Scan(workshopId);
            if (!result.Scanned || !result.HasRisk)
            {
                return false;
            }

            message = result.ToMessage(workshopId.ToString());
            return true;
        }

        private static ScanResult Scan(ulong workshopId)
        {
            if (Cache.TryGetValue(workshopId, out ScanResult cached))
            {
                return cached;
            }

            ScanResult result = ScanResult.Allow();
            try
            {
                if (TryGetWorkshopInstallFolder(workshopId, out string folder))
                {
                    string dataPath = Path.Combine(folder, "data");
                    if (File.Exists(dataPath))
                    {
                        result = ScanBundle(dataPath);
                    }
                    else
                    {
                        UnityEngine.Debug.LogWarning("[WorkshopAudioRiskScanner] 未找到 data 文件: " + workshopId + " " + dataPath);
                    }
                }
                else
                {
                    UnityEngine.Debug.LogWarning("[WorkshopAudioRiskScanner] 未找到工坊安装目录: " + workshopId);
                }
            }
            catch (Exception ex)
            {
                UnityEngine.Debug.LogWarning("[WorkshopAudioRiskScanner] 扫描失败: " + workshopId + " " + ex.Message);
                result = ScanResult.Allow();
            }

            Cache[workshopId] = result;
            return result;
        }

        private static ScanResult ScanBundle(string path)
        {
            ScanResult result = ScanResult.Allow();
            using (FileStream stream = File.Open(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
            {
                string signature = ReadNullString(stream);
                if (signature != "UnityFS")
                {
                    return result;
                }

                uint version = ReadUInt32BE(stream);
                ReadNullString(stream);
                ReadNullString(stream);
                ReadInt64BE(stream);
                uint compressedInfoSize = ReadUInt32BE(stream);
                uint uncompressedInfoSize = ReadUInt32BE(stream);
                uint archiveFlags = ReadUInt32BE(stream);

                if (version >= 7)
                {
                    Align(stream, 16);
                }

                bool blocksInfoAtEnd = (archiveFlags & 0x80U) != 0U;
                long dataStart = stream.Position;
                if (blocksInfoAtEnd)
                {
                    stream.Position = stream.Length - compressedInfoSize;
                }

                byte[] blocksInfo = ReadBytes(stream, checked((int)compressedInfoSize));
                blocksInfo = DecompressByFlags(blocksInfo, checked((int)uncompressedInfoSize), archiveFlags);
                if (!blocksInfoAtEnd)
                {
                    dataStart = stream.Position;
                }

                using (MemoryStream infoStream = new MemoryStream(blocksInfo))
                {
                    infoStream.Position += 16;
                    int blockCount = ReadInt32BE(infoStream);
                    bool allBlocksPlain = true;
                    for (int i = 0; i < blockCount; i++)
                    {
                        ReadUInt32BE(infoStream);
                        ReadUInt32BE(infoStream);
                        ushort flags = ReadUInt16BE(infoStream);
                        if ((flags & 0x3F) != 0)
                        {
                            allBlocksPlain = false;
                        }
                    }

                    if (!allBlocksPlain)
                    {
                        return result;
                    }

                    int nodeCount = ReadInt32BE(infoStream);
                    for (int i = 0; i < nodeCount; i++)
                    {
                        long offset = ReadInt64BE(infoStream);
                        long size = ReadInt64BE(infoStream);
                        ReadUInt32BE(infoStream);
                        string nodePath = ReadNullString(infoStream);
                        if (size <= 0L || string.IsNullOrEmpty(nodePath))
                        {
                            continue;
                        }

                        ScanSerializedFile(stream, dataStart + offset, size, result);
                    }
                }
            }

            result.HasRisk = result.LargestNonStreamingBytes >= LargeNonStreamingClipBytes
                || result.TotalNonStreamingBytes >= LargeNonStreamingTotalBytes
                || result.LargestPreloadedNonStreamingBytes >= PreloadedNonStreamingClipBytes;
                UnityEngine.Debug.Log("[WorkshopAudioRiskScanner] 扫描完成: " + Path.GetFileName(Path.GetDirectoryName(path))
                    + " 音频 " + result.AudioClipCount
                    + " 解析失败 " + result.AudioClipReadFailureCount
                    + " Streaming " + result.StreamingClipCount
                + " 非Streaming总量 " + FormatBytes(result.TotalNonStreamingBytes)
                + " 最大非Streaming " + FormatBytes(result.LargestNonStreamingBytes)
                + " 最大预加载非Streaming " + FormatBytes(result.LargestPreloadedNonStreamingBytes)
                + " 风险 " + result.HasRisk);
            return result;
        }

        private static void ScanSerializedFile(FileStream stream, long assetOffset, long assetSize, ScanResult result)
        {
            if (assetSize < 32L)
            {
                return;
            }

            long end = assetOffset + assetSize;
            stream.Position = assetOffset;
            uint metadataSize = ReadUInt32BE(stream);
            ReadUInt32BE(stream);
            uint serializedVersion = ReadUInt32BE(stream);
            uint dataOffset = ReadUInt32BE(stream);
            if (serializedVersion < 9 || serializedVersion > 21 || dataOffset >= assetSize || metadataSize == 0U)
            {
                return;
            }

            bool bigEndian = ReadByte(stream) != 0;
            stream.Position += 3;
            if (bigEndian)
            {
                return;
            }

            if (serializedVersion >= 7)
            {
                ReadNullString(stream);
            }

            if (serializedVersion >= 8)
            {
                ReadInt32LE(stream);
            }

            bool enableTypeTree = true;
            if (serializedVersion >= 13)
            {
                enableTypeTree = ReadByte(stream) != 0;
            }

            int typeCount = ReadInt32LE(stream);
            if (typeCount < 0 || typeCount > 4096)
            {
                return;
            }

            int[] classIds = new int[typeCount];
            for (int i = 0; i < typeCount; i++)
            {
                int classId = ReadInt32LE(stream);
                classIds[i] = classId;

                if (serializedVersion >= 16)
                {
                    stream.Position += 1;
                }

                short scriptTypeIndex = -1;
                if (serializedVersion >= 17)
                {
                    scriptTypeIndex = ReadInt16LE(stream);
                }

                if (serializedVersion >= 13)
                {
                    if ((serializedVersion < 16 && classId < 0) || (serializedVersion >= 16 && classId == 114))
                    {
                        stream.Position += 16;
                    }
                    stream.Position += 16;
                }

                if (enableTypeTree)
                {
                    SkipTypeTree(stream, serializedVersion);
                }
            }

            if (serializedVersion >= 7 && serializedVersion < 14)
            {
                ReadInt32LE(stream);
            }

            int objectCount = ReadInt32LE(stream);
            if (objectCount < 0 || objectCount > 500000)
            {
                return;
            }

            for (int i = 0; i < objectCount; i++)
            {
                if (serializedVersion >= 14)
                {
                    AlignRelative(stream, assetOffset, 4);
                }

                if (stream.Position + 24L > end)
                {
                    return;
                }

                ReadInt64LE(stream);
                uint byteStart = ReadUInt32LE(stream);
                uint byteSize = ReadUInt32LE(stream);
                int typeId = ReadInt32LE(stream);
                if (typeId < 0 || typeId >= classIds.Length)
                {
                    return;
                }

                int classId = classIds[typeId];
                if (serializedVersion < 16)
                {
                    classId = ReadUInt16LE(stream);
                }

                if (serializedVersion < 11)
                {
                    stream.Position += 2;
                }

                if (serializedVersion >= 11 && serializedVersion < 17)
                {
                    stream.Position += 2;
                }

                if (serializedVersion == 15 || serializedVersion == 16)
                {
                    stream.Position += 1;
                }

                if (classId == AudioClipClassId)
                {
                    long objectPos = assetOffset + dataOffset + byteStart;
                    if (objectPos > assetOffset && objectPos + byteSize <= end)
                    {
                        ScanAudioClip(stream, objectPos, result);
                    }
                }
            }
        }

        private static void ScanAudioClip(FileStream stream, long objectPos, ScanResult result)
        {
            long oldPos = stream.Position;
            try
            {
                stream.Position = objectPos;
                string name = ReadAlignedStringLERelative(stream, objectPos);
                int loadType = ReadInt32LE(stream);
                ReadInt32LE(stream);
                ReadInt32LE(stream);
                ReadInt32LE(stream);
                stream.Position += 4;
                stream.Position += 2;
                AlignRelative(stream, objectPos, 4);
                ReadInt32LE(stream);
                bool preloadAudioData = ReadByte(stream) != 0;
                stream.Position += 2;
                AlignRelative(stream, objectPos, 4);
                ReadAlignedStringLERelative(stream, objectPos);
                ReadUInt64LE(stream);
                ulong size = ReadUInt64LE(stream);
                ReadInt32LE(stream);

                result.AudioClipCount++;
                if (loadType == StreamingLoadType)
                {
                    result.StreamingClipCount++;
                    return;
                }

                if (preloadAudioData && size > result.LargestPreloadedNonStreamingBytes)
                {
                    result.LargestPreloadedNonStreamingBytes = size;
                    result.LargestPreloadedNonStreamingClipName = name;
                    result.LargestPreloadedNonStreamingLoadType = loadType;
                }

                result.TotalNonStreamingBytes += size;
                if (size > result.LargestNonStreamingBytes)
                {
                    result.LargestNonStreamingBytes = size;
                    result.LargestNonStreamingClipName = name;
                    result.LargestNonStreamingLoadType = loadType;
                }
            }
            catch (Exception ex)
            {
                result.AudioClipReadFailureCount++;
                UnityEngine.Debug.LogWarning("[WorkshopAudioRiskScanner] AudioClip 解析失败: pos=" + objectPos + " " + ex.Message);
            }
            finally
            {
                stream.Position = oldPos;
            }
        }

        private static string FormatBytes(ulong bytes)
        {
            double mib = bytes / 1024.0 / 1024.0;
            return mib.ToString("0.##") + "MiB";
        }

        private static void SkipTypeTree(Stream stream, uint version)
        {
            int nodeCount = ReadInt32LE(stream);
            int stringBufferSize = ReadInt32LE(stream);
            if (nodeCount < 0 || stringBufferSize < 0)
            {
                throw new InvalidDataException("Invalid type tree");
            }

            int nodeSize = version >= 19 ? 32 : 24;
            stream.Position += checked(nodeCount * nodeSize + stringBufferSize);
        }

        private static bool TryGetWorkshopInstallFolder(ulong workshopId, out string folderPath)
        {
            folderPath = null;
            MethodInfo[] methods = typeof(SteamUGC).GetMethods(BindingFlags.Public | BindingFlags.Static);
            for (int i = 0; i < methods.Length; i++)
            {
                MethodInfo method = methods[i];
                if (method.Name != "GetItemInstallInfo")
                {
                    continue;
                }

                ParameterInfo[] parameters = method.GetParameters();
                if (parameters.Length < 3)
                {
                    continue;
                }

                object[] args = new object[parameters.Length];
                args[0] = new PublishedFileId_t(workshopId);
                for (int p = 1; p < parameters.Length; p++)
                {
                    Type parameterType = parameters[p].ParameterType;
                    if (parameterType.IsByRef)
                    {
                        parameterType = parameterType.GetElementType();
                    }

                    args[p] = parameterType == typeof(string) ? string.Empty : Activator.CreateInstance(parameterType);
                }

                object result = method.Invoke(null, args);
                if (!(result is bool) || !(bool)result)
                {
                    continue;
                }

                for (int p = 1; p < args.Length; p++)
                {
                    if (args[p] is string value && !string.IsNullOrEmpty(value))
                    {
                        folderPath = value;
                        return true;
                    }
                }
            }

            return TryGetFallbackWorkshopInstallFolder(workshopId, out folderPath);
        }

        private static bool TryGetFallbackWorkshopInstallFolder(ulong workshopId, out string folderPath)
        {
            folderPath = null;
            string id = workshopId.ToString();
            List<string> steamappsCandidates = new List<string>();

            try
            {
                string dataPath = UnityEngine.Application.dataPath;
                if (!string.IsNullOrEmpty(dataPath))
                {
                    DirectoryInfo dataDir = new DirectoryInfo(dataPath);
                    DirectoryInfo gameDir = dataDir.Parent;
                    DirectoryInfo commonDir = gameDir?.Parent;
                    DirectoryInfo steamappsDir = commonDir?.Parent;
                    if (steamappsDir != null)
                    {
                        steamappsCandidates.Add(steamappsDir.FullName);
                    }
                }
            }
            catch
            {
            }

            try
            {
                DirectoryInfo cwd = new DirectoryInfo(Environment.CurrentDirectory);
                DirectoryInfo commonDir = cwd.Parent;
                DirectoryInfo steamappsDir = commonDir?.Parent;
                if (steamappsDir != null)
                {
                    steamappsCandidates.Add(steamappsDir.FullName);
                }
            }
            catch
            {
            }

            steamappsCandidates.Add(@"E:\SteamLibrary\steamapps");
            steamappsCandidates.Add(@"D:\SteamLibrary\steamapps");
            steamappsCandidates.Add(@"C:\Program Files (x86)\Steam\steamapps");

            for (int i = 0; i < steamappsCandidates.Count; i++)
            {
                string steamapps = steamappsCandidates[i];
                if (string.IsNullOrEmpty(steamapps))
                {
                    continue;
                }

                string candidate = Path.Combine(steamapps, "workshop", "content", "477160", id);
                if (File.Exists(Path.Combine(candidate, "data")))
                {
                    folderPath = candidate;
                    return true;
                }
            }

            return false;
        }

        private static byte[] DecompressByFlags(byte[] data, int uncompressedSize, uint flags)
        {
            uint compression = flags & 0x3F;
            if (compression == 0U)
            {
                return data;
            }

            if (compression == 2U || compression == 3U)
            {
                return DecodeLz4Block(data, uncompressedSize);
            }

            throw new InvalidDataException("Unsupported UnityFS compression: " + compression);
        }

        private static byte[] DecodeLz4Block(byte[] input, int outputSize)
        {
            byte[] output = new byte[outputSize];
            int src = 0;
            int dst = 0;
            while (src < input.Length)
            {
                int token = input[src++];
                int literalLength = token >> 4;
                if (literalLength == 15)
                {
                    int value;
                    do
                    {
                        value = input[src++];
                        literalLength += value;
                    }
                    while (value == 255);
                }

                Buffer.BlockCopy(input, src, output, dst, literalLength);
                src += literalLength;
                dst += literalLength;
                if (src >= input.Length)
                {
                    break;
                }

                int matchOffset = input[src] | (input[src + 1] << 8);
                src += 2;
                int matchLength = token & 0x0F;
                if (matchLength == 15)
                {
                    int value;
                    do
                    {
                        value = input[src++];
                        matchLength += value;
                    }
                    while (value == 255);
                }

                matchLength += 4;
                int matchPos = dst - matchOffset;
                for (int i = 0; i < matchLength; i++)
                {
                    output[dst++] = output[matchPos + i];
                }
            }

            return output;
        }

        private static byte[] ReadBytes(Stream stream, int count)
        {
            byte[] data = new byte[count];
            int read = 0;
            while (read < count)
            {
                int n = stream.Read(data, read, count - read);
                if (n <= 0)
                {
                    throw new EndOfStreamException();
                }
                read += n;
            }
            return data;
        }

        private static byte ReadByte(Stream stream)
        {
            int value = stream.ReadByte();
            if (value < 0)
            {
                throw new EndOfStreamException();
            }
            return (byte)value;
        }

        private static string ReadNullString(Stream stream)
        {
            List<byte> bytes = new List<byte>();
            int value;
            while ((value = stream.ReadByte()) > 0)
            {
                bytes.Add((byte)value);
            }

            if (value < 0)
            {
                throw new EndOfStreamException();
            }

            return System.Text.Encoding.UTF8.GetString(bytes.ToArray());
        }

        private static string ReadAlignedStringLE(Stream stream)
        {
            int length = ReadInt32LE(stream);
            if (length < 0 || length > 1024 * 1024)
            {
                throw new InvalidDataException("Invalid string length");
            }

            byte[] bytes = ReadBytes(stream, length);
            Align(stream, 4);
            return System.Text.Encoding.UTF8.GetString(bytes);
        }

        private static string ReadAlignedStringLERelative(Stream stream, long baseOffset)
        {
            int length = ReadInt32LE(stream);
            if (length < 0 || length > 1024 * 1024)
            {
                throw new InvalidDataException("Invalid string length");
            }

            byte[] bytes = ReadBytes(stream, length);
            AlignRelative(stream, baseOffset, 4);
            return System.Text.Encoding.UTF8.GetString(bytes);
        }

        private static void Align(Stream stream, int alignment)
        {
            long mod = stream.Position % alignment;
            if (mod != 0L)
            {
                stream.Position += alignment - mod;
            }
        }

        private static void AlignRelative(Stream stream, long baseOffset, int alignment)
        {
            long mod = (stream.Position - baseOffset) % alignment;
            if (mod != 0L)
            {
                stream.Position += alignment - mod;
            }
        }

        private static short ReadInt16LE(Stream stream) => (short)ReadUInt16LE(stream);
        private static int ReadInt32LE(Stream stream) => unchecked((int)ReadUInt32LE(stream));
        private static long ReadInt64LE(Stream stream) => unchecked((long)ReadUInt64LE(stream));
        private static int ReadInt32BE(Stream stream) => unchecked((int)ReadUInt32BE(stream));
        private static long ReadInt64BE(Stream stream) => unchecked((long)ReadUInt64BE(stream));

        private static ushort ReadUInt16LE(Stream stream)
        {
            int b0 = ReadByte(stream);
            int b1 = ReadByte(stream);
            return (ushort)(b0 | (b1 << 8));
        }

        private static uint ReadUInt32LE(Stream stream)
        {
            uint b0 = ReadByte(stream);
            uint b1 = ReadByte(stream);
            uint b2 = ReadByte(stream);
            uint b3 = ReadByte(stream);
            return b0 | (b1 << 8) | (b2 << 16) | (b3 << 24);
        }

        private static ulong ReadUInt64LE(Stream stream)
        {
            ulong lo = ReadUInt32LE(stream);
            ulong hi = ReadUInt32LE(stream);
            return lo | (hi << 32);
        }

        private static ushort ReadUInt16BE(Stream stream)
        {
            int b0 = ReadByte(stream);
            int b1 = ReadByte(stream);
            return (ushort)((b0 << 8) | b1);
        }

        private static uint ReadUInt32BE(Stream stream)
        {
            uint b0 = ReadByte(stream);
            uint b1 = ReadByte(stream);
            uint b2 = ReadByte(stream);
            uint b3 = ReadByte(stream);
            return (b0 << 24) | (b1 << 16) | (b2 << 8) | b3;
        }

        private static ulong ReadUInt64BE(Stream stream)
        {
            ulong hi = ReadUInt32BE(stream);
            ulong lo = ReadUInt32BE(stream);
            return (hi << 32) | lo;
        }

        private class ScanResult
        {
            public bool Scanned;
            public bool HasRisk;
            public int AudioClipCount;
            public int StreamingClipCount;
            public int AudioClipReadFailureCount;
            public ulong TotalNonStreamingBytes;
            public ulong LargestNonStreamingBytes;
            public string LargestNonStreamingClipName;
            public int LargestNonStreamingLoadType;
            public ulong LargestPreloadedNonStreamingBytes;
            public string LargestPreloadedNonStreamingClipName;
            public int LargestPreloadedNonStreamingLoadType;

            public static ScanResult Allow()
            {
                return new ScanResult { Scanned = true };
            }

            public string ToMessage(string title)
            {
                string clipName = LargestPreloadedNonStreamingBytes > 0UL ? LargestPreloadedNonStreamingClipName : LargestNonStreamingClipName;
                int loadType = LargestPreloadedNonStreamingBytes > 0UL ? LargestPreloadedNonStreamingLoadType : LargestNonStreamingLoadType;
                ulong bytes = LargestPreloadedNonStreamingBytes > 0UL ? LargestPreloadedNonStreamingBytes : LargestNonStreamingBytes;
                string loadTypeName = loadType == 0 ? "DecompressOnLoad" : "CompressedInMemory";
                return $"音频风险：{title} 含预加载音频 {clipName}，约 {FormatBytes(bytes)}，加载方式 {loadTypeName}，不是 Streaming，可能整段进内存导致崩溃，已取消换图。";
            }
        }
    }
}
