using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace YxModDll.Mod.Pets
{
    [System.Reflection.Obfuscation(Exclude = true, ApplyToMembers = true)]
    internal sealed class PetRules
    {
        internal string DefaultPetId;
        internal string[] InitialOwnedPets;
        internal int SkinSwapLevel, PetSyncLevel, EmoteTalkLevel, MoodEmoteLevel, ComboEmoteLevel;
        internal float LonelinessFloor, SnackMood, BondSnackProgress;
        internal PetReward[] Rewards;
    }
    [System.Reflection.Obfuscation(Exclude = true, ApplyToMembers = true)]
    internal struct PetReward { internal PetEventKind Kind; internal int Coins; internal float Cooldown; }
    [System.Reflection.Obfuscation(Exclude = true, ApplyToMembers = true)]
    internal sealed class PetSnapshot
    {
        internal PetDefinition[] Pets;
        internal ShopItem[] Shop;
        internal PetDefinition Defaults;
        internal PetRules Rules;
        internal string Json, Source;
    }

    [System.Reflection.Obfuscation(Exclude = true, Feature = "renaming,hidemethods", ApplyToMembers = true)]
    internal static class PetManifest
    {
        private static PetSnapshot current;
        internal static int Revision { get; private set; }
        internal static string Status { get; private set; }
        internal static string Folder => Path.Combine(PetPaths.BepInExRoot, "pets");
        internal static string LocalFile => Path.Combine(Folder, "manifest.local.json");
        internal static string CacheFile => Path.Combine(Folder, "manifest.cache.json");
        internal static PetSnapshot Current { get { if (current == null) LoadLocal(); return current; } }
        internal static string BuiltinJson()
        {
            using (var stream = typeof(PetManifest).Assembly.GetManifestResourceStream("YxModDll.Pets.catalog.json"))
            using (var reader = new StreamReader(stream, Encoding.UTF8)) return reader.ReadToEnd();
        }
        internal static void LoadLocal()
        {
            if (current == null) Apply(Parse(BuiltinJson(), "内置七宠"));
            string warning = null;
            foreach (string file in new[] { LocalFile, CacheFile })
            {
                if (!File.Exists(file)) continue;
                try { Apply(Parse(File.ReadAllText(file, Encoding.UTF8), file == LocalFile ? "本地配置" : "远端缓存")); if (warning != null) Status=warning+"；使用"+current.Source; return; }
                catch (Exception error) when (error is IOException || error is FormatException || error is UnauthorizedAccessException)
                { warning=Status=error.Message; UnityEngine.Debug.LogWarning("[YxMod 宠物] " + Status); }
            }
        }
        internal static void Apply(PetSnapshot snapshot)
        {
            current = snapshot; Revision++; Status = snapshot.Source + " · " + snapshot.Pets.Length + " 种宠物";
        }
        internal static void Report(string status) { Status = status; }
        internal static void Cache(PetSnapshot snapshot)
        {
            Directory.CreateDirectory(Folder);
            string temp = CacheFile + ".tmp";
            File.WriteAllText(temp, snapshot.Json, new UTF8Encoding(false));
            if (File.Exists(CacheFile)) File.Replace(temp, CacheFile, null); else File.Move(temp, CacheFile);
        }
        internal static bool ValidId(string id)
        {
            if (string.IsNullOrEmpty(id) || Encoding.UTF8.GetByteCount(id) > 32) return false;
            foreach (char c in id) if (!(c >= 'a' && c <= 'z' || c >= '0' && c <= '9' || c == '_' || c == '-')) return false;
            return id[0] != '_';
        }
        private static string DirectoryName(string value)
        {
            if (string.IsNullOrEmpty(value) || !value.StartsWith("pets/", StringComparison.Ordinal) || value.Contains("\\") || value.Contains(":")
                || value.Split('/').Any(part => part.Length == 0 || part == "." || part == ".." || part.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)) throw new FormatException("非法宠物素材目录");
            return value;
        }
        private static Dictionary<string, object> Obj(object value) => value as Dictionary<string, object> ?? throw new FormatException("宠物清单需要 JSON 对象");
        private static object Get(Dictionary<string, object> data, string key) { object value; if (!data.TryGetValue(key, out value)) throw new FormatException("宠物清单缺少 " + key); return value; }
        private static List<object> List(object value) => value as List<object> ?? throw new FormatException("宠物清单需要数组");
        private static string Str(object value) => value as string ?? throw new FormatException("宠物清单需要字符串");
        private static string S(Dictionary<string, object> d, string key) => Str(Get(d, key));
        private static float Number(object value, float min = 0, float max = float.MaxValue)
        {
            if (!(value is double)) throw new FormatException("宠物清单需要数字");
            double n = (double)value;
            if (n < min || n > max || double.IsNaN(n) || double.IsInfinity(n)) throw new FormatException("宠物清单数值超出范围");
            return (float)n;
        }
        private static float N(Dictionary<string, object> d, string key, float min = 0, float max = float.MaxValue) => Number(Get(d, key), min, max);
        private static int Int(Dictionary<string, object> d, string key, int min = 0, int max = int.MaxValue)
        { object value=Get(d,key); if (!(value is double)) throw new FormatException(key + " 必须为整数"); double n=(double)value; if (n<min || n>max || n!=Math.Floor(n)) throw new FormatException(key + " 必须为范围内的整数"); return (int)n; }
        private static bool Bool(Dictionary<string, object> d, string key) { object value = Get(d, key); if (!(value is bool)) throw new FormatException(key + " 必须为布尔值"); return (bool)value; }
        private static string[] Strings(object value) => List(value).Select(Str).ToArray();
        private static string Optional(Dictionary<string, object> d, string key) { object v; return d.TryGetValue(key, out v) && v != null ? Str(v) : null; }
        private static T EnumValue<T>(string value) where T : struct { T result; if (!Enum.TryParse(value, false, out result) || !Enum.IsDefined(typeof(T), result)) throw new FormatException("未知宠物类型 " + value); return result; }
        private static string ActionName(string value)
        {
            if (string.IsNullOrEmpty(value) || Encoding.UTF8.GetByteCount(value) > 32 || value.Any(c => char.IsControl(c) || "/\\<>:,".IndexOf(c) >= 0) || value == "." || value == ".." || value == "off") throw new FormatException("非法宠物动作名");
            return value;
        }
        private static string EmoteName(string value)
        {
            if (value != null && (Encoding.UTF8.GetByteCount(value) > 32 || value.Any(char.IsControl))) throw new FormatException("宠物表情名超过协议范围");
            return value;
        }
        private static PetGrowthProfile Growth(object value)
        {
            var d = Obj(value); float[] levels = List(Get(d, "bondThresholds")).Select(v => Number(v)).ToArray();
            if (levels.Length < 2 || levels[0] != 0 || levels.Skip(1).Where((n,i) => n <= levels[i]).Any()) throw new FormatException("亲密度阈值必须从 0 严格递增");
            float hatch = N(d, "hatchTarget", 1), small = N(d, "eggSmallCrack"), big = N(d, "eggBigCrack");
            if (small > big || big > hatch) throw new FormatException("蛋裂纹阈值不合法");
            return new PetGrowthProfile(hatch, N(d, "babyTarget", 0.001f), small, big, levels);
        }
        private static PetEventProfile Events(object value)
        {
            var rows = List(Get(Obj(value), "cfg"));
            if (rows.Count != Enum.GetValues(typeof(PetEventKind)).Length) throw new FormatException("成长事件表长度不正确");
            return new PetEventProfile(rows.Select(v => { var d = Obj(v); return new PetEventProfile.EventCfg { weight = N(d,"weight"), cooldown = N(d,"cooldown"), emote = EmoteName(Optional(d,"emote")), mood = N(d,"mood",-100,100), maxShare = N(d,"maxShare",0,1) }; }).ToArray());
        }
        private static PetExpressionProfile Expression(object value)
        { var d = Obj(value); var baby = Strings(Get(d,"babyEmotes")).Select(EmoteName).ToArray(); var mature = Strings(Get(d,"matureEmotes")).Select(EmoteName).ToArray(); if (baby.Length > 52 || mature.Length > 52 || baby.Any(string.IsNullOrEmpty) || mature.Any(string.IsNullOrEmpty)) throw new FormatException("宠物表情表不合法"); return new PetExpressionProfile(baby,mature); }
        private static PetBehaviorProfile Behavior(object value)
        {
            var d = Obj(value); float w = N(d,"wanderWeight",0,1), c = N(d,"casualWeight",0,1), min = N(d,"idleIntervalMin",0.01f), max = N(d,"idleIntervalMax",0.01f);
            if (w+c > 1.00001f || min > max) throw new FormatException("宠物行为概率或间隔不合法");
            return new PetBehaviorProfile(EnumValue<PetMoveMode>(S(d,"moveMode")), Bool(d,"avoidCenter"),w,c,min,max,N(d,"wanderSpeed"),Strings(Get(d,"casualActions")).Select(ActionName).ToArray());
        }
        private static PetDialogueProfile Dialogue(object value)
        {
            var d = Obj(value);
            return new PetDialogueProfile(List(Get(d,"lines")).Select(v => { var row = Obj(v); return new PetDialogueProfile.LineDef { trigger = EnumValue<PetDialogue.Trigger>(S(row,"trigger")), text = S(row,"text"), minBond = Int(row,"minBond"), emote = EmoteName(Optional(row,"emote")) }; }).ToArray(), N(d,"cooldown"), N(d,"showDuration"));
        }
        private static PetMoodProfile Mood(object value)
        {
            var d = Obj(value); float he = N(d,"happyEnter",0,100), hx = N(d,"happyExit",0,100), le = N(d,"lowEnter",0,100), lx = N(d,"lowExit",0,100);
            if (hx > he || le > lx || le >= he) throw new FormatException("宠物心情阈值不合法");
            return new PetMoodProfile(he,hx,le,lx,N(d,"positiveSensitivity"),N(d,"negativeSensitivity"),EmoteName(Optional(d,"happyEmote")),EmoteName(Optional(d,"lowEmote")));
        }
        private static PetSkinDef[] Skins(object value)
        {
            var actions = new HashSet<string>();
            var result = List(value).Select(v => { var d = Obj(v); string a = ActionName(S(d,"action")); if (!actions.Add(a)) throw new FormatException("重复宠物皮肤 " + a); return new PetSkinDef { name = S(d,"name"), action = a, emoteStage = Int(d,"emoteStage",1,2), unlockBond = Int(d,"unlockBond") }; }).ToArray();
            if (result.Length == 0 || result[0].action != "mature") throw new FormatException("皮肤首项必须为 mature 原皮"); return result;
        }
        private static T Profile<T>(Dictionary<string, object> d, string key, Func<object,T> parse, T fallback)
        { object value; return d.TryGetValue(key,out value) && value != null ? parse(value) : fallback; }
        private static PetDefinition Definition(Dictionary<string, object> d, PetDefinition fallback, bool defaults)
        {
            string id = defaults ? "defaults" : S(d,"petId");
            if (!ValidId(id)) throw new FormatException("非法宠物 ID " + id);
            string name = defaults ? "默认宠物" : S(d,"displayName");
            if (string.IsNullOrWhiteSpace(name) || Encoding.UTF8.GetByteCount(name) > 64 || name.Any(c => char.IsControl(c) || c == '<' || c == '>')) throw new FormatException("非法宠物名称");
            return new PetDefinition(id,name,defaults ? "pets/defaults" : DirectoryName(S(d,"spriteDir")),
                Profile(d,"growth",Growth,fallback?.Growth), Profile(d,"events",Events,fallback?.Events), Profile(d,"expression",Expression,fallback?.Expression),
                Profile(d,"behavior",Behavior,fallback?.Behavior), Profile(d,"dialogue",Dialogue,fallback?.Dialogue), Profile(d,"skins",Skins,fallback?.Skins), Profile(d,"mood",Mood,fallback?.Mood),
                DirectoryName(Optional(d,"eggDir") ?? fallback?.EggDir ?? "pets/_shared"));
        }
        internal static PetSnapshot Parse(string json, string source)
        {
            var d = Obj(PetJson.Parse(json)); if (Int(d,"schemaVersion") != 1) throw new FormatException("不支持的宠物清单版本");
            var defaults = Obj(Get(d,"defaults"));
            foreach (string key in new[] { "growth","events","expression","behavior","dialogue","skins","mood","eggDir" }) if (Get(defaults,key) == null) throw new FormatException("默认配置不能为空 " + key);
            PetDefinition basis = Definition(defaults,null,true);
            PetDefinition[] pets = List(Get(d,"pets")).Select(v => Definition(Obj(v),basis,false)).ToArray();
            if (pets.Length == 0 || pets.Select(p => p.PetId).Distinct().Count() != pets.Length) throw new FormatException("宠物为空或 ID 重复");
            var r = Obj(Get(d,"rules"));
            var rules = new PetRules { DefaultPetId = S(r,"defaultPetId"), InitialOwnedPets = Strings(Get(r,"initialOwnedPets")), SkinSwapLevel = Int(r,"skinSwapLevel",1), PetSyncLevel = Int(r,"petSyncLevel",1), EmoteTalkLevel = Int(r,"emoteTalkLevel",1), MoodEmoteLevel = Int(r,"moodEmoteLevel",1), ComboEmoteLevel = Int(r,"comboEmoteLevel",1), LonelinessFloor = N(r,"lonelinessFloor",0,100), SnackMood = N(r,"snackMood",0,100), BondSnackProgress = N(r,"bondSnackProgress",0.001f),
                Rewards = List(Get(r,"rewards")).Select(v => { var row = Obj(v); return new PetReward { Kind = EnumValue<PetEventKind>(S(row,"kind")), Coins = Int(row,"coins",0,1000000), Cooldown = N(row,"cooldown") }; }).ToArray() };
            if (!pets.Any(p => p.PetId == rules.DefaultPetId) || !rules.InitialOwnedPets.Contains(rules.DefaultPetId) || rules.InitialOwnedPets.Any(id => !pets.Any(p => p.PetId == id)) || rules.Rewards.Select(x => x.Kind).Distinct().Count() != rules.Rewards.Length) throw new FormatException("默认宠物、初始所有权或奖励表不合法");
            var ids = new HashSet<string>();
            ShopItem[] shop = List(Get(d,"shop")).Select(v => {
                var row = Obj(v); string id = S(row,"id"); if (!ValidId(id) || !ids.Add(id)) throw new FormatException("商品 ID 不合法或重复");
                var item = new ShopItem { id=id, name=S(row,"name"), type=EnumValue<ShopItemType>(S(row,"type")), price=Int(row,"price",0,100000000), targetId=Optional(row,"targetId"), skinAction=Optional(row,"skinAction") };
                if (item.type == ShopItemType.Pet || item.type == ShopItemType.Skin) {
                    var pet = Array.Find(pets,p => p.PetId == item.targetId); if (pet == null || item.type == ShopItemType.Skin && !pet.Skins.Any(s => s.action == item.skinAction)) throw new FormatException("商品引用不存在的宠物或皮肤");
                }
                return item;
            }).ToArray();
            if (!shop.Any(x => x.id == "snack" && x.type == ShopItemType.Snack) || !shop.Any(x => x.id == "bond_l" && x.type == ShopItemType.BondSnackL) || !shop.Any(x => x.id == "incubator" && x.type == ShopItemType.Incubator)) throw new FormatException("缺少三种基础消耗品");
            if (shop.Where(x => x.type == ShopItemType.Pet).GroupBy(x => x.targetId).Any(g => g.Count() > 1) || shop.Where(x => x.type == ShopItemType.Skin).GroupBy(x => x.targetId + "/" + x.skinAction).Any(g => g.Count() > 1)) throw new FormatException("宠物或皮肤重复上架");
            foreach (var pet in pets) if (!rules.InitialOwnedPets.Contains(pet.PetId) && !shop.Any(x => x.type == ShopItemType.Pet && x.targetId == pet.PetId)) throw new FormatException("宠物没有获得方式 " + pet.PetId);
            return new PetSnapshot { Pets=pets, Shop=shop, Defaults=basis, Rules=rules, Json=json, Source=source };
        }
    }
}
