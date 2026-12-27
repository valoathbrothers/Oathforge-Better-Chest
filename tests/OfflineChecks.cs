using System;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.Serialization;
using HarmonyLib;
using Mono.Cecil;
using OathforgeBetterChest;
using UnityEngine;

static partial class OfflineChecks
{
    private static int checks;

    private static int Main()
    {
        try
        {
            Run();
            System.Console.WriteLine("Passed {0} offline checks.", checks);
            return 0;
        }
        catch (Exception error)
        {
            System.Console.Error.WriteLine(error);
            return 1;
        }
    }

    private static void Check(bool condition, string message)
    {
        if (!condition) throw new Exception("Failed: " + message);
        checks++;
    }

    private static T Blank<T>() => (T)FormatterServices.GetUninitializedObject(typeof(T));

    private static GameObject prefab;
    private static readonly ConditionalWeakTable<Container, string> names = new ConditionalWeakTable<Container, string>();
    private static int overflowWarnings;
    private static readonly BindingFlags Instance = BindingFlags.Instance | BindingFlags.NonPublic;
    private static RectTransform viewport;
    private static Vector2 panel, delta;
    private static Vector3 scale;
    private static Vector2i moved;
    private static int rebuilds;

    private static ItemDrop.ItemData Item(int id)
    {
        var data = Blank<ItemDrop.ItemData.SharedData>();
        data.m_name = "test" + id;
        data.m_maxStackSize = 1;
        if (id == 900) data.m_maxStackSize = 500;
        data.m_weight = 1f;
        var item = new ItemDrop.ItemData { m_shared = data, m_dropPrefab = prefab, m_stack = 1,
            m_quality = 2, m_durability = 87.5f, m_crafterID = 67L, m_crafterName = "Test" };
        item.m_customData.Add("check", id.ToString());
        return item;
    }

    // The stand-ins are local to this test executable. They intercept only calls
    // which would otherwise need native Unity objects, prefabs or a world.
    [HarmonyPatch]
    private static class Fixtures
    {
        private static readonly MethodInfo PlaceLoadedItem = typeof(Inventory).GetMethod("AddItem",
            Instance | BindingFlags.Public, null,
            new[] { typeof(ItemDrop.ItemData), typeof(int), typeof(int), typeof(int), typeof(bool) }, null);

        [HarmonyPrefix, HarmonyPatch(typeof(UnityEngine.Object), "IsNativeObjectAlive")]
        private static bool Alive(ref bool __result) { __result = true; return false; }

        [HarmonyPrefix, HarmonyPatch(typeof(UnityEngine.Object), "get_name")]
        private static bool Name(UnityEngine.Object __instance, ref string __result)
        {
            __result = ReferenceEquals(__instance, prefab) ? "TestPrefab" :
                __instance is Container chest && names.TryGetValue(chest, out string name) ? name : "ContainerGrid";
            return false;
        }

        [HarmonyPrefix, HarmonyPatch(typeof(ZLog), "LogWarning")]
        private static bool Warning(object __0)
        {
            Check(__0.ToString().StartsWith("Trying to add item to occupied slot"), "expected overflow warning");
            overflowWarnings++;
            return false;
        }

        [HarmonyPrefix, HarmonyPatch(typeof(ZLog), "Log")]
        private static bool StackLog(object __0)
        {
            Check(__0.ToString().StartsWith("Added to stack", StringComparison.Ordinal), "unexpected log " + __0);
            return false;
        }

        [HarmonyPrefix, HarmonyPatch(typeof(Inventory), "AddItem", typeof(int), typeof(ItemDrop.ItemData), typeof(bool))]
        private static bool LoadPrefab(Inventory __instance, int __0, ItemDrop.ItemData __1, bool __2, ref bool __result)
        {
            Check(__0 == "TestPrefab".GetStableHashCode(), "prefab id");
            __1.m_dropPrefab = prefab;
            __1.m_shared = Item(__1.m_customData.TryGetValue("check", out string id) ? int.Parse(id) : 900).m_shared;
            // Bypass prefab instantiation only. Retain the native loader's flag
            // for a saved row that lies below the current chest's default size.
            __result = (bool)PlaceLoadedItem.Invoke(__instance,
                new object[] { __1, __1.m_stack, __1.m_gridPos.x, __1.m_gridPos.y, __2 });
            Check(__result, "loaded item could be placed");
            return false;
        }

        // Replace networking and component lookup with the same constructor call
        // the game makes, after the product prefix has set the dimensions.
        [HarmonyPrefix, HarmonyPriority(Priority.Last), HarmonyPatch(typeof(Container), "Awake")]
        private static bool CreateInventory(Container __instance)
        {
            var items = new Inventory(__instance.m_name, null, __instance.m_width, __instance.m_height);
            typeof(Container).GetField("m_inventory", Instance).SetValue(__instance, items);
            return false;
        }

        [HarmonyPrefix, HarmonyPatch(typeof(Component), "get_transform")]
        private static bool TransformOf(ref Transform __result) { __result = viewport; return false; }

        [HarmonyPrefix, HarmonyPatch(typeof(RectTransform), "get_rect")]
        private static bool Bounds(ref Rect __result) { __result = new Rect(Vector2.zero, panel + delta); return false; }

        [HarmonyPrefix, HarmonyPatch(typeof(RectTransform), "get_sizeDelta")]
        private static bool Size(ref Vector2 __result) { __result = delta; return false; }

        [HarmonyPrefix, HarmonyPatch(typeof(RectTransform), "set_sizeDelta")]
        private static bool Resize(Vector2 __0) { delta = __0; return false; }

        [HarmonyPrefix, HarmonyPatch(typeof(Transform), "get_localScale")]
        private static bool Scale(ref Vector3 __result) { __result = scale; return false; }

        [HarmonyPrefix, HarmonyPatch(typeof(Transform), "set_localScale")]
        private static bool Zoom(Vector3 __0) { scale = __0; return false; }

        [HarmonyPrefix, HarmonyPriority(Priority.Last), HarmonyPatch(typeof(InventoryGrid), "UpdateGui")]
        private static bool Layout(Inventory ___m_inventory, ref int ___m_width, ref int ___m_height)
        {
            if (___m_width != ___m_inventory.GetWidth() || ___m_height != ___m_inventory.GetHeight()) ++rebuilds;
            ___m_width = ___m_inventory.GetWidth();
            ___m_height = ___m_inventory.GetHeight();
            return false;
        }

        [HarmonyPrefix, HarmonyPatch(typeof(InventoryGrid), "OnDisable")]
        private static bool NoInput() => false;

        [HarmonyPrefix, HarmonyPriority(Priority.Last), HarmonyPatch(typeof(InventoryGui), "MoveToUpperInventoryGrid")]
        private static bool CapturePosition(Vector2i __0) { moved = __0; return false; }
    }

    private static Container Chest(string name, int width, int height)
    {
        var chest = Blank<Container>();
        names.Add(chest, name);
        chest.m_name = "$piece_chestwood";
        chest.m_width = width;
        chest.m_height = height;
        chest.m_privacy = (Container.PrivacySetting)1;
        typeof(Container).GetMethod("Awake", Instance).Invoke(chest, null);
        Check((int)chest.m_privacy == 1 && chest.m_name == "$piece_chestwood", "privacy and name intact");
        return chest;
    }

    private static byte[] Save(Inventory source)
    {
        var data = new ZPackage();
        source.Save(data);
        return data.GetArray();
    }

    private static void Load(Container chest, byte[] data, int expectedRows)
    {
        chest.GetInventory().Load(new ZPackage(data));
        typeof(Container).GetMethod("UpdateRows", Instance).Invoke(chest, null);
        Check(chest.GetInventory().GetHeight() == expectedRows, "row count after load");
        Check(data.SequenceEqual(Save(chest.GetInventory())), "byte-identical inventory round trip");
    }

    private static void CheckChest(string name, int width, int height, int rows)
    {
        int capacity = 9 * rows;
        Check(capacity > width * height && rows >= height && width <= 9, name + " expands vanilla grid");
        var old = new Inventory("original", null, width, height);
        for (int i = 0; i < width * height; ++i) Check(old.AddItem(Item(i)), "original fill");
        var chest = Chest(name + "(Clone)", width, height);
        var inv = chest.GetInventory();
        Check(inv.GetWidth() == 9 && inv.GetHeight() == rows, name + " expanded before construction");
        Load(chest, Save(old), rows);
        foreach (var item in old.GetAllItems())
        {
            var loaded = inv.GetItemAt(item.m_gridPos.x, item.m_gridPos.y);
            Check(loaded.m_customData["check"] == item.m_customData["check"], "old position retained");
        }
        for (int i = width * height; i < capacity; ++i)
        {
            Check(inv.GetEmptySlots() == capacity - i && inv.HaveEmptySlot(), "free slots");
            Check(inv.AddItem(Item(i)), "fill new cells");
        }
        Check(!inv.HaveEmptySlot() && !inv.CanAddItem(Item(capacity), 1), "capacity check");
        var full = Save(inv);
        Check(!inv.AddItem(Item(capacity)) && Save(inv).SequenceEqual(full), "reject overflow without changes");
        var reloaded = Chest(name, width, height);
        Load(reloaded, full, rows);
        var restored = reloaded.GetInventory();
        for (int y = 0; y < rows; ++y)
            for (int x = 0; x < 9; ++x)
                Check(restored.GetItemAt(x, y) != null, "all cells addressable");
        var last = restored.GetItemAt(8, rows - 1);
        Check(restored.RemoveItem(last) && restored.GetEmptySlots() == 1, "remove last slot");
        Check(restored.AddItem(last) && restored.GetItemAt(8, rows - 1) == last, "refill last slot");
        var other = new Inventory("target", null, 9, rows);
        other.MoveAll(restored);
        Check(restored.NrOfItems() == 0 && other.NrOfItems() == capacity && other.GetTotalWeight() == capacity, "move all");

        // A world with a larger grid may have items below the new limit. The game keeps those
        // rows while occupied, then returns to the tier's size on a later load.
        var legacy = new Inventory("legacy", null, 9, 6);
        Check(legacy.AddItem(Item(99), new Vector2i(8, 5)), "old sixth-row item");
        Load(reloaded, Save(legacy), 6);
        var overflow = restored.GetItemAt(8, 5);
        Check(overflow != null && overflow.m_customData["check"] == "99", "retained old sixth row");
        Check(restored.RemoveItem(overflow), "empty old row");
        Load(reloaded, Save(restored), rows);
        legacy = new Inventory("legacy", null, 9, 6);
        for (int i = 0; i < 54; ++i)
        {
            var tagged = Item(1000 + i);
            tagged.m_customData["extra"] = "Ægir • " + new string((char)('a' + i % 26), 180 + i);
            Check(legacy.AddItem(tagged, new Vector2i(i % 9, i / 9)), "fill legacy chest");
        }
        var oldFull = Save(legacy);
        Load(reloaded, oldFull, 6);
        Check(restored.NrOfItems() == 54 && restored.GetEmptySlots() == 0, "all legacy cells available");
        foreach (var item in restored.GetAllItems().ToList())
            if (item.m_gridPos.y >= rows) Check(restored.RemoveItem(item), "remove legacy surplus");
        Load(reloaded, Save(restored), rows);
        Check(restored.NrOfItems() == capacity && restored.GetEmptySlots() == 0, "back to exact tier capacity");
        System.Console.WriteLine("Verified {0} ({1}x{2} to 9x{3})", name, width, height, rows);
    }

    private static void CheckStacksAndTransfers()
    {
        var chest = Chest("piece_chest_grausten(Clone)", 8, 5);
        var inv = chest.GetInventory();
        var wood = Item(0);
        wood.m_shared.m_maxStackSize = 50;
        wood.m_stack = 45;
        Check(inv.AddItem(wood), "add partial stack");
        for (int i = 1; i < 54; ++i) Check(inv.AddItem(Item(i)), "fill remaining slots");
        var extra = wood.Clone();
        extra.m_stack = 5;
        Check(inv.CanAddItem(extra, 5) && !inv.CanAddItem(extra, 6), "stack space at capacity");
        Check(inv.AddItem(extra) && wood.m_stack == 50 && !inv.HaveEmptySlot(), "merge at capacity");
        var player = new Inventory("player", null, 8, 4);
        player.MoveAll(inv);
        Check(player.NrOfItems() == 32 && inv.NrOfItems() == 22, "partial take all");
        var combined = inv.GetAllItems().Concat(player.GetAllItems()).ToList();
        Check(combined.Sum(i => i.m_stack) == 103, "stack counts retained");
        Check(combined.Select(i => i.m_customData["check"]).Distinct().Count() == 54, "no duplicate or lost items");
        System.Console.WriteLine("Verified partial stacks and transfer to a smaller inventory");
    }

    private static void Display(InventoryGui gui, Container container)
    {
        // Match both the game's normal display and a direct backpack tab switch.
        typeof(InventoryGui).GetField("m_currentContainer", Instance).SetValue(gui, container);
        var grid = gui.ContainerGrid;
        typeof(InventoryGrid).GetField("m_inventory", Instance).SetValue(grid, container.GetInventory());
        typeof(InventoryGrid).GetMethod("UpdateGui", Instance).Invoke(grid, new object[] { null, null });
    }

    private static void CheckLayout(int width, int height, float spacing, string name, int rows)
    {
        var gui = Blank<InventoryGui>();
        typeof(InventoryGui).GetField("m_instance", BindingFlags.Static | BindingFlags.NonPublic).SetValue(null, gui);
        var grid = Blank<InventoryGrid>();
        typeof(InventoryGrid).GetField("m_elements", Instance).SetValue(grid,
            new System.Collections.Generic.List<InventoryElement>(new InventoryElement[54]));
        typeof(InventoryGui).GetField("m_containerGrid", Instance).SetValue(gui, grid);
        gui.m_playerGrid = Blank<InventoryGrid>();
        typeof(InventoryGrid).GetField("m_inventory", Instance).SetValue(gui.m_playerGrid,
            new Inventory("player", null, 8, 4));
        grid.m_elementSpace = spacing;
        viewport = Blank<RectTransform>();
        panel = new Vector2(width, height + 46);
        var initialDelta = delta = new Vector2(0, -46);
        var initialScale = scale = new Vector3(1, 1, 1);
        var chest = Chest(name + "(Clone)", 5, 2);
        Check(chest.GetInventory().AddItem(Item(1), new Vector2i(8, rows - 1)), "occupied last cell in UI");
        var move = typeof(InventoryGui).GetMethod("MoveToUpperInventoryGrid", Instance);
        rebuilds = 0;
        Display(gui, chest);
        Check((panel.x + delta.x) >= 9 * spacing && (panel.y + delta.y) >= rows * spacing, "cells fit");
        float expectedScale = Math.Min(1f, Math.Min(width / (9 * spacing + 10), height / (rows * spacing + 10)));
        Check(Math.Abs(scale.x - expectedScale) < 0.001f, "uses this chest's row count");
        Check(Math.Abs((panel.x + delta.x) * scale.x - width) < 0.001f &&
              Math.Abs((panel.y + delta.y) * scale.y - height) < 0.001f, "same outer bounds");
        Check(scale.x == scale.y && scale.x > 0 && scale.x <= 1, "undistorted cells");
        var position = typeof(InventoryGrid).GetMethod("GetPositionFromIndex", Instance | BindingFlags.Public);
        for (int index = 0; index < 9 * rows; ++index)
        {
            var p = (Vector2i)position.Invoke(grid, new object[] { index });
            Check(p.x == index % 9 && p.y == index / 9, "grid index to slot " + index);
        }
        var fitted = delta;
        var zoom = scale;
        for (int frame = 0; frame < 100; ++frame) Display(gui, chest);
        Check(delta == fitted && scale == zoom && rebuilds == 1, "no cumulative scaling or repeated rebuilding");
        // A layout mod can resize the panel after the window's first frame.
        var basePanel = panel;
        panel = new Vector2(width * 0.75f, height * 0.75f + 46);
        Display(gui, chest);
        Check(Math.Abs((panel.x + delta.x) * scale.x - width * 0.75f) < 0.001f &&
              Math.Abs((panel.y + delta.y) * scale.y - height * 0.75f) < 0.001f &&
              panel.x + delta.x >= 9 * spacing && panel.y + delta.y >= rows * spacing, "refit in-place panel resize");
        panel = basePanel;
        Display(gui, chest);
        Check(delta == fitted && scale == zoom, "restore after panel resize");
        grid.m_elementSpace = spacing + 8;
        Display(gui, chest);
        Check(panel.x + delta.x >= 9 * (spacing + 8) && panel.y + delta.y >= rows * (spacing + 8), "adjust to changed slot spacing");
        grid.m_elementSpace = spacing;
        Display(gui, chest);
        Check(delta == fitted && scale == zoom, "restore after slot spacing change");
        var resizedByAnotherMod = typeof(Inventory).GetField("m_width", Instance);
        resizedByAnotherMod.SetValue(chest.GetInventory(), 10);
        Display(gui, chest);
        Check(delta == initialDelta && scale == initialScale, "release layout when inventory width changes");
        resizedByAnotherMod.SetValue(chest.GetInventory(), 9);
        Display(gui, chest);
        Check(delta == fitted && scale == zoom, "refit after original width returns");
        if (rows < 6)
        {
            chest.GetInventory().SetHeight(6);
            Display(gui, chest);
            Check(panel.y + delta.y >= 6 * spacing, "extra loaded rows visible");
            chest.GetInventory().SetHeight(rows);
            Display(gui, chest);
            Check(delta == fitted && scale == zoom, "recover after extra rows are removed");
        }
        gui.m_playerGrid.OnDisable();
        Check(delta == fitted && scale == zoom, "player grid independent");
        for (int x = 0; x < 9; ++x)
        {
            move.Invoke(gui, new object[] { new Vector2i(x, 0) });
            Check(moved.x == Math.Min(7, x) && moved.y == 0, "move to player column " + x);
        }
        grid.OnDisable();
        Check(delta == initialDelta && scale == initialScale, "restored on close");
        int beforeReopen = rebuilds;
        Display(gui, Chest("Backpack", 9, rows));
        Check(delta == initialDelta && scale == initialScale, "different container after close");
        Check(zoom.x == 1f || rebuilds == beforeReopen + 1, "refresh cached positions after close");
        Display(gui, Chest(name, 5, 2));
        int beforeSwitch = rebuilds;
        Display(gui, Chest("TreasureChest_meadows", 9, rows));
        Check(delta == initialDelta && scale == initialScale, "restored on switch to loot");
        Check(zoom.x == 1f || rebuilds == beforeSwitch + 1, "recenter same-size grid");
        move.Invoke(gui, new object[] { new Vector2i(8, 0) });
        Check(moved.x == 8, "other inventories retain unmodified input");
        Display(gui, Chest(name, 5, 2));
        Display(gui, Chest("Backpack", 5, 4));
        Check(delta == initialDelta && scale == initialScale, "backpack uses original layout");
        Display(gui, Chest(name, 5, 2));
        Check(delta == fitted && scale == zoom, "fit on return from backpack");
        Display(gui, Chest("piece_chest", 9, 7));
        Check(delta == initialDelta && scale == initialScale, "taller modded chest layout left alone");
        var late = Chest(name, 5, 2);
        panel.y = 46;
        Display(gui, late);
        Check(delta == initialDelta && scale == initialScale, "wait for usable viewport");
        panel.y += height;
        Display(gui, late);
        Check(delta == fitted && scale == zoom, "retry once the panel is ready");
        scale = new Vector3(0.9f, 0.9f, 1f);
        grid.OnDisable();
        Check(scale.x == 0.9f && delta == initialDelta, "preserve another layout change");
        System.Console.WriteLine("Verified {0} viewport {1}x{2}, spacing {3}", name, width, height, spacing);
    }

    private static void CheckReferences()
    {
        var metadata = typeof(Plugin).GetCustomAttribute<BepInEx.BepInPlugin>();
        Check(metadata.GUID == "oathforge.betterchest" && metadata.Name == "Oathforge Better Chest" &&
            metadata.Version.ToString() == "1.0.0", "BepInEx identity");
        using (var game = AssemblyDefinition.ReadAssembly(typeof(Container).Assembly.Location))
        {
            var body = game.MainModule.GetType("Container").Methods.Single(m => m.Name == "Awake").Body.Instructions;
            var make = body.Single(i => i.Operand is MethodReference m && m.DeclaringType.Name == "Inventory" && m.Name == ".ctor");
            Check(((FieldReference)make.Previous.Operand).Name == "m_height" &&
                  ((FieldReference)make.Previous.Previous.Previous.Operand).Name == "m_width" &&
                  ((FieldReference)make.Next.Operand).Name == "m_inventory", "actual inventory construction");
        }
    }

    private static void Run()
    {
        CheckReferences();
        var harmony = new Harmony("oathforge.betterchest");
        var patches = typeof(Plugin).Assembly.GetType("OathforgeBetterChest.ChestPatches", true);
        harmony.PatchAll(patches);
        var targets = harmony.GetPatchedMethods().Select(m => m.DeclaringType.Name + "." + m.Name).OrderBy(s => s);
        Check(targets.SequenceEqual(new[] { "Container.Awake", "InventoryGrid.OnDisable",
            "InventoryGrid.UpdateGui", "InventoryGui.MoveToUpperInventoryGrid" }), "Harmony bindings");
        var fixtures = new Harmony("offline.chest.fixtures");
        fixtures.PatchAll(typeof(Fixtures));
        prefab = Blank<GameObject>();
        CheckChest("piece_chest_private", 3, 2, 2);
        CheckChest("piece_chest_wood", 5, 2, 3);
        CheckChest("piece_chest", 6, 4, 4);
        CheckChest("piece_chest_blackmetal", 8, 4, 5);
        CheckChest("piece_chest_grausten", 8, 5, 6);
        Check(overflowWarnings == 5, "one intentional overflow per chest type");
        CheckStacksAndTransfers();
        foreach (var name in new[] { "TreasureChest_meadows", "TreasureChest_meadows(Clone)", "piece_chest_barrel",
            "piece_chest_warderobe", "piece_chest_treasure", "piece_chest_modded", "piece_chest_wood(Clone)extra",
            "piece_chest(Clone)(Clone)", "TW_RuneforgeStorage", "Cart", "TombStone", "Ship", "Backpack",
            "MWL_port_chest_wood", "MWL_port_chest_blackmetal(Clone)", "MWL_port_chest_finewood", "MWL_port_chest_dvergr",
            "piece_chest_drawer(Clone)", "TW_RuneforgeStorage(Clone)", "piece_chest_extra", "piece_chest_wood ", "" })
        {
            var other = Chest(name, 5, 2);
            Check(other.m_width == 5 && other.m_height == 2, "unchanged " + name);
        }
        Check(Chest("piece_chest", 10, 4).m_width == 10, "never narrow");
        Check(Chest("piece_chest", 6, 7).m_height == 7, "never shorten");
        Check(Chest("piece_chest", 0, 0).m_width == 0, "invalid dimensions");
        CheckLayout(570, 294, 70f, "piece_chest_private", 2);
        CheckLayout(570, 294, 70f, "piece_chest_wood", 3);
        CheckLayout(570, 294, 70f, "piece_chest", 4);
        CheckLayout(570, 294, 70f, "piece_chest_blackmetal", 5);
        CheckLayout(570, 294, 70f, "piece_chest_grausten", 6);
        CheckLayout(490, 252, 70f, "piece_chest_grausten", 6);
        CheckLayout(690, 460, 70f, "piece_chest_grausten", 6);
        CheckLayout(510, 440, 65f, "piece_chest_grausten", 6);
#if CHECK_MODS
        CheckProfileMethods();
#endif
        fixtures.UnpatchSelf();
        harmony.UnpatchSelf();
        Check(!harmony.GetPatchedMethods().Any(), "clean unpatch");
    }
}
