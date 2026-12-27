// Optional interoperability checks, restricted to audited assemblies in the
// archived reference fixture. No plugin startup, patch discovery or RPC calls.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using BepInEx.Configuration;
using HarmonyLib;

static partial class OfflineChecks
{
    const BindingFlags AllMethods = BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Static | BindingFlags.Instance;

    static Assembly Reference(string relative, string hash)
    {
        var root = Directory.GetParent(typeof(Harmony).Assembly.Location).Parent;
        var bytes = File.ReadAllBytes(Path.Combine(root.FullName, "plugins", relative));
        using (var sha = SHA256.Create())
            Check(BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-", "") == hash, relative + " fixture identity");
        return Assembly.Load(bytes);
    }

    static void CheckProfileMethods()
    {
        var multi = Reference(@"MSchmoecker-MultiUserChest\MultiUserChest.dll",
            "AFE0D6B437495FB6624A049BA72C2393572C8C02E1221AC090F16C0D99914514");
        var quick = Reference(@"Goldenrevolver-Quick_Stack_Store_Sort_Trash_Restock\QuickStackStore.dll",
            "71CCC644DA95D4FA94897968D5D90331210A574A6C65129DC8EC6032E3CF6EEB");
        var bags = Reference(@"Vapok-AdventureBackpacks\AdventureBackpacks.dll",
            "110E8A893DB78D6C7BC1EF1E9A1F872160B586605634377922632887D3549B1A");
        var equipment = Reference(@"RandyKnapp-EquipmentAndQuickSlots\EquipmentAndQuickSlots.dll",
            "71793A5B8EB8287FF1DA4E90223CB0446438B6FF8DFC580A305C2A28D5DEB59B");
        var archery = Reference(@"ishid4-BetterArchery\BetterArchery.dll",
            "86D9594C2151E2AFE56B609E34CB398D27EA2E6BCBA6FF360C12568BF1285C54");
        var inventoryPatches = equipment.GetType("EquipmentAndQuickSlots.InventoryPatches+Inventory_FindEmptySlot_VisibleRowsThenQuickSlots", true);
        var equipmentHooks = new Harmony("offline.chest.slotfixture");
        equipmentHooks.Patch(AccessTools.Method(typeof(Inventory), "FindEmptySlot"),
            prefix: new HarmonyMethod(inventoryPatches.GetMethod("Prefix", AllMethods)),
            postfix: new HarmonyMethod(inventoryPatches.GetMethod("Postfix", AllMethods)));
        var capacity = equipment.GetType("EquipmentAndQuickSlots.InventoryPatches+Inventory_CanAddItem_ItemData_CountSlotCapacity", true);
        equipmentHooks.Patch(AccessTools.Method(typeof(Inventory), "CanAddItem", new[] { typeof(ItemDrop.ItemData), typeof(int) }),
            prefix: new HarmonyMethod(capacity.GetMethod("Prefix", AllMethods)),
            postfix: new HarmonyMethod(capacity.GetMethod("Postfix", AllMethods)));
        var gridUpdate = AccessTools.Method(typeof(InventoryGrid), "UpdateGui");
        var controls = equipment.GetType("EquipmentAndQuickSlots.GamepadNavigation+InventoryGui_MoveToUpperInventoryGrid_LandOnInventory", true);
        equipmentHooks.Patch(AccessTools.Method(typeof(InventoryGui), "MoveToUpperInventoryGrid"),
            prefix: new HarmonyMethod(controls.GetMethod("Prefix", AllMethods)),
            postfix: new HarmonyMethod(controls.GetMethod("Postfix", AllMethods)));
        foreach (var post in new[] {
            equipment.GetType("EquipmentAndQuickSlots.EquipmentPanel+InventoryGrid_UpdateGui_RelocateSlotElements", true).GetMethod("Postfix", AllMethods),
            archery.GetType("BetterArchery.InventoryGrid_UpdateGui_Patch", true).GetMethod("Postfix", AllMethods),
            quick.GetType("QuickStackStore.BorderRenderer", true).GetMethod("UpdateGui", AllMethods)
        }) equipmentHooks.Patch(gridUpdate, postfix: new HarmonyMethod(post));
        Check(equipmentHooks.GetPatchedMethods().Count() == 4, "companion hook registration");
        CheckStacksAndTransfers();
        var request = multi.GetType("MultiUserChest.RequestMove", true);
        var previewType = multi.GetType("MultiUserChest.SlotPreview", true);
        var helper = multi.GetType("MultiUserChest.InventoryHelper", true);
        var find = helper.GetMethod("FindEmptySlot", AllMethods);
        var sort = quick.GetType("QuickStackStore.SortModule", true).GetMethod("GetAllowedSlots", AllMethods);
        var topDown = quick.GetType("QuickStackStore.QSSConfig+GeneralConfig", true)
            .GetField("UseTopDownLogicForEverything", AllMethods);
        var setting = Blank<ConfigEntry<bool>>();
        topDown.SetValue(null, setting);
        foreach (var name in new[] { "piece_chest_private", "piece_chest_wood", "piece_chest",
            "piece_chest_blackmetal", "piece_chest_grausten" })
        {
            var chest = Chest(name + "(Clone)", 3, 2);
            var inv = chest.GetInventory();
            int rows = inv.GetHeight();
            // Quick Stack passes true and a null player configuration for chest sorting.
            foreach (bool direction in new[] { false, true })
            {
                typeof(ConfigEntry<bool>).GetField("_typedValue", Instance).SetValue(setting, direction);
                var slots = (List<Vector2i>)sort.Invoke(null, new object[] { inv, true, null });
                Check(slots.Count == rows * 9, "quick sort size");
                for (int i = 0; i < slots.Count; ++i)
                    Check(slots[i].x == i % 9 && slots[i].y == (direction ? i / 9 : rows - 1 - i / 9), "sort order");
            }
            var start = new Vector2i(0, 0);
            var last = new Vector2i(8, rows - 1);
            var reserved = new List<Vector2i>();
            for (int i = 0; i < rows * 9; i++)
            {
                var next = (Vector2i)find.Invoke(null, new object[] { inv, reserved });
                Check(next.x == i % 9 && next.y == i / 9, "shared chest free slot");
                Check(inv.AddItem(Item(i), next), "fill shared slot");
            }
            var full = (Vector2i)find.Invoke(null, new object[] { inv, reserved });
            Check(full.x == -1 && full.y == -1, "shared chest full");
            var original = inv.GetItemAt(last.x, last.y);
            var message = Activator.CreateInstance(request, AllMethods, null, new object[] { original, start, 1, inv }, null);
            var data = (ZPackage)request.GetMethod("WriteToPackage", AllMethods).Invoke(message, null);
            var decoded = Activator.CreateInstance(request, AllMethods, null, new object[] { new ZPackage(data.GetArray()) }, null);
            Check(((Vector2i)request.GetField("fromPos").GetValue(decoded)).Equals(last), "source coordinate round trip");
            Check(((Vector2i)request.GetField("toPos").GetValue(decoded)).Equals(start), "destination coordinate round trip");
            Check(inv.RemoveItem(original), "release bottom corner");
            reserved.Add(last);
            Check(((Vector2i)find.Invoke(null, new object[] { inv, reserved })).x == -1, "reserved shared cell");
            var preview = Activator.CreateInstance(previewType, AllMethods, null, new object[] { inv }, null);
            var previewAdd = previewType.GetMethod("Add", AllMethods, null, new[] { typeof(Vector2i), typeof(ItemDrop.ItemData) }, null);
            previewAdd.Invoke(preview, new object[] { last, original });
            var args = new object[] { last, null };
            Check((bool)previewType.GetMethod("GetSlot", AllMethods).Invoke(preview, args), "MUC preview changed");
            Check(((ItemDrop.ItemData)args[1]).m_customData["check"] == original.m_customData["check"] &&
                inv.GetItemAt(8, rows - 1) == null, "MUC preview leaves the real slot empty");

            // Exercise a 50-unit base stack at the profile's 10x multiplier.
            var add = helper.GetMethod("AddItemToInventory", AllMethods);
            var material = Item(900);
            material.m_shared.m_maxStackSize = 500;
            material.m_stack = 500;
            Check((bool)add.Invoke(null, new object[] { inv, material, 410, last }), "MUC insert in final cell");
            Check((bool)add.Invoke(null, new object[] { inv, material, 90, last }), "MUC stack to 500");
            Check(!(bool)add.Invoke(null, new object[] { inv, material, 1, last }), "MUC reject 501st");
            Check(inv.CountItems("test900", 2, false) == 500, "crafting can count final cell");
            inv.RemoveItem("test900", 137, 2, false);
            Check(inv.CountItems("test900", 2, false) == 363, "crafting deduction");
            Check(inv.RemoveItem(inv.GetItemAt(0, 0)), "free first cell");
            Check((bool)add.Invoke(null, new object[] { inv, material, 130, start }), "split stack");
            var merge = sort.DeclaringType.GetMethod("MergeStacks", AllMethods);
            var tagged = Save(inv);
            merge.Invoke(null, new object[] { inv.GetAllItems().ToList(), inv });
            Check(tagged.SequenceEqual(Save(inv)), "Quick Stack preserves tagged items");
            // Quick Stack intentionally leaves any item with custom data alone.
            // Remove only our fixture's identity tag from the two synthetic stacks.
            foreach (var stack in inv.GetAllItems().Where(i => i.m_shared.m_name == "test900"))
                stack.m_customData.Remove("check");
            merge.Invoke(null, new object[] { inv.GetAllItems().ToList(), inv });
            Check(inv.CountItems("test900", 2, false) == 493 && inv.GetEmptySlots() == 1, "Quick Stack merges without loss");
            Load(chest, Save(inv), rows);
            Check(inv.CountItems("test900", 2, false) == 493, "merged stack after reload");
            System.Console.WriteLine("Verified Quick Stack sorting slots and merges, MultiUserChest moves, previews and stacks for " + name);
        }

        // Combine the real tab mod's grid prefix with our patches, without activating its plugin.
        var prefix = bags.GetType("AdventureBackpacks.Patches.InventoryGridPatches+UpdateGuiPatch", true)
            .GetMethod("Prefix", AllMethods);
        var tabs = new Harmony("offline.chest.tabfixture");
        foreach (int priority in new[] { Priority.High, Priority.Low })
        {
            tabs.Patch(gridUpdate,
                prefix: new HarmonyMethod(prefix) { priority = priority });
            try { CheckLayout(570, 294, 70f, "piece_chest", 4); }
            finally { tabs.UnpatchSelf(); }
        }
        equipmentHooks.UnpatchSelf();
        Check(!tabs.GetPatchedMethods().Any() && !equipmentHooks.GetPatchedMethods().Any(), "companion cleanup");
        System.Console.WriteLine("Verified Adventure Backpacks in both patch orders alongside Equipment and Quick Slots, Better Archery and Quick Stack");
    }
}
