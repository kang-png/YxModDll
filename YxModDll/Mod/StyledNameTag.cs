using System.Reflection;
using System.Text.RegularExpressions;
using YxModDll.Mod.Emoji;
using Multiplayer;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace YxModDll.Mod
{
    [Obfuscation(Exclude = true, Feature = "renaming,hidemethods", ApplyToMembers = true)]
    internal sealed class StyledNameTag : MonoBehaviour
    {
        private const float AvatarSize = 36f;
        private const float AvatarGap = 7f;
        private const float MaxNameWidth = 430f;
        private readonly SteamAvatarSlot avatarSlot = new SteamAvatarSlot();
        private NetPlayer player;
        private NameTag nameTag;
        private Renderer originalText;
        private bool styled, textWasActive, backgroundWasActive;
        private RectTransform plate;
        private TextMeshProUGUI label;
        private RawImage avatar;
        private Material outlinedMaterial;
        private TMP_FontAsset primaryFont;
        private readonly NameTagSymbolFont symbolFont = new NameTagSymbolFont();
        private string lastName;
        private float nameWidth, nextAvatarCheck;

        private void Awake()
        {
            nameTag = GetComponent<NameTag>();
            player = GetComponentInParent<NetPlayer>();
            originalText = nameTag.textMesh.GetComponent<Renderer>();
        }

        private void LateUpdate()
        {
            if (!UI_SheZhi.styledNameTags)
            {
                if (styled) RestoreOriginal();
                return;
            }
            // The game's Update still controls the renderer flags, including the name key
            // timeout and hide-and-seek. Both name styles share its billboard transform.
            bool visible = originalText.enabled && player != null && player.host != null;
            if (!visible)
            {
                if (plate != null && plate.gameObject.activeSelf) plate.gameObject.SetActive(false);
                return;
            }
            if (!styled)
            {
                if (plate == null)
                {
                    var subtitles = SubtitleManager.instance;
                    if (subtitles == null || subtitles.progressText == null || subtitles.progressText.font == null) return;
                    Build(subtitles.progressText.font);
                }
                textWasActive = originalText.gameObject.activeSelf;
                backgroundWasActive = nameTag.textBG.activeSelf;
                originalText.gameObject.SetActive(false);
                nameTag.textBG.SetActive(false);
                styled = true;
            }
            if (!plate.gameObject.activeSelf) plate.gameObject.SetActive(true);
            bool layoutChanged = false;
            string name = player.host.name ?? string.Empty;
            if (lastName != name)
            {
                lastName = name;
                FitNickname(name);
                layoutChanged = true;
            }
            if (Time.unscaledTime >= nextAvatarCheck)
            {
                nextAvatarCheck = Time.unscaledTime + 0.5f;
                var texture = avatarSlot.Get(PausePlayerList.ResolveSteamId(player.human, player.skinUserId));
                avatar.texture = texture;
                if (avatar.enabled != (texture != null))
                {
                    avatar.enabled = texture != null;
                    layoutChanged = true;
                }
            }
            if (layoutChanged)
            {
                float leading = avatar.enabled ? AvatarSize + AvatarGap : 0f;
                plate.sizeDelta = new Vector2(nameWidth + leading, 66f);
                label.rectTransform.offsetMin = new Vector2(leading, 0f);
            }
        }

        private static readonly Regex RichTag = new Regex(@"<[^<>]+>");

        private void FitNickname(string name)
        {
            string source = EmojiUnicode.CleanInput(name.Replace('\r', ' ').Replace('\n', ' '), false);
            var font = symbolFont.ForName(primaryFont, nameTag.textMesh.font, RichTag.Replace(source, string.Empty));
            if (label.font != font)
            {
                label.font = font;
                label.fontSharedMaterial = outlinedMaterial;
            }
            label.text = source;
            const float padding = 4f;
            if (label.preferredWidth > MaxNameWidth - padding)
            {
                // TMP 2017's built-in ellipsis can reuse a sprite's material and
                // element type for the replacement glyph. Cut the display copy before parsing.
                var ends = EmojiUnicode.Boundaries(source);
                Match tag = RichTag.Match(source);
                ends.RemoveAll(end =>
                {
                    while (tag.Success && end >= tag.Index + tag.Length) tag = tag.NextMatch();
                    return tag.Success && end > tag.Index;
                });

                int low = 0, high = ends.Count - 1;
                while (low < high)
                {
                    int mid = low + (high - low + 1) / 2;
                    label.text = source.Substring(0, ends[mid]) + "…";
                    if (label.preferredWidth <= MaxNameWidth - padding) low = mid;
                    else high = mid - 1;
                }
                label.text = source.Substring(0, ends[low]) + "…";
            }
            nameWidth = Mathf.Clamp(Mathf.Ceil(label.preferredWidth) + padding, padding, MaxNameWidth);
        }

        private RectTransform Child(string childName, Transform parent)
        {
            var obj = new GameObject(childName, typeof(RectTransform));
            obj.layer = originalText.gameObject.layer;
            var rect = (RectTransform)obj.transform;
            rect.SetParent(parent, false);
            return rect;
        }

        private void Build(TMP_FontAsset font)
        {
            plate = Child("YxModStyledNameTag", transform);
            plate.localPosition = transform.InverseTransformPoint(originalText.transform.position);
            plate.localScale = Vector3.one * 0.0024f;
            plate.gameObject.AddComponent<Canvas>().renderMode = RenderMode.WorldSpace;

            RectTransform photo = Child("SteamAvatar", plate);
            photo.anchorMin = photo.anchorMax = photo.pivot = new Vector2(0f, 0.5f);
            photo.anchoredPosition = Vector2.zero;
            photo.sizeDelta = new Vector2(AvatarSize, AvatarSize);
            avatar = photo.gameObject.AddComponent<RawImage>();
            avatar.raycastTarget = false;
            avatar.enabled = false;

            RectTransform text = Child("Nickname", plate);
            label = text.gameObject.AddComponent<TextMeshProUGUI>();
            label.autoSizeTextContainer = false;
            text.anchorMin = Vector2.zero;
            text.anchorMax = Vector2.one;
            text.offsetMin = text.offsetMax = Vector2.zero;
            label.raycastTarget = false;
            label.font = font;
            primaryFont = font;
            outlinedMaterial = new Material(font.material);
            outlinedMaterial.SetColor(ShaderUtilities.ID_OutlineColor, Color.black);
            outlinedMaterial.SetFloat(ShaderUtilities.ID_OutlineWidth, 0.16f);
            outlinedMaterial.EnableKeyword("OUTLINE_ON");
            label.fontSharedMaterial = outlinedMaterial;
            label.fontSize = 36f;
            label.color = Color.white;
            label.richText = true;
            label.enableWordWrapping = false;
            label.overflowMode = TextOverflowModes.Overflow;
            label.alignment = TextAlignmentOptions.MidlineLeft;
            label.enableVertexGradient = true;
            var lower = new Color32(191, 219, 255, 255);
            label.colorGradient = new VertexGradient(Color.white, Color.white, lower, lower);
        }

        private void RestoreOriginal()
        {
            if (plate != null) plate.gameObject.SetActive(false);
            if (originalText != null) originalText.gameObject.SetActive(textWasActive);
            if (nameTag != null && nameTag.textBG != null) nameTag.textBG.SetActive(backgroundWasActive);
            avatarSlot.Release();
            if (avatar != null) avatar.texture = null;
            nextAvatarCheck = 0f;
            lastName = null;
            styled = false;
        }

        private void OnDisable()
        {
            if (styled) RestoreOriginal();
        }

        private void OnDestroy()
        {
            symbolFont.Release();
            if (outlinedMaterial != null) Destroy(outlinedMaterial);
            if (plate != null) Destroy(plate.gameObject);
        }
    }
}
