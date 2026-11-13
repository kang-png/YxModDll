using HarmonyLib;
using HumanAPI;
using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using UnityEngine;
using UnityEngine.UI;
using YxModDll.Mod;
using Button = UnityEngine.UI.Button;

namespace YxModDll.Patches
{
    [HarmonyPatch, Obfuscation(Exclude = true, Feature = "renaming,hidemethods", ApplyToMembers = true)]
    internal static class Patcher_PresetMenu
    {
        [HarmonyPrefix, HarmonyPatch(typeof(ListView), "Bind")]
        private static bool Bind(ListView __instance, IList list, List<Button> ___buttons,
            ref int ___orginalItemsInList, ref int ___maxItemsOnScreen, ref bool ___forceSnap,
            ref GameObject ___newSelectedObject, ref float ___transitionPhase)
        {
            if (__instance.itemTemplate.GetComponent<CustomizationPresetMenuItem>() == null
                || __instance.itemContainer.GetComponent<HorizontalLayoutGroup>() == null) return true;
            __instance.Clear();
            ___orginalItemsInList = list.Count;
            ___newSelectedObject = null; ___forceSnap = false; ___transitionPhase = 1f;
            if (list.Count == 0) return false;
            float step = __instance.itemTemplate.GetComponent<LayoutElement>().preferredWidth + __instance.itemSpacing;
            ___maxItemsOnScreen = Mathf.CeilToInt(((RectTransform)__instance.transform).rect.width / step) + 1;
            __instance.isCarousel = list.Count > ___maxItemsOnScreen;
            var state = __instance.GetComponent<PresetMenuList>() ?? __instance.gameObject.AddComponent<PresetMenuList>();
            state.Bind(__instance, list, ___buttons, ___maxItemsOnScreen);
            return false;
        }

        [HarmonyPrefix, HarmonyPatch(typeof(ListView), "Clear")]
        private static bool Clear(ListView __instance)
        {
            var state = __instance.GetComponent<PresetMenuList>();
            if (state == null || !state.IsBound) return true;
            state.Clear(); __instance.isCarousel = false;
            return false;
        }

        [HarmonyPrefix, HarmonyPatch(typeof(ListView), "GetButton")]
        private static void GetButton(ListView __instance, int index) => Ensure(__instance, index);

        [HarmonyPrefix, HarmonyPatch(typeof(ListView), "FocusItem", new[] { typeof(int) })]
        private static void Focus(ListView __instance, int index, int ___maxItemsOnScreen, int ___orginalItemsInList)
        {
            if (__instance.isCarousel)
            {
                index += ___maxItemsOnScreen;
                if (index > ___orginalItemsInList) index -= ___orginalItemsInList;
            }
            Ensure(__instance, index);
        }

        [HarmonyPrefix, HarmonyPatch(typeof(ListView), "JumpToTarget")]
        private static void Jump(ListView __instance, int ___targetItemIndex) => Ensure(__instance, ___targetItemIndex);

        [HarmonyPrefix, HarmonyPatch(typeof(ListView), "ScrollToItem")]
        private static void ScrollToItem(ListView __instance, ListViewItem item, int ___maxItemsOnScreen)
        {
            var state = __instance.GetComponent<PresetMenuList>();
            if (state != null && state.IsBound) state.EnsureCarouselSlot(item, ___maxItemsOnScreen);
        }

        private static void Ensure(ListView list, int index)
        {
            var state = list.GetComponent<PresetMenuList>();
            if (state != null && state.IsBound) state.EnsureSlot(index);
        }

        [HarmonyPrefix, HarmonyPatch(typeof(ListView), "OnPointerClick")]
        private static void Click(ListView __instance) => __instance.GetComponent<PresetMenuList>()?.CancelSelection();

        [HarmonyPrefix, HarmonyPatch(typeof(ListView), "OnSubmit")]
        private static void Submit(ListView __instance) => Click(__instance);

        [HarmonyPrefix, HarmonyPatch(typeof(CustomizationPresetMenu), "LoadClick")]
        private static void Commit(CustomizationPresetMenu __instance) => __instance.list.GetComponent<PresetMenuList>()?.FlushSelection();

        [HarmonyPrefix, HarmonyPatch(typeof(CustomizationPresetMenu), "SaveClick")]
        private static void Save(CustomizationPresetMenu __instance) => Commit(__instance);

        [HarmonyPrefix, HarmonyPatch(typeof(CustomizationPresetMenu), "DeleteClick")]
        private static void Delete(CustomizationPresetMenu __instance) => Commit(__instance);

        // 保留原生标签、按钮、新建槽和选中逻辑，只移走 Bind 中的同步读图。
        [HarmonyTranspiler, HarmonyPatch(typeof(CustomizationPresetMenuItem), "Bind")]
        private static IEnumerable<CodeInstruction> DeferThumbnail(IEnumerable<CodeInstruction> instructions)
        {
            MethodInfo getter = AccessTools.PropertyGetter(typeof(WorkshopItemMetadata), "thumbnailTexture");
            MethodInfo replacement = ((Func<WorkshopItemMetadata, CustomizationPresetMenuItem, Texture2D>)ReadThumbnail).Method;
            bool found = false;
            foreach (var code in instructions)
            {
                if (code.Calls(getter))
                {
                    yield return new CodeInstruction(OpCodes.Ldarg_0).MoveLabelsFrom(code).MoveBlocksFrom(code);
                    code.opcode = OpCodes.Call; code.operand = replacement; found = true;
                }
                yield return code;
            }
            if (!found) throw new InvalidOperationException("未找到原生模板卡片的缩略图读取调用。");
        }

        private static bool IsManaged(CustomizationPresetMenuItem item)
        {
            var state = item.GetComponentInParent<PresetMenuList>();
            return state != null && state.IsBound;
        }

        private static Texture2D ReadThumbnail(WorkshopItemMetadata preset, CustomizationPresetMenuItem item)
            => IsManaged(item) ? null : preset.thumbnailTexture;

        [HarmonyPrefix, HarmonyPatch(typeof(CustomizationPresetMenuItem), "Bind")]
        private static void BeforeBind(CustomizationPresetMenuItem __instance, ref RagdollPresetMetadata ___boundData)
        {
            if (IsManaged(__instance)) ___boundData = null;
        }

        [HarmonyPostfix, HarmonyPatch(typeof(CustomizationPresetMenuItem), "Bind")]
        private static void AfterBind(CustomizationPresetMenuItem __instance, ref RagdollPresetMetadata ___boundData)
        {
            if (IsManaged(__instance)) ___boundData = null;
        }
    }
}
