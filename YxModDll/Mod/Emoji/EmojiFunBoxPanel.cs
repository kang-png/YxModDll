using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace YxModDll.Mod.Emoji
{
    public partial class EmojiManager
    {
        private List<FunBoxPack> funBoxPacks = new List<FunBoxPack>();
        private List<EmojiData> funBoxImages;
        private bool funBoxLoading, funBoxRefreshing, funBoxLoaded;
        private string funBoxSearch = "", funBoxTitle = "";
        private string funBoxCatalogSearch = "";
        private Vector2 funBoxCatalogScrollPos;

        private void DrawFunBox(ref Rect area)
        {
            bool enabled = GUI.enabled;
            GUI.enabled = enabled && !funBoxLoading;
            UI.LabelAt(area.x, area.y + 2f, 44f, 28f, "筛选", emptyStyle);
            GUI.SetNextControlName("FunBoxSearch");
            string previousSearch = funBoxSearch;
            funBoxSearch = GUI.TextField(new Rect(area.x + 48f, area.y, area.width - 230f, 30f), funBoxSearch, 80, inputStyle);
            if (UI.ButtonAt(area.xMax - 174f, area.y, 72f, 30f, "清空", actionButtonStyle)) funBoxSearch = "";
            if (previousSearch != funBoxSearch) scrollPos = Vector2.zero;
            GUI.enabled = enabled && !funBoxLoading && !funBoxRefreshing;
            if (UI.ButtonAt(area.xMax - 96f, area.y, 96f, 30f, funBoxImages == null ? "刷新目录" : "返回列表", actionButtonStyle))
            {
                if (funBoxImages == null) StartCoroutine(LoadFunBoxCatalog());
                else ReturnToFunBoxCatalog();
            }
            GUI.enabled = enabled;
            area.y += 40f; area.height -= 40f;
            if (funBoxImages != null)
            {
                UI.LabelAt(area.x, area.y, area.width, 28f, funBoxTitle, emptyStyle);
                area.y += 34f; area.height -= 34f;
                List<EmojiData> images = FilterFunBoxImages();
                if (images.Count == 0) UI.LabelAt(area.x + 10f, area.y + 12f, area.width - 20f, 28f, "当前包内没有匹配的表情文字", emptyStyle);
                else DrawEmojiGrid(ref area, images, false);
                return;
            }
            List<FunBoxPack> packs = FilterFunBoxPacks();
            UI.LabelAt(area.x, area.y, area.width, 28f, "全部表情包（" + funBoxPacks.Count + "） · 匹配 " + packs.Count + " 个", emptyStyle);
            area.y += 34f; area.height -= 34f;
            if (packs.Count == 0)
            {
                UI.LabelAt(area.x + 10f, area.y + 12f, area.width - 20f, 56f,
                    funBoxLoading ? "正在加载 FunBox 表情包…" : "没有找到匹配的包名；清空筛选或刷新目录", guideBodyStyle);
                return;
            }
            const float rowHeight = 76f;
            Rect content = new Rect(0, 0, area.width - 20f, Mathf.Max(area.height, packs.Count * rowHeight));
            bool inside = area.Contains(Event.current.mousePosition);
            scrollPos = GUI.BeginScrollView(area, scrollPos, content);
            int first = Mathf.Max(0, (int)(scrollPos.y / rowHeight));
            int last = Mathf.Min(packs.Count, Mathf.CeilToInt((scrollPos.y + area.height) / rowHeight) + 1);
            for (int i = first; i < last; i++)
            {
                FunBoxPack pack = packs[i];
                Rect row = new Rect(0, i * rowHeight, content.width, rowHeight - 4f);
                GUI.enabled = enabled && !funBoxLoading;
                bool clicked = UI.ButtonAt(ref row, "", emojiButtonStyle);
                GUI.enabled = enabled;
                Rect image = new Rect(4f, row.y + 4f, 64f, 64f);
                Texture2D cover = null;
                if (!string.IsNullOrEmpty(pack.Cover)) { EnsureThumbnail(pack.Cover); thumbnailCache.TryGetValue(pack.Cover, out cover); }
                if (cover != null) UI.DrawImage(ref image, cover, ScaleMode.ScaleToFit);
                UI.LabelAt(80f, row.y + 6f, row.width - 88f, 30f, pack.Name, emptyStyle);
                UI.LabelAt(80f, row.y + 38f, row.width - 88f, 28f, "下载 " + pack.Downloads + " 次 · 点击查看", emptyStyle);
                if (inside && image.Contains(Event.current.mousePosition)) { hoveredTexture = cover; hoveredName = pack.Name; }
                if (clicked) { StartCoroutine(LoadFunBoxImages(pack)); guiActionTriggered = true; break; }
            }
            GUI.EndScrollView();
        }

        private List<FunBoxPack> FilterFunBoxPacks() => funBoxSearch.Length == 0 ? funBoxPacks
            : funBoxPacks.FindAll(pack => (pack.Name ?? "").IndexOf(funBoxSearch, StringComparison.OrdinalIgnoreCase) >= 0);
        private List<EmojiData> FilterFunBoxImages() => funBoxSearch.Length == 0 ? funBoxImages
            : funBoxImages.FindAll(image => (image.emojiName ?? "").IndexOf(funBoxSearch, StringComparison.OrdinalIgnoreCase) >= 0);

        private void ReturnToFunBoxCatalog()
        {
            funBoxImages = null;
            funBoxSearch = funBoxCatalogSearch;
            scrollPos = funBoxCatalogScrollPos;
            mediaStatus = "FunBox：按包名搜索已收录的全部目录；刷新目录会合并新增包。";
        }

        private void InitializeFunBoxCatalog()
        {
            if (funBoxLoaded) return;
            funBoxPacks = FunBoxCatalog.Load(); funBoxLoaded = true;
            mediaStatus = "FunBox：已收录 " + funBoxPacks.Count + " 个包；可按包名搜索全部目录。";
        }

        private IEnumerator LoadFunBoxCatalog()
        {
            if (funBoxLoading || funBoxRefreshing) yield break;
            InitializeFunBoxCatalog();
            funBoxRefreshing = true; mediaStatus = "FunBox：已收录 " + funBoxPacks.Count + " 个包，正在合并在线更新…";
            try
            {
                List<FunBoxPack> result = null; string error = null;
                yield return FunBoxService.Catalog((items, message) => { result = items; error = message; });
                if (error != null) { if (funBoxImages == null) mediaStatus = "已收录 " + funBoxPacks.Count + " 个包；在线刷新失败：" + error; yield break; }
                funBoxPacks = FunBoxCatalog.Merge(funBoxPacks, result);
                try { FunBoxCatalog.Save(funBoxPacks); }
                catch (Exception e) { mediaStatus = "目录已更新，缓存保存失败：" + e.Message; yield break; }
                if (funBoxImages == null) mediaStatus = "FunBox：已收录 " + funBoxPacks.Count + " 个包；按包名搜索全部目录，刷新合并新增包。";
            }
            finally { funBoxRefreshing = false; }
        }

        private IEnumerator LoadFunBoxImages(FunBoxPack pack)
        {
            if (funBoxLoading) yield break;
            funBoxLoading = true; mediaStatus = "正在读取表情包…";
            try
            {
                List<EmojiData> result = null; string error = null;
                yield return FunBoxService.Images(pack, (items, message) => { result = items; error = message; });
                if (error != null) { mediaStatus = error; yield break; }
                funBoxCatalogSearch = funBoxSearch;
                funBoxCatalogScrollPos = scrollPos;
                funBoxImages = result; funBoxSearch = ""; funBoxTitle = pack.Name + "（" + result.Count + " 张）";
                scrollPos = Vector2.zero;
                mediaStatus = "FunBox：点击图片发送，悬停查看原图 / GIF，☆ 收藏。";
            }
            finally { funBoxLoading = false; }
        }
    }
}
