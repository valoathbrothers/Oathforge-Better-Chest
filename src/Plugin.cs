using System;
using System.Reflection;
using BepInEx;
using HarmonyLib;
using UnityEngine;

[assembly: AssemblyTitle("Oathforge Better Chest")]
[assembly: AssemblyProduct("Oathforge Better Chest")]
[assembly: AssemblyVersion("1.0.0.0")]
[assembly: AssemblyFileVersion("1.0.0.0")]
[assembly: AssemblyInformationalVersion("1.0.0")]

namespace OathforgeBetterChest
{
    [BepInPlugin("oathforge.betterchest", "Oathforge Better Chest", "1.0.0")]
    public sealed class Plugin : BaseUnityPlugin
    {
        private Harmony patches;

        private void Awake()
        {
            patches = new Harmony(Info.Metadata.GUID);
            try
            {
                patches.PatchAll(typeof(ChestPatches));
            }
            catch
            {
                patches.UnpatchSelf();
                throw;
            }
        }

        private void OnDestroy()
        {
            ChestPatches.RestoreGrid();
            patches?.UnpatchSelf();
        }
    }

    [HarmonyPatch]
    internal static class ChestPatches
    {
        private const int Columns = 9;

        private static int RowsFor(string name)
        {
            // Some world loot containers share the wooden chest's localized name.
            if (string.IsNullOrEmpty(name)) return 0;
            const string clone = "(Clone)";
            if (name.EndsWith(clone, StringComparison.Ordinal))
                name = name.Substring(0, name.Length - clone.Length);
            switch (name)
            {
                case "piece_chest_private":    return 2;
                case "piece_chest_wood":       return 3;
                case "piece_chest":            return 4;
                case "piece_chest_blackmetal": return 5;
                case "piece_chest_grausten":   return 6;
                default:                       return 0;
            }
        }

        // Valheim creates the inventory in Awake and reads existing items afterwards.
        // Never shrink either axis, replace an inventory, or rearrange its contents.
        [HarmonyPrefix, HarmonyPatch(typeof(Container), "Awake")]
        private static void Expand(Container __instance)
        {
            if (__instance.m_width <= 0 || __instance.m_width > Columns || __instance.m_height <= 0) return;
            int rows = RowsFor(__instance.name);
            if (rows == 0 || __instance.m_height > rows) return;

            __instance.m_width = Columns;
            __instance.m_height = rows;
        }

        private static readonly FieldInfo CurrentContainer = AccessTools.Field(typeof(InventoryGui), "m_currentContainer");
        private static InventoryGrid activeGrid;
        private static Inventory activeInventory;
        private static int activeColumns, activeRows;
        private static float activeSpacing;
        private static Vector2 layoutSize;
        private static bool showingChest, lastLayoutScaled;
        private static RectTransform viewport;
        private static Vector2 originalSize, fittedSize;
        private static Vector3 originalScale, fittedScale;

        // Some mods switch tabs without calling InventoryGui.Show. Check the actual
        // inventory before Valheim lays out the slots. Unchanged frames do no layout.
        [HarmonyPrefix, HarmonyPatch(typeof(InventoryGrid), "UpdateGui")]
        private static void FitChest(InventoryGrid __instance, Inventory ___m_inventory, ref int ___m_width)
        {
            InventoryGui gui = InventoryGui.instance;
            if (!ReferenceEquals(gui?.ContainerGrid, __instance)) return;
            int columns = ___m_inventory?.GetWidth() ?? 0;
            int height = ___m_inventory?.GetHeight() ?? 0;
            float cell = __instance.m_elementSpace;
            if (ReferenceEquals(activeInventory, ___m_inventory) && ReferenceEquals(activeGrid, __instance)
                && columns == activeColumns && height == activeRows)
            {
                if (!showingChest) return;
                // A tab or UI mod can change the panel without replacing the inventory.
                if (cell == activeSpacing && viewport && (viewport.rect.size - layoutSize).sqrMagnitude < 0.001f)
                    return;
            }

            RestoreGrid();
            activeGrid = __instance;
            activeInventory = ___m_inventory;
            activeColumns = columns;
            activeRows = height;
            // Closing the window hides the grid but preserves its cached slot positions.
            bool recenter = lastLayoutScaled;
            lastLayoutScaled = false;
            if (activeColumns != Columns) return;
            if (recenter && ___m_width == Columns) ___m_width = 0;
            if (!(CurrentContainer?.GetValue(gui) is Container chest) || !chest ||
                !ReferenceEquals(chest.GetInventory(), activeInventory) || chest.m_width != Columns) return;
            int rows = RowsFor(chest.name);
            if (rows == 0 || chest.m_height != rows || activeRows < rows) return;

            // The stock window fits eight columns and scrolls only vertically.
            // Give its grid more layout space, keeping its on-screen footprint fixed.
            showingChest = true;
            if (!(__instance.transform is RectTransform rect)) return;
            Vector2 size = rect.rect.size;
            if (size.x <= 0 || size.y <= 0 || cell <= 0)
            {
                activeInventory = null; // Layout is not ready yet.
                return;
            }
            const float padding = 10f;
            // Container.UpdateRows may keep a lower row occupied by an item from a larger grid.
            // Fit the loaded contents, with native scrolling beyond six rows.
            float factor = Math.Min(size.x / (cell * Columns + padding),
                                    size.y / (cell * Math.Min(activeRows, 6) + padding));
            viewport = rect;
            activeSpacing = cell;
            layoutSize = size;
            if (___m_width == Columns) ___m_width = 0;
            if (factor >= 1f) return;

            lastLayoutScaled = true;
            originalSize = rect.sizeDelta;
            originalScale = rect.localScale;
            fittedSize = originalSize + (size / factor - size);
            fittedScale = new Vector3(originalScale.x * factor, originalScale.y * factor, originalScale.z);
            rect.sizeDelta = fittedSize;
            rect.localScale = fittedScale;
            layoutSize = rect.rect.size;
        }

        // The ninth column has no counterpart in the standard player grid.
        [HarmonyPrefix, HarmonyPatch(typeof(InventoryGui), "MoveToUpperInventoryGrid")]
        private static void MoveUp(InventoryGui __instance, ref Vector2i __0)
        {
            if (!showingChest || __instance.ContainerGrid != activeGrid || !__instance.m_playerGrid) return;
            int width = __instance.m_playerGrid.GetInventory()?.GetWidth() ?? 0;
            if (width > 0 && __0.x >= width) __0.x = width - 1;
        }

        [HarmonyPostfix, HarmonyPatch(typeof(InventoryGrid), "OnDisable")]
        private static void GridClosed(InventoryGrid __instance)
        {
            if (ReferenceEquals(activeGrid, __instance)) RestoreGrid();
        }

        internal static void RestoreGrid()
        {
            // Leave later changes by other UI mods alone.
            if (lastLayoutScaled && viewport)
            {
                if (viewport.localScale == fittedScale) viewport.localScale = originalScale;
                if (viewport.sizeDelta == fittedSize) viewport.sizeDelta = originalSize;
            }
            viewport = null;
            activeGrid = null;
            activeInventory = null;
            activeColumns = activeRows = 0;
            showingChest = false;
        }
    }
}
